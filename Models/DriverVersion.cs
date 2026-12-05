using System.Text.RegularExpressions;

namespace TweakPal.Models;

public static class DriverVersion
{
    /// <summary>Compares dotted driver versions numerically; missing segments count as zero.</summary>
    public static int Compare(string? left, string? right)
    {
        var a = Parse(left);
        var b = Parse(right);
        if (a.Count == 0 && b.Count == 0) return 0;
        if (a.Count == 0) return -1;
        if (b.Count == 0) return 1;

        int count = Math.Max(a.Count, b.Count);
        for (int i = 0; i < count; i++)
        {
            long x = i < a.Count ? a[i] : 0;
            long y = i < b.Count ? b[i] : 0;
            if (x != y) return x < y ? -1 : 1;
        }
        return 0;
    }

    public static bool IsNewer(string? candidate, string? installed) => Compare(candidate, installed) > 0;

    public static List<long> Parse(string? version)
    {
        var list = new List<long>();
        if (string.IsNullOrWhiteSpace(version)) return list;
        foreach (Match m in Regex.Matches(version, @"\d+"))
        {
            list.Add(long.TryParse(m.Value, out var v) ? v : 0);
        }
        return list;
    }
}
