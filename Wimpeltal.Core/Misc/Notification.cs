/*
 * Notification.cs - Player notification messages
 *
 * Copyright (C) 2019  Robert Schneckenhaus
 *
 * This file is part of freeserf.net. freeserf.net is based on freeserf.
 *
 * freeserf.net is free software: you can redistribute it and/or modify
 * it under the terms of the GNU General Public License as published by
 * the Free Software Foundation, either version 3 of the License, or
 * (at your option) any later version.
 *
 * freeserf.net is distributed in the hope that it will be useful,
 * but WITHOUT ANY WARRANTY; without even the implied warranty of
 * MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
 * GNU General Public License for more details.
 *
 * You should have received a copy of the GNU General Public License
 * along with freeserf.net. If not, see <http://www.gnu.org/licenses/>.
 */

namespace Wimpeltal
{
    using Serialize;
    using MapPos = System.UInt32;

    public class Notification
    {
        public enum Type
        {
            None = 0,
            UnderAttack = 1,
            LoseFight = 2,
            WinFight = 3,
            MineEmpty = 4,
            // 5 was the old position reminder. Keep the save IDs stable.
            KnightOccupied = 6,
            NewStock = 7,
            LostLand = 8,
            EmergencyActive = 10,
            EmergencyNeutral = 11,
            FoundGold = 12,
            FoundIron = 13,
            FoundCoal = 14,
            FoundStone = 15,
            CallToMenu = 16,
            ThirtyMinutesSinceSave = 17,
            OneHourSinceSave = 18,
            CallToStock = 19,
            PlayerLeft = 20, // new in freeserf.net (multiplayer)
            PlayerRejoined = 21, // new in freeserf.net (multiplayer)
            LostLandWithFire = 22,
            // Beginner hints (BeginnerHints.cs), new in 2.3.77.
            HintNoRoad = 23,
            HintMineFood = 24,
            HintUnreachableMilitary = 25,
            HintNoForester = 26,
            MissionReminder = 27,
            TradeArrival = 28,
            MissionLesson = 29,
            TradeLost = 30,
            RivalLetter = 31,
            UnderSiege = 32,
            TribockUnderAttack = 33
        }

        internal bool HasLocation => Position != Global.INVALID_MAPPOS && NotificationType is
            Type.UnderAttack or Type.UnderSiege or Type.TribockUnderAttack or Type.LoseFight or Type.WinFight or Type.MineEmpty or
            Type.KnightOccupied or Type.NewStock or Type.LostLand or Type.LostLandWithFire or Type.EmergencyActive or
            Type.EmergencyNeutral or Type.FoundGold or Type.FoundIron or Type.FoundCoal or
            Type.FoundStone or Type.CallToStock or Type.PlayerLeft or Type.PlayerRejoined or
            Type.HintNoRoad or Type.HintMineFood or Type.HintUnreachableMilitary or Type.HintNoForester or Type.TradeArrival or Type.TradeLost or Type.RivalLetter;

        /// <summary>Beginner hints (<see cref="BeginnerHints"/>), never written to a save.</summary>
        internal static bool IsHint(Type type) => type is Type.HintNoRoad or Type.HintMineFood or
            Type.HintUnreachableMilitary or Type.HintNoForester;

        /// <summary>
        /// Letters a save may carry: those a 2.3.76 reader can show (IDs up to 22).
        /// Hints stay out, so an older build never meets a type it has no letter for;
        /// on reading, hints and unknown IDs (5, 9, anything newer) are dropped.
        /// </summary>
        internal static bool IsStored(Type type) => System.Enum.IsDefined(type) && !IsHint(type) && type is not
            (Type.MissionReminder or Type.TradeArrival or Type.TradeLost or Type.MissionLesson or Type.RivalLetter or
             Type.UnderSiege or Type.TribockUnderAttack);

        // Only alarms take sound priority and play the horn. A wagon gets normal mail.
        internal static bool IsAlarm(Type type) => type is Type.UnderAttack or Type.UnderSiege;

        // Keep Data for the attacker. Older saves only identify the wagon by its tile.
        internal uint AttackedEngine { get; set; }
        internal Tribock AttackedTribock(Game game, uint owner) => NotificationType != Type.TribockUnderAttack ? null :
            game.Tribocks.Find(t => t.Owner == owner && t.Built && !t.Burning &&
                (AttackedEngine != 0 ? t.Index == AttackedEngine : t.Footprint == Position));

        internal Resource.Type[] Cargo { get; set; }
        internal bool AlternateLetter { get; set; }
        internal RivalLetters.Occasion LetterOccasion { get; set; }
        internal bool Announced { get; set; }
        // Sent in this session, not read from a save.
        internal bool Fresh { get; set; }

        [Data]
        public Type NotificationType { get; set; } = Type.None;
        [Data]
        public MapPos Position { get; set; } = 0;
        [Data]
        public uint Data { get; set; } = 0;
    }
}
