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
    private readonly HashSet<string> _reservedPaths =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Создаёт компрессор с указанными настройками.
    /// </summary>
    /// <param name="options">Настройки сжатия.</param>
    public Compressor(CompressionOptions? options = null)
    {
        _options = options ?? CompressionOptions.Default;
        ValidateOptions(_options);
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
            if (info.Frames.Count == 0)
            {
                throw new InvalidDataException("Image does not contain any frames.");
            }

            // SSIM пока вычисляется только для одного кадра. Не превращаем
            // анимированный GIF в статический и не выбираем палитру по одному
            // кадру, игнорируя качество остальных.
            if (format == ImageFormat.Gif && info.Frames.Count > 1)
            {
                return new CompressionResult
                {
                    InputPath = inputPath,
                    Status = CompressionStatus.SkippedMultiFrameImage,
                    OriginalSize = originalSize,
                };
            }

            // Эталонные пиксели для расчёта SSIM (один раз). Materialлизуем
            // пиксели, чтобы не зависеть от жизненного цикла pipeline.
            byte[] referenceLuma;
            int referenceWidth;
            int referenceHeight;
            using (var refPipeline = MagicImageProcessor.BuildPipeline(inputPath,
                new ProcessImageSettings
                {
                    Width = 0,
                    Height = 0,
                    ResizeMode = CropScaleMode.Crop,
                    ColorProfileMode = ColorProfileMode.Ignore,
                }))
            {
                referenceWidth = refPipeline.PixelSource.Width;
                referenceHeight = refPipeline.PixelSource.Height;
                referenceLuma = SsimCalculator.ExtractLuma(refPipeline.PixelSource);
            }

            byte[]? bestBuffer = null;
            long bestSize = long.MaxValue;
            double bestSsim = 0;

            foreach (var candidate in EnumerateCandidates(format))
            {
                using var ms = new MemoryStream();
                var settings = BuildSettings(format, candidate);
                MagicImageProcessor.ProcessImage(inputPath, ms, settings);

                if (ms.Length >= bestSize)
                {
                    continue; // Кандидат не лучше уже найденного.
                }

                // Materialлизуем luma кандидата, пока pipeline жив.
                byte[] candidateLuma;
                int candidateWidth;
                int candidateHeight;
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
                    candidateWidth = candPipeline.PixelSource.Width;
                    candidateHeight = candPipeline.PixelSource.Height;
                    candidateLuma = SsimCalculator.ExtractLuma(candPipeline.PixelSource);
                }

                if (candidateWidth != referenceWidth ||
                    candidateHeight != referenceHeight)
                {
                    throw new InvalidDataException(
                        "Encoder changed image dimensions: " +
                        $"{referenceWidth}x{referenceHeight} -> " +
                        $"{candidateWidth}x{candidateHeight}.");
                }

                double ssim = SsimCalculator.Calculate(
                    referenceLuma,
                    candidateLuma,
                    referenceWidth,
                    referenceHeight);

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

            string outputPath = WriteOutputAtomically(inputPath, bestBuffer);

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
        catch (EncoderUnavailableException ex)
        {
            return new CompressionResult
            {
                InputPath = inputPath,
                Status = CompressionStatus.CodecUnavailable,
                OriginalSize = originalSize,
                ErrorMessage = ex.Message,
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
                // NoDither — лучший выбор для скриншотов/диаграмм (ограниченная
                // палитра); ErrorDiffusion — для фотографий, но добавляет шум
                // и часто проигрывает даже truecolor'у по размеру.
                yield return new Candidate(CandidateKind.PngIndexed256NoDither, 0);
                yield return new Candidate(CandidateKind.PngIndexed256, 0);
                yield return new Candidate(CandidateKind.PngTrueColor, 0);
                break;

            case ImageFormat.WebP:
                // WebP через WIC требует установки "WebP Image Extensions" из
                // Microsoft Store. Используем дефолтные настройки энкодера
                // (WIC-кодек сам подбирает оптимальное качество).
                yield return new Candidate(CandidateKind.WebpDefault, 0);
                break;

            case ImageFormat.Bmp:
                // У BMP нет универсальных параметров сжатия в MagicScaler.
                // Перекодируем системным WIC-кодеком и применяем общий порог
                // выигрыша, сохраняя BMP-контейнер.
                yield return new Candidate(CandidateKind.BmpDefault, 0);
                break;

            case ImageFormat.Gif:
                // GIF оптимизируем по палитре.
                yield return new Candidate(CandidateKind.GifPalette256, 0);
                yield return new Candidate(CandidateKind.GifPalette128, 0);
                yield return new Candidate(CandidateKind.GifPalette64, 0);
                break;
        }
    }

    /// <summary>
    /// Строит <see cref="ProcessImageSettings"/> для конкретного кандидата.
    /// </summary>
    private ProcessImageSettings BuildSettings(
        ImageFormat format, Candidate candidate)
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

        string mime = ImageFormatDetector.ToMime(format);
        if (!settings.TrySetEncoderFormat(mime))
        {
            throw new EncoderUnavailableException(
                $"No encoder is registered for '{mime}'.");
        }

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
        else
        {
            // По умолчанию сохраняем только цветовой профиль (ICC) для правильной цветопередачи,
            // а тяжелые/конфиденциальные метаданные (EXIF, IPTC, XMP, GPS) отбрасываем.
            settings.MetadataNames = new[]
            {
                "/app2/icc"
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

            CandidateKind.PngIndexed256NoDither => new PngIndexedEncoderOptions(
                256,
                null,
                DitherMode.None,
                PngFilter.Adaptive,
                false),

            CandidateKind.PngIndexed256 => new PngIndexedEncoderOptions(
                256,
                null,
                DitherMode.ErrorDiffusion,
                PngFilter.Adaptive,
                false),

            // TrySetEncoderFormat уже установил настройки выбранного WIC-кодека.
            CandidateKind.WebpDefault => settings.EncoderOptions,

            CandidateKind.GifPalette256 => new GifEncoderOptions(
                256, null, DitherMode.ErrorDiffusion),
            CandidateKind.GifPalette128 => new GifEncoderOptions(
                128, null, DitherMode.ErrorDiffusion),
            CandidateKind.GifPalette64 => new GifEncoderOptions(
                64, null, DitherMode.ErrorDiffusion),

            _ => settings.EncoderOptions,
        };

        return settings;
    }

    private static void ValidateOptions(CompressionOptions options)
    {
        if (!double.IsFinite(options.MinSsim) ||
            options.MinSsim is < 0 or > 1)
        {
            throw new ArgumentOutOfRangeException(
                nameof(options), "MinSsim must be between 0 and 1.");
        }

        if (!double.IsFinite(options.MinSizeGain) ||
            options.MinSizeGain is < 0 or > 1)
        {
            throw new ArgumentOutOfRangeException(
                nameof(options), "MinSizeGain must be between 0 and 1.");
        }

        if (string.IsNullOrWhiteSpace(options.OutputSuffix) ||
            options.OutputSuffix.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            throw new ArgumentException(
                "OutputSuffix must be a non-empty valid file-name suffix.",
                nameof(options));
        }
    }

    /// <summary>
    /// Записывает результат через временный файл в той же директории и
    /// атомарно переименовывает его. File.Move без overwrite защищает от
    /// межпроцессной гонки за одинаковое выходное имя.
    /// </summary>
    private string WriteOutputAtomically(string inputPath, byte[] buffer)
    {
        string directory = Path.GetDirectoryName(inputPath) ?? string.Empty;
        string tempPath = Path.Combine(
            directory, $".image-squeeze-{Guid.NewGuid():N}.tmp");

        File.WriteAllBytes(tempPath, buffer);
        try
        {
            for (int attempt = 0; attempt < 1001; attempt++)
            {
                string outputPath = ResolveOutputPath(inputPath);
                try
                {
                    File.Move(tempPath, outputPath, overwrite: false);
                    return outputPath;
                }
                catch (IOException) when (File.Exists(outputPath))
                {
                    // Другой процесс успел занять имя после проверки.
                }
            }

            throw new IOException("Could not reserve a unique output path.");
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }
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

        lock (_reservedPaths)
        {
            string candidate = Path.Combine(dir, baseName + ext);
            if (!File.Exists(candidate) && _reservedPaths.Add(candidate))
            {
                return candidate;
            }

            for (int i = 1; i < 1000; i++)
            {
                candidate = Path.Combine(dir, $"{baseName} ({i}){ext}");
                if (!File.Exists(candidate) && _reservedPaths.Add(candidate))
                {
                    return candidate;
                }
            }

            // Фоллбэк с уникальным суффиксом.
            candidate = Path.Combine(dir, $"{baseName}_{Guid.NewGuid():N}{ext}");
            _reservedPaths.Add(candidate);
            return candidate;
        }
    }

    private readonly record struct Candidate(CandidateKind Kind, int Value);

    private enum CandidateKind
    {
        JpegQuality,
        PngTrueColor,
        PngIndexed256NoDither,
        PngIndexed256,
        WebpDefault,
        BmpDefault,
        GifPalette256,
        GifPalette128,
        GifPalette64,
    }

    private sealed class EncoderUnavailableException(string message)
        : Exception(message);
}
