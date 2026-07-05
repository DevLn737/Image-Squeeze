namespace ImageSqueeze.Cmd;

/// <summary>
/// Простое файловое логирование с ротацией 5 файлов × 1 МБ.
/// Никакого вывода в консоль (кроме критических ошибок старта).
/// Потокобезопасно через единственную блокировку.
/// </summary>
internal sealed class Logger : IDisposable
{
    private const long MaxFileSize = 1 * 1024 * 1024; // 1 МБ
    private const int MaxFiles = 5;

    private readonly string _logPath;
    private readonly LogLevel _minLevel;
    private readonly object _gate = new();
    private StreamWriter? _writer;
    private bool _disposed;

    private Logger(string logPath, LogLevel minLevel)
    {
        _logPath = logPath;
        _minLevel = minLevel;
    }

    /// <summary>
    /// Создаёт логгер в %LOCALAPPDATA%\ImageSqueeze\logs\image-squeeze.log,
    /// создавая директории при необходимости.
    /// </summary>
    /// <param name="minLevel">Минимальный уровень (через env <c>IMAGESQUEEZE_LOG</c>).</param>
    /// <returns>Готовый логгер.</returns>
    public static Logger Create(LogLevel minLevel)
    {
        string baseDir = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string logDir = Path.Combine(baseDir, "ImageSqueeze", "logs");
        string logPath = Path.Combine(logDir, "image-squeeze.log");

        var logger = new Logger(logPath, minLevel);
        try
        {
            Directory.CreateDirectory(logDir);
            logger.Open();
        }
        catch
        {
            // Недоступный каталог логов не должен мешать обработке файлов.
        }

        return logger;
    }

    private void Open()
    {
        try
        {
            var stream = new FileStream(
                _logPath,
                FileMode.Append,
                FileAccess.Write,
                FileShare.ReadWrite | FileShare.Delete);
            _writer = new StreamWriter(stream) { AutoFlush = true };
        }
        catch
        {
            // Логирование не должно валить приложение.
            _writer = null;
        }
    }

    public void Log(LogLevel level, string message)
    {
        if (level < _minLevel) return;

        lock (_gate)
        {
            if (_writer is null) return;

            try
            {
                _writer.WriteLine($"{DateTime.UtcNow:yyyy-MM-dd HH:mm:ss.fff} [{level}] {message}");

                // Ротация по размеру.
                if (_writer.BaseStream.Length > MaxFileSize)
                {
                    Rotate();
                }
            }
            catch
            {
                // Игнорируем ошибки записи.
            }
        }
    }

    private void Rotate()
    {
        _writer?.Dispose();
        _writer = null;

        try
        {
            // Всего храним пять файлов: текущий + четыре архивных.
            for (int i = MaxFiles - 2; i >= 1; i--)
            {
                string from = $"{_logPath}.{i}";
                string to = $"{_logPath}.{i + 1}";
                if (File.Exists(to)) File.Delete(to);
                if (File.Exists(from)) File.Move(from, to);
            }

            if (File.Exists(_logPath))
            {
                File.Move(_logPath, $"{_logPath}.1");
            }
        }
        catch
        {
            // Игнорируем ошибки ротации.
        }

        Open();
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            _writer?.Dispose();
            _writer = null;
        }
    }
}

/// <summary>
/// Уровни логирования в порядке возрастания подробности.
/// </summary>
internal enum LogLevel
{
    Debug = 0,
    Info = 1,
    Warn = 2,
    Error = 3,
}
