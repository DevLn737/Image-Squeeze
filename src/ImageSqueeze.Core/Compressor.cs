using System.Drawing;
using PhotoSauce.MagicScaler;

namespace ImageSqueeze.Core;

/// <summary>
/// Выполняет сжатие изображения с сохранением формата входного файла.
/// Для каждого файла перебирает варианты кодирования (quality ramp для JPEG,
/// lossless/quantization для PNG), выбирает минимальный по размеру,
/// удовлетворяющий порогу SSIM. Если выигрыш в размере меньше порога —
/// выходной файл не создаётся.
/// </summary>
public sealed class Compressor
{
    // Регистрируем WIC-кодеки Windows один раз на процесс. На .NET 6+ MagicScaler
    // не регистрирует их автоматически (в отличие от .NET Framework). Без этого
    // вызовы ProcessImage падают с WINCODEC_ERR_COMPONENTINITIALIZEFAILURE (0x88982F60).
    static Compressor()
    {
        // Идёмпотентная инициализация WIC-кодеков.
        CodecSetup.EnsureConfigured();
    }

    // Кандидаты качества для JPEG — перебираются от высокого к низкому.
    // Минимальный по размеру, прошедший порог SSIM, побеждает.
    private static readonly int[] JpegQualityRamp = { 90, 85, 80, 75, 70 };

    private readonly CompressionOptions _options;

    /// <summary>
    /// Создаёт компрессор с указанными настройками.
    /// </summary>
    /// <param name="options">Настройки сжатия.</param>
    public Compressor(CompressionOptions? options = null)
    {
        _options = options ?? CompressionOptions.Default;
    }

    /// <summary>
    /// Сжимает один файл. Выходной файл создаётся рядом с суффиксом
    /// <see cref="CompressionOptions.OutputSuffix"/>.
    /// </summary>
    /// <param name="inputPath">Путь к исходному файлу.</param>
    /// <returns>Результат операции.</returns>
    public CompressionResult Compress(string inputPath)
    {
        // Гарантируем регистрацию кодеков перед первой операцией.
        CodecSetup.EnsureConfigured();

        if (!File.Exists(inputPath))
        {
            return new CompressionResult
            {
                InputPath = inputPath,
                Status = CompressionStatus.Error,
                ErrorMessage = "Input file does not exist",
            };
        }

        var format = ImageFormatDetector.FromPath(inputPath);
        if (format == ImageFormat.Unknown)
        {
            return new CompressionResult
            {
                InputPath = inputPath,
                Status = CompressionStatus.UnsupportedFormat,
            };
        }

        long originalSize = new FileInfo(inputPath).Length;
        try
        {
            var info = ImageFileInfo.Load(inputPath);
            int width = info.Frames[0].Width;
            int height = info.Frames[0].Height;

            // Эталонные пиксели для расчёта SSIM (один раз). Materialлизуем
            // пиксели, чтобы не зависеть от жизненного цикла pipeline.
            double[] referenceLuma;
            using (var refPipeline = MagicImageProcessor.BuildPipeline(inputPath,
                new ProcessImageSettings
                {
                    Width = 0,
                    Height = 0,
                    ResizeMode = CropScaleMode.Crop,
                    ColorProfileMode = ColorProfileMode.Ignore,
                }))
            {
                referenceLuma = SsimCalculator.ExtractLuma(refPipeline.PixelSource);
            }

            byte[]? bestBuffer = null;
            long bestSize = long.MaxValue;
            double bestSsim = 0;

            foreach (var candidate in EnumerateCandidates(format))
            {
                using var ms = new MemoryStream();
                var settings = BuildSettings(format, candidate, width, height);
                MagicImageProcessor.ProcessImage(inputPath, ms, settings);

                if (ms.Length >= bestSize)
                {
                    continue; // Кандидат не лучше уже найденного.
                }

                // Materialлизуем luma кандидата, пока pipeline жив.
                double[] candidateLuma;
                byte[] candidateBytes = ms.ToArray();
                using (var candPipeline = MagicImageProcessor.BuildPipeline(
                    new MemoryStream(candidateBytes),
                    new ProcessImageSettings
                    {
                        Width = 0,
                        Height = 0,
                        ResizeMode = CropScaleMode.Crop,
                        ColorProfileMode = ColorProfileMode.Ignore,
                    }))
                {
                    candidateLuma = SsimCalculator.ExtractLuma(candPipeline.PixelSource);
                }

                double ssim = SsimCalculator.Calculate(referenceLuma, candidateLuma, width, height);

                if (ssim >= _options.MinSsim)
                {
                    bestBuffer = candidateBytes;
                    bestSize = candidateBytes.Length;
                    bestSsim = ssim;
                }
            }

            if (bestBuffer is null)
            {
                return new CompressionResult
                {
                    InputPath = inputPath,
                    Status = CompressionStatus.SkippedQualityThreshold,
                    OriginalSize = originalSize,
                };
            }

            // Проверяем порог выигрыша в размере.
            if ((double)bestSize / originalSize > 1.0 - _options.MinSizeGain)
            {
                return new CompressionResult
                {
                    InputPath = inputPath,
                    Status = CompressionStatus.SkippedAlreadyOptimal,
                    OriginalSize = originalSize,
                    CompressedSize = bestSize,
                    Ssim = bestSsim,
                };
            }

            string outputPath = ResolveOutputPath(inputPath);
            File.WriteAllBytes(outputPath, bestBuffer);

            return new CompressionResult
            {
                InputPath = inputPath,
                OutputPath = outputPath,
                Status = CompressionStatus.Compressed,
                OriginalSize = originalSize,
                CompressedSize = bestSize,
                Ssim = bestSsim,
            };
        }
        catch (Exception ex)
        {
            return new CompressionResult
            {
                InputPath = inputPath,
                Status = CompressionStatus.Error,
                OriginalSize = originalSize,
                ErrorMessage = ex.Message,
            };
        }
    }

