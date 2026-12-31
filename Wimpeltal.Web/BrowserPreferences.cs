using Microsoft.JSInterop;
using Wimpeltal.Localization;

namespace Wimpeltal.Web;

public static partial class BrowserGame
{
    [JSInvokable]
    public static void ApplyProfileOptions(int[] values, string language)
    {
        if (values?.Length != 9 || view == null) return;
        view.ApplyPreferences(values);
        if (LanguageSettings.IsSupported(language))
        {
            UserConfig.Game.Language = language;
            SyncLanguage();
        }
    }
}

internal sealed partial class BrowserView
{
    internal void ApplyPreferences(int[] values)
    {
        var ui = gui.ActiveViewer.MainInterface;
        void Set(Option flag, int value)
        {
            if (value == 1) ui.SetOption(flag);
            if (value == 0) ui.ResetOption(flag);
        }
        Set(Option.FastBuilding, values[4]);
        Set(Option.PathwayScrolling, values[6]);
        Set(Option.InvertScrolling, values[7]);
        if (values[3] is >= 0 and <= 3)
        {
            Set(Option.MessagesFew, values[3] >= 1 ? 1 : 0);
            Set(Option.MessagesMost, values[3] >= 2 ? 1 : 0);
            Set(Option.MessagesAll, values[3] >= 3 ? 1 : 0);
        }
        UserConfig.Game.Options = ui.Options;
        var music = audio.GetMusicPlayer();
        var sound = audio.GetSoundPlayer();
        if (values[8] is >= 0 and <= 100) music.GetVolumeController().SetVolume(values[8] / 100f);
        if (values[2] is >= 0 and <= 100) sound.GetVolumeController().SetVolume(values[2] / 100f);
        if (values[0] is 0 or 1) UserConfig.Audio.Music = music.Enabled = values[0] == 1;
        if (values[1] is 0 or 1) UserConfig.Audio.Sound = sound.Enabled = values[1] == 1;
    }
}
