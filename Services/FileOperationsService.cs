using Microsoft.VisualBasic.FileIO;
using TweakPal.Infrastructure;

namespace TweakPal.Services;

/// <summary>Sends files and folders to the Recycle Bin so an action can be undone.</summary>
public static class FileOperationsService
{
    public static (bool Success, string Message) RecycleFile(string path)
    {
        try
        {
            if (!File.Exists(path)) return (false, "The file no longer exists.");
            FileSystem.DeleteFile(path, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
            return (true, "Moved to the Recycle Bin.");
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Could not recycle {path}: {ex.Message}");
            return (false, ex.Message);
        }
    }

    public static (bool Success, string Message) RecycleDirectory(string path)
    {
        try
        {
            if (!Directory.Exists(path)) return (false, "The folder no longer exists.");
            FileSystem.DeleteDirectory(path, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
            return (true, "Moved to the Recycle Bin.");
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Could not recycle {path}: {ex.Message}");
            return (false, ex.Message);
        }
    }

    public static (bool Success, string Message) OpenInExplorer(string path)
    {
        try
        {
            var psi = File.Exists(path)
                ? new System.Diagnostics.ProcessStartInfo("explorer.exe", $"/select,\"{path}\"")
                : new System.Diagnostics.ProcessStartInfo("explorer.exe", $"\"{path}\"");
            psi.UseShellExecute = true;
            System.Diagnostics.Process.Start(psi);
            return (true, string.Empty);
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }
}
