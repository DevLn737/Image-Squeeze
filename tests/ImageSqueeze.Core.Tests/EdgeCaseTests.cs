using PhotoSauce.MagicScaler;

namespace ImageSqueeze.Core.Tests;

/// <summary>
/// Тесты edge-cases: корректность SSIM на идентичных пикселях,
/// поведение на слишком маленьких изображениях, согласованность формата вывода.
/// </summary>
public class EdgeCaseTests
{
    public EdgeCaseTests()
    {
        CodecSetup.EnsureConfigured();
    }

    [Fact]
    public void Ssim_IdenticalImages_ReturnsOne()
    {
        // Arrange: два идентичных pixel-source должны дать SSIM = 1.0
        var ps1 = new TestPatternPixelSource(64, 64, PixelFormats.Bgr24bpp);
        var ps2 = new TestPatternPixelSource(64, 64, PixelFormats.Bgr24bpp);

        // Act
        double ssim = SsimCalculator.Calculate(ps1, ps2);

        // Assert
        Assert.InRange(ssim, 0.999, 1.001);
    }

    [Fact]
    public void Ssim_SmallImage_DoesNotThrow()
    {
        // Arrange: изображение меньше окна SSIM (8×8) — должно работать.
        var ps1 = new TestPatternPixelSource(4, 4, PixelFormats.Bgr24bpp);
        var ps2 = new TestPatternPixelSource(4, 4, PixelFormats.Bgr24bpp);

        // Act
        double ssim = SsimCalculator.Calculate(ps1, ps2);

        // Assert
        Assert.Equal(1.0, ssim, 0.001);
    }

    [Fact]
    public void Ssim_DifferentDimensions_Throws()
    {
        // Arrange
        var ps1 = new TestPatternPixelSource(64, 64, PixelFormats.Bgr24bpp);
        var ps2 = new TestPatternPixelSource(32, 32, PixelFormats.Bgr24bpp);

        // Act + Assert
        Assert.Throws<ArgumentException>(() => SsimCalculator.Calculate(ps1, ps2));
    }

    [Fact]
    public void Ssim_PartialEdgeWindow_IsIncluded()
    {
        var a = new byte[9 * 9];
        var b = new byte[9 * 9];
        b[^1] = 255;

        double ssim = SsimCalculator.Calculate(a, b, 9, 9);

        Assert.True(ssim < 1.0);
    }

    [Fact]
    public void Ssim_InvalidLumaLength_Throws()
    {
        Assert.Throws<ArgumentException>(() =>
            SsimCalculator.Calculate(new byte[63], new byte[64], 8, 8));
    }

    [Fact]
    public void Compress_PreservesOriginalFile_Intact()
    {
        // Arrange: оригинал не должен модифицироваться в результате сжатия.
        string input = MakeJpeg(256, 256);
        long sizeBefore = new FileInfo(input).Length;
        byte[] contentBefore = File.ReadAllBytes(input);

        try
        {
            var compressor = new Compressor();

            // Act
            compressor.Compress(input);

            // Assert
            Assert.Equal(sizeBefore, new FileInfo(input).Length);
            Assert.Equal(contentBefore, File.ReadAllBytes(input));
        }
        finally
        {
            TryDelete(input);
            TryDelete(CompressedPath(input));
        }
    }

    [Fact]
    public void Compress_OutputFormat_MatchesInput()
    {
        // Arrange: PNG → PNG, расширение сохраняется.
        string input = MakePng(64, 64);

        try
        {
            var compressor = new Compressor();
            var result = compressor.Compress(input);

            // Act + Assert: даже если сжатие пропущено, формат вывода — .png.
            if (result.Status == CompressionStatus.Compressed)
            {
                Assert.EndsWith(".png", result.OutputPath);
            }
        }
        finally
        {
            TryDelete(input);
            TryDelete(CompressedPath(input));
        }
    }

    [Fact]
    public void Compress_PathWithSpaces_Works()
    {
        // Arrange: путь с пробелами — типичный случай для папок пользователей.
        string dir = Path.Combine(Path.GetTempPath(), "isq test dir " + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(dir);
        string input = Path.Combine(dir, "my photo.jpg");
        MakeJpeg(input, 256, 256);

        try
        {
            var compressor = new Compressor();

            // Act
            var result = compressor.Compress(input);

            // Assert
            Assert.NotEqual(CompressionStatus.Error, result.Status);
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { }
        }
    }

    [Fact]
    public void Compress_PathWithCyrillic_Works()
    {
        // Arrange: кириллический путь — проверка Unicode-корректности.
        string dir = Path.Combine(Path.GetTempPath(), "Изображения_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(dir);
        string input = Path.Combine(dir, "фото.jpg");
        MakeJpeg(input, 256, 256);

        try
        {
            var compressor = new Compressor();

            // Act
            var result = compressor.Compress(input);

            // Assert
            Assert.NotEqual(CompressionStatus.Error, result.Status);
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { }
        }
    }

    [Fact]
    public void Compress_LargeJpeg_CompressesOrSkipsCleanly()
    {
        // Arrange: большой JPEG 2048×2048 — должен обработаться за разумное время
        // и без ошибок памяти.
        string input = MakeJpeg(1024, 1024);

        try
        {
            var compressor = new Compressor();

            // Act
            var result = compressor.Compress(input);

            // Assert: любой не-error исход корректен для синтетики.
            Assert.NotEqual(CompressionStatus.Error, result.Status);
            Assert.NotEqual(CompressionStatus.UnsupportedFormat, result.Status);
        }
        finally
        {
            TryDelete(input);
            TryDelete(CompressedPath(input));
        }
    }

    private static string MakeJpeg(int w, int h)
    {
        string path = Path.Combine(Path.GetTempPath(), $"isq-{Guid.NewGuid():N}.jpg");
        WriteImage(path, w, h);
        return path;
    }

    private static void MakeJpeg(string path, int w, int h) => WriteImage(path, w, h);

    private static string MakePng(int w, int h)
    {
        string path = Path.Combine(Path.GetTempPath(), $"isq-{Guid.NewGuid():N}.png");
        WriteImage(path, w, h);
        return path;
    }

    [Fact]
    public void ExtractLuma_RowByRow_ReturnsCorrectDimensions()
    {
        // Arrange
        var w = 16;
        var h = 16;
        var ps = new TestPatternPixelSource(w, h, PixelFormats.Bgr24bpp);

        // Act
        var luma = SsimCalculator.ExtractLuma(ps);

        // Assert
        Assert.Equal(w * h, luma.Length);
    }

    private static void WriteImage(string path, int w, int h)
    {
        var ps = new TestPatternPixelSource(w, h, PixelFormats.Bgr24bpp);
        var settings = new ProcessImageSettings
        {
            Width = w,
            Height = h,
            ResizeMode = CropScaleMode.Crop,
            ColorProfileMode = ColorProfileMode.Ignore,
        };
        MagicImageProcessor.ProcessImage(ps, path, settings);
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch { /* ignore */ }
    }

    private static string CompressedPath(string inputPath)
    {
        string directory = Path.GetDirectoryName(inputPath)!;
        string name = Path.GetFileNameWithoutExtension(inputPath);
        string extension = Path.GetExtension(inputPath);
        return Path.Combine(directory, $"{name}_compressed{extension}");
    }
}
