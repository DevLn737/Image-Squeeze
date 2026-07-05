using PhotoSauce.MagicScaler;

namespace ImageSqueeze.Core;

/// <summary>
/// Инициализация кодеков MagicScaler. На .NET 6+ WIC-кодеки Windows
/// не регистрируются автоматически (в отличие от .NET Framework), поэтому
/// требуется явный вызов <see cref="CodecManager.Configure"/> с
/// <c>UseWicCodecs</c>. Без этого <c>ProcessImage</c> падает с
/// WINCODEC_ERR_COMPONENTINITIALIZEFAILURE (0x88982F60).
///
/// <see cref="CodecManager.Configure"/> может вызываться только один раз
/// за процесс; последующие вызовы бросают <see cref="InvalidOperationException"/>.
/// Этот класс гарантирует однократную регистрацию через флаг.
/// </summary>
public static class CodecSetup
{
    private static readonly object Gate = new();
    private static bool _configured;

    /// <summary>
    /// Регистрирует WIC-кодеки Windows, если это ещё не сделано.
    /// Потокобезопасно; повторные вызовы безопасны и ничего не делают.
    /// </summary>
    /// <param name="policy">Политика выбора кодеков. По умолчанию —
    /// <see cref="WicCodecPolicy.Microsoft"/> (встроенные + Microsoft).</param>
    public static void EnsureConfigured(WicCodecPolicy policy = WicCodecPolicy.Microsoft)
    {
        lock (Gate)
        {
            if (_configured)
            {
                return;
            }

            // Не подавляем исключения конфигурации: иначе приложение
            // продолжит работу без гарантированно зарегистрированных кодеков
            // и вернёт менее понятную ошибку при первой обработке изображения.
            CodecManager.Configure(c => c.UseWicCodecs(policy));
            _configured = true;
        }
    }
}
