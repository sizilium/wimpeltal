using Wimpeltal.Data;
using System;
using System.Linq;

namespace Wimpeltal.Audio.Bass
{
    internal class ModPlayer : MusicPlayer
    {
        const string SoundtrackPrefix = "Soundtrack.";
        static readonly string[] Soundtrack = typeof(ModPlayer).Assembly.GetManifestResourceNames()
            .Where(name => name.StartsWith(SoundtrackPrefix, StringComparison.Ordinal))
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();

        int[] playlist = Array.Empty<int>();
        int nextTrack;
        int lastTrack = -1;
        bool playlistRequested;

        public ModPlayer(DataSource dataSource)
            : base(dataSource)
        {
        }

        public override void PlayTrack(int trackID)
        {
            // Viewer changes request background music again. Keep the current song playing.
            playlistRequested = true;
            UpdatePlaylist();
        }

        public override void Stop()
        {
            playlistRequested = false;
            base.Stop();
        }

        internal void UpdatePlaylist()
        {
            if (!playlistRequested || !CanPlay || !BassLib.Initialized || !IsCurrentTrackStopped)
                return;

            if (nextTrack == playlist.Length)
                ShufflePlaylist();

            while (nextTrack < playlist.Length)
            {
                int trackID = playlist[nextTrack++];
                base.PlayTrack(trackID);
                if (trackCache.ContainsKey(trackID))
                {
                    lastTrack = trackID;
                    return;
                }
            }

            // No further playable tracks in this round. Retry only if one has played before.
            playlistRequested = lastTrack >= 0 && playlist.Any(trackCache.ContainsKey);
        }

        void ShufflePlaylist()
        {
            int[] newTracks = Enumerable.Range(1, Soundtrack.Length).ToArray();
            Random.Shared.Shuffle(newTracks);
            // Play the original module before each set of new pieces.
            playlist = newTracks.Prepend(0).ToArray();
            nextTrack = 0;
        }

        protected override Audio.ITrack CreateTrack(int trackID)
        {
            byte[] bytes;
            if (trackID == 0)
            {
                bytes = dataSource.GetMusic(0)?.Unfix();
                if (bytes == null)
                    return null;
            }
            else
            {
                using var resource = typeof(ModPlayer).Assembly.GetManifestResourceStream(Soundtrack[trackID - 1]);
                bytes = new byte[resource.Length];
                resource.ReadExactly(bytes);
            }

            var track = new ModMusic(bytes, useAmigaTiming: trackID == 0);
            return track.IsLoaded ? track : null;
        }
    }
}
