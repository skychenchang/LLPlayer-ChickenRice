using System.Linq;
using System.Text.RegularExpressions;

namespace FlyleafLib.ChickenRice;

public enum GpuVendor
{
    Unknown,
    Nvidia,
    Amd,
    Intel
}

public sealed record ChickenRiceGpu(
    string Name,
    GpuVendor Vendor,
    long VramBytes,
    Version DriverVersion,
    Version CudaVersion,
    string GfxArch)
{
    public double VramGb => VramBytes / 1024.0 / 1024 / 1024;
}

public sealed record ChickenRiceHardware(
    bool IsWindows64,
    long RamBytes,
    long DiskFreeBytes,
    IReadOnlyList<ChickenRiceGpu> Gpus);

public enum ChickenRiceRecommendationStatus
{
    Ok,
    CpuOnly,
    DriverTooOld,
    UnsupportedGpu,
    UnsupportedPlatform,
    DetectionFailed
}

/// <summary>Package id, e.g. "cu122" or "gfx103x_dgpu". Empty when nothing can be installed.</summary>
public sealed record ChickenRiceRecommendation(
    ChickenRiceRecommendationStatus Status,
    string PackageId,
    string ComputeType,
    bool UseGpu,
    string Detail);

/// <summary>
/// Hardware → package rules for the TransWithAI ChickenRice "translate" packages.
/// Pure logic (no IO), so it can be unit tested offline.
/// </summary>
public static class ChickenRiceCatalog
{
    public const string Repo = "TransWithAI/Faster-Whisper-TransWithAI-ChickenRice";
    public const string DefaultTag = "v1.10";
    public const string AssetPrefix = "faster_whisper_transwithai_windows_";
    public const string VariantSuffix = "-translate";

    /// <summary>Rough download size of each translate package (sum of its split parts).</summary>
    public static readonly IReadOnlyDictionary<string, long> PackageBytes = new Dictionary<string, long>
    {
        ["cu118"] = 4_871_844_447,
        ["cu122"] = 5_302_370_092,
        ["cu128"] = 5_963_110_763,
        ["gfx101x_dgpu"] = 3_191_658_047,
        ["gfx103x_dgpu"] = 3_184_895_520,
        ["gfx110x_all"] = 3_200_000_000,
        ["gfx120x_all"] = 3_200_000_000
    };

    public static string[] AllPackages =>
        ["cu118", "cu122", "cu128", "gfx101x_dgpu", "gfx103x_dgpu", "gfx110x_all", "gfx120x_all"];

    public static string AssetBase(string packageId) => $"{AssetPrefix}{packageId}{VariantSuffix}.zip";

    public static ChickenRiceRecommendation Recommend(ChickenRiceHardware hw)
    {
        if (hw is null || !hw.IsWindows64)
            return new(ChickenRiceRecommendationStatus.UnsupportedPlatform, "", "auto", false, "");

        if (hw.Gpus is null || hw.Gpus.Count == 0)
            return Cpu("no-gpu");

        ChickenRiceGpu nvidia = hw.Gpus
            .Where(g => g.Vendor == GpuVendor.Nvidia && g.VramBytes > 0)
            .OrderByDescending(g => g.VramBytes)
            .FirstOrDefault();

        if (nvidia is not null)
            return RecommendNvidia(nvidia);

        ChickenRiceGpu amd = hw.Gpus
            .Where(g => g.Vendor == GpuVendor.Amd && g.VramBytes > 0)
            .OrderByDescending(g => g.VramBytes)
            .FirstOrDefault();

        if (amd is null)
            return Cpu("no-discrete-gpu");

        if (string.IsNullOrWhiteSpace(amd.GfxArch) || amd.GfxArch.Contains("115", StringComparison.OrdinalIgnoreCase))
            return new(ChickenRiceRecommendationStatus.UnsupportedGpu, "", "auto", false, amd.Name);

        if (amd.VramBytes < 4L * 1024 * 1024 * 1024)
            return Cpu(amd.Name);

        ChickenRiceGpu gpu = amd;
        string packageId = gpu.GfxArch switch
        {
            "gfx101x" => "gfx101x_dgpu",
            "gfx103x" => "gfx103x_dgpu",
            "gfx110x" => "gfx110x_all",
            "gfx120x" => "gfx120x_all",
            _ => ""
        };

        if (packageId.Length == 0)
            return new(ChickenRiceRecommendationStatus.UnsupportedGpu, "", "auto", false, gpu.Name);

        return new(ChickenRiceRecommendationStatus.Ok, packageId, ComputeType(gpu), true, Detail(gpu));
    }

