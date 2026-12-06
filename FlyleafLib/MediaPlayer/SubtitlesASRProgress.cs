namespace FlyleafLib.MediaPlayer;

public enum SubtitlesASRActivity
{
    Idle,
    Identifying,
    Completed,
    Failed,
    Cancelled
}

/// <summary>Progress snapshot for the ASR subtitle generation pipeline.</summary>
public sealed record SubtitlesASRProgress(
    SubtitlesASRActivity Activity,
    double Fraction,
    bool Indeterminate,
    string Message = "");
