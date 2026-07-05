using ImageSqueeze.Core;

namespace ImageSqueeze.Cmd;

/// <summary>
/// Точка входа CLI. Вызывается shell-командой из контекстного меню Explorer
/// с путями файлов в качестве аргументов:
///   image-squeeze.exe "C:\path\photo1.jpg" "C:\path\photo2.png" ...
/// </summary>
internal static class Program
{
    private const int ExitOk = 0;
    private const int ExitNoArgs = 1;
    private const int ExitSomeFailed = 2;
    private const int ExitFatal = 3;

    private static int Main(string[] args)
    {
        if (args.Length == 0)
        {
            return ExitNoArgs;
        }

        var options = BuildOptions();
        var logLevel = ResolveLogLevel();
        using var logger = Logger.Create(logLevel);

        logger.Log(LogLevel.Info, $"Starting compression of {args.Length} file(s)");

        var compressor = new Compressor(options);
        int ok = 0, skipped = 0, failed = 0;

        Parallel.ForEach(args, new ParallelOptions { MaxDegreeOfParallelism = Math.Min(4, Math.Max(1, Environment.ProcessorCount / 2)) }, arg =>
        {
            try
            {
                // Раскрываем кавычки и нормализуем путь.
                string path = arg.Trim().Trim('"');
                if (string.IsNullOrWhiteSpace(path)) return;

                var result = compressor.Compress(path);
                LogResult(logger, result);

                switch (result.Status)
                {
                    case CompressionStatus.Compressed:
                        Interlocked.Increment(ref ok);
                        break;
                    case CompressionStatus.SkippedAlreadyOptimal:
                    case CompressionStatus.SkippedQualityThreshold:
                    case CompressionStatus.UnsupportedFormat:
                        Interlocked.Increment(ref skipped);
                        break;
                    default:
                        Interlocked.Increment(ref failed);
                        break;
                }
            }
            catch (Exception ex)
            {
                logger.Log(LogLevel.Error, $"Unhandled error for '{arg}': {ex.Message}");
                Interlocked.Increment(ref failed);
            }
        });

        logger.Log(LogLevel.Info, $"Done. OK={ok}, skipped={skipped}, failed={failed}");

        if (failed > 0) return ExitSomeFailed;
        return ExitOk;
    }

    /// <summary>
    /// Создаёт <see cref="CompressionOptions"/> из переменных окружения.
    /// </summary>
    private static CompressionOptions BuildOptions()
    {
        var options = CompressionOptions.Default;

        if (Environment.GetEnvironmentVariable("IMAGESQUEEZE_KEEP_EXIF") == "1")
        {
            options = options with { KeepMetadata = true };
        }

        return options;
    }

    private static LogLevel ResolveLogLevel()
    {
        string? raw = Environment.GetEnvironmentVariable("IMAGESQUEEZE_LOG");
        return raw?.ToLowerInvariant() switch
        {
            "debug" => LogLevel.Debug,
            "warn" => LogLevel.Warn,
            "error" => LogLevel.Error,
            _ => LogLevel.Info,
        };
    }

    private static void LogResult(Logger logger, CompressionResult r)
    {
        switch (r.Status)
        {
            case CompressionStatus.Compressed:
                logger.Log(LogLevel.Info,
                    $"Compressed '{r.InputPath}' → '{r.OutputPath}' " +
                    $"{r.OriginalSize}→{r.CompressedSize} bytes " +
                    $"(gain {r.GainPercent:F1}%, SSIM {r.Ssim:F4})");
                break;

            case CompressionStatus.SkippedAlreadyOptimal:
                logger.Log(LogLevel.Info,
                    $"Skipped '{r.InputPath}': already optimal " +
                    $"(best {r.CompressedSize} bytes, SSIM {r.Ssim:F4}, " +
                    $"gain would be {r.GainPercent:F1}%)");
                break;

            case CompressionStatus.SkippedQualityThreshold:
                logger.Log(LogLevel.Info,
                    $"Skipped '{r.InputPath}': no candidate met SSIM threshold");
                break;

            case CompressionStatus.UnsupportedFormat:
                logger.Log(LogLevel.Warn,
                    $"Skipped '{r.InputPath}': unsupported format");
                break;

            case CompressionStatus.Error:
                logger.Log(LogLevel.Error,
                    $"Failed '{r.InputPath}': {r.ErrorMessage}");
                break;
        }
    }
}
