using System.Drawing;
using PhotoSauce.MagicScaler;

namespace ImageSqueeze.Core;

/// <summary>
/// Расчёт индекса структурного сходства (SSIM) между двумя изображениями.
/// Используется скользящее окно 8×8 без перекрытия (быстрая аппроксимация).
/// Расчёт ведётся по одному каналу освещённости (luma), получаемому из RGB
/// через взвешенную сумму BT.601.
/// </summary>
public static class SsimCalculator
{
    // Константы стабилизации деления (C1, C2) для 8-битных изображений.
    // L = 255 (динамический диапазон); K1 = 0.01, K2 = 0.03 — стандартные значения.
    private const double L = 255.0;
    private const double K1 = 0.01;
    private const double K2 = 0.03;
    private const double C1 = (K1 * L) * (K1 * L);
    private const double C2 = (K2 * L) * (K2 * L);

    private const int WindowSize = 8;

    /// <summary>
    /// Вычисляет средний SSIM между двумя изображениями по каналу освещённости.
    /// Оба изображения должны иметь одинаковые размеры.
    /// </summary>
    /// <param name="a">Первый пиксельный источник.</param>
    /// <param name="b">Второй пиксельный источник.</param>
    /// <returns>Значение SSIM от -1 до 1 (1 = идентичны).</returns>
    /// <exception cref="ArgumentException">Размеры не совпадают.</exception>
    public static double Calculate(IPixelSource a, IPixelSource b)
    {
        if (a.Width != b.Width || a.Height != b.Height)
        {
            throw new ArgumentException(
                $"Image dimensions mismatch: {a.Width}x{a.Height} vs {b.Width}x{b.Height}");
        }

        var lumaA = ExtractLuma(a);
        var lumaB = ExtractLuma(b);

        return MeanSsim(lumaA, lumaB, a.Width, a.Height);
    }

    /// <summary>
    /// Вычисляет средний SSIM по предвычисленным массивам освещённости.
    /// Удобно, когда luma извлекается в момент жизни pipeline.
    /// </summary>
    /// <param name="lumaA">Luma первого изображения.</param>
    /// <param name="lumaB">Luma второго изображения.</param>
    /// <param name="width">Ширина изображения в пикселях.</param>
    /// <param name="height">Высота изображения в пикселях.</param>
    /// <returns>Значение SSIM от -1 до 1.</returns>
    public static double Calculate(double[] lumaA, double[] lumaB, int width, int height)
        => MeanSsim(lumaA, lumaB, width, height);

    /// <summary>
    /// Извлекает один канал освещённости (0..255) из пиксельного источника.
    /// Поддерживает форматы Bgr24/Bgra32/Grey8 из MagicScaler.
    /// </summary>
    /// <param name="src">Источник пикселей.</param>
    /// <returns>Массив luma-значений размером width*height.</returns>
    /// <exception cref="NotSupportedException">Формат пикселей не поддерживается.</exception>
    public static double[] ExtractLuma(IPixelSource src)
    {
        int width = src.Width;
        int height = src.Height;
        Guid format = src.Format;

        int bpp;
        int iR, iG, iB;
        bool isGray;

        if (format == PixelFormats.Bgr24bpp)
        {
            bpp = 3; iR = 2; iG = 1; iB = 0; isGray = false;
        }
        else if (format == PixelFormats.Bgra32bpp)
        {
            bpp = 4; iR = 2; iG = 1; iB = 0; isGray = false;
        }
        else if (format == PixelFormats.Grey8bpp)
        {
            bpp = 1; iR = iG = iB = 0; isGray = true;
        }
        else
        {
            throw new NotSupportedException($"Unsupported pixel format for SSIM: {format}");
        }

        int stride = width * bpp;
        // WIC-источники могут требовать выровненный stride. Делаем запас и
        // копируем построчно, что устойчиво к любому требованию stride.
        int alignedStride = ((stride + 3) / 4) * 4;
        var buffer = new byte[stride * height];

        if (alignedStride == stride)
        {
            // Быстрый путь: stride уже выровнен.
            src.CopyPixels(new Rectangle(0, 0, width, height), stride, buffer);
        }
        else
        {
            // Медленный путь: копируем по одной строке во временный буфер.
            var rowBuffer = new byte[alignedStride];
            for (int y = 0; y < height; y++)
            {
                src.CopyPixels(new Rectangle(0, y, width, 1), alignedStride, rowBuffer);
                Buffer.BlockCopy(rowBuffer, 0, buffer, y * stride, stride);
            }
        }

        var luma = new double[width * height];
        for (int i = 0; i < luma.Length; i++)
        {
            if (isGray)
            {
                luma[i] = buffer[i * bpp];
            }
            else
            {
                // BT.601: Y = 0.299R + 0.587G + 0.114B
                luma[i] = 0.299 * buffer[i * bpp + iR]
                          + 0.587 * buffer[i * bpp + iG]
                          + 0.114 * buffer[i * bpp + iB];
            }
        }

        return luma;
    }

    /// <summary>
    /// Средний SSIM по скользящему окну без перекрытия (быстрая аппроксимация).
    /// </summary>
    private static double MeanSsim(double[] a, double[] b, int width, int height)
    {
        if (width < WindowSize || height < WindowSize)
        {
            // Для слишком маленьких изображений считаем по всему полю.
            return SsimWindow(a, b, 0, 0, width, height, width);
        }

        double sum = 0;
        int count = 0;

        for (int y = 0; y + WindowSize <= height; y += WindowSize)
        {
            for (int x = 0; x + WindowSize <= width; x += WindowSize)
            {
                sum += SsimWindow(a, b, x, y, WindowSize, WindowSize, width);
                count++;
            }
        }

        return count > 0 ? sum / count : 1.0;
    }

    /// <summary>
    /// SSIM в одном окне размером winW × winH.
    /// </summary>
    private static double SsimWindow(
        double[] a, double[] b,
        int x0, int y0, int winW, int winH, int stride)
    {
        int n = winW * winH;
        if (n == 0) return 1.0;

        // Средние.
        double meanA = 0, meanB = 0;
        for (int y = 0; y < winH; y++)
        {
            for (int x = 0; x < winW; x++)
            {
                int idx = (y0 + y) * stride + (x0 + x);
                meanA += a[idx];
                meanB += b[idx];
            }
        }
        meanA /= n;
        meanB /= n;

        // Дисперсии и ковариация.
        double varA = 0, varB = 0, cov = 0;
        for (int y = 0; y < winH; y++)
        {
            for (int x = 0; x < winW; x++)
            {
                int idx = (y0 + y) * stride + (x0 + x);
                double da = a[idx] - meanA;
                double db = b[idx] - meanB;
                varA += da * da;
                varB += db * db;
                cov += da * db;
            }
        }
        varA /= n;
        varB /= n;
        cov /= n;

        double numerator = (2 * meanA * meanB + C1) * (2 * cov + C2);
        double denominator = (meanA * meanA + meanB * meanB + C1) * (varA + varB + C2);

        return denominator == 0 ? 1.0 : numerator / denominator;
    }
}
