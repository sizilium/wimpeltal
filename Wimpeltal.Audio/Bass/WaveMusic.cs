using System;
using System.Collections.Generic;

namespace Wimpeltal.Audio.Bass
{
    internal class WaveMusic : Audio.ITrack
    {
        readonly int sample;
        readonly Dictionary<int, Playback> playbacks = new();
        int loopChannel;
        float loopVolume;

        sealed class Playback(float gain, Func<float> sourceGain, float volume)
        {
            public float Gain => sourceGain?.Invoke() ?? gain;
            public bool IsSpatial => sourceGain != null;
            public float Volume { get; set; } = volume;
        }

        internal WaveMusic(int sample)
        {
            this.sample = sample;
        }

        public void Play(Audio.Player player) => Play((WavePlayer)player, 1.0f);

        internal void Play(WavePlayer player, float gain, Func<float> sourceGain = null)
        {
            float volume = player.GetEffectiveVolume(gain);
            int channel = BassLib.PlaySoundSample(sample, volume);
            if (channel != 0)
                playbacks[channel] = new Playback(gain, sourceGain, volume);
        }

        internal void SetVolume(WavePlayer player, bool spatialOnly)
        {
            foreach (var (channel, playback) in playbacks)
            {
                if (BassLib.IsStopped(channel))
                {
                    playbacks.Remove(channel);
                    continue;
                }

                if (spatialOnly && !playback.IsSpatial)
                    continue;

                float volume = player.GetEffectiveVolume(playback.Gain);
                if (volume != playback.Volume)
                {
                    BassLib.SetVolume(channel, volume);
                    playback.Volume = volume;
                }
            }
        }

        internal void SetLoopVolume(float volume)
        {
            if (volume <= 0.0f)
            {
                if (loopChannel != 0)
                    BassLib.Stop(loopChannel);
                loopChannel = 0;
            }
            else if (BassLib.IsStopped(loopChannel))
                loopChannel = BassLib.PlaySoundSample(sample, volume, loop: true);
            else if (volume != loopVolume)
                BassLib.SetVolume(loopChannel, volume);

            loopVolume = volume;
        }

        internal void Stop()
        {
            BassLib.StopSoundSample(sample);
            playbacks.Clear();
            loopChannel = 0;
        }
    }
}
