using TweakPal.Models;

namespace TweakPal.Services;

public sealed class HealthService
{
    public HealthResult Compute(int totalDevices, int outdatedDrivers, long? junkBytes,
        int startupCount, long diskFreeBytes, long diskTotalBytes, int volumeIssues = 0,
        int securityIssues = 0)
    {
        int driverScore = totalDevices == 0
            ? 60
            : Clamp(100 - outdatedDrivers * 12);

        int junkScore = junkBytes is null
            ? 70
            : Clamp(100 - (int)(junkBytes.Value / 1073741824.0 / 12.0 * 100));

        int startupScore = Clamp(100 - Math.Max(0, startupCount - 6) * 6, 40);

        double freePercent = diskTotalBytes <= 0 ? 0 : 100.0 * diskFreeBytes / diskTotalBytes;
        int storageScore = diskTotalBytes <= 0
            ? 70
            : Clamp((int)((freePercent - 5) / 35 * 100));

        int score = (int)Math.Round(
            driverScore * 0.35 + junkScore * 0.25 + startupScore * 0.15 + storageScore * 0.25);

        // A volume that Windows flags for repair is an active warning, not just missing free space.
        // Deduct for each one and keep the label from claiming "Excellent" while it is unresolved.
        if (volumeIssues > 0)
        {
            score = Clamp(score - Math.Min(24, volumeIssues * 12));
            if (score >= 85) score = 84;
        }

        if (securityIssues > 0)
        {
            score = Clamp(score - Math.Min(18, securityIssues * 6));
            if (score >= 85) score = 84;
        }

        string label = score >= 85 ? "Excellent"
            : score >= 70 ? "Good"
            : score >= 50 ? "Fair"
            : "Needs attention";

        return new HealthResult(score, label, driverScore, junkScore, startupScore, storageScore,
            junkBytes ?? 0, startupCount, freePercent);
    }

    private static int Clamp(int value, int min = 0) => Math.Clamp(value, min, 100);
}
