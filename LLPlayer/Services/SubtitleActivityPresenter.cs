using System.Windows.Threading;
using FlyleafLib;
using FlyleafLib.MediaPlayer;
using LLPlayer.Extensions;

namespace LLPlayer.Services;

/// <summary>
/// Aggregates ASR activity into a small overlay on the playback page
/// (identifying % / completed / failed / retry / restart from here).
/// </summary>
public sealed class SubtitleActivityPresenter : Bindable
{
    private readonly FlyleafManager FL;
    private DispatcherTimer? _hideTimer;
    private SubtitlesASRProgress _last = new(SubtitlesASRActivity.Idle, 0, false);

    public SubtitleActivityPresenter(FlyleafManager fl)
    {
        FL = fl;
    }

    private bool _started;

    /// <summary>Called once the overlay (and the player) is ready.</summary>
    public void Start()
    {
        if (_started)
            return;

        _started = true;

        try
        {
            // DispatcherTimer must be created on the UI thread (overlay Loaded).
            _hideTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            _hideTimer.Tick += (_, _) =>
            {
                _hideTimer?.Stop();
                IsVisible = false;
            };

            FL.Player.SubtitlesASR.ProgressChanged += progress =>
                Utils.UI(() => Apply(progress));

            MenuStrings.LanguageChanged += () =>
            {
                Apply(_last, keepVisibility: true);
                OnPropertyChanged(nameof(RetryText));
            };
        }
        catch
        {
            // The overlay must never fail to load because of this indicator.
        }
    }

    public string Text { get; private set => Set(ref field, value); } = "";
    public bool IsVisible { get; private set => Set(ref field, value); }
    public double Progress { get; private set => Set(ref field, value); }
    public bool IsIndeterminate { get; private set => Set(ref field, value); }
    public bool ProgressVisible { get; private set => Set(ref field, value); }
    public bool CanRetry => _last.Activity is SubtitlesASRActivity.Failed;

    public string RetryText => MenuStrings.Translate("Retry");

    public DelegateCommand CmdRetry => field ??= new(() =>
    {
        RestartFromHere();
    });

    public DelegateCommand CmdRestart => field ??= new(() =>
    {
        RestartFromHere();
    });

    private void RestartFromHere()
    {
        FL.Player.SubtitlesASR.TryCancel(true);
        FL.Player.Subtitles[0].EnableASR();
        IsVisible = true;
        Text = MenuStrings.Translate("Restarting subtitles from here...");
        ProgressVisible = true;
        IsIndeterminate = true;
        _hideTimer?.Stop();
    }

    private void Apply(SubtitlesASRProgress progress, bool keepVisibility = false)
    {
        _last = progress;

        switch (progress.Activity)
        {
            case SubtitlesASRActivity.Identifying:
                _hideTimer?.Stop();
                IsVisible = true;
                ProgressVisible = true;
                IsIndeterminate = progress.Indeterminate;
                Progress = progress.Fraction * 100;
                Text = progress.Indeterminate
                    ? MenuStrings.Translate("Identifying subtitles...")
                    : MenuStrings.Format("Identifying subtitles... {0}%", (int)(progress.Fraction * 100));
                break;

            case SubtitlesASRActivity.Completed:
                IsVisible = true;
                ProgressVisible = false;
                IsIndeterminate = false;
                Progress = 100;
                Text = MenuStrings.Translate("Subtitles ready");
                _hideTimer?.Stop();
                _hideTimer?.Start();
                break;

            case SubtitlesASRActivity.Failed:
                _hideTimer?.Stop();
                IsVisible = true;
                ProgressVisible = false;
                IsIndeterminate = false;
                Text = MenuStrings.Translate("Subtitle generation failed (click retry)");
                break;

            case SubtitlesASRActivity.Cancelled:
                _hideTimer?.Stop();
                IsVisible = false;
                break;

            default:
                if (!keepVisibility)
                    IsVisible = false;
                break;
        }

        OnPropertyChanged(nameof(CanRetry));

        // Show on the video itself (Flyleaf OSD) so progress is visible without
        // opening a menu; no extra XAML is required.
        try
        {
            FL.Player.OSDMessage = IsVisible ? Text : "";
        }
        catch
        {
            // OSD is best-effort only.
        }
    }
}
