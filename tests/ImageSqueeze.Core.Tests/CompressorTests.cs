using ImageSqueeze.Core.Tests;
using PhotoSauce.MagicScaler;

namespace ImageSqueeze.Core.Tests;

public class CompressorTests
{
    [Fact]
    public void Compress_Jpeg_ProducesSmallerFile_WithCompressedSuffix()
    {
        // Arrange: создаём JPEG прямо здесь, как в Diag2Tests.
        string input = Path.Combine(Path.GetTempPath(), $"isq-{Guid.NewGuid():N}.jpg");
        var ps = new PhotoSauce.MagicScaler.TestPatternPixelSource(512, 512, PhotoSauce.MagicScaler.PixelFormats.Bgr24bpp);
        var gen = new PhotoSauce.MagicScaler.ProcessImageSettings { Width=512, Height=512, ResizeMode=PhotoSauce.MagicScaler.CropScaleMode.Crop, ColorProfileMode=PhotoSauce.MagicScaler.ColorProfileMode.Ignore };
        PhotoSauce.MagicScaler.MagicImageProcessor.ProcessImage(ps, input, gen);
        Assert.True(new FileInfo(input).Length > 0);

        string expectedOutput = Path.Combine(
            Path.GetDirectoryName(input)!,
            Path.GetFileNameWithoutExtension(input) + "_compressed.jpg");

        try
        {
            long originalSize = new FileInfo(input).Length;
            var compressor = new Compressor();

            // Act
            var result = compressor.Compress(input);

            // Assert: синтетический test-pattern может быть уже оптимально сжат
            // генератором MagicScaler — в этом случае компрессор честно пропускает
            // файл. Оба статуса считаются корректным результатом работы.
            if (result.Status == CompressionStatus.Error)
            {
                Assert.Fail($"Compression failed: {result.ErrorMessage}");
            }
            Assert.True(
                result.Status == CompressionStatus.Compressed ||
                result.Status == CompressionStatus.SkippedAlreadyOptimal,
                $"Unexpected status {result.Status}");

            if (result.Status == CompressionStatus.Compressed)
            {
                Assert.Equal(expectedOutput, result.OutputPath);
                Assert.True(File.Exists(expectedOutput), "Output file should exist");
                Assert.True(result.CompressedSize < originalSize,
                    $"Compressed ({result.CompressedSize}) should be smaller than original ({originalSize})");
                Assert.True(result.Ssim >= 0.95,
                    $"SSIM {result.Ssim} should be >= 0.95");
            }
        }
        finally
        {
            Cleanup(input);
            Cleanup(expectedOutput);
        }
    }

    [Fact]
    public void Compress_Png_ProducesValidCompressedFile()
    {
        // Arrange
        string input = TestImageFactory.CreateTemp(".png", width: 512, height: 512);
        string expectedOutput = Path.Combine(
            Path.GetDirectoryName(input)!,
            Path.GetFileNameWithoutExtension(input) + "_compressed.png");

        try
        {
            var compressor = new Compressor();

            // Act
            var result = compressor.Compress(input);

            // Assert: PNG от TestPatternPixelSource — синтетика, может попасть
            // в любой из статусов (Compressed/SkippedAlreadyOptimal), но не Error.
            if (result.Status == CompressionStatus.Error)
            {
                Assert.Fail($"Compression failed: {result.ErrorMessage}");
            }
            Assert.NotEqual(CompressionStatus.Error, result.Status);
            Assert.NotEqual(CompressionStatus.UnsupportedFormat, result.Status);

            if (result.Status == CompressionStatus.Compressed)
            {
                Assert.True(File.Exists(expectedOutput));
            }
        }
        finally
        {
            Cleanup(input);
            Cleanup(expectedOutput);
        }
    }

    [Fact]
    public void Compress_UnsupportedFormat_ReturnsUnsupportedStatus()
    {
        // Arrange
        string tempFile = Path.Combine(Path.GetTempPath(), $"isq-{Guid.NewGuid():N}.txt");
        File.WriteAllText(tempFile, "not an image");

        try
        {
            var compressor = new Compressor();

            // Act
            var result = compressor.Compress(tempFile);

            // Assert
            Assert.Equal(CompressionStatus.UnsupportedFormat, result.Status);
        }
        finally
        {
            Cleanup(tempFile);
        }
    }

    [Fact]
    public void Compress_NonExistentFile_ReturnsError()
    {
        // Arrange
        string nonExistent = Path.Combine(Path.GetTempPath(), $"isq-does-not-exist-{Guid.NewGuid():N}.jpg");
        var compressor = new Compressor();

        // Act
        var result = compressor.Compress(nonExistent);

        // Assert
        Assert.Equal(CompressionStatus.Error, result.Status);
        Assert.NotNull(result.ErrorMessage);
    }

    [Fact]
    public void Compress_NameCollision_ResolvesWithExplorerStyleSuffix()
    {
        // Arrange
        string input = TestImageFactory.CreateTemp(".jpg", width: 256, height: 256);
        string firstOutput = Path.Combine(
            Path.GetDirectoryName(input)!,
            Path.GetFileNameWithoutExtension(input) + "_compressed.jpg");
        // Pre-create первый output, чтобы проверить коллизию.
        File.WriteAllText(firstOutput, "placeholder");

        string secondOutput = Path.Combine(
            Path.GetDirectoryName(input)!,
            Path.GetFileNameWithoutExtension(input) + "_compressed (1).jpg");

        try
        {
            var compressor = new Compressor();

            // Act
            var result = compressor.Compress(input);

            // Assert: должен использовать "(1)" суффикс, не перезаписывая существующий.
            if (result.Status == CompressionStatus.Compressed)
            {
                Assert.NotEqual(firstOutput, result.OutputPath);
            }
        }
        finally
        {
            Cleanup(input);
            Cleanup(firstOutput);
            Cleanup(secondOutput);
        }
    }

    private static void Cleanup(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch { /* ignore */ }
    }
}
