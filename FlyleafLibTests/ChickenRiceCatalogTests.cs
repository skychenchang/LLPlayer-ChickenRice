using AwesomeAssertions;
using FlyleafLib.ChickenRice;

namespace FlyleafLib;

public class ChickenRiceCatalogTests
{
    private static ChickenRiceHardware Hw(params ChickenRiceGpu[] gpus) =>
        new(true, 32L * 1024 * 1024 * 1024, 200L * 1024 * 1024 * 1024, gpus);

    private static ChickenRiceGpu Nv(string name, double vramGb, string driver, string cuda) =>
        new(name, GpuVendor.Nvidia, (long)(vramGb * 1024 * 1024 * 1024),
            Version.Parse(driver), Version.Parse(cuda), "");

    [Fact]
    public void Rtx3060_12GB_NewDriver_UsesCu122_HighMemory()
    {
        ChickenRiceRecommendation r = ChickenRiceCatalog.Recommend(Hw(Nv("NVIDIA GeForce RTX 3060", 12, "560.94", "12.6")));
        r.Status.Should().Be(ChickenRiceRecommendationStatus.Ok);
        r.PackageId.Should().Be("cu122");
        r.ComputeType.Should().Be("auto", ">=8GB follows the upstream default (no compute_type, engine picks bf16/fp16)");
    }

    [Fact]
    public void Gtx1060_6GB_UsesCu118_AndAutoComputeType()
    {
        // README: GPU mode is recommended at >=6 GB and leaves compute_type unset.
        ChickenRiceRecommendation r = ChickenRiceCatalog.Recommend(Hw(Nv("NVIDIA GeForce GTX 1060", 6, "500.29", "11.8")));
        r.PackageId.Should().Be("cu118");
        r.ComputeType.Should().Be("auto");
    }

    [Fact]
    public void GpuWith5GB_UsesLowVramMode()
    {
        ChickenRiceRecommendation r = ChickenRiceCatalog.Recommend(Hw(Nv("NVIDIA GeForce GTX 1650", 5, "500.29", "11.8")));
        r.PackageId.Should().Be("cu118");
        r.ComputeType.Should().Be("int8_float16", "below the 6 GB threshold the low-VRAM mode applies");
    }

    [Fact]
    public void Rtx3060_OldDriver_FallsBackToCu118()
    {
        // README: RTX 20/30 accept CUDA 11.8; do not hard-fail just because 12.2 needs 525.60.
        ChickenRiceRecommendation r = ChickenRiceCatalog.Recommend(Hw(Nv("NVIDIA GeForce RTX 3060", 12, "470.05", "11.4")));
        r.Status.Should().Be(ChickenRiceRecommendationStatus.Ok);
        r.PackageId.Should().Be("cu118");
    }

    [Fact]
    public void Rtx5090_OldDriver_IsRejected()
    {
        ChickenRiceRecommendation r = ChickenRiceCatalog.Recommend(Hw(Nv("NVIDIA GeForce RTX 5090", 32, "560.94", "12.6")));
        r.Status.Should().Be(ChickenRiceRecommendationStatus.DriverTooOld);
        r.PackageId.Should().BeEmpty();
    }

    [Fact]
    public void Rtx5090_NewDriver_UsesCu128()
    {
        ChickenRiceRecommendation r = ChickenRiceCatalog.Recommend(Hw(Nv("NVIDIA GeForce RTX 5090", 32, "572.16", "12.8")));
        r.Status.Should().Be(ChickenRiceRecommendationStatus.Ok);
        r.PackageId.Should().Be("cu128");
    }

    [Fact]
    public void Rtx3050_4GB_UsesLowMemoryMode()
    {
        ChickenRiceRecommendation r = ChickenRiceCatalog.Recommend(Hw(Nv("NVIDIA GeForce RTX 3050", 4, "560.94", "12.6")));
        r.Status.Should().Be(ChickenRiceRecommendationStatus.Ok);
        r.PackageId.Should().Be("cu122");
        r.ComputeType.Should().Be("int8_float16");
    }

    [Fact]
    public void GpuWith3GB_IsCpuOnly()
    {
        ChickenRiceRecommendation r = ChickenRiceCatalog.Recommend(Hw(Nv("NVIDIA GeForce GTX 1050", 3, "500.29", "11.8")));
        r.Status.Should().Be(ChickenRiceRecommendationStatus.CpuOnly);
    }

