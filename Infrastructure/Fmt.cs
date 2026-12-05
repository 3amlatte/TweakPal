using System.Globalization;

namespace TweakPal.Infrastructure;

public static class Fmt
{
    public static string Bytes(long bytes)
    {
        if (bytes <= 0) return "—";
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        double value = bytes;
        int unit = 0;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        return $"{value.ToString(value >= 100 ? "0" : "0.#", CultureInfo.InvariantCulture)} {units[unit]}";
    }

    public static string Ago(DateTime? when)
    {
        if (when is null) return "never";
        var delta = DateTime.Now - when.Value;
        if (delta < TimeSpan.FromSeconds(45)) return "just now";
        if (delta < TimeSpan.FromMinutes(60)) return $"{(int)delta.TotalMinutes} min ago";
        if (delta < TimeSpan.FromHours(24)) return $"{(int)delta.TotalHours} h ago";
        if (delta < TimeSpan.FromDays(7)) return $"{(int)delta.TotalDays} d ago";
        return when.Value.ToString("MMM d, yyyy", CultureInfo.CurrentCulture);
    }

    public static string Duration(TimeSpan span)
    {
        if (span.TotalDays >= 1) return $"{(int)span.TotalDays}d {span.Hours}h";
        if (span.TotalHours >= 1) return $"{(int)span.TotalHours}h {span.Minutes}m";
        return $"{span.Minutes}m {span.Seconds}s";
    }
}
