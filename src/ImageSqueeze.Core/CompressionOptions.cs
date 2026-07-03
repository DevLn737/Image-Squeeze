namespace ImageSqueeze.Core;

/// <summary>
/// Настройки сжатия. Неизменяемый объект — используйте выражение <c>with</c>
/// для создания модифицированной копии.
/// </summary>
public sealed record CompressionOptions
{
    /// <summary>
    /// Минимально допустимое значение SSIM между оригиналом и сжатой копией.
    /// Значения ниже отвергаются. По умолчанию 0.95 (визуально неотличимо).
    /// </summary>
    public double MinSsim { get; init; } = 0.95;

    /// <summary>
    /// Минимальный выигрыш в размере относительно оригинала, в долях единицы.
    /// Если лучший валидный кандидат не даёт выигрыш ≥ этого порога — файл
    /// не создаётся. По умолчанию 0.05 (5%).
    /// </summary>
    public double MinSizeGain { get; init; } = 0.05;

    /// <summary>
    /// Сохранять ли EXIF-метаданные. По умолчанию <c>false</c> (отбрасывать —
    /// меньше размер).
    /// </summary>
    public bool KeepMetadata { get; init; } = false;

    /// <summary>
    /// Суффикс, добавляемый к имени выходного файла перед расширением.
    /// </summary>
    public string OutputSuffix { get; init; } = "_compressed";

    /// <summary>
    /// Экземпляр с настройками по умолчанию.
    /// </summary>
    public static CompressionOptions Default { get; } = new();
}
