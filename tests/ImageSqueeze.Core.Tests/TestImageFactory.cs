using System.Drawing;
using System.Runtime.CompilerServices;
using PhotoSauce.MagicScaler;

namespace ImageSqueeze.Core.Tests;

/// <summary>
/// Гарантирует регистрацию WIC-кодеков до запуска любых тестов в сборке.
/// </summary>
internal static class TestModuleInitializer
{
    [ModuleInitializer]
    internal static void Init()
    {
        CodecSetup.EnsureConfigured();
    }
}

/// <summary>
/// Генерирует эталонные изображения через встроенный TestPatternPixelSource.
/// </summary>
internal static class TestImageFactory
{
    /// <summary>
    /// Создаёт тестовый файл указанного формата на диске.
    /// </summary>
    /// <param name="path">Путь выходного файла (формат определяется расширением).</param>
    /// <param name="width">Ширина в пикселях.</param>
    /// <param name="height">Высота в пикселях.</param>
    public static void Create(string path, int width = 256, int height = 256)
    {
        var pixelSource = new TestPatternPixelSource(width, height, PixelFormats.Bgr24bpp);

        var settings = new ProcessImageSettings
        {
            Width = width,
            Height = height,
            ResizeMode = CropScaleMode.Crop,
            ColorProfileMode = ColorProfileMode.Ignore,
        };

        // ProcessImage с IPixelSource требует, чтобы выходной кодек определялся
        // по расширению пути. Используем перегрузку с outPath.
        MagicImageProcessor.ProcessImage(pixelSource, path, settings);
    }

    /// <summary>
    /// Создаёт временный файл с уникальным именем.
    /// </summary>
    /// <param name="extension">Расширение с точкой, например ".jpg".</param>
    /// <param name="width">Ширина.</param>
    /// <param name="height">Высота.</param>
    /// <returns>Путь к созданному файлу.</returns>
    public static string CreateTemp(string extension, int width = 256, int height = 256)
    {
        string path = Path.Combine(Path.GetTempPath(), $"isq-{Guid.NewGuid():N}{extension}");
        Create(path, width, height);
        return path;
    }
}
