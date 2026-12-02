using System.Globalization;
using System.Text;

namespace Netak.Core.Services;

public static class ByteFormatter
{
    public const long BytesPerKB = 1024L;
    public const long BytesPerMB = 1024L * 1024L;
    public const long BytesPerGB = 1024L * 1024L * 1024L;

    public static long GigabytesToBytes(double gigabytes)
    {
        if (gigabytes <= 0) return 0;
        return (long)Math.Round(gigabytes * BytesPerGB);
    }

    public static string FormatArabic(long bytes)
    {
        if (bytes < 0) bytes = 0;

        if (bytes >= BytesPerGB)
            return $"{(double)bytes / BytesPerGB:0.##} غ.ب";
        if (bytes >= BytesPerMB)
            return $"{(double)bytes / BytesPerMB:0.#} م.ب";
        if (bytes >= BytesPerKB)
            return $"{(double)bytes / BytesPerKB:0.#} ك.ب";

        return $"{bytes} بايت";
    }

    public static string FormatEnglish(long bytes)
    {
        if (bytes < 0) bytes = 0;

        if (bytes >= BytesPerGB)
            return $"{(double)bytes / BytesPerGB:0.##} GB";
        if (bytes >= BytesPerMB)
            return $"{(double)bytes / BytesPerMB:0.#} MB";
        if (bytes >= BytesPerKB)
            return $"{(double)bytes / BytesPerKB:0.#} KB";

        return $"{bytes} B";
    }

    public static string FormatSpeed(double bytesPerSecond)
    {
        if (bytesPerSecond < 0) bytesPerSecond = 0;
        if (bytesPerSecond >= BytesPerMB)
            return $"{bytesPerSecond / BytesPerMB:0.00} MB/s";
        if (bytesPerSecond >= BytesPerKB)
            return $"{bytesPerSecond / BytesPerKB:0.0} KB/s";
        return $"{bytesPerSecond:0} B/s";
    }

    /// <summary>
    /// Converts Arabic/Persian digits to standard ASCII English digits required by ptc.gov.ye/4g.
    /// </summary>
    public static string NormalizeToEnglishDigits(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return string.Empty;

        var sb = new StringBuilder(input.Length);
        foreach (char c in input.Trim())
        {
            if (c >= '٠' && c <= '٩') // Arabic-Indic ٠-٩
                sb.Append((char)('0' + (c - '٠')));
            else if (c >= '۰' && c <= '۹') // Extended Persian ۰-۹
                sb.Append((char)('0' + (c - '۰')));
            else if (char.IsDigit(c))
                sb.Append(c);
        }
        return sb.ToString();
    }
}
