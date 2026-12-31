using Wimpeltal.Data;
using System;
using System.Collections.Generic;

namespace Wimpeltal.Audio.Bass
{
    internal class WavePlayer : Audio.Player, Audio.IVolumeController
    {
        readonly DataSource dataSource;
        bool enabled = true;
        bool paused;
        bool fastForward;
        float zoomGain = 1.0f;
        readonly Dictionary<object, Func<float>> burningSounds = new();
        WaveMusic burningTrack;

        public WavePlayer(DataSource dataSource)
        {
            this.dataSource = dataSource;
        }

        public override bool Enabled
        {
            get => enabled;
            set
            {
                if (enabled == value)
                    return;

                enabled = value;
                if (!enabled)
                    Stop();
            }
        }

        internal bool Paused
        {
            set
            {
                if (paused == value)
                    return;
                paused = value;
                if (paused)
                    Stop();
            }
        }

        internal bool FastForward
        {
            set
            {
                if (fastForward == value)
                    return;

                fastForward = value;
                UpdateVolumes();
            }
        }

        internal float ZoomGain
        {
            set
            {
                if (zoomGain == value)
                    return;
                zoomGain = value;
                UpdateVolumes();
            }
        }

        public float Volume { get; private set; } = 1.0f;

        internal float GetEffectiveVolume(float gain) =>
            Volume * gain * zoomGain * (fastForward ? Audio.QuietSoundGain : 1.0f);

        public override Audio.IVolumeController GetVolumeController() => this;

        public void SetVolume(float volume)
        {
            Volume = Misc.Clamp(0.0f, volume, 1.0f);
            UpdateVolumes();
        }

        internal void UpdateSpatialVolumes()
        {
            if (enabled && !paused)
                UpdateVolumes(spatialOnly: true);
        }

        void UpdateVolumes(bool spatialOnly = false)
        {
            foreach (WaveMusic track in trackCache.Values)
                track.SetVolume(this, spatialOnly);

            UpdateBurningSound();
        }

        public override void SetBurningSound(object source, Func<float> gain)
        {
            if (gain == null)
                burningSounds.Remove(source);
            else
                burningSounds[source] = gain;

            UpdateBurningSound();
        }

        void UpdateBurningSound()
        {
            if (!enabled || paused || !BassLib.Initialized)
                return;

            // Overlapping fires share a loop at the loudest audible position.
            float gain = 0.0f;
            foreach (var sourceGain in burningSounds.Values)
                gain = Math.Max(gain, sourceGain());

            if (gain > 0.0f)
                burningTrack ??= GetTrack((int)Audio.TypeSfx.Burning) as WaveMusic;

            burningTrack?.SetLoopVolume(GetEffectiveVolume(gain));
        }

        public void VolumeDown() => SetVolume(Volume - 0.1f);

        public void VolumeUp() => SetVolume(Volume + 0.1f);

        public override void PlayTrack(int trackID) => PlayTrack(trackID, 1.0f);

        public override void PlayTrack(int trackID, float gain)
        {
            if (enabled && !paused && BassLib.Initialized && gain > 0.0f)
                (GetTrack(trackID) as WaveMusic)?.Play(this, gain);
        }

        public override void PlayTrack(int trackID, Func<float> sourceGain)
        {
            if (!enabled || paused || !BassLib.Initialized)
                return;

            float gain = sourceGain();
            if (gain > 0.0f)
                (GetTrack(trackID) as WaveMusic)?.Play(this, gain, sourceGain);
        }

        public override void Stop()
        {
            foreach (WaveMusic track in trackCache.Values)
                track.Stop();
        }

        protected override Audio.ITrack CreateTrack(int trackID)
        {
            var soundData = dataSource.GetSound((uint)trackID);
            if (soundData == null)
                return null;

            var amiga = dataSource as GameAssetSource;
            int sampleRate = amiga?.GetSoundSampleRate(trackID) ?? 8000;
            short[] data = SFX.ConvertToWav(soundData, signed: amiga != null);
            // Each construction or sampling strike should ring out even if another serf strikes nearby.
            int voices = (Audio.TypeSfx)trackID is Audio.TypeSfx.HammerBlow or Audio.TypeSfx.GeologistSampling ? 4 : 1;
            int sample = BassLib.LoadSoundSample(data, sampleRate, voices);
            if (sample != 0)
                return new WaveMusic(sample);

            Log.Warn.Write(ErrorSystemType.Audio, $"Failed to load sound sample {trackID}: {BassLib.LastError}");
            return null;
        }
    }
}
