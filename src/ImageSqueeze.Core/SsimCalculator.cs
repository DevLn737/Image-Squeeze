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
    /// <exception cref="ArgumentOutOfRangeException">
    /// Ширина или высота не являются положительными.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// Размер массива не соответствует указанным размерам изображения.
    /// </exception>
    public static double Calculate(byte[] lumaA, byte[] lumaB, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(lumaA);
        ArgumentNullException.ThrowIfNull(lumaB);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);

        int pixelCount = checked(width * height);
        if (lumaA.Length != pixelCount || lumaB.Length != pixelCount)
        {
            throw new ArgumentException(
                $"Luma dimensions mismatch: expected {pixelCount} values, " +
                $"got {lumaA.Length} and {lumaB.Length}.");
        }

        return MeanSsim(lumaA, lumaB, width, height);
    }

    /// <summary>
    /// Извлекает один канал освещённости (0..255) из пиксельного источника.
    /// Поддерживает форматы Bgr24/Bgra32/Grey8 из MagicScaler.
    /// </summary>
    /// <param name="src">Источник пикселей.</param>
    /// <returns>Массив luma-значений размером width*height.</returns>
    /// <exception cref="NotSupportedException">Формат пикселей не поддерживается.</exception>
    public static byte[] ExtractLuma(IPixelSource src)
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

        int stride = checked(width * bpp);
        // WIC-источники могут требовать выровненный stride. Делаем запас.
        int alignedStride = ((stride + 3) / 4) * 4;

        var luma = new byte[checked(width * height)];
        var rowBuffer = new byte[alignedStride];

        for (int y = 0; y < height; y++)
        {
            src.CopyPixels(new Rectangle(0, y, width, 1), alignedStride, rowBuffer);
            int rowOffset = y * width;
            if (isGray)
            {
                for (int x = 0; x < width; x++)
                {
                    luma[rowOffset + x] = rowBuffer[x];
                }
            }
            else
            {
                for (int x = 0; x < width; x++)
                {
                    int pixelOffset = x * bpp;
                    // BT.601: Y = 0.299R + 0.587G + 0.114B
                    double yVal = 0.299 * rowBuffer[pixelOffset + iR]
                                + 0.587 * rowBuffer[pixelOffset + iG]
                                + 0.114 * rowBuffer[pixelOffset + iB];
                    luma[rowOffset + x] = (byte)(yVal + 0.5);
                }
            }
        }

        return luma;
    }

    /// <summary>
    /// Средний SSIM по скользящему окну без перекрытия (быстрая аппроксимация).
    /// </summary>
    private static double MeanSsim(byte[] a, byte[] b, int width, int height)
    {
        double sum = 0;
        int count = 0;

        // Последние неполные окна тоже учитываются. Иначе изменения в полосе
        // шириной до 7 пикселей справа или снизу вообще не влияли бы на SSIM.
        for (int y = 0; y < height; y += WindowSize)
        {
            int windowHeight = Math.Min(WindowSize, height - y);
            for (int x = 0; x < width; x += WindowSize)
            {
                int windowWidth = Math.Min(WindowSize, width - x);
                sum += SsimWindow(
                    a, b, x, y, windowWidth, windowHeight, width);
                count++;
            }
        }

        return count > 0 ? sum / count : 1.0;
    }

    /// <summary>
    /// SSIM в одном окне размером winW × winH.
    /// </summary>
    private static double SsimWindow(
        byte[] a, byte[] b,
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
