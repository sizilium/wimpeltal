/*
 * Audio.cs - Music and sound effects playback base.
 *
 * Copyright (C) 2015-2017  Wicked_Digger
 * Copyright (C) 2018       Robert Schneckenhaus
 *
 * This file is part of freeserf.net.freeserf.net is based on freeserf.
 *
 * freeserf.net is free software: you can redistribute it and/or modify
 * it under the terms of the GNU General Public License as published by
 * the Free Software Foundation, either version 3 of the License, or
 * (at your option) any later version.
 *
 * freeserf.net is distributed in the hope that it will be useful,
 * but WITHOUT ANY WARRANTY; without even the implied warranty of
 * MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.See the
 * GNU General Public License for more details.
 *
 * You should have received a copy of the GNU General Public License
 * along with freeserf.net. If not, see<http://www.gnu.org/licenses/>.
 */

using System;
using System.Collections.Generic;

namespace Wimpeltal.Audio
{
    public class ExceptionAudio : WimpeltalException
    {
        public ExceptionAudio(string description)
            : base(description)
        {

        }

        public virtual string Platform => "Abstract";

        public override ErrorSystemType System => ErrorSystemType.Audio;

        public override string Message => "[" + System + ":" + Platform + "]" + Description;
    }

    public abstract class Audio
    {
        public const float QuietSoundGain = 0.4f;

        public enum TypeSfx
        {
            Message = 1,
            Accepted = 2,
            NotAccepted = 4,
            PathScrolling = 6,
            Click = 8,
            Fight01 = 10,
            Fight02 = 14,
            Fight03 = 18,
            Fight04 = 22,
            ResourceFound = 26,
            PickBlow = 28,
            MetalHammering = 30,
            AxeBlow = 32,
            TreeFall = 34,
            WoodHammering = 36,
            Elevator = 38,
            HammerBlow = 40,
            Sawing = 42,
            MillGrinding = 43,
            BackswordBlow = 44,
            GeologistSampling = 46,
            Planting = 48,
            Digging = 50,
            Mowing = 52,
            FishingRodReel = 54,
            Hmpf = 58,
            PigOink = 60,
            GoldBoils = 62,
            Rowing = 64,
            Crush = 66,
            SerfDying = 69,
            BirdChirp0 = 70,
            BirdChirp1 = 74,
            Ahhh = 76,
            BirdChirp2 = 78,
            BirdChirp3 = 82,
            Burning = 84,
            Waves = 86,
            WindBlowing = 88,
            // Synthesised browser cues. Native samples end at WindBlowing.
            Sowing = 90,
            Kneading = 91,
            GrainPour = 92,
            FurnaceBellows = 93,
            FeedTrough = 94,
            Oven = 95,
            BoatWork = 96,
            SmithForge = 97,
            ChoppingBlock = 98,
            BattleHorn = 99,
            FishSplash = 100,
            FishingRodLower = 101,
            KnightVictory = 102,
            KnightVictoryHighVoice = 103,
            EmptyBowl = 104,
            TavernClink = 105,
            LuteD = 106, LuteF = 107, LuteG = 108, LuteA = 109, LuteC = 110, LuteHighD = 111,
            TreeSplit = 112,
            SwordSwing = 113, SwordSweep = 114, ShieldBrace = 115, BowShave = 116, BowTap = 117, BonusDelivery = 118, CrossedBlades = 119,
            Watering = 120,
            CastleFanfare = 121, CastleDrums = 122
        }

        // Only track 0 is used at the moment? What's with the other ones?
        public enum TypeMidi
        {
            None = -1,
            Track0 = 0,
            Track1 = 1,
            Track2 = 2,
            Track3 = 4,
            TrackLast = Track3,
        }

        public interface IVolumeController
        {
            float Volume { get; }
            void SetVolume(float volume);
            void VolumeUp();
            void VolumeDown();
        }

        public interface ITrack
        {
            void Play(Player player);
        }

        public abstract class Player
        {
            protected Dictionary<int, ITrack> trackCache = new Dictionary<int, ITrack>();

            public virtual void PlayTrack(int trackID) => GetTrack(trackID)?.Play(this);

            public virtual void PlayTrack(int trackID, float gain) => PlayTrack(trackID);

            public virtual void SetBurningSound(object source, Func<float> gain) { }

            // Players with a seamless mill loop replace the original per-turn sample.
            public virtual bool SetMillSound(object source, Func<float> gain) => false;

            public virtual void PlayTrack(int trackID, Func<float> sourceGain)
            {
                float gain = sourceGain();
                if (gain > 0.0f)
                    PlayTrack(trackID, gain);
            }

            protected ITrack GetTrack(int trackID)
            {
                ITrack track;

                if (!trackCache.ContainsKey(trackID))
                {
                    track = CreateTrack(trackID);

                    if (track != null)
                    {
                        trackCache[trackID] = track;
                    }
                }
                else
                {
                    track = trackCache[trackID];
                }

                return track;
            }

            public abstract bool Enabled
            {
                get;
                set;
            }

            public abstract IVolumeController GetVolumeController();

            protected abstract ITrack CreateTrack(int trackID);

            public abstract void Stop();
        }

        protected float volume = 0.75f;

        public static float GetZoomEffectGain(float zoom, float maxZoom) =>
            0.2f + 0.8f * Math.Clamp(zoom / (maxZoom * 0.7f), 0.0f, 1.0f);

        // Common audio. 

        public abstract IVolumeController GetVolumeController();
        public abstract Player GetSoundPlayer();
        public abstract Player GetMusicPlayer();
    }

    public interface IAudioFactory
    {
        Audio GetAudio();
    }
}
