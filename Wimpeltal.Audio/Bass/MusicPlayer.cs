using Wimpeltal.Data;

namespace Wimpeltal.Audio.Bass
{
    internal abstract class MusicPlayer : Audio.Player, Audio.IVolumeController
    {
        protected DataSource dataSource = null;
        bool enabled = true;
        bool paused;
        int currentChannel = 0;
        float volume = 1.0f;

        public MusicPlayer(DataSource dataSource)
        {
            this.dataSource = dataSource;
        }

        protected bool IsCurrentTrackStopped => BassLib.IsStopped(currentChannel);

        public override bool Enabled
        {
            get => enabled;
            set
            {
                if (enabled == value)
                    return;

                enabled = value;
                UpdatePlayback();
            }
        }

        internal bool Paused
        {
            set
            {
                if (paused == value)
                    return;
                paused = value;
                UpdatePlayback();
            }
        }

        protected bool CanPlay => enabled && !paused;

        void UpdatePlayback()
        {
            if (IsCurrentTrackStopped)
                return;

            if (CanPlay)
                BassLib.Play(currentChannel, false);
            else
                BassLib.Pause(currentChannel);
        }

        public float Volume
        {
            get => volume;
            set
            {
                volume = Misc.Clamp(0.0f, value, 1.0f);

                if (currentChannel != 0)
                    BassLib.SetVolume(currentChannel, volume);
            }
        }

        public override Audio.IVolumeController GetVolumeController()
        {
            return this;
        }

        public void SetVolume(float volume)
        {
            Volume = volume;
        }

        public override void Stop()
        {
            if (currentChannel != 0)
                BassLib.Stop(currentChannel);
            currentChannel = 0;
        }

        internal void SetCurrentChannel(int channel)
        {
            currentChannel = channel;

            if (currentChannel != 0) // use set volume for the new channel
                BassLib.SetVolume(currentChannel, Volume);
        }

        public void VolumeDown()
        {
            SetVolume(Volume - 0.1f);
        }

        public void VolumeUp()
        {
            SetVolume(Volume + 0.1f);
        }
    }
}
