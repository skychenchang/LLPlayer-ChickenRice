using FlyleafLib;
using FlyleafLib.Online;
using LLPlayer.Extensions;

namespace LLPlayer.Services;

/// <summary>
/// Shared, bindable presentation of the last online-subtitle outcome.
/// Lives on <see cref="FlyleafManager"/> so both the main context menu
/// (FlyleafOverlayVM) and the CC-button menu (MainWindowVM) can bind the same text.
/// </summary>
public sealed class SubtitleCatStatusPresenter : Bindable
{
    private SubtitleCatStatus _last = new(SubtitleCatState.Idle, "");

    public string Text { get; private set => Set(ref field, value); } = "";

    public SubtitleCatStatusPresenter()
    {
        SubtitleCatEvents.StatusChanged += status =>
            Utils.UI(() =>
            {
                _last = status;
                Update();
            });

        MenuStrings.LanguageChanged += Update;
        Update();
    }

    private void Update()
    {
        Text = _last.State switch
        {
            SubtitleCatState.Searching => MenuStrings.Translate("Online subtitles: searching..."),
            SubtitleCatState.Loaded => MenuStrings.Format("Online subtitles: loaded ({0})", _last.Detail),
            SubtitleCatState.NotFound => MenuStrings.Translate("Online subtitles: not found"),
            SubtitleCatState.Timeout => MenuStrings.Translate("Online subtitles: site timeout"),
            SubtitleCatState.CoolingDown => MenuStrings.Translate("Online subtitles: cooling down"),
            _ => MenuStrings.Translate("Online subtitles: idle")
        };
    }
}
