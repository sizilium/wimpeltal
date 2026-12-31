using ManagedBass;
using System;
using System.Collections.Generic;
using System.Linq;
using MBass = ManagedBass.Bass;

namespace Wimpeltal.Audio.Bass
{
    internal static class BassLib
    {
        public static bool Initialized { get; private set; } = false;
        private static Dictionary<int, Music.Type> createdChannels = new Dictionary<int, Music.Type>();
        private static readonly Dictionary<int, SyncProcedure> modTimingSyncs = new();

        public static void EnsureBass()
        {
            if (!Initialized)
            {
                Initialized = MBass.Init(-1, 44100, 0u, 0, IntPtr.Zero);
                if (!Initialized)
                    Log.Error.Write(ErrorSystemType.Audio, "BASS init failed: " + MBass.LastError);
                else
                    MBass.Start(); // ensure the output device is actually started
            }
        }

        public static void FreeBass()
        {
            if (Initialized)
            {
                foreach (var createdChannel in createdChannels.ToList())
                {
                    switch (createdChannel.Value)
                    {
                        case Music.Type.Mod:
                            FreeModMusic(createdChannel.Key);
                            break;
                        case Music.Type.Sfx:
                            FreeSfxMusic(createdChannel.Key);
                            break;
                    }
                }

                MBass.Free();

                Initialized = false;
            }
        }

        public static int LoadModMusic(byte[] data, bool useAmigaTiming)
        {
            var rowSpeeds = useAmigaTiming ? ReadAmigaRowSpeeds(ref data) : null;

            int music = MBass.MusicLoad(
                Memory: data,
                Offset: 0,
                Length: data.Length,
                Flags: BassFlags.MusicPT1Mod,
                Frequency: 44100
            );

            if (music == 0)
                return 0;

            // The original module's loudest passages overload BASS at its default amplification.
            if (useAmigaTiming)
                MBass.ChannelSetAttribute(music, ChannelAttribute.MusicAmplify, 40);

            if (rowSpeeds?.Count > 0)
            {
                SyncProcedure sync = (handle, channel, position, user) =>
                {
                    if (rowSpeeds.TryGetValue(position, out byte speed))
                        MBass.ChannelSetAttribute(channel, ChannelAttribute.MusicSpeed, speed);
                };
                if (MBass.ChannelSetSync(music, SyncFlags.MusicPosition | SyncFlags.Mixtime, uint.MaxValue, sync) == 0)
                {
                    Log.Warn.Write(ErrorSystemType.Audio, $"Failed to apply Amiga music timing: {LastError}");
                    MBass.MusicFree(music);
                    return 0;
                }
                modTimingSyncs.Add(music, sync);
            }

            createdChannels.Add(music, Music.Type.Mod);
            return music;
        }

        static Dictionary<int, byte> ReadAmigaRowSpeeds(ref byte[] data)
        {
            const int orderCountOffset = 950;
            const int orderTableOffset = 952;
            const int patternStart = 1084;
            const int rowsPerPattern = 64;
            const int bytesPerNote = 4;
            const int bytesPerRow = 4 * bytesPerNote;
            const int bytesPerPattern = rowsPerPattern * bytesPerRow;

            if (data.Length < patternStart || !data.AsSpan(1080, 4).SequenceEqual("M!K!"u8) ||
                data[orderCountOffset] is 0 or > 128)
                return null;

            // PAL VBlank uses every Fxx command to set ticks per row at a fixed tick rate.
            // BASS treats F20 and above as BPM changes, so apply those speeds in a mix-time sync.
            var rowSpeeds = new Dictionary<int, byte>();
            var corrected = (byte[])data.Clone();
            for (int order = 0; order < data[orderCountOffset]; ++order)
            {
                int pattern = patternStart + data[orderTableOffset + order] * bytesPerPattern;
                if (pattern + bytesPerPattern > data.Length)
                    return null;

                for (int row = 0; row < rowsPerPattern; ++row)
                {
                    byte speed = 0;
                    for (int note = 0; note < bytesPerRow; note += bytesPerNote)
                    {
                        int effect = pattern + row * bytesPerRow + note + 2;
                        if ((data[effect] & 0xf) != 0xf || data[effect + 1] == 0)
                            continue;

                        speed = data[effect + 1];
                        if (speed >= 0x20)
                        {
                            corrected[effect] &= 0xf0;
                            corrected[effect + 1] = 0;
                        }
                    }
                    if (speed >= 0x20)
                        rowSpeeds.Add((row << 16) | order, speed);
                }
            }

            data = corrected;
            return rowSpeeds;
        }

        public static int LoadSoundSample(short[] data, int sampleRate, int voices)
        {
            int sample = MBass.CreateSample(data.Length * sizeof(short), sampleRate, 1, voices,
                BassFlags.SampleOverrideLongestPlaying);
            if (sample == 0)
                return 0;

            if (!MBass.SampleSetData(sample, data))
            {
                Log.Warn.Write(ErrorSystemType.Audio, $"Failed to upload sound sample: {LastError}");
                MBass.SampleFree(sample);
                return 0;
            }

            createdChannels.Add(sample, Music.Type.Sfx);
            return sample;
        }

        public static int PlaySoundSample(int sample, float volume, bool loop = false)
        {
            // A new playback channel starts at the first PCM frame.
            int channel = MBass.SampleGetChannel(sample, false);
            if (channel != 0)
            {
                MBass.ChannelFlags(channel, loop ? BassFlags.Loop : BassFlags.Default, BassFlags.Loop);
                SetVolume(channel, volume);
                Play(channel, true);
            }

            return channel;
        }

        public static int[] GetSoundSampleChannels(int sample) => MBass.SampleGetChannels(sample);

        public static void StopSoundSample(int sample) => MBass.SampleStop(sample);

        public static void FreeModMusic(int music)
        {
            createdChannels.Remove(music);
            MBass.MusicFree(music);
            modTimingSyncs.Remove(music);
        }


        public static void FreeSfxMusic(int music)
        {
            createdChannels.Remove(music);
            MBass.SampleFree(music);
        }

        public static void StartAll()
        {
            MBass.Start();
        }

        public static void StopAll()
        {
            MBass.Stop();
        }

        public static void PauseAll()
        {
            MBass.Pause();
        }

        public static bool IsStopped(int channel)
        {
            return channel == 0 || MBass.ChannelIsActive(channel) == PlaybackState.Stopped;
        }

        public static void Play(int music, bool restart)
        {
            MBass.ChannelPlay(music, restart);
        }

        public static void Stop(int music)
        {
            MBass.ChannelStop(music);
        }

        public static void Pause(int music)
        {
            MBass.ChannelPause(music);
        }


        public static void SetVolume(int music, float volume)
        {
            MBass.ChannelSetAttribute(music, ChannelAttribute.Volume, volume);
        }

        public static string LastError => MBass.LastError.ToString();

    }
}