    [Fact]
    public void Rx6700Xt_UsesGfx103x()
    {
        ChickenRiceGpu amd = new("AMD Radeon RX 6700 XT", GpuVendor.Amd,
            12L * 1024 * 1024 * 1024, Version.Parse("31.0.21000"), new Version(0, 0), "gfx103x");

        ChickenRiceRecommendation r = ChickenRiceCatalog.Recommend(Hw(amd));
        r.Status.Should().Be(ChickenRiceRecommendationStatus.Ok);
        r.PackageId.Should().Be("gfx103x_dgpu");
        r.UseGpu.Should().BeTrue();
    }

    [Fact]
    public void IgpuGfx115x_IsUnsupported()
    {
        ChickenRiceGpu igpu = new("AMD Radeon 890M", GpuVendor.Amd, 2L * 1024 * 1024 * 1024,
            new Version(0, 0), new Version(0, 0), "gfx115x");

        ChickenRiceRecommendation r = ChickenRiceCatalog.Recommend(Hw(igpu));
        r.Status.Should().Be(ChickenRiceRecommendationStatus.UnsupportedGpu);
        r.UseGpu.Should().BeFalse();
    }

    [Fact]
    public void NoGpu_IsCpuOnly()
    {
        ChickenRiceRecommendation r = ChickenRiceCatalog.Recommend(Hw());
        r.Status.Should().Be(ChickenRiceRecommendationStatus.CpuOnly);
        r.PackageId.Should().Be("cu118");
        r.ComputeType.Should().Be("auto", "CPU mode also leaves compute_type to the engine (int16/int8)");
    }

    [Fact]
    public void NonWindows64_IsUnsupportedPlatform()
    {
        ChickenRiceRecommendation r = ChickenRiceCatalog.Recommend(new ChickenRiceHardware(false, 0, 0, []));
        r.Status.Should().Be(ChickenRiceRecommendationStatus.UnsupportedPlatform);
    }

    [Fact]
    public void AssetName_IsTranslateOnly()
    {
        ChickenRiceCatalog.AssetBase("cu122").Should()
            .Be("faster_whisper_transwithai_windows_cu122-translate.zip");
    }

    private const string ManifestJson = """
        {
          "name": "faster_whisper_transwithai_windows_cu122-translate.zip",
          "hash": "b6afeda70992806d2cc5cabfc3a612fc3ad393e354690a8ae629b7a75a9a7f04",
          "size": 5302370092,
          "chunk_size": 2097152000,
          "chunks": [
            "faster_whisper_transwithai_windows_cu122-translate.zip.0000",
            "faster_whisper_transwithai_windows_cu122-translate.zip.0001",
            "faster_whisper_transwithai_windows_cu122-translate.zip.0002"
          ]
        }
        """;

    [Fact]
    public void Manifest_ParsesRealReleaseSample()
    {
        ChickenRiceManifest manifest = ChickenRiceManifestParser.Parse(ManifestJson);

        manifest.Name.Should().Be("faster_whisper_transwithai_windows_cu122-translate.zip");
        manifest.Size.Should().Be(5_302_370_092);
        manifest.ChunkSize.Should().Be(2_097_152_000);
        manifest.Chunks.Should().HaveCount(3);
        manifest.Chunks[2].Should().EndWith(".0002");
    }

    [Fact]
    public void Manifest_DerivesLastPartSize_AndMatchesCatalog()
    {
        ChickenRiceManifest manifest = ChickenRiceManifestParser.Parse(ManifestJson);

        long lastPart = manifest.Size - manifest.ChunkSize * (manifest.Chunks.Length - 1);
        lastPart.Should().Be(1_108_066_092);

        ChickenRiceCatalog.PackageBytes["cu122"].Should().Be(manifest.Size);
    }

    [Theory]
    [InlineData("hash")]
    [InlineData("size")]
    [InlineData("chunk_size")]
    [InlineData("chunks")]
    public void Manifest_RejectsInvalidFields(string field)
    {
        string broken = field switch
        {
            "hash" => ManifestJson.Replace("b6afeda70992806d2cc5cabfc3a612fc3ad393e354690a8ae629b7a75a9a7f04", "abc"),
            "size" => ManifestJson.Replace("5302370092", "0"),
            "chunk_size" => ManifestJson.Replace("2097152000", "0"),
            _ => ManifestJson.Replace(@"""chunks"": [", @"""chunks"": [], ""unused"": [")
        };

        System.Action act = () => ChickenRiceManifestParser.Parse(broken);
        act.Should().Throw<FormatException>();
    }
}
