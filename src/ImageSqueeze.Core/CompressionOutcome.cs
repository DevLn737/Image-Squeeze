namespace ImageSqueeze.Core;

/// <summary>
/// Статус результата сжатия одного файла.
/// </summary>
public enum CompressionStatus
{
    /// <summary>Файл успешно сжат, создан выходной файл.</summary>
    Compressed,

    /// <summary>Сжатие нецелесообразно: выигрыш меньше порога.</summary>
    SkippedAlreadyOptimal,

    /// <summary>Ни один кандидат не достиг порога качества SSIM.</summary>
    SkippedQualityThreshold,

    /// <summary>Формат файла не поддерживается.</summary>
    UnsupportedFormat,

    /// <summary>
    /// Многостраничное или анимированное изображение пропущено, поскольку
    /// текущая оценка качества выполняется только для одного кадра.
    /// </summary>
    SkippedMultiFrameImage,

    /// <summary>Для формата не найден доступный системный энкодер.</summary>
    CodecUnavailable,

    /// <summary>Ошибка ввода-вывода или обработки.</summary>
    Error,
}

/// <summary>
/// Результат сжатия одного файла.
/// </summary>
public sealed class CompressionResult
{
    /// <summary>Исходный путь файла.</summary>
    public required string InputPath { get; init; }

    /// <summary>Путь выходного файла (если создан).</summary>
    public string? OutputPath { get; init; }

    /// <summary>Статус операции.</summary>
    public required CompressionStatus Status { get; init; }

    /// <summary>Размер оригинала в байтах.</summary>
    public long OriginalSize { get; init; }

    /// <summary>Размер сжатой копии в байтах.</summary>
    public long CompressedSize { get; init; }

    /// <summary>SSIM между оригиналом и выбранной копией.</summary>
    public double Ssim { get; init; }

    /// <summary>Текст ошибки, если <see cref="Status"/> == <see cref="CompressionStatus.Error"/>.</summary>
    public string? ErrorMessage { get; init; }

    /// <summary>Доля размера сжатой копии от оригинала (1.0 = без выигрыша).</summary>
    public double SizeRatio => OriginalSize > 0 ? (double)CompressedSize / OriginalSize : 1.0;

    /// <summary>Выигрыш в размере в процентах (может быть отрицательным).</summary>
    public double GainPercent => OriginalSize > 0
        ? (1.0 - (double)CompressedSize / OriginalSize) * 100.0
        : 0.0;
}
