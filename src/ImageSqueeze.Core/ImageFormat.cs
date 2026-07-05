namespace ImageSqueeze.Core;

/// <summary>
/// Поддерживаемые форматы изображений. Формат вывода всегда равен формату ввода.
/// </summary>
public enum ImageFormat
{
    Unknown,
    Jpeg,
    Png,
    WebP,
    Bmp,
    Gif,
}

/// <summary>
/// Определяет формат по расширению файла.
/// </summary>
public static class ImageFormatDetector
{
    /// <summary>
    /// Возвращает <see cref="ImageFormat"/> по пути файла (без учёта регистра).
    /// </summary>
    /// <param name="path">Путь к файлу.</param>
    /// <returns>Распознанный формат или <see cref="ImageFormat.Unknown"/>.</returns>
    public static ImageFormat FromPath(string path)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        return ext switch
        {
            ".jpg" or ".jpeg" or ".jpe" => ImageFormat.Jpeg,
            ".png" => ImageFormat.Png,
            ".webp" => ImageFormat.WebP,
            ".bmp" => ImageFormat.Bmp,
            ".gif" => ImageFormat.Gif,
            _ => ImageFormat.Unknown,
        };
    }

    /// <summary>
    /// MIME-тип контейнера для MagicScaler.
    /// </summary>
    /// <param name="format">Формат изображения.</param>
    /// <returns>MIME (например, "image/jpeg").</returns>
    /// <exception cref="ArgumentException">Если формат неизвестен.</exception>
    public static string ToMime(ImageFormat format) => format switch
    {
        ImageFormat.Jpeg => "image/jpeg",
        ImageFormat.Png => "image/png",
        ImageFormat.WebP => "image/webp",
        ImageFormat.Bmp => "image/png", // Сжатие BMP в lossless PNG
        ImageFormat.Gif => "image/gif",
        _ => throw new ArgumentException($"Unsupported format: {format}", nameof(format)),
    };
}
