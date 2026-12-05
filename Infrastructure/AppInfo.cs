using System.Reflection;

namespace TweakPal.Infrastructure;

public static class AppInfo
{
    public static Version Version { get; } =
        Assembly.GetExecutingAssembly().GetName().Version ?? new Version(1, 5, 0, 0);

    public static string VersionText => Version.ToString(3);
}
