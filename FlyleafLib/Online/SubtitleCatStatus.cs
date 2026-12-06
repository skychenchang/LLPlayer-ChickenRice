namespace FlyleafLib.Online;

public enum SubtitleCatState
{
    Idle,
    Searching,
    Loaded,
    NotFound,
    Timeout,
    CoolingDown
}

/// <summary>Last automatic SubtitleCat outcome, surfaced in the subtitle menu.</summary>
public sealed record SubtitleCatStatus(SubtitleCatState State, string Detail);

/// <summary>Cross-layer notification so the UI can show what the online search did.</summary>
public static class SubtitleCatEvents
{
    public static event Action<SubtitleCatStatus> StatusChanged;

    public static void Report(SubtitleCatState state, string detail = "")
        => StatusChanged?.Invoke(new SubtitleCatStatus(state, detail));
}
