using System.Globalization;

namespace CloudFileManage;

/// <summary>Formats and parses byte counts such as "1.5 GB" and "500MB" (1 KB = 1024 bytes).</summary>
public static class Bytes
{
    private static readonly string[] Units = ["B", "KB", "MB", "GB", "TB"];

    public static string Format(long bytes)
    {
        double value = bytes;
        var unit = 0;
        while (Math.Abs(value) >= 1024 && unit < Units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        return unit == 0
            ? $"{bytes} B"
            : value.ToString(value >= 100 ? "0" : "0.0", CultureInfo.InvariantCulture) + " " + Units[unit];
    }

    public static bool TryParse(string text, out long bytes)
    {
        bytes = 0;
        text = text.Trim().ToUpperInvariant();
        var multiplier = 1L;
        for (var i = Units.Length - 1; i >= 1; i--)
        {
            if (text.EndsWith(Units[i], StringComparison.Ordinal))
            {
                multiplier = 1L << (10 * i);
                text = text[..^Units[i].Length];
                break;
            }
        }

        if (multiplier == 1 && text.EndsWith('B'))
        {
            text = text[..^1];
        }

        if (!double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var value) || value < 0)
        {
            return false;
        }

        bytes = (long)(value * multiplier);
        return true;
    }
}
