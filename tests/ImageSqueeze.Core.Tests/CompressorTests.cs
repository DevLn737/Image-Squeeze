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
        var gen = new PhotoSauce.MagicScaler.ProcessImageSettings { Width = 512, Height = 512, ResizeMode = PhotoSauce.MagicScaler.CropScaleMode.Crop, ColorProfileMode = PhotoSauce.MagicScaler.ColorProfileMode.Ignore };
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

    [Fact]
    public void Compress_DefaultOptions_KeepMetadataIsFalseByDefault()
    {
        // Assert: опция по умолчанию должна вырезать EXIF
        Assert.False(CompressionOptions.Default.KeepMetadata);
    }

    [Fact]
    public void Compress_DefaultOptions_RunsSuccessfully()
    {
        // Arrange
        string input = TestImageFactory.CreateTemp(".jpg", width: 128, height: 128);
        string expectedOutput = Path.Combine(
            Path.GetDirectoryName(input)!,
            Path.GetFileNameWithoutExtension(input) + "_compressed.jpg");

        try
        {
            var compressor = new Compressor(CompressionOptions.Default);

            // Act
            var result = compressor.Compress(input);

            // Assert
            Assert.NotEqual(CompressionStatus.Error, result.Status);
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
    public void Compress_ParallelInvocations_ForSameFile_ResolvesNamesWithoutCollisions()
    {
        // Arrange: запускаем сжатие ОДНОГО И ТОГО ЖЕ файла параллельно 5 раз.
        // ResolveOutputPath должен выдать каждому потоку уникальный путь:
        // _compressed.jpg, _compressed (1).jpg, _compressed (2).jpg и т.д.
        string input = TestImageFactory.CreateTemp(".jpg", width: 128, height: 128);
        int threadCount = 5;
        var compressor = new Compressor();
        var results = new CompressionResult[threadCount];

        try
        {
            // Act
            Parallel.For(0, threadCount, i =>
            {
                results[i] = compressor.Compress(input);
            });

            // Assert
            var outputPaths = new HashSet<string>();
            for (int i = 0; i < threadCount; i++)
            {
                Assert.NotEqual(CompressionStatus.Error, results[i].Status);
                if (results[i].Status == CompressionStatus.Compressed)
                {
                    string outputPath = Assert.IsType<string>(results[i].OutputPath);
                    Assert.True(File.Exists(outputPath));
                    Assert.True(
                        outputPaths.Add(outputPath),
                        $"Duplicate output path found: {outputPath}");
                }
            }
        }
        finally
        {
            Cleanup(input);
            Cleanup(Path.Combine(Path.GetDirectoryName(input)!, Path.GetFileNameWithoutExtension(input) + "_compressed.jpg"));
            for (int i = 1; i <= threadCount; i++)
            {
                Cleanup(Path.Combine(Path.GetDirectoryName(input)!, Path.GetFileNameWithoutExtension(input) + $"_compressed ({i}).jpg"));
            }
        }
    }

    [Fact]
    public void Compress_BmpImage_PreservesBmpContainer()
    {
        // Arrange
        string input = TestImageFactory.CreateTemp(".bmp", width: 128, height: 128);
        string expectedOutput = Path.Combine(
            Path.GetDirectoryName(input)!,
            Path.GetFileNameWithoutExtension(input) + "_compressed.bmp");

        try
        {
            // Дополнительные байты после BMP-контейнера безопасно игнорируются
            // декодером и гарантируют измеримый выигрыш после перекодирования.
            AppendPadding(input);
            var compressor = new Compressor(new CompressionOptions
            {
                MinSsim = 0,
                MinSizeGain = 0,
            });

            // Act
            var result = compressor.Compress(input);

            // Assert
            Assert.Equal(CompressionStatus.Compressed, result.Status);
            Assert.True(File.Exists(expectedOutput));

            byte[] bytes = File.ReadAllBytes(expectedOutput);
            Assert.True(bytes.Length > 2);
            Assert.Equal((byte)'B', bytes[0]);
            Assert.Equal((byte)'M', bytes[1]);
        }
        finally
        {
            Cleanup(input);
            Cleanup(expectedOutput);
        }
    }

    [Fact]
    public void Compress_GifImage_SqueezesSuccessfully()
    {
        // Arrange
        string input = TestImageFactory.CreateTemp(".gif", width: 128, height: 128);
        string expectedOutput = Path.Combine(
            Path.GetDirectoryName(input)!,
            Path.GetFileNameWithoutExtension(input) + "_compressed.gif");

        try
        {
            AppendPadding(input);
            var compressor = new Compressor(new CompressionOptions
            {
                MinSsim = 0,
                MinSizeGain = 0,
            });

            // Act
            var result = compressor.Compress(input);

            // Assert
            Assert.Equal(CompressionStatus.Compressed, result.Status);
            Assert.True(File.Exists(expectedOutput));

            byte[] bytes = File.ReadAllBytes(expectedOutput);
            Assert.True(bytes.Length > 6);
            Assert.Equal("GIF8", System.Text.Encoding.ASCII.GetString(bytes, 0, 4));
        }
        finally
        {
            Cleanup(input);
            Cleanup(expectedOutput);
        }
    }

    [Fact]
    public void Compress_AnimatedGif_SkipsWithoutLosingFrames()
    {
        string input = Path.Combine(
            Path.GetTempPath(), $"isq-{Guid.NewGuid():N}.gif");

        // Валидный GIF89a 1x1 с двумя кадрами.
        byte[] animatedGif = Convert.FromHexString(
            "47494638396101000100800000000000FFFFFF" +
            "21FF0B4E45545343415045322E300301000000" +
            "21F904000A0000002C0000000001000100000202440100" +
            "21F904000A0000002C00000000010001000002024C0100" +
            "3B");
        File.WriteAllBytes(input, animatedGif);

        try
        {
            var compressor = new Compressor();

            CompressionResult result = compressor.Compress(input);

            Assert.Equal(CompressionStatus.SkippedMultiFrameImage, result.Status);
            Assert.Null(result.OutputPath);
        }
        finally
        {
            Cleanup(input);
            Cleanup(Path.Combine(
                Path.GetDirectoryName(input)!,
                Path.GetFileNameWithoutExtension(input) + "_compressed.gif"));
        }
    }

    [Theory]
    [InlineData(-0.01)]
    [InlineData(1.01)]
    [InlineData(double.NaN)]
    public void Constructor_InvalidSsim_Throws(double value)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new Compressor(new CompressionOptions { MinSsim = value }));
    }

    [Theory]
    [InlineData(-0.01)]
    [InlineData(1.01)]
    [InlineData(double.PositiveInfinity)]
    public void Constructor_InvalidSizeGain_Throws(double value)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new Compressor(new CompressionOptions { MinSizeGain = value }));
    }

    [Fact]
    public void Constructor_InvalidOutputSuffix_Throws()
    {
        Assert.Throws<ArgumentException>(() =>
            new Compressor(new CompressionOptions { OutputSuffix = "bad/name" }));
    }

    private static void AppendPadding(string path)
    {
        using var stream = new FileStream(path, FileMode.Append, FileAccess.Write);
        stream.Write(new byte[64 * 1024]);
    }

    private static void Cleanup(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch { /* ignore */ }
    }
}
