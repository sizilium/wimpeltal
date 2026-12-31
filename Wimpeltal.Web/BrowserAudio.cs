using System.Runtime.InteropServices;
using GameAudio = Wimpeltal.Audio.Audio;

namespace Wimpeltal.Web;

internal sealed class BrowserAudio : GameAudio
{
    readonly SoundPlayer sound = new();
    readonly MusicPlayer music = new();
    public float ZoomGain { get => sound.ZoomGain; set => sound.ZoomGain = value; }

    public BrowserAudio() => music.PlayTrack(0);
    public float GalleryFire { set => sound.GalleryFire = value; }
    public void CastleFire(bool own, bool result) => sound.CastleFire(own, result);

    public override IVolumeController GetVolumeController() => sound.GetVolumeController();
    public override Player GetSoundPlayer() => sound;
    public override Player GetMusicPlayer() => music;

    sealed class ChannelVolume : IVolumeController
    {
        readonly string preference;
        public float Volume { get; private set; }
        public ChannelVolume(string preference, float defaultLevel)
        {
            this.preference = preference;
            SetVolume((float)BrowserInterop.VolumePreference(preference, defaultLevel));
        }
        public void SetVolume(float value)
        {
            Volume = Math.Clamp(value, 0, 1);
            BrowserInterop.AudioVolume(preference, Volume);
        }
        public void VolumeUp() => SetVolume(Volume + 0.1f);
        public void VolumeDown() => SetVolume(Volume - 0.1f);
    }

    public void Update(bool paused, bool fastForward, Map map, float rain)
    {
        if (sound.FastForwarding != fastForward)
        {
            sound.FastForwarding = fastForward;
            BrowserInterop.SoundGain(fastForward ? GameAudio.QuietSoundGain : 1);
        }
        if (paused && !sound.Paused)
            sound.Stop();
        if (paused != sound.Paused)
            BrowserInterop.PauseMusic(paused);
        sound.Paused = paused;
        sound.InGame = map != null;
        sound.UpdateBuildings(map != null);
        sound.Ambience.Update(sound.Enabled && !paused ? map : null, ZoomGain, rain);
    }

    sealed class SoundPlayer : Player
    {
        readonly ChannelVolume level = new("effectsVolume", UserConfig.Audio.Volume);
        bool enabled = BrowserInterop.TogglePreference("sound", UserConfig.Audio.Sound);
        bool burning, grinding;
        long nextSaw;
        public bool FastForwarding { get; set; }
        public WebAmbience Ambience { get; } = new();
        readonly Dictionary<object, Func<float>> fires = new();
        readonly Dictionary<object, Func<float>> mills = new();
        public float ZoomGain { get; set; } = 0.2f;
        public bool Paused { get; set; }
        public bool InGame { get; set; }
        public float GalleryFire { get; set; }
        public override bool Enabled
        {
            get => enabled;
            set
            {
                enabled = value;
                BrowserInterop.RememberToggle("sound", value);
                if (!value) Stop();
            }
        }

        public override void PlayTrack(int trackID) => PlayTrack(trackID, 1.0f);
        public void CastleFire(bool own, bool result)
        {
            // A realm-wide announcement, independent of the visible fire loop.
            if (!Enabled || !InGame || (Paused && !result) || level.Volume <= 0) return;
            GetTrack((int)(own ? TypeSfx.CastleDrums : TypeSfx.CastleFanfare))?.Play(this);
        }

        public override void PlayTrack(int trackID, float gain)
        {
            if (!Enabled || Paused || gain <= 0) return;
            // A small settlement works behind the menus. Nobody sees it, so
            // its hammers and saws stay silent; clicks and answers do not.
            if (!InGame && (TypeSfx)trackID is not (TypeSfx.Click or TypeSfx.Accepted or TypeSfx.NotAccepted or TypeSfx.Message)) return;
            // A cut lasts nearly a full feed stroke. At 8×, let it play
            // through instead of layering eight copies of the blade.
            if (trackID == (int)TypeSfx.Sawing)
            {
                long now = Environment.TickCount64;
                if (FastForwarding && now < nextSaw) return;
                nextSaw = now + 1180;
            }
            gain *= ZoomGain;
            if (!Ambience.Play((TypeSfx)trackID, gain) && GetTrack(trackID) is SoundTrack track)
                track.Play(gain);
        }

        public override IVolumeController GetVolumeController() => level;
        public override void Stop()
        {
            nextSaw = 0;
            burning = grinding = false;
            Ambience.Update(null, 0);
            BrowserInterop.StopSounds();
        }

        public override void SetBurningSound(object source, Func<float> gain)
        {
            if (gain == null)
                fires.Remove(source);
            else
                fires[source] = gain;
        }

        public override bool SetMillSound(object source, Func<float> gain)
        {
            if (gain == null)
                mills.Remove(source);
            else
                mills[source] = gain;
            return true;
        }

        public void UpdateBuildings(bool inGame)
        {
            float fire = 0, mill = 0;
            if (Enabled && !Paused && inGame)
            {
                fire = GalleryFire;
                foreach (var gain in fires.Values) fire += gain();
                // One continuous stone bed even with several mills close together.
                foreach (var gain in mills.Values) mill = Math.Max(mill, gain());
            }
            GalleryFire = 0;
            UpdateLoop(TypeSfx.Burning, Math.Min(1, fire), ref burning);
            UpdateLoop(TypeSfx.MillGrinding, mill, ref grinding);
        }

        void UpdateLoop(TypeSfx effect, float gain, ref bool playing)
        {
            if (!playing && (gain <= 0 || GetTrack((int)effect) == null)) return;
            BrowserInterop.BuildingLoop((int)effect, gain * ZoomGain);
            playing = gain > 0;
        }

        protected override ITrack CreateTrack(int trackID)
        {
            if (!Enum.IsDefined((TypeSfx)trackID))
                return null;
            if (trackID == (int)TypeSfx.MillGrinding)
                BrowserInterop.RegisterFieldSound(trackID, WebSound.Rate, MemoryMarshal.AsBytes(WebSound.MillGrinding().AsSpan()));
            else if (trackID == (int)TypeSfx.Elevator)
                BrowserInterop.RegisterFieldSound(trackID, WebSound.Rate, MemoryMarshal.AsBytes(WebSound.MineKnocks().AsSpan()));
            else if ((TypeSfx)trackID is TypeSfx.CastleFanfare or TypeSfx.CastleDrums)
                BrowserInterop.RegisterFieldSound(trackID, WebSound.Rate, MemoryMarshal.AsBytes(WebSound.CastleFire((TypeSfx)trackID).AsSpan()));
            else
                BrowserInterop.RegisterSound(trackID, WebSound.Rate, WebSound.CreateEffect((TypeSfx)trackID));
            return new SoundTrack(trackID);
        }
    }

    sealed class SoundTrack(int id) : ITrack
    {
        public void Play(Player player) => Play(1.0f);
        public void Play(float gain) => BrowserInterop.Sound(id, gain);
    }

    sealed class MusicPlayer : Player
    {
        readonly ChannelVolume level = new("musicVolume", .4f);
        bool enabled = BrowserInterop.TogglePreference("music", true);

        public override bool Enabled
        {
            get => enabled;
            set
            {
                enabled = value;
                BrowserInterop.RememberToggle("music", value);
                PlayTrack(0);
            }
        }
        public override void PlayTrack(int id)
        {
            BrowserInterop.MusicEnabled(enabled);
        }
        public override IVolumeController GetVolumeController() => level;
        public override void Stop() => BrowserInterop.MusicEnabled(false);
        protected override ITrack CreateTrack(int id) => null;
    }
}