    /// <summary>
    /// Перебирает варианты кодирования для данного формата.
    /// </summary>
    private static IEnumerable<Candidate> EnumerateCandidates(ImageFormat format)
    {
        switch (format)
        {
            case ImageFormat.Jpeg:
                // JPEG не имеет lossless-режима — только quality ramp.
                foreach (var q in JpegQualityRamp)
                {
                    yield return new Candidate(CandidateKind.JpegQuality, q);
                }
                break;

            case ImageFormat.Png:
                // PNG всегда lossless. 8-bit палитра проходит SSIM только при
                // достаточном числе цветов — иначе отбрасывается порогом.
                yield return new Candidate(CandidateKind.PngIndexed256, 0);
                yield return new Candidate(CandidateKind.PngTrueColor, 0);
                break;

            case ImageFormat.WebP:
                // WebP через WIC требует установки "WebP Image Extensions" из
                // Microsoft Store. Используем дефолтные настройки энкодера
                // (WIC-кодек сам подбирает оптимальное качество).
                yield return new Candidate(CandidateKind.WebpDefault, 0);
                break;
        }
    }

    /// <summary>
    /// Строит <see cref="ProcessImageSettings"/> для конкретного кандидата.
    /// </summary>
    private ProcessImageSettings BuildSettings(
        ImageFormat format, Candidate candidate, int width, int height)
    {
        // Width=0/Height=0 — без масштабирования (сохраняем исходный размер).
        var settings = new ProcessImageSettings
        {
            Width = 0,
            Height = 0,
            ResizeMode = CropScaleMode.Crop,
            Sharpen = false,
            ColorProfileMode = ColorProfileMode.Ignore,
        };

        if (_options.KeepMetadata)
        {
            // Копируем базовый набор метаданных (EXIF, IPTC, XMP, ICC).
            settings.MetadataNames = new[]
            {
                "/app1/{exif}",
                "/app1/{iptc}",
                "/xmp",
                "/app2/icc",
            };
        }

        settings.EncoderOptions = candidate.Kind switch
        {
            CandidateKind.JpegQuality => new JpegEncoderOptions(
                candidate.Value,
                ChromaSubsampleMode.Subsample420,
                false),

            CandidateKind.PngTrueColor => new PngEncoderOptions(
                PngFilter.Adaptive,
                false),

            CandidateKind.PngIndexed256 => new PngIndexedEncoderOptions(
                256,
                null,
                DitherMode.ErrorDiffusion,
                PngFilter.Adaptive,
                false),

            CandidateKind.WebpDefault => null, // использовать дефолтный энкодер WIC

            _ => settings.EncoderOptions,
        };

        return settings;
    }

    /// <summary>
    /// Вычисляет путь выходного файла с суффиксом и разрешением коллизий
    /// в стиле Explorer: name_compressed.jpg, name_compressed (1).jpg и т.д.
    /// </summary>
    private string ResolveOutputPath(string inputPath)
    {
        string dir = Path.GetDirectoryName(inputPath) ?? string.Empty;
        string name = Path.GetFileNameWithoutExtension(inputPath);
        string ext = Path.GetExtension(inputPath);
        string baseName = $"{name}{_options.OutputSuffix}";

        string candidate = Path.Combine(dir, baseName + ext);
        if (!File.Exists(candidate))
        {
            return candidate;
        }

        for (int i = 1; i < 1000; i++)
        {
            candidate = Path.Combine(dir, $"{baseName} ({i}){ext}");
            if (!File.Exists(candidate))
            {
                return candidate;
            }
        }

        // Фоллбэк с уникальным суффиксом.
        return Path.Combine(dir, $"{baseName}_{Guid.NewGuid():N}{ext}");
    }

    private readonly record struct Candidate(CandidateKind Kind, int Value);

    private enum CandidateKind
    {
        JpegQuality,
        PngTrueColor,
        PngIndexed256,
        WebpDefault,
    }
}
