using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Text.RegularExpressions;
using FlyleafLib;
using FlyleafLib.ChickenRice;
using Microsoft.Win32;

namespace LLPlayer.Services;

/// <summary>
/// Best-effort hardware detection for the ChickenRice package recommendation.
/// Every probe is isolated: a failure only marks the field empty, never throws.
/// </summary>
public static class ChickenRiceHardwareDetector
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private class MemoryStatusEx
    {
        public uint Length = (uint)Marshal.SizeOf(typeof(MemoryStatusEx));
        public uint MemoryLoad;
        public ulong TotalPhys;
        public ulong AvailPhys;
        public ulong TotalPageFile;
        public ulong AvailPageFile;
        public ulong TotalVirtual;
        public ulong AvailVirtual;
        public ulong AvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx([In, Out] MemoryStatusEx buffer);

    // The probes (nvidia-smi, registry) are slow and hardware does not change
    // mid-session: reuse the result while it is fresh. A benign race on the cache
    // fields at worst re-runs detection once.
    private static ChickenRiceHardware? _cached;
    private static DateTime _cachedAtUtc;
    private static readonly TimeSpan CacheTtl = TimeSpan.FromMinutes(5);

    public static ChickenRiceHardware Detect()
    {
        ChickenRiceHardware? cached = _cached;
        if (cached is not null && DateTime.UtcNow - _cachedAtUtc < CacheTtl)
            return cached;

        bool windows64 = OperatingSystem.IsWindows() && Environment.Is64BitOperatingSystem;

        long ram = 0;
        try
        {
            MemoryStatusEx status = new();
            if (GlobalMemoryStatusEx(status))
                ram = (long)status.TotalPhys;
        }
        catch
        {
            // ignored
        }

        long disk = 0;
        try
        {
            string dir = ExistingParent(WhisperConfig.EnginesDirectory);
            disk = new DriveInfo(Path.GetPathRoot(dir) ?? dir).AvailableFreeSpace;
        }
        catch
        {
            // ignored
        }

        List<ChickenRiceGpu> gpus = [];
        if (windows64)
        {
            TryNvidia(gpus);
            if (gpus.Count == 0)
                TryRegistry(gpus);
        }

        ChickenRiceHardware result = new(windows64, ram, disk, gpus);
        _cached = result;
        _cachedAtUtc = DateTime.UtcNow;
        return result;
    }

    private static string ExistingParent(string path)
    {
        string current = path;
        while (!Directory.Exists(current) && !string.IsNullOrEmpty(current))
            current = Path.GetDirectoryName(current) ?? "";

        return string.IsNullOrEmpty(current) ? AppDomain.CurrentDomain.BaseDirectory : current;
    }

    private static void TryNvidia(List<ChickenRiceGpu> gpus)
    {
        try
        {
            string output = Run("nvidia-smi",
                "--query-gpu=name,memory.total,driver_version --format=csv,noheader,nounits", 3000);

            if (string.IsNullOrWhiteSpace(output))
                return;

            string cudaText = Run("nvidia-smi", "", 3000);
            Match cudaMatch = Regex.Match(cudaText, @"CUDA Version:\s*([\d.]+)");
            Version cuda = cudaMatch.Success ? SafeVersion(cudaMatch.Groups[1].Value) : new Version(0, 0);

            foreach (string line in output.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                string[] parts = line.Split(',');
                if (parts.Length < 3)
                    continue;

                long vramMb = long.TryParse(parts[1].Trim(), out long mb) ? mb : 0;
                gpus.Add(new ChickenRiceGpu(
                    parts[0].Trim(),
                    GpuVendor.Nvidia,
                    vramMb * 1024 * 1024,
                    SafeVersion(parts[2].Trim()),
                    cuda,
                    ""));
            }
        }
        catch
        {
            // nvidia-smi missing or blocked
        }
    }

    private static void TryRegistry(List<ChickenRiceGpu> gpus)
    {
        try
        {
            using RegistryKey? video = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Video");
            if (video is null)
                return;

            foreach (string guid in video.GetSubKeyNames())
            {
                using RegistryKey? sub = video.OpenSubKey($@"{guid}\0000");
                if (sub is null)
                    continue;

                string name = sub.GetValue("DriverDesc") as string ?? "";
                if (name.Length == 0)
                    continue;

                GpuVendor vendor = name.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase)
                    ? GpuVendor.Nvidia
                    : name.Contains("AMD", StringComparison.OrdinalIgnoreCase) ||
                      name.Contains("Radeon", StringComparison.OrdinalIgnoreCase)
                        ? GpuVendor.Amd
                        : name.Contains("Intel", StringComparison.OrdinalIgnoreCase)
                            ? GpuVendor.Intel
                            : GpuVendor.Unknown;

                if (vendor is GpuVendor.Unknown or GpuVendor.Intel)
                    continue;

                long vram = 0;
                object? qw = sub.GetValue("HardwareInformation.qwMemorySize");
                if (qw is long qwLong)
                    vram = qwLong;
                else if (qw is byte[] bytes && bytes.Length == 8)
                    vram = BitConverter.ToInt64(bytes, 0);
                else if (sub.GetValue("HardwareInformation.MemorySize") is int mb)
                    vram = (long)mb * 1024 * 1024;

                gpus.Add(new ChickenRiceGpu(
                    name,
                    vendor,
                    vram,
                    SafeVersion(sub.GetValue("DriverVersion") as string ?? ""),
                    new Version(0, 0),
                    vendor == GpuVendor.Amd ? GfxFromName(name) : ""));
            }
        }
        catch
        {
            // ignored
        }
    }

    private static string GfxFromName(string name)
    {
        if (Regex.IsMatch(name, @"RX\s*9\d{3}", RegexOptions.IgnoreCase))
            return "gfx120x";
        if (Regex.IsMatch(name, @"RX\s*7\d{3}", RegexOptions.IgnoreCase))
            return "gfx110x";
        if (Regex.IsMatch(name, @"RX\s*6\d{3}", RegexOptions.IgnoreCase))
            return "gfx103x";
        if (Regex.IsMatch(name, @"RX\s*5\d{3}", RegexOptions.IgnoreCase))
            return "gfx101x";
        if (Regex.IsMatch(name, @"(780M|760M|740M|880M|890M|8060S)", RegexOptions.IgnoreCase))
            return "gfx115x";

        return "";
    }

    private static Version SafeVersion(string text)
    {
        string cleaned = Regex.Match(text, @"\d+(\.\d+){1,3}").Value;
        return cleaned.Length > 0 && Version.TryParse(cleaned, out Version? version)
            ? version
            : new Version(0, 0);
    }

    private static string Run(string file, string arguments, int timeoutMs)
    {
        using Process process = new()
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = file,
                Arguments = arguments,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            }
        };

        process.Start();

        // Both redirected pipes must be drained: reading only stdout lets a tool
        // that writes to stderr block on a full pipe buffer until the timeout kill.
        Task<string> errorTask = process.StandardError.ReadToEndAsync();
        string output = process.StandardOutput.ReadToEnd();

        if (!process.WaitForExit(timeoutMs))
        {
            try { process.Kill(true); } catch { }
            return "";
        }

        try { errorTask.Wait(1000); } catch { /* stderr is not used, only drained */ }

        return output;
    }
}
