using System;

namespace Wimpeltal.Audio.Bass
{
    internal abstract class Music : Audio.ITrack, IDisposable
    {
        public enum Type
        {
            Mod,
            Sfx
        }

        int channel = 0;
        bool disposed = false;

        protected Music(int channel)
        {
            this.channel = channel;
            if (channel == 0)
                Log.Warn.Write(ErrorSystemType.Audio, $"Failed to load music from data: {BassLib.LastError}");
        }

        internal bool IsLoaded => channel != 0;

        public void Play(Audio.Player player)
        {
            if (!disposed && channel != 0 && BassLib.Initialized)
            {
                (player as MusicPlayer).SetCurrentChannel(channel);

                if (player.Enabled)
                    BassLib.Play(channel, true);
            }
        }

        protected abstract void FreeMusic(int channel);

        public void Dispose()
        {
            if (!disposed)
            {
                if (channel != 0)
                {
                    FreeMusic(channel);
                    channel = 0;
                }

                disposed = true;
            }
        }
    }
}
