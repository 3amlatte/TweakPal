using System.Text.Json;
using TweakPal.Infrastructure;
using TweakPal.Models;

namespace TweakPal.Services;

public static class PlanJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };
}

/// <summary>Runs inside the elevated helper process (--apply-plan).</summary>
public static class ApplyPlanRunner
{
    public static int Run(string planPath)
    {
        var resultPath = planPath.Replace(".json", ".result.json", StringComparison.OrdinalIgnoreCase);
        var statusPath = planPath.Replace(".json", ".status.json", StringComparison.OrdinalIgnoreCase);

        void Status(PlanStatus status)
        {
            try
            {
                var json = JsonSerializer.Serialize(status, PlanJson.Options);
                var tmp = statusPath + ".tmp";
                File.WriteAllText(tmp, json);
                File.Move(tmp, statusPath, overwrite: true);
            }
            catch (Exception ex)
            {
                Infrastructure.AppLog.Warn($"Could not write status: {ex.Message}");
            }
        }

        InstallPlan? plan = null;
        var result = new PlanResult();
        try
        {
            Interop.NativeMethods.AttachToParentConsole();
            plan = JsonSerializer.Deserialize<InstallPlan>(File.ReadAllText(planPath), PlanJson.Options)
                   ?? throw new InvalidOperationException("The update plan could not be read.");

            int total = plan.Kind == PlanKind.Install ? plan.Items.Count : 1;
            Status(new PlanStatus { Index = 0, Total = total, Message = "Preparing…", Percent = 0 });

            if (plan.CreateRestorePoint && plan.Kind == PlanKind.Install)
            {
                Status(new PlanStatus { Index = 0, Total = total, Message = "Creating a system restore point…", Percent = 2 });
                bool created = Interop.NativeMethods.TryCreateRestorePoint("TweakPal driver update",
                    Interop.NativeMethods.DeviceDriverInstall);
                Infrastructure.AppLog.Info(created
                    ? "System restore point created."
                    : "System restore point was not created (System Restore may be disabled or throttled).");
            }

            switch (plan.Kind)
            {
                case PlanKind.Backup:
                {
                    var target = plan.TargetDir ?? throw new InvalidOperationException("No backup folder was specified.");
                    Status(new PlanStatus { Index = 0, Total = 1, Message = "Exporting the driver store…", Percent = 20 });
                    var (ok, count, output) = DriverInstaller.ExportAllDrivers(target);
                    if (count > 0)
                    {
                        // pnputil exports .inf/.sys files; keep a manifest for the UI.
                        try
                        {
                            File.WriteAllText(Path.Combine(target, "backup.json"),
                                JsonSerializer.Serialize(new
                                {
                                    createdUtc = DateTime.UtcNow,
                                    drivers = count,
                                    windows = Environment.OSVersion.VersionString
                                }, PlanJson.Options));
                        }
                        catch { /* ignore */ }
                    }

                    result.Items.Add(new PlanItemResult
                    {
                        Id = "backup",
                        Name = "Driver backup",
                        Success = ok,
                        Message = ok
                            ? $"Exported {count} driver package{(count == 1 ? "" : "s")}."
                            : output
                    });
                    result.Success = ok;
                    break;
                }

                case PlanKind.Restore:
                {
                    var source = plan.TargetDir ?? throw new InvalidOperationException("No backup folder was specified.");
                    Status(new PlanStatus { Index = 0, Total = 1, Message = "Restoring driver packages…", Percent = 20 });
                    var (ok, message) = DriverInstaller.AddDrivers(source);
                    result.Items.Add(new PlanItemResult
                    {
                        Id = "restore",
                        Name = "Driver restore",
                        Success = ok,
                        Message = ok ? "Driver packages restored." : message
                    });
                    result.Success = ok;
                    break;
                }

                default:
                {
                    int index = 0;
                    foreach (var item in plan.Items)
                    {
                        index++;
                        Status(new PlanStatus
                        {
                            Index = index,
                            Total = total,
                            Name = item.Name,
                            Message = $"Installing {item.Name}…",
                            Percent = total > 0 ? (index - 1) * 100.0 / total : 0
                        });

                        bool ok;
                        bool reboot = false;
                        string message;

                        if (string.Equals(item.Kind, "wua", StringComparison.OrdinalIgnoreCase))
                        {
                            var wua = WindowsUpdateService.InstallAsync(item.WuaUpdateId ?? string.Empty)
                                .GetAwaiter().GetResult();
                            ok = wua.Success;
                            reboot = wua.RebootRequired;
                            message = wua.Message;
                        }
                        else if (!string.IsNullOrWhiteSpace(item.InfPath) && File.Exists(item.InfPath))
                        {
                            var inf = DriverInstaller.InstallInf(item.InfPath);
                            ok = inf.Success;
                            reboot = inf.RebootRequired;
                            message = inf.Message;
                        }
                        else
                        {
                            ok = false;
                            message = "The driver package is missing from the temporary folder.";
                        }

                        result.Items.Add(new PlanItemResult
                        {
                            Id = item.Id,
                            Name = item.Name,
                            Success = ok,
                            RebootRequired = reboot,
                            Message = message
                        });

                        result.RebootRequired |= reboot;
                        AppLog.Info($"Install {item.Name}: {(ok ? "success" : "failed")} — {message}");

                        Status(new PlanStatus
                        {
                            Index = index,
                            Total = total,
                            Name = item.Name,
                            Message = ok ? $"Installed {item.Name}" : message,
                            State = ok ? "item-done" : "item-failed",
                            Percent = total > 0 ? index * 100.0 / total : 0
                        });
                    }

                    result.Success = result.Items.Count > 0 && result.Items.All(i => i.Success);
                    break;
                }
            }

            if (!result.Success && result.Error is null)
                result.Error = result.Items.FirstOrDefault(i => !i.Success)?.Message;
        }
        catch (Exception ex)
        {
            result.Success = false;
            result.Error = ex.Message;
            AppLog.Error("Update plan failed", ex);
        }
        finally
        {
            try
            {
                var json = JsonSerializer.Serialize(result, PlanJson.Options);
                var tmp = resultPath + ".tmp";
                File.WriteAllText(tmp, json);
                File.Move(tmp, resultPath, overwrite: true);
            }
            catch (Exception ex)
            {
                AppLog.Error("Could not write apply-plan result", ex);
            }

            if (plan is not null)
            {
                try
                {
                    int total = plan.Kind == PlanKind.Install ? plan.Items.Count : 1;
                    Status(new PlanStatus
                    {
                        Index = total,
                        Total = total,
                        State = "done",
                        Message = result.Success ? "Completed" : "Finished with errors",
                        Percent = 100
                    });
                }
                catch { /* ignore */ }
            }
        }

        return result.Success ? 0 : 1;
    }
}
