using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using TweakPal.Interop;
using TweakPal.Models;

namespace TweakPal.Services;

/// <summary>Live CPU, memory, disk and network counters plus a top-process list.</summary>
public sealed class PerformanceService
{
    [StructLayout(LayoutKind.Sequential)]
    private struct FileTime
    {
        public uint Low;
        public uint High;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetSystemTimes(out FileTime idle, out FileTime kernel, out FileTime user);

    private ulong _previousIdle;
    private ulong _previousKernel;
    private ulong _previousUser;
    private DateTime _previousSample = DateTime.MinValue;
    private Dictionary<int, TimeSpan> _processCpu = new();

    private long _previousReceived;
    private long _previousSent;
    private DateTime _previousNetwork = DateTime.MinValue;

    public PerformanceSnapshot GetSnapshot()
    {
        var now = DateTime.UtcNow;
        double seconds = _previousSample == DateTime.MinValue
            ? 0
            : Math.Max(0.001, (now - _previousSample).TotalSeconds);

        double cpu = 0;
        if (GetSystemTimes(out var idle, out var kernel, out var user))
        {
            ulong idleValue = ToUlong(idle);
            ulong kernelValue = ToUlong(kernel);
            ulong userValue = ToUlong(user);

            if (_previousSample != DateTime.MinValue)
            {
                ulong idleDelta = idleValue - _previousIdle;
                ulong totalDelta = (kernelValue - _previousKernel) + (userValue - _previousUser);
                if (totalDelta > 0)
                    cpu = Math.Clamp((1.0 - (double)idleDelta / totalDelta) * 100.0, 0, 100);
            }

            _previousIdle = idleValue;
            _previousKernel = kernelValue;
            _previousUser = userValue;
            _previousSample = now;
        }

        var (totalMemory, availableMemory) = NativeMethods.GetMemoryUsage();
        ulong usedMemory = totalMemory > availableMemory ? totalMemory - availableMemory : 0;
        double memoryPercent = totalMemory == 0 ? 0 : 100.0 * usedMemory / totalMemory;

        long diskFree = 0;
        long diskTotal = 0;
        try
        {
            var drive = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\");
            if (drive.IsReady)
            {
                diskFree = drive.AvailableFreeSpace;
                diskTotal = drive.TotalSize;
            }
        }
        catch { /* ignore */ }

        double freePercent = diskTotal == 0 ? 0 : 100.0 * diskFree / diskTotal;

        var (received, sent) = ReadNetworkTotals();
        double downBps = 0;
        double upBps = 0;
        if (_previousNetwork != DateTime.MinValue)
        {
            double networkSeconds = Math.Max(0.001, (now - _previousNetwork).TotalSeconds);
            downBps = Math.Max(0, received - _previousReceived) / networkSeconds;
            upBps = Math.Max(0, sent - _previousSent) / networkSeconds;
        }

        _previousReceived = received;
        _previousSent = sent;
        _previousNetwork = now;

        return new PerformanceSnapshot
        {
            CpuPercent = cpu,
            MemoryPercent = memoryPercent,
            MemoryUsedBytes = usedMemory,
            MemoryTotalBytes = totalMemory,
            DiskFreeBytes = diskFree,
            DiskTotalBytes = diskTotal,
            DiskFreePercent = freePercent,
            NetworkDownBps = downBps,
            NetworkUpBps = upBps,
            Processes = ReadProcesses(seconds)
        };
    }

    private List<ProcessUsage> ReadProcesses(double seconds)
    {        var rows = new List<ProcessUsage>();
        var nextCpu = new Dictionary<int, TimeSpan>();

        foreach (var process in Process.GetProcesses())
        {
            try
            {
                TimeSpan cpuTime = process.TotalProcessorTime;
                nextCpu[process.Id] = cpuTime;

                double percent = 0;
                if (seconds > 0 && _processCpu.TryGetValue(process.Id, out var previous))
                {
                    double delta = (cpuTime - previous).TotalSeconds;
                    percent = Math.Clamp(delta / (seconds * Environment.ProcessorCount) * 100.0, 0, 100);
                }

                rows.Add(new ProcessUsage
                {
                    Pid = process.Id,
                    Name = process.ProcessName,
                    Path = SafePath(process),
                    CpuPercent = percent,
                    MemoryBytes = process.WorkingSet64
                });
            }
            catch
            {
                // access denied or exited
            }
            finally
            {
                process.Dispose();
            }
        }

        _processCpu = nextCpu;

        return rows
            .OrderByDescending(p => p.CpuPercent)
            .ThenByDescending(p => p.MemoryBytes)
            .Take(10)
            .ToList();
    }

    private static string SafePath(Process process)
    {
        try { return process.MainModule?.FileName ?? string.Empty; }
        catch { return string.Empty; }
    }

    private static (long Received, long Sent) ReadNetworkTotals()
    {
        long received = 0;
        long sent = 0;

        try
        {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up) continue;
                if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;

                try
                {
                    var stats = nic.GetIPv4Statistics();
                    received += stats.BytesReceived;
                    sent += stats.BytesSent;
                }
                catch { /* ignore */ }
            }
        }
        catch { /* ignore */ }

        return (received, sent);
    }

    private static ulong ToUlong(FileTime time) => ((ulong)time.High << 32) | time.Low;
}
