using AwesomeAssertions;
using FlyleafLib;
using FlyleafLib.MediaPlayer;

namespace FlyleafLib;

public class ChickenRiceArgumentsTests
{
    private static ChickenRiceConfig Config(string extra = "") => new()
    {
        Task = "translate",
        Device = "cuda",
        ComputeType = "int8_float16",
        ModelDirectory = "models",
        ExtraArguments = extra
    };

    [Fact]
    public void LogLevel_Debug_Is_Present_By_Default()
    {
        string args = ChickenRiceASRService.BuildArguments(Config(), @"C:/media/episode01.mp4", @"C:/temp/out");

        args.Should().Contain("--log_level=DEBUG");
        args.Split("--log_level").Length.Should().Be(2, "exactly one --log_level option");
    }

    [Fact]
    public void User_LogLevel_Cannot_Disable_Progressive_Debug()
    {
        string args = ChickenRiceASRService.BuildArguments(
            Config("--batch_size=4 --log_level=INFO"),
            @"C:/media/episode01.mp4",
            @"C:/temp/out");

        int user = args.IndexOf("--log_level=INFO", StringComparison.Ordinal);
        int enforced = args.IndexOf("--log_level=DEBUG", StringComparison.Ordinal);

        user.Should().BeGreaterThan(-1, "user option must be kept");
        enforced.Should().BeGreaterThan(user, "argparse keeps the last occurrence, so DEBUG must come after INFO");
    }

    [Fact]
    public void User_Extra_Arguments_Are_Kept()
    {
        string args = ChickenRiceASRService.BuildArguments(
            Config("--batch_size=4"), @"C:/media/episode01.mp4", @"C:/temp/out");

        args.Should().Contain("--batch_size=4");
    }

    [Fact]
    public void Media_Path_Is_The_Last_Argument()
    {
        string args = ChickenRiceASRService.BuildArguments(
            Config("--log_level=INFO"), @"C:/media/episode01.mp4", @"C:/temp/out");

        args.TrimEnd().Should().EndWith("episode01.mp4");
        args.TrimEnd().TrimEnd('"').Should().EndWith("episode01.mp4");
    }

    [Fact]
    public void Core_Options_Match_Upstream_Batch_Files()
    {
        string args = ChickenRiceASRService.BuildArguments(Config(), @"C:/media/a.mp4", @"C:/temp/out");

        args.Should().Contain("--device cuda");
        args.Should().Contain("--compute_type int8_float16");
        args.Should().Contain("--task translate");
        args.Should().Contain("--sub_formats srt");
        args.Should().Contain("--overwrite");
        args.Should().Contain("--output_dir");
        args.Should().Contain("--model_name_or_path");
    }
}