    private static ChickenRiceRecommendation RecommendNvidia(ChickenRiceGpu gpu)
    {
        if (gpu.VramBytes < 4L * 1024 * 1024 * 1024)
            return Cpu(gpu.Name);

        int series = Series(gpu.Name);
        Version driver = gpu.DriverVersion;
        Version cuda = gpu.CudaVersion;

        if (series == 50)
        {
            if (driver < new Version(570, 0) && cuda < new Version(12, 8))
                return new(ChickenRiceRecommendationStatus.DriverTooOld, "", "auto", false, $"{gpu.Name}|{driver}|{cuda}");

            return new(ChickenRiceRecommendationStatus.Ok, "cu128", ComputeType(gpu), true, Detail(gpu));
        }

        if (series == 40)
        {
            if (driver >= new Version(570, 0) || cuda >= new Version(12, 8))
                return new(ChickenRiceRecommendationStatus.Ok, "cu128", ComputeType(gpu), true, Detail(gpu));
            if (driver >= new Version(525, 60) || cuda >= new Version(12, 2))
                return new(ChickenRiceRecommendationStatus.Ok, "cu122", ComputeType(gpu), true, Detail(gpu));

            return new(ChickenRiceRecommendationStatus.DriverTooOld, "", "auto", false, $"{gpu.Name}|{driver}|{cuda}");
        }

        if (series == 30)
        {
            if (driver >= new Version(525, 60) || cuda >= new Version(12, 2))
                return new(ChickenRiceRecommendationStatus.Ok, "cu122", ComputeType(gpu), true, Detail(gpu));
            // README lists CUDA 11.8 as valid for RTX 20/30: fall back instead of failing.
            if (driver >= new Version(452, 39) || cuda >= new Version(11, 8))
                return new(ChickenRiceRecommendationStatus.Ok, "cu118", ComputeType(gpu), true, Detail(gpu));

            return new(ChickenRiceRecommendationStatus.DriverTooOld, "", "auto", false, $"{gpu.Name}|{driver}|{cuda}");
        }

        if (series == 20)
        {
            if (driver >= new Version(525, 60) || cuda >= new Version(12, 2))
                return new(ChickenRiceRecommendationStatus.Ok, "cu122", ComputeType(gpu), true, Detail(gpu));
            if (driver >= new Version(452, 39) || cuda >= new Version(11, 8))
                return new(ChickenRiceRecommendationStatus.Ok, "cu118", ComputeType(gpu), true, Detail(gpu));

            return new(ChickenRiceRecommendationStatus.DriverTooOld, "", "auto", false, $"{gpu.Name}|{driver}|{cuda}");
        }

        if (series is 10 or 16)
        {
            if (driver >= new Version(452, 39) || cuda >= new Version(11, 8))
                return new(ChickenRiceRecommendationStatus.Ok, "cu118", ComputeType(gpu), true, Detail(gpu));

            return new(ChickenRiceRecommendationStatus.DriverTooOld, "", "auto", false, $"{gpu.Name}|{driver}|{cuda}");
        }

        // Unknown NVIDIA model: fall back to the CUDA capability reported by the driver.
        if (cuda >= new Version(12, 8))
            return new(ChickenRiceRecommendationStatus.Ok, "cu128", ComputeType(gpu), true, Detail(gpu));
        if (cuda >= new Version(12, 2))
            return new(ChickenRiceRecommendationStatus.Ok, "cu122", ComputeType(gpu), true, Detail(gpu));
        if (cuda >= new Version(11, 8))
            return new(ChickenRiceRecommendationStatus.Ok, "cu118", ComputeType(gpu), true, Detail(gpu));

        return new(ChickenRiceRecommendationStatus.DriverTooOld, "", "auto", false, $"{gpu.Name}|{driver}|{cuda}");
    }

    private static ChickenRiceRecommendation Cpu(string detail)
        => new(ChickenRiceRecommendationStatus.CpuOnly, "cu118", "auto", false, detail);

    /// <summary>
    /// Mirrors the upstream README: "翻译 GPU模式（推荐，显存≥6GB）" leaves compute_type
    /// unset so the engine picks the best supported precision (bf16 on Ampere), while
    /// "GPU低显存模式（int8_float16，显存4GB）" forces int8_float16. 8 GB+ only adds
    /// batching (--enable_batching), which is an optional extra argument, not a
    /// different compute type.
    /// </summary>
    private static string ComputeType(ChickenRiceGpu gpu)
        => gpu.VramGb >= 6 ? "auto" : "int8_float16";

    private static string Detail(ChickenRiceGpu gpu)
        => $"{gpu.Name}|{gpu.DriverVersion}|{gpu.CudaVersion}|{gpu.VramGb:0.#}GB";

    private static int Series(string name)
    {
        Match match = Regex.Match(name, @"(?:RTX|GTX)\s*(\d{4})", RegexOptions.IgnoreCase);
        if (!match.Success)
            match = Regex.Match(name, @"\b(\d{4})\s*(?:Ti|SUPER)?\b", RegexOptions.IgnoreCase);

        if (!match.Success)
            return 0;

        return int.Parse(match.Groups[1].Value[..2]);
    }
}
