/*
 * RenderSerf.cs - Handles serf rendering
 *
 * Copyright (C) 2018  Robert Schneckenhaus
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

using Wimpeltal.Data;
using System;
using System.Collections.Generic;

namespace Wimpeltal.Render
{
    using Data = Data.Data;
    using MapPos = UInt32;

    // Optional layered artwork. The moving tool shares the worker's anchor and
    // depth so that stockpiles, fields and buildings never separate the two.
    // The sign records the finding even if a nearby mine subsequently extracts ore.
    internal static class DiscoveryPose
    {
        public const int FrameTicks = 8;
        public static int Phase(int counter) => Math.Clamp(7 - counter / FrameTicks, 0, 7);
        public static bool Celebrate(Map.Object sign) => sign is Map.Object.SignLargeGold or
            Map.Object.SignLargeIron or Map.Object.SignLargeCoal or Map.Object.SignLargeStone;
        public static int Lift(int phase) => phase switch { 2 or 4 => 2, 3 => 3, _ => 0 };
    }

    internal readonly record struct WorkMotion(uint Body, uint Tool, int Width, int Height,
        int OffsetX, int OffsetY, int Contact, Audio.Audio.TypeSfx? Sound, int Lean = 0);


    internal interface IWorkerPart
    {
        const float Scale = .62f;
        float WorkerDepthOffset { get; }
        // The sidestep to other walkers in the last picture.
        System.Numerics.Vector2 LaneShift => default;
        bool ContainsWorkerPoint(int x, int y);
        void SetFootAnchor(int x, int y, uint id, int travel, System.Numerics.Vector2 subpixel, Serf walker = null, int view = 0, int lean = 0, bool behindCounter = false, System.Numerics.Vector2 tangent = default, float bend = 0, float stepLift = 0, float runLean = 0, float panic = 0, float runPhase = 0, float sink = 0);
    }

    internal interface ICombatMotionSource
    {
        List<uint> Duels { get; }
        Dictionary<Serf, ArcherStrike> ArcherStrikes { get; }
        SiegeEscorts Escorts { get; }
        WorkMotion GetCombatMotion(uint player, bool female, int variant, int phase);
    }

    internal readonly record struct CarrierRest(int Gesture, int Phase, bool Left, int WalkTick)
    {
        internal const int SlotTicks = 224;
        internal static bool FacesFront(int gesture) => gesture is 2 or 3 or 6 or 7 or 8;
        internal int Facing => FacesFront(Gesture) ? (Left ? 2 : 1) : (Left ? 3 : 0);
        internal static CarrierRest At(uint ticks, uint index)
        {
            // Two short walks break up the ten gestures. A worker's phase
            // depends only on the game clock, even after a pause or a reload.
            // Mix neighbouring worker IDs so a newly staffed road does
            // not start with a row of identical poses and facing directions.
            uint time = unchecked(ticks + ((index * 2654435761u) >> 12) % (12 * SlotTicks));
            int slot = (int)(time / SlotTicks % 12);
            int elapsed = (int)(time % SlotTicks);
            bool left = (slot < 6) == ((index & 1) == 0);
            return new CarrierRest(slot % 6 == 5 ? -1 : slot - slot / 6, Math.Clamp((elapsed - 44) / 18, 0, 7),
                left, elapsed + (left ? SlotTicks : 0));
        }
    }

    internal readonly record struct TurnFrame(uint Index, int Milliseconds);

    internal interface IWorkerMotionSource
    {
        bool HasTurnArt { get; }
        TurnFrame TurnFrame { get; }
        int RearCargo(int head);
        uint FerryGear(Serf.Type type, int view) => 0;
        WorkMotion GetCarrierRest(Serf worker, int gesture, int phase);
        WorkMotion GetPastime(Serf worker, Pastime kind, int frame);
        (uint Sprite, System.Numerics.Vector2 Centre, float Alpha) GetPastimeProp(CarrierPastime visit);
        WorkMotion? GetWorkMotion(Serf worker, int cycle, int phase, OutdoorWorkPose? outdoor);
    }

    // Only the visual facing changes. The simulation supplies the ground position
    // and the gait phase, and keeps advancing during the short turn.
    internal struct WorkerTurn
    {
        // Odd headings use a parallel atlas with identical frame metadata.
        internal const uint HalfStepOffset = 120000;
        int shown, target, lastTurn, lastWalkTick;
        uint lastStepFrame, lastWalkFrame;
        int lastStepMs, stepMs;
        bool active, fine, corner;

        // The walker can turn while his boat remains moored. Resume from
        // the actual hull orientation rather than rotating it to match his boots.
        internal void Reboard(Direction docked, int tick, TurnFrame renderFrame)
        {
            active = true;
            fine = corner = false;
            shown = target = (int)docked;
            lastTurn = lastWalkTick = tick;
            lastStepFrame = lastWalkFrame = renderFrame.Index;
            lastStepMs = renderFrame.Milliseconds;
            stepMs = 0;
        }

        internal static int Heading(System.Numerics.Vector2 motion, bool fine)
        {
            int count = fine ? 12 : 6;
            return ((int)MathF.Round(MathF.Atan2(motion.Y, motion.X) * count / MathF.Tau) + count) % count;
        }

        // Procedural walkers use consecutive 30-degree views instead of
        // two six-direction atlases. Keep the same turn clock as the serfs.
        internal int Facing(int tick, System.Numerics.Vector2 motion, TurnFrame frame)
        {
            int body = 0, head = -1;
            var half = Apply(ref body, ref head, tick, motion, true, frame);
            return body / 4 + (half == HalfStepOffset ? 1 : 0);
        }

        internal uint Apply(ref int body, ref int head, int tick,
            System.Numerics.Vector2 motion = default, bool high = false, TurnFrame? renderFrame = null)
        {
            // Short pickups keep the last view. Check the gap on return too:
            // inside a building the worker may receive no drawing calls at all.
            if (renderFrame.HasValue && unchecked(renderFrame.Value.Index - lastWalkFrame) > 12)
                active = false;
            if (body < 0) return 0;
            if (body >= 192)
            {
                if (!renderFrame.HasValue) active = false;
                return 0;
            }
            bool advanced = tick != lastWalkTick;
            lastWalkTick = tick;
            lastWalkFrame = renderFrame?.Index ?? 0;
            bool detailed = high;
            int count = detailed ? 12 : 6, ticksPerStep = detailed ? 3 : 6;
            if (renderFrame.HasValue) ticksPerStep = detailed ? 5 : 9;
            int original = body % 48 / 8;
            int direction = motion.LengthSquared() > .001f
                ? Heading(motion, detailed) : original * (detailed ? 2 : 1);
            uint frameId = renderFrame?.Index ?? unchecked((uint)tick);
            int now = renderFrame?.Milliseconds ?? 0;
            if (!active)
            {
                active = true;
                shown = target = direction;
                corner = false;
                lastStepFrame = frameId;
                lastStepMs = now;
                stepMs = 0;
                lastTurn = tick;
            }
            else if (fine != detailed)
            {
                shown = detailed ? shown * 2 : (shown + 1) / 2 % 6;
                target = shown;
                stepMs = 0;
                lastTurn = tick;
            }
            fine = detailed;
            if (target != direction)
            {
                int gap = Math.Abs(direction - shown);
                int distance = Math.Min(gap, count - gap);
                corner = distance <= count / 3;
                // Pace sharp turns in presentation time. A walker who has been
                // facing straight for a while can take the first step immediately.
                // A changing tangent can speed up the arc, never slow its tail.
                int degrees = distance * (360 / count);
                bool rowing = body is >= 96 and < 144;
                if (shown == target || rowing) stepMs = 0;
                if (renderFrame.HasValue && !rowing && degrees >= 90)
                {
                    int delay = degrees switch { 90 => 60, 120 => 40, 150 => 32, _ => 30 };
                    if (!detailed) delay *= 2;
                    stepMs = stepMs == 0 ? delay : Math.Min(stepMs, delay);
                }
                if (shown == target && stepMs == 0) lastTurn = tick;
                target = direction;
            }
            bool holdCorner = renderFrame.HasValue && corner;
            if (holdCorner) ticksPerStep = detailed ? 9 : 12;
            int elapsed = unchecked((ushort)(tick - lastTurn));
            // One presentation can run many simulation updates, particularly at 8x.
            // Never consume a second heading until the first one has been drawn.
            uint frames = unchecked(frameId - lastStepFrame);
            if (shown != target && advanced && (stepMs > 0
                ? frames != 0 && unchecked(now - lastStepMs) >= stepMs
                : elapsed >= ticksPerStep && frames >= (holdCorner ? 3u : renderFrame.HasValue ? 2u : 1u)))
            {
                int delta = (target - shown + count) % count;
                if (delta > count / 2) delta -= count;
                // Even at fast-forward a half-turn must pass through the intervening views.
                shown = (shown + Math.Sign(delta) + count) % count;
                lastStepFrame = frameId;
                lastStepMs = now;
                lastTurn = stepMs > 0 || holdCorner ? tick : tick - elapsed % ticksPerStep;
            }
            int frame = detailed ? shown / 2 : shown;
            body += (frame - original) * 8;
            if (head >= 0) head += frame - original;
            return detailed && (shown & 1) != 0 ? HalfStepOffset : 0;
        }
    }

    // TODO: The baseline offset is bad when a serf walks through resources at a flag.
    //       The serf is always on top of the resources. Maybe fix later somehow.
    // TODO: Shadow
    internal class RenderSerf : RenderObject
    {
        // Sound effects are only played for visible serfs. So this must not be
        // part of the game state (which must be equal for all multiplayer participants).
        bool playingSfx = false;
        int previousSoundAnimation = -1;
        int previousSoundCounter;
        int previousSoundFrame;
        int previousHammerAnimation = -1;
        int previousHammerCounter;
        int previousHammerFrame;
        int lastWorkAnimation = -1, lastWorkCounter = -1, workCycle;
        CivilianFlight flight;
        int lastCombatPhase = -1;
        WorkerTurn turn;
        WorkApproach.Station workStation;

        static readonly int[] AppearanceIndex1 = new int[]
        {
            0, 0, 48, 6, 96, -1, 48, 24,
            240, -1, 48, 30, 248, -1, 48, 12,
            48, 18, 96, 306, 96, 300, 48, 54,
            48, 72, 48, 36, 0, 48, 272, -1,
            48, 60, 264, -1, 48, 42, 280, -1,
            48, 66, 96, 312, 500, 600, 48, 318,
            48, 78, 0, 84, 48, 90, 48, 96,
            48, 102, 48, 108, 48, 114, 96, 324,
            96, 330, 96, 336, 96, 342, 96, 348,
            48, 354, 48, 360, 48, 366, 48, 372,
            48, 378, 48, 384, 504, 604, 509, -1,
            48, 120, 288, -1, 288, 420, 48, 126,
            48, 132, 96, 426, 0, 138, 304, -1,
            48, 390, 48, 144, 96, 432, 48, 198,
            510, 608, 48, 204, 48, 402, 48, 150,
            96, 438, 48, 156, 312, -1, 320, -1,
            48, 162, 48, 168, 96, 444, 0, 174,
            513, -1, 48, 408, 48, 180, 96, 450,
            0, 186, 520, -1, 48, 414, 48, 192,
            96, 456, 328, -1, 48, 210, 344, -1,
            48, 6, 48, 6, 48, 216, 528, -1,
            48, 534, 48, 528, 48, 288, 48, 282,
            48, 222, 533, -1, 48, 540, 48, 546,
            48, 552, 48, 558, 48, 564, 96, 468,
            96, 462, 48, 570, 48, 576, 48, 582,
            48, 396, 48, 228, 48, 234, 48, 240,
            48, 246, 48, 252, 48, 258, 48, 264,
            48, 270, 48, 276, 96, 474, 96, 480,
            96, 486, 96, 492, 96, 498, 96, 504,
            96, 510, 96, 516, 96, 522, 96, 612,
            144, 294, 144, 588, 144, 594, 144, 618,
            144, 624, 401, 294, 352, 297, 401, 588,
            352, 591, 401, 594, 352, 597, 401, 618,
            352, 621, 401, 624, 352, 627, 450, -1,
            192, -1
        };

        static readonly int[] AppearanceIndex2 = new int[]
        {
            0, 0, 1, 0, 2, 0, 3, 0,
            4, 0, 5, 0, 6, 0, 7, 0,
            8, 1, 9, 1, 10, 1, 11, 1,
            12, 1, 13, 1, 14, 1, 15, 1,
            16, 2, 17, 2, 18, 2, 19, 2,
            20, 2, 21, 2, 22, 2, 23, 2,
            24, 3, 25, 3, 26, 3, 27, 3,
            28, 3, 29, 3, 30, 3, 31, 3,
            32, 4, 33, 4, 34, 4, 35, 4,
            36, 4, 37, 4, 38, 4, 39, 4,
            40, 5, 41, 5, 42, 5, 43, 5,
            44, 5, 45, 5, 46, 5, 47, 5,
            0, 0, 1, 0, 2, 0, 3, 0,
            4, 0, 5, 0, 6, 0, 2, 0,
            0, 1, 1, 1, 2, 1, 3, 1,
            4, 1, 5, 1, 6, 1, 2, 1,
            0, 2, 1, 2, 2, 2, 3, 2,
            4, 2, 5, 2, 6, 2, 2, 2,
            0, 3, 1, 3, 2, 3, 3, 3,
            4, 3, 5, 3, 6, 3, 2, 3,
            0, 0, 1, 0, 2, 0, 3, 0,
            4, 0, 5, 0, 6, 0, 7, 0,
            8, 0, 9, 0, 10, 0, 11, 0,
            12, 0, 13, 0, 14, 0, 15, 0,
            16, 0, 17, 0, 18, 0, 19, 0,
            20, 0, 21, 0, 22, 0, 23, 0,
            24, 0, 25, 0, 26, 0, 27, 0,
            28, 0, 29, 0, 30, 0, 31, 0,
            32, 0, 33, 0, 34, 0, 35, 0,
            36, 0, 37, 0, 38, 0, 39, 0,
            40, 0, 41, 0, 42, 0, 43, 0,
            44, 0, 45, 0, 46, 0, 47, 0,
            48, 0, 49, 0, 50, 0, 51, 0,
            52, 0, 53, 0, 54, 0, 55, 0,
            56, 0, 57, 0, 58, 0, 59, 0,
            60, 0, 61, 0, 62, 0, 63, 0,
            64, 0
        };

        static readonly int[] IdleAnimations1 = new int[]
        {
            0x240, 0x40, 0x380, 0x140, 0x300, 0x80, 0x180, 0x200,
            0, 0x340, 0x280, 0x100, 0x1c0, 0x2c0, 0x3c0, 0xc0
        };

        static readonly int[] IdleAnimations2 = new int[]
        {
            0x8800, 0x8800, 0x8800, 0x8800, 0x8801, 0x8802, 0x8803, 0x8804,
            0x8804, 0x8804, 0x8804, 0x8804, 0x8803, 0x8802, 0x8801, 0x8800,
            0x8800, 0x8800, 0x8800, 0x8800, 0x8801, 0x8802, 0x8803, 0x8804,
            0x8805, 0x8806, 0x8807, 0x8808, 0x8809, 0x8808, 0x8809, 0x8808,
            0x8809, 0x8807, 0x8806, 0x8805, 0x8804, 0x8804, 0x8804, 0x8804,
            0x28, 0x29, 0x2a, 0x2b, 0x4, 0x5, 0xe, 0xf,
            0x10, 0x11, 0x1a, 0x1b, 0x23, 0x25, 0x26, 0x27,
            0x8800, 0x8800, 0x8800, 0x8800, 0x8801, 0x8802, 0x8803, 0x8804,
            0x8803, 0x8802, 0x8801, 0x8800, 0x8800, 0x8800, 0x8800, 0x8800,
            0x8801, 0x8802, 0x8803, 0x8804, 0x8804, 0x8804, 0x8804, 0x8804,
            0x8805, 0x8806, 0x8807, 0x8808, 0x8809, 0x8807, 0x8806, 0x8805,
            0x8804, 0x8803, 0x8802, 0x8802, 0x8802, 0x8802, 0x8801, 0x8800,
            0x8800, 0x8800, 0x8800, 0x8801, 0x8802, 0x8803, 0x8803, 0x8803,
            0x8803, 0x8804, 0x8804, 0x8804, 0x8805, 0x8806, 0x8807, 0x8808,
            0x8809, 0x8808, 0x8809, 0x8808, 0x8809, 0x8807, 0x8806, 0x8805,
            0x8803, 0x8803, 0x8803, 0x8802, 0x8802, 0x8801, 0x8801, 0x8801
        };

        static readonly int[] IdleAnimations3 = new int[]
        {
            0, 0, 0, 0, 0, 0, -2, 1, 0, 0, 2, 2, 0, 5, 0, 0,
            0, 0, 0, 3, -2, 2, 0, 0, 2, 1, 0, 0, 0, 0, 0, 0,
            0, 0, -1, 2, -2, 1, 0, 0, 2, 1, 0, 0, 0, 0, 0, 0,
            1, 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
            0, 0, -1, 2, -2, 1, 0, 0, 2, 1, 0, 0, 0, 0, 0, 0,
            1, 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
            0, 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
            0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0
        };

        static readonly int[] FightingFlashOffsets = new int[]
        {
             9, 5,
            10, 7,
            10, 2,
             8, 6,
            11, 8,
             9, 6,
             9, 8,
             0, 0,
             0, 0,
             0, 0,
             5, 5,
             4, 7,
             4, 2,
             7, 5,
             3, 8,
             5, 6,
             5, 8,
             0, 0,
             0, 0,
             0, 0
        };

        static readonly int[] TransporterType = new int[]
        {
            0, 0x3000, 0x3500, 0x3b00, 0x4100, 0x4600, 0x4b00, 0x1400,
            0x700, 0x5100, 0x800, 0x1c00, 0x1d00, 0x1e00, 0x1a00, 0x1b00,
            0x6800, 0x6d00, 0x6500, 0x6700, 0x6b00, 0x6a00, 0x6600, 0x6900,
            0x6c00, 0x5700, 0x5600, 0x4b00, 0, 0x4b00, 0x4b00, 0
        };

        static readonly int[] SailorType = new int[]
        {
            0, 0x3100, 0x3600, 0x3c00, 0x4200, 0x4700, 0x4c00, 0x1500,
            0x900, 0x7700, 0xa00, 0x2100, 0x2200, 0x2300, 0x1f00, 0x2000,
            0x6e00, 0x6f00, 0x7000, 0x7100, 0x7200, 0x7300, 0x7400, 0x7500,
            0x7600, 0x5f00, 0x6000, 0x4c00, 0, 0x4c00, 0x4c00, 0
        };

        static readonly int[] BuildingBaseLineOffsetLeft = new int[]
        {
            0, 12, 3, 15, 6,
            10, 14, 12, 12,
            4, 20, 10, 18, 3, 18, 6,
            10, 12, 7, 11, 3, 8, 17, 8, 20, 8, 10, 12, 20, 8, 8, 10, 10
        };

        static readonly int[] BuildingBaseLineOffsetRight = new int[]
        {
            0, 3, 3, 6, 2,
            3, 7, 5, 5,
            0, 20, 2, 20, 0, 16, 6,
            0, 11, 0, 0, 0, 0, 15, 0, 20, 3, 8, 12, 20, 3, 3, 2, 2
        };

        Serf serf = null;
        const uint HeadOffset = 0u;
        const uint TorsoOffset = 640u; // 630 heads, then 8 × 541 torso frames through 4967.
        // Pack the team variants below the shadow and combat effects at 5000.
        internal static readonly uint TorsoFrameCount = Data.GetResourceCount(Data.Resource.SerfTorso);
        internal static uint TorsoIndex(uint player, uint frame) => TorsoOffset + player * TorsoFrameCount + frame;
        const uint ShadowIndex = 5000u;
        static readonly Dictionary<uint, Position> torsoDeltas = new Dictionary<uint, Position>();
        static readonly Dictionary<uint, Rect> headSpriteInfos = new Dictionary<uint, Rect>();
        static readonly Dictionary<uint, Rect> torsoSpriteInfos = new Dictionary<uint, Rect>();
        static Rect shadowSpriteInfo = null;
        ISprite headSprite = null;
        ISprite pickupCargo, secondCargo, skiffHull, ferryGear;
        int sailingHeading;
        Direction mooredHeading = Direction.None;
        ISprite pastimeProp;
        CarrierPastime pastime;
        System.Numerics.Vector2 vergeAnchor;
        DataSource dataSource = null;
        Audio.Audio audio = null;
        ISprite fightingFlash = null;
        ISprite promotionSprite, tavernBadge;
        readonly Serf parentSerf = null;
        readonly RenderSerf parentRenderSerf = null;
        RenderSerf fightingEnemy = null;
        readonly ISpriteFactory spriteFactory = null;

        // Note: The base sprite used in RenderObject will be the torso sprite.

        public RenderSerf(Serf serf, IRenderLayer renderLayer, ISpriteFactory spriteFactory, DataSource dataSource, Audio.Audio audio)
            : this(null, null, serf, renderLayer, spriteFactory, dataSource, audio)
        {
        }

        // if parent is not null this is the fight enemy
        RenderSerf(Serf parentSerf, RenderSerf parentRenderSerf, Serf serf, IRenderLayer renderLayer, ISpriteFactory spriteFactory, DataSource dataSource, Audio.Audio audio)
            : base(renderLayer, spriteFactory, dataSource)
        {
            this.serf = serf;
            this.spriteFactory = spriteFactory;
            this.dataSource = dataSource;
            this.audio = audio;

            Initialize();

            headSprite.Layer = sprite.Layer;

            InitOffsets(dataSource);

            this.parentSerf = parentSerf;
            this.parentRenderSerf = parentRenderSerf;
        }

        // The last step ends beside the loading rail. Keep this purely visual
        // side choice through the handover and the first step back to the flag.
        int stoneLandingSide;

        internal int ScreenDepth => sprite.Y + sprite.Height + sprite.BaseLineOffset;

        internal float SelectionDepth => ScreenDepth + ((sprite as IWorkerPart)?.WorkerDepthOffset ?? 0);

        // A knight at his post belongs to the wagon, which takes the click.
        internal bool HitTest(int x, int y) => serf.SerfState != Serf.State.TribockGuard &&
            (ContainsPoint(sprite, x, y) || ContainsPoint(pickupCargo, x, y) || ContainsPoint(secondCargo, x, y) ||
            // The paddle layer has large transparent margins for the full sweep.
            ((skiffHull?.Visible != true || serf.SerfState == Serf.State.Delivering) && ContainsPoint(headSprite, x, y)));

        static bool ContainsPoint(ISprite part, int x, int y) =>
            part?.Visible == true && (part is IWorkerPart worker
                ? worker.ContainsWorkerPoint(x, y)
                : x >= part.X && x < part.X + part.Width && y >= part.Y && y < part.Y + part.Height);

        public override bool Visible
        {
            get => sprite.Visible;
            set
            {
                base.Visible = value;
                if (!value && skiffHull != null)
                    skiffHull.Visible = false;
                if (!value && ferryGear != null)
                    ferryGear.Visible = false;
                if (!value && pickupCargo != null)
                    pickupCargo.Visible = false;
                if (!value && secondCargo != null)
                    secondCargo.Visible = false;
                if (!value && pastimeProp != null)
                    pastimeProp.Visible = false;

                if (headSprite != null)
                    headSprite.Visible = value;
                if (!value && tavernBadge != null) tavernBadge.Visible = false;
                if (!value && promotionSprite != null)
                    promotionSprite.Visible = false;
            }
        }

        public override void Delete()
        {
            base.Delete();
            skiffHull?.Delete();
            skiffHull = null;
            ferryGear?.Delete();
            ferryGear = null;
            pickupCargo?.Delete();
            secondCargo?.Delete();
            secondCargo = null;
            pastimeProp?.Delete();
            pastimeProp = null;
            pickupCargo = null;
            headSprite?.Delete();
            headSprite = null;

            fightingEnemy?.Delete();
            fightingEnemy = null;

            fightingFlash?.Delete();
            fightingFlash = null;
            tavernBadge?.Delete();
            promotionSprite?.Delete();
            promotionSprite = null;
        }

        static void InitOffsets(DataSource dataSource)
        {
            if (shadowSpriteInfo != null)
                return;

            SpriteInfo spriteInfo;

            for (uint i = 0u; i <= 629u; ++i)
            {
                spriteInfo = dataSource.GetSpriteInfo(Data.Resource.SerfHead, i);

                if (spriteInfo != null)
                    headSpriteInfos.Add(HeadOffset + i, new Rect(spriteInfo.OffsetX, spriteInfo.OffsetY, spriteInfo.Width, spriteInfo.Height));
            }

            for (uint i = 0u; i < TorsoFrameCount; ++i)
            {
                spriteInfo = dataSource.GetSpriteInfo(Data.Resource.SerfTorso, i);

                if (spriteInfo != null)
                {
                    torsoSpriteInfos.Add(TorsoOffset + i, new Rect(spriteInfo.OffsetX, spriteInfo.OffsetY, spriteInfo.Width, spriteInfo.Height));
                    torsoDeltas.Add(TorsoOffset + i, new Position(spriteInfo.DeltaX, spriteInfo.DeltaY));
                }
            }

            spriteInfo = dataSource.GetSpriteInfo(Data.Resource.SerfShadow, 0u);
            shadowSpriteInfo = new Rect(spriteInfo.OffsetX, spriteInfo.OffsetY, spriteInfo.Width, spriteInfo.Height);
        }

        protected override void Create(ISpriteFactory spriteFactory, DataSource dataSource)
        {
            sprite = spriteFactory.Create(0, 0, 0, 0, false, false);
            shadowSprite = spriteFactory.Create(0, 0, 0, 0, false, false);
            headSprite = spriteFactory.Create(0, 0, 0, 0, false, false);
        }

        public int GetHeadSprite(ref int body)
        {
            int hi = ((body >> 8) & 0xff) * 2;
            int lo = (body & 0xff) * 2;

            body = AppearanceIndex1[hi];
            int head = AppearanceIndex1[hi + 1];

            if (head < 0)
            {
                if (lo >= AppearanceIndex2.Length)
                {
                    Log.Error.Write(ErrorSystemType.Render, "Invalid serf body sprite index");
                    return -1;
                }

                body += AppearanceIndex2[lo];
            }
            else
            {
                if (lo >= AppearanceIndex2.Length - 1)
                {
                    Log.Error.Write(ErrorSystemType.Render, "Invalid serf body sprite index");
                    return -1;
                }

                body += AppearanceIndex2[lo];
                head += AppearanceIndex2[lo + 1];
            }

            return head;
        }

        static int GetBuildingBaseLine(uint mapPos, Game game, DataSource dataSource, Map map)
        {
            return GetBuildingBaseLine(game.GetBuildingAtPosition(mapPos), dataSource, map);
        }

        static int GetBuildingBaseLine(Building building, DataSource dataSource, Map map)
        {
            if (building == null)
                return -1;

            uint sprite;

            if (building.IsDone || Misc.BitTest(building.Progress, 15))
            {
                sprite = RenderBuilding.MapBuildingSprite[(int)building.BuildingType];
            }
            else
            {
                sprite = RenderBuilding.FrameIndex(building.BuildingType, dataSource is IBuildingMotion);
            }

            var info = dataSource.GetSpriteInfo(Data.Resource.MapObject, sprite);

            return map.RenderMap.CoordinateSpace.ViewCoordinates(building.Position).Y + info.OffsetY + info.Height
                + (dataSource is IBuildingMotion ? RoadCurve.FoundationY(building) : 0);
        }

        static bool InFrontOfBuilding(int x, int width, Building building, DataSource dataSource, Map map)
        {
            if (building == null)
                return false;

            uint sprite = 0;

            if (building.IsDone || building.FrameFinished)
            {
                sprite = RenderBuilding.MapBuildingSprite[(int)building.BuildingType];
            }
            else
            {
                sprite = RenderBuilding.FrameIndex(building.BuildingType, dataSource is IBuildingMotion);
            }

            var info = dataSource.GetSpriteInfo(Data.Resource.MapObject, sprite);

            int facadeWidth = dataSource is IBuildingMotion && building.Monument is { } project
                ? MonumentFacade.For(project.Cell).Width : info.Width;
            int buildingLeft = map.RenderMap.CoordinateSpace.ViewCoordinates(building.Position).X
                + (facadeWidth != info.Width ? -facadeWidth / 2 : info.OffsetX)
                + (dataSource is IBuildingMotion ? RoadCurve.FoundationX(building.BuildingType) : 0);
            int buildingRight = buildingLeft + facadeWidth;

            int serfLeft = x;
            int serfRight = x + width;

            if (serfRight <= buildingLeft || serfLeft >= buildingRight)
                return false;

            return true;
        }

        void SetBaseLineOffset(int baseLineOffset)
        {
            sprite.BaseLineOffset = System.Math.Max(sprite.BaseLineOffset, baseLineOffset);

            if (headSprite != null)
            {
                int bodyBaseLine = sprite.Y + sprite.Height;
                int headBaseLine = headSprite.Y + headSprite.Height;

                headSprite.BaseLineOffset = sprite.BaseLineOffset + (bodyBaseLine - headBaseLine); // so we have the same baseline as the body
            }
        }

        // The legacy foreground strips are specific to the native sprites.
        // Painted roads already skirt the facade. Raising a walker when the
        // destination changes can put it above an unrelated tree on a slope.
        internal static int BuildingOverlap(Building.Type type, bool right, bool painted) =>
            painted ? 0 :
            1 + (right ? BuildingBaseLineOffsetRight : BuildingBaseLineOffsetLeft)[(int)type];

        internal static (float Light, float Person, float Cargo, OpenDeliveryPose? Handover) EntranceAppearance(
            Building.Type type, bool delivery, float distance, bool returning = false, bool monument = false)
        {
            float fade = Math.Clamp(distance * 6, 0, 1);
            float opacity = fade * fade * (3 - 2 * fade);
            // Only a painted doorway can hide a courier. A fence, furnace or
            // work counter is a handover point. Staff can still go inside.
            bool doorway = monument || type is Building.Type.Castle or Building.Type.Stock or Building.Type.Harbour or Building.Type.Fortress
                or Building.Type.Hut or Building.Type.Tower or Building.Type.TrainingArena
                or Building.Type.Residence or Building.Type.Mill or Building.Type.Baker
                or Building.Type.Forester or Building.Type.Farm or Building.Type.Brewery or Building.Type.Tavern
                or Building.Type.Merchant;
            if (delivery && !doorway)
            {
                var pose = OpenDeliveryPose.At(distance, returning);
                return (1, 1, pose.Opacity, pose);
            }
            return (.2f + .8f * Math.Clamp(distance * 3.5f, 0, 1), opacity, opacity, null);
        }

        // Painted torsos have four rows below the anchor plus the two
        // baseline units shared by all walkers. Align tree roots to these.
        internal const int PaintedFootDepth = 4 + 2;

        // A food wait lasts 256 simulation ticks. Start and finish at the
        // door. Hold at each end for a short appeal before turning back.
        internal static (float X, bool Left, int Cycle, int Phase) MinerPicket(int counter)
        {
            int tick = (255 - counter) & 255;
            int local = (tick + 48) & 127;
            bool left = ((tick + 48) & 128) != 0;
            float distance = Math.Min(96, local) * (14f / 96);
            float x = left ? 6 - distance : -8 + distance;
            return local < 96 ? (x, left, 1, (local / 6) & 7) :
                (x, left, 0, (local - 96) / 4);
        }

        // The painted log and its stump sort at the foot line. A worker drawn further
        // forward would stand in the crown of the next tree, which on a slope is
        // only a few units lower.
        internal static int LoggingBaseLine(bool painted) => painted ? 3 : 12;

        // Draw order on a painted bridge, measured from the ground line below it:
        // boats 0, deck and far rail 10, people 17 give or take a passing lane of 7,
        // near rail 24, flag and goods of the near bank 25. A tree one row further down starts at 26, so the whole span
        // stays behind it. bridges.js uses the same two numbers for the wood.
        internal const int BridgeDeckDepth = 10, BridgeRailDepth = 24, BridgeWalkerDepth = 17;

        // A level span is one quad at its lower bank. Across the rows the wood
        // follows the ground in strips, and so do the people on it.
        internal static int BridgeRaise(int dy, float t, int lift) => lift + BridgeWalkerDepth - PaintedFootDepth +
            (Math.Abs(dy) > 16 ? 0 : (int)MathF.Round(Math.Max(0, dy) - dy * t));

        internal static float BridgeRise(float t)
        {
            float s = MathF.Sin(MathF.PI * Math.Clamp(t, 0, 1));
            return 11 * s * (.62f + .38f * s);
        }

        // Deck centres relative to the four painted building anchors.
        // The fortress has two separate bastions at different depths.
        internal static (int X, int Y) BowGallery(Building.Type type, int slot = 0) => type switch
        {
            Building.Type.Hut => (-2, -20),
            Building.Type.Tower => (0, -55),
            Building.Type.Fortress => slot == 0 ? (-29, -53) : (15, -47),
            _ => slot switch { 0 => (-17, -43), 1 => (21, -41), 2 => (-9, -77), _ => (33, -75) }
        };

        internal static (int X, int Y) BowGallery(Building post, int slot = 0) =>
            (post.Monument is { } project ? MonumentFacade.Bastion(project.Cell, slot) : null) ?? BowGallery(post.BuildingType, slot);

        internal static float WalkDepth(float visualY, float lift) => visualY + lift;

        void SetBaseLineOffset(Building building, int relativeOffset, Map map)
        {
            if (building == null || relativeOffset == 0)
                return;

            uint sprite = 0;

            if (building.IsDone || building.FrameFinished)
            {
                sprite = RenderBuilding.MapBuildingSprite[(int)building.BuildingType];
            }
            else
            {
                sprite = RenderBuilding.FrameIndex(building.BuildingType, dataSource is IBuildingMotion);
            }

            var info = dataSource.GetSpriteInfo(Data.Resource.MapObject, sprite);
            int buildingBaseLine = map.RenderMap.CoordinateSpace.ViewCoordinates(building.Position).Y + info.OffsetY + info.Height
                + (dataSource is IBuildingMotion ? RoadCurve.FoundationY(building) : 0);

            int serfBaseLine = this.sprite.Y + this.sprite.Height;

            if (serfBaseLine <= buildingBaseLine && serfBaseLine > buildingBaseLine - relativeOffset)
                SetBaseLine(buildingBaseLine + 1);
        }

        void SetBaseLine(int baseLine)
        {
            SetBaseLineOffset(System.Math.Max(0, 1 + baseLine - (sprite.Y + sprite.Height)));
        }

        // Above the field, but one unit behind the first thing in front of the feet.
        internal static int FarmerDepth(int own, int raised, int limit) =>
            raised < limit ? raised : Math.Max(own, limit - 1);

        void DrawFarmerInFrontOfFields(DataSource dataSource, Map map, uint position, float lift)
        {
            int own = sprite.Y + sprite.Height + sprite.BaseLineOffset, raised = own, limit = int.MaxValue;
            RaiseAboveField(position);
            foreach (var direction in DirectionCycleCW.CreateDefault())
                RaiseAboveField(map.Move(position, direction));
            if (raised == own) return;

            // The crops are flat. A tree, rock, flag or house between them that
            // stands further forward than the farmer still covers the farmer.
            if (dataSource is IBuildingMotion)
            {
                StayBehind(position);
                foreach (var direction in DirectionCycleCW.CreateDefault())
                    StayBehind(map.Move(position, direction));
            }
            raised = FarmerDepth(own, raised, limit);
            if (raised > own) SetBaseLine(raised - 1);

            void StayBehind(uint tile)
            {
                var thing = map.GetObject(tile);
                var ground = map.RenderMap.CoordinateSpace.ViewCoordinates(tile);
                if (thing is >= Map.Object.Tree0 and <= Map.Object.Pine7 or >= Map.Object.WaterTree0 and <= Map.Object.WaterTree3)
                    Cover(13, 13, ground.Y + PaintedFootDepth);
                else if (thing is >= Map.Object.LargeRock and <= Map.Object.Stone7)
                    Cover(16, 16, ground.Y + 4);
                else if (thing == Map.Object.Flag)
                    Cover(2, 14, ground.Y + RenderFlag.PoleDepth);
                else if (map.HasBuilding(tile))
                    Cover(24, 24, GetBuildingBaseLine(tile, serf.Game, dataSource, map));

                void Cover(int left, int right, int depth)
                {
                    // The slope of a step is added to the farmer's depth afterwards.
                    depth -= (int)MathF.Ceiling(lift);
                    if (depth > own && sprite.X < ground.X + right && ground.X - left < sprite.X + sprite.Width)
                        limit = Math.Min(limit, depth);
                }
            }

            void RaiseAboveField(uint tile)
            {
                var crop = map.GetObject(tile);
                if (crop is not (>= Map.Object.Seeds0 and <= Map.Object.FieldExpired or >= Map.Object.Field0 and <= Map.Object.Field5))
                    return;

                var info = dataSource.GetSpriteInfo(Data.Resource.MapObject, (uint)crop - 8);
                var origin = map.RenderMap.CoordinateSpace.ViewCoordinates(tile);
                var (dx, dy) = RenderMapObject.CropOffset(tile);
                int x = origin.X + info.OffsetX + dx;
                int y = origin.Y + info.OffsetY + dy;

                if (Overlaps(sprite) || (headSprite?.Visible == true && Overlaps(headSprite)))
                    raised = Math.Max(raised, y + info.Height + 1);

                bool Overlaps(ISprite part) => part.X < x + info.Width && x < part.X + part.Width &&
                    part.Y < y + info.Height && y < part.Y + part.Height;
            }
        }

        bool outOfSight;

        // Far outside the picture: hide everything and forget the running action,
        // so that coming back is the same as being drawn for the first time.
        internal void Rest()
        {
            if (outOfSight) return;
            outOfSight = true;
            Visible = false;
            if (fightingFlash != null)
                fightingFlash.Visible = false;
            playingSfx = false;
            previousSoundAnimation = previousHammerAnimation = lastWorkAnimation = lastWorkCounter = lastCombatPhase = -1;
            previousSoundCounter = previousSoundFrame = 0;
        }

        public void Update(Game game, DataSource dataSource, int tick, Map map, MapPos position)
        {
            outOfSight = false;
            if (skiffHull != null)
                skiffHull.Visible = false;
            if (ferryGear != null)
                ferryGear.Visible = false;
            if (pickupCargo != null)
                pickupCargo.Visible = false;
            if (secondCargo != null)
                secondCargo.Visible = false;
            bool sparring = serf.TryGetArenaSparringPose(out int sparringAnimation, out int sparringTick, out int sparringX);
            // Siege construction and repairs draw the worker at the job, not
            // at the delivery flag. Another carrier can occupy that flag.
            if (serf.BuildingBridge && game.SiegeWorker(serf) ||
                dataSource is IWorkerMotionSource && serf.SerfState == Serf.State.MakingWeapon &&
                game.GetBuildingAtPosition(position)?.BuildingType == Building.Type.Bowyer ||
                serf.IsInsideTavern || serf.OffRoadPassenger && !serf.WaitingForFerry || serf.IsTrainingInside || (serf.IsInsideTrainingArena && !sparring))
            {
                Visible = false;
                if (fightingFlash != null)
                    fightingFlash.Visible = false;

                return;
            }

            var textureAtlas = TextureAtlasManager.Instance.GetOrCreate(Layer.Serfs);
            var renderPosition = map.RenderMap.CoordinateSpace.ViewCoordinates(position);
            int x = 0;
            int y = 0;
            int body = -1;
            int head = -1;
            WorkMotion? work = null;
            bool behindCounter = false;
            BuilderPose? builder = null;
            OutdoorWorkPose? outdoor = null;
            bool mirrorRest = false;
            int restFacing = -1;
            bool visited = false;
            // The baseline decides render order. The serfs should be in front of buildings and objects
            // in most cases even if their baseline is lower. So we add a small offset to the serf baseline.
            int baseLineOffset = 2;

            bool mirrorCombat = false;
            DuelFrame? duelling = null;
            float doorwayLight = 1, doorwayOpacity = 1, cargoOpacity = 1;
            OpenDeliveryPose? handover = null;
            System.Numerics.Vector2 subpixel = default, strideFraction = default;
            System.Numerics.Vector2 walkVector = default, facing = default;
            float bend = 0, stepLift = 0, strideLift = 0;
            bool unloadingBoat = dataSource is IWorkerMotionSource && serf.SerfType == Serf.Type.Sailor &&
                serf.SerfState == Serf.State.Delivering && serf.WalkingDirection is >= 0 and < 6;
            var berth = unloadingBoat ? SkiffPose.Landing((Direction)serf.WalkingDirection) : default;
            int duelFlagOffset = dataSource is ICombatMotionSource && serf.IsKnight ? DuelPose.FlagOffset(serf) : 0;
            bool fieldDuel = !sparring && dataSource is ICombatMotionSource && (serf.IsKnight || serf.SerfType == Serf.Type.Dead)
                && serf.SerfState is >= Serf.State.KnightEngageDefendingFree and <= Serf.State.KnightAttackingFreeWait
                    or Serf.State.KnightAttackingDefeatFree;
            int liftPhase = FlagPickupPose.LiftSteps;
            uint separateGear = 0;
            System.Numerics.Vector2 loadAdjustment = default, secondAdjustment = default;
            bool pair = serf.CarriesPair && dataSource is IWorkerMotionSource;
            bool keepSecond = serf.SecondLoad != 0 && serf.SerfState == Serf.State.Delivering &&
                serf.SecondDestination != game.GetFlagAtPosition(position)?.Index;
            float pairLift = 1;
            bool raisingLog = dataSource is IWorkerMotionSource && OutdoorWorkPose.LiftingLog(serf);
            var approach = serf.FlagPickupDirection;
            if (serf.SerfState == Serf.State.TribockGuard)
            {
                // No place of his own on the map. See SiegeEscorts below.
                x = renderPosition.X;
                y = renderPosition.Y;
            }
            else if (serf.WaitingForFerry)
            {
                var flag = game.GetFlagAtPosition(position);
                // All departures at the same flag share one shore, even for different boats.
                var waiting = new PassingGround(game, position, default).PassengerFeet(flag?.PassengerPlace(serf) ?? 0);
                x = renderPosition.X + waiting.X;
                y = renderPosition.Y + waiting.Y;
                // WaitForFerry already sets a stationary pose facing the crossing.
                // Resolve the usual profession, tools and rank for that pose.
                body = GetActiveSerfBody();
            }
            else if (approach != Direction.None)
            {
                int rise = (int)map.GetHeight(map.Move(position, approach)) - (int)map.GetHeight(position);
                var curve = sprite is IWorkerPart ? RoadCurve.Between(game, position, approach) : default;
                var pickupPose = FlagPickupPose.At(approach, rise, serf.FlagPickupSlot, serf.Counter, curve);
                int dx = (int)MathF.Round(pickupPose.Feet.X), dy = (int)MathF.Round(pickupPose.Feet.Y);
                x = renderPosition.X + dx;
                y = renderPosition.Y + dy;
                subpixel = pickupPose.Feet - new System.Numerics.Vector2(dx, dy);
                walkVector = pickupPose.Facing;
                int delivery = serf.GetDelivery();
                body = pickupPose.Frame + TransporterType[delivery];
                // Before contact only RenderFlag draws the good in its actual slot.
                // Afterwards the hand or shoulder owns the same good, even on a bend.
                int phase = FlagPickupPose.LiftPhase(serf.Counter);
                if (delivery > 0 && phase >= 0 && phase < FlagPickupPose.LiftSteps && dataSource is IWorkerMotionSource)
                {
                    bool longLoad = FlagPickupPose.OnShoulder((Resource.Type)(delivery - 1));
                    loadAdjustment = pickupPose.TransferOffset(serf.FlagPickupSlot, longLoad, phase);
                    if (pair)
                    {
                        pairLift = phase / (float)FlagPickupPose.LiftSteps;
                        // Keep the leftmost item in the left hand so their paths never cross.
                        var first = RenderFlag.ResourceOffset(serf.FlagPickupSlot);
                        var other = serf.SecondPickupSlot < 0 ? first : RenderFlag.ResourceOffset(serf.SecondPickupSlot);
                        var origin = loadAdjustment + new System.Numerics.Vector2(Math.Sign(pickupPose.Facing.X) * 6, 3) *
                            ((1 - pairLift) * IWorkerPart.Scale);
                        var difference = (other - first) * (1 - pairLift);
                        loadAdjustment = origin + (difference.X < 0 ? difference : default);
                        secondAdjustment = origin + (difference.X < 0 ? default : difference);
                    }
                    else if (longLoad)
                        liftPhase = phase;
                    else
                    {
                        body = pickupPose.Frame;
                        pickupCargo ??= spriteFactory.Create(14, 12, 0, 0, false, false);
                        pickupCargo.Layer = sprite.Layer;
                        pickupCargo.Resize(14, 12);
                        bool left = pickupPose.Facing.X < 0;
                        pickupCargo.TextureAtlasOffset = textureAtlas.OffsetFor(pickupCargo.TextureAtlasOffset, FlagPickupPose.CargoIndex(delivery - 1, left));
                        pickupCargo.X = x + (left ? -6 : 6) - 7;
                        pickupCargo.Y = y - 10 - (int)MathF.Round(3f * phase / FlagPickupPose.LiftSteps);
                        pickupCargo.BaseLineOffset = y + baseLineOffset + 1 - pickupCargo.Y - pickupCargo.Height;
                        pickupCargo.Visible = true;
                    }
                }
            }
            else if (dataSource is ICombatMotionSource combat && (sparring ||
                serf.IsKnight && serf.SerfState is Serf.State.KnightAttacking or Serf.State.KnightDefending
                    or Serf.State.KnightAttackingFree or Serf.State.KnightDefendingFree))
            {
                bool defending = sparring ? sparringX > 0 :
                    serf.SerfState is Serf.State.KnightDefending or Serf.State.KnightDefendingFree;
                mirrorCombat = sparring ? defending : defending != DuelPose.AttackerRight(serf);
                var (variant, phase) = DuelPose.Exchange(game.SimulationTicks,
                    sparring ? sparringTick : serf.Counter, defending, sparring);
                // The prepare state hands over a zero counter one tick before
                // the first actual exchange is selected.
                if (!sparring && serf.Animation is < 147 or > 166) phase = 0;
                var motion = combat.GetCombatMotion(serf.Player, serf.IsFemale, variant, phase);
                playingSfx = false;
                work = motion;
                // Both participants share one tile. Center the pair and only sound the contact once.
                var action = DuelChoreography.At(variant, phase);
                duelling = action;
                float distance = DuelPose.Distance(phase,variant) * (mirrorCombat ? 1 : -1);
                int whole = (int)MathF.Round(distance);
                subpixel.X = distance - whole;
                stepLift = action.Lift * IWorkerPart.Scale;
                subpixel.Y = -stepLift;
                x = renderPosition.X + whole;
                y = renderPosition.Y;
                if (sparring && game.GetBuildingAtPosition(position) is { } court)
                {
                    // Centre the exchange on the visible sand behind the raised gate.
                    var sand = court.Monument is { } ring ? MonumentFacade.Station(ring.Cell) : null;
                    x += (sand?.X ?? 17) + RoadCurve.FoundationX(court.BuildingType);
                    y += RoadCurve.FoundationY(court) + (sand?.Y ?? -12);
                }
                if (map.HasFlag(position)) baseLineOffset += 3;
                if (variant < DuelPose.Techniques && lastCombatPhase >= 0)
                {
                    if (lastCombatPhase < 6 && phase is >= 6 and < DuelPose.Contact)
                        PlaySound(variant is 0 or 3 or 4 ? Audio.Audio.TypeSfx.SwordSweep : Audio.Audio.TypeSfx.SwordSwing);
                    if (lastCombatPhase < motion.Contact && phase >= motion.Contact && motion.Sound is { } clash)
                        PlaySound(clash);
                    if (variant is 0 or 3 && lastCombatPhase < 13 && phase >= 13)
                        PlaySound(Audio.Audio.TypeSfx.ShieldBrace);
                }
                lastCombatPhase = phase;
                if (fightingFlash != null)
                    fightingFlash.Visible = false;
            }
            else if (dataSource is ICombatMotionSource stances && serf.IsKnight &&
                DuelPose.Transition(game, serf) is DuelPose stance)
            {
                x = renderPosition.X + stance.X;
                y = renderPosition.Y;
                if (stance.WalkFrame >= 0)
                    body = GetKnightBody(stance.WalkFrame, serf.SerfType);
                else
                {
                    mirrorCombat = stance.Left;
                    int variant = stance.FinishPhase >= 0 ? 1 : 0;
                    int phase = Math.Max(0, stance.FinishPhase);
                    duelling = DuelChoreography.At(variant, phase);
                    work = stances.GetCombatMotion(serf.Player, serf.IsFemale, variant, phase);
                    if (stance.FinishPhase >= 0)
                    {
                        // Close the distance to the opponent's stationary guard.
                        float lunge = Math.Clamp(1 - Math.Abs(phase - DuelPose.Contact) / 4f, 0, 1);
                        subpixel.X = (stance.Left ? 1 : -1) * (DuelPose.Distance(phase,variant) - DuelPose.Stance - 3 * lunge);
                    }
                }
                if (map.HasFlag(position)) baseLineOffset += 3;
                lastCombatPhase = -1;
                if (fightingFlash != null)
                    fightingFlash.Visible = false;
            }
            else if (sparring)
            {
                int frames = dataSource.GetAnimationPhaseCount(sparringAnimation);
                int frame = (Serf.ArenaSparringMoveTicks - 1 - sparringTick) * frames / Serf.ArenaSparringMoveTicks;
                var animation = dataSource.GetArenaSparringAnimation(sparringAnimation, frame << 3, sparringX < 0);
                body = GetKnightBody(animation.Sprite, serf.SerfType);
                // The native poses sit left of their shared anchor. Align their midpoint with the sand court.
                x = renderPosition.X + 14 + sparringX + animation.X;
                y = renderPosition.Y + animation.Y + (dataSource is IBuildingMotion && game.GetBuildingAtPosition(position) is { } arena
                    ? RoadCurve.FoundationY(arena) - 4 : -1);
                if (fightingFlash != null)
                    fightingFlash.Visible = false;
            }
            else
            /*if (parentSerf != null)
            {
                // this is the fighting enemy
                int index = parentSerf.GetAttackingDefIndex();

                if (index != 0)
                {
                    var defendingSerf = game.GetSerf((uint)index);

                    if (defendingSerf.Animation < 0 || defendingSerf.Animation > 199 || defendingSerf.Counter < 0)
                    {
                        Log.Error.Write(ErrorSystemType.UI, $"bad animation for serf #{defendingSerf.Index} ({Serf.GetStateName(defendingSerf.SerfState)}): {defendingSerf.Animation},{defendingSerf.Counter});
                        return;
                    }

                    body = GetActiveSerfBody();

                    var animation = dataSource.GetAnimation(defendingSerf.Animation, defendingSerf.Counter);
                    x = renderPosition.X + animation.X;
                    y = renderPosition.Y + animation.Y;

                    if (parentRenderSerf.sprite.BaseLineOffset > baseLineOffset)
                        baseLineOffset = parentRenderSerf.sprite.BaseLineOffset;
                }
            }
            else*/
            {
                lastCombatPhase = -1;
                // Serfs which wait inside a building to leave it are only visible
                // when they stand in the door. Otherwise another serf is there (#97).
                // Right after entering this state the counter of the previous state
                // might still be negative. It is reset with the next update.
                bool insideBuilding = (serf.SerfState == Serf.State.ReadyToLeave || serf.SerfState == Serf.State.ReadyToLeaveInventory) &&
                    (map.GetSerfIndex(position) != serf.Index || serf.Counter < 0);

                // Annex and bridge workers keep the entrance or flag free.
                if ((map.HasSerf(position) || serf.Deck != null || serf.BuildingBowTower || serf.BuildingBridge) && !insideBuilding &&
                    serf.SerfState != Serf.State.IdleOnPath && serf.SerfState != Serf.State.WaitIdleOnPath)
                {
                    if (serf.SerfState == Serf.State.Mining &&
                        (game.GetBuildingAtPosition(position)?.MinePaused == true || serf.MiningSubstate == 0 ||
                        serf.MiningSubstate == 2 ||
                        serf.MiningSubstate == 5 ||
                        serf.MiningSubstate == 6 ||
                        serf.MiningSubstate == 7 ||
                        serf.MiningSubstate == 8))
                    {
                        sprite.Visible = false;
                        headSprite.Visible = false;
                        shadowSprite.Visible = false;

                        return;
                    }

                    if (serf.Animation < 0 || serf.Animation > 199 || serf.Counter < 0)
                    {
                        Log.Error.Write(ErrorSystemType.UI, $"bad animation for serf #{serf.Index} ({Serf.GetStateName(serf.SerfState)}): {serf.Animation},{serf.Counter}");
                        // Don't leave the serf visible at its old position.
                        Visible = false;
                        return;
                    }

                    if (dataSource is IWorkerMotionSource motions)
                    {
                        int workCounter = serf.Counter;
                        if (serf.SerfState == Serf.State.Building && serf.Animation is >= 102 and <= 109)
                            builder = BuilderPose.For(serf, out workCounter);
                        bool newAction = lastWorkAnimation != serf.Animation || workCounter > lastWorkCounter;
                        if (newAction) workCycle = (workCycle + 1) % 3;
                        // Keep the timing of strokes tied to a moving workpiece.
                        int frameTicks = serf.SerfState is Serf.State.StoneCutting or
                            Serf.State.Milling or Serf.State.Baking or Serf.State.PigFarming or
                            Serf.State.Butchering or Serf.State.BuildingBoat or Serf.State.SamplingGeoSpot ? 14 : 16;
                        int phase = 7 - (serf.Counter / frameTicks & 7);
                        int cycle = (workCycle + (int)(serf.Index % 3) + serf.Counter / (8 * frameTicks)) % 3;
                        if (serf.SerfState == Serf.State.Planting)
                        {
                            int frame = PlantingPose.Frame(serf.Animation, serf.Counter);
                            (cycle, phase) = (frame / 8, frame % 8);
                        }
                        if (serf.SerfState == Serf.State.SamplingGeoSpot && serf.Animation == 142)
                        {
                            // The discovery only lasts 64 ticks. Give it its own full arc.
                            frameTicks = DiscoveryPose.FrameTicks;
                            phase = DiscoveryPose.Phase(serf.Counter);
                            cycle = DiscoveryPose.Celebrate(map.GetObject(serf.Position)) ? 1 + cycle % 2 : 0;
                        }
                        if (serf.SerfState == Serf.State.Mining && serf.MiningSubstate == 1 && serf.Animation == 98)
                        {
                            var picket = MinerPicket(serf.Counter);
                            mirrorRest = picket.Left;
                            cycle = picket.Cycle;
                            phase = picket.Phase;
                        }
                        // The smith restarts at 576 ticks. Fit four complete swings
                        // so the first one also starts with the hammer raised.
                        if (serf.SerfState == Serf.State.MakingWeapon && serf.Animation == 143)
                        {
                            frameTicks = 18;
                            phase = 7 - (serf.Counter / frameTicks & 7);
                            cycle = (workCycle + (int)(serf.Index % 3) + serf.Counter / (8 * frameTicks)) % 3;
                        }
                        bool fishing = serf.SerfState == Serf.State.Fishing && serf.Animation is >= 131 and <= 134;
                        if (fishing)
                        {
                            phase = FishingPose.Frame(serf.Animation, serf.Counter);
                            // Both strokes meet at the same endpoints, even when the engine phase changes.
                            cycle = (int)(serf.Index % 3);
                        }
                        if (builder is { } buildingPose)
                        {
                            frameTicks = buildingPose.FrameTicks;
                            phase = buildingPose.Phase;
                            cycle = buildingPose.Cycle;
                        }
                        if (serf.SerfState is Serf.State.Logging or Serf.State.Farming)
                        {
                            outdoor = OutdoorWorkPose.At(serf.SerfState, serf.Animation, serf.AnimationDuration, serf.Counter,
                                serf.WillWater);
                            if (outdoor is { } poseAtWork)
                            {
                                frameTicks = poseAtWork.FrameTicks;
                                phase = poseAtWork.Phase;
                                cycle = poseAtWork.Cycle(serf.Index);
                            }
                        }
                        if (raisingLog)
                        {
                            body = 0x1000; // same torso as the homeward walk with timber
                            liftPhase = (OutdoorWorkPose.LogLiftTicks - 1 - serf.Counter) *
                                FlagPickupPose.LiftSteps / OutdoorWorkPose.LogLiftTicks;
                        }
                        else if (outdoor is { WalkBody: >= 0 } step)
                            body = step.WalkBody;
                        else if (builder is { WalkFrame: >= 0 } walk)
                            body = 0x500 + walk.WalkFrame;
                        else
                            work = motions.GetWorkMotion(serf, cycle, phase, outdoor);
                        if (serf.SerfState == Serf.State.Logging &&
                            OutdoorWorkPose.TreeCue(lastWorkAnimation, serf.Animation) is { } treeCue)
                            PlaySound(treeCue);
                        if (fishing && work != null)
                        {
                            if (FishingPose.CrossedCue(serf.Animation, serf.Counter, lastWorkAnimation, lastWorkCounter) is { } cue)
                                PlaySound(cue);
                        }
                        else if (serf.SerfState == Serf.State.Planting)
                        {
                            if (serf.Animation == 121 && !newAction && lastWorkCounter > PlantingPose.StrikeCounter
                                && serf.Counter <= PlantingPose.StrikeCounter)
                                PlaySound(Audio.Audio.TypeSfx.Planting);
                        }
                        else if (work is WorkMotion motion && motion.Sound is { } sound)
                        {
                            // Test the crossed interval, not equality, when fast-forward skips frames.
                            int swingTicks = 8 * frameTicks;
                            int contact = (outdoor?.SwingEnd ?? builder?.SwingEnd ?? (serf.Counter / swingTicks * swingTicks)) + (8 - motion.Contact) * frameTicks;
                            if (serf.IsKnight && serf.SerfState == Serf.State.Logging && !newAction &&
                                lastWorkCounter >= contact + frameTicks && workCounter < contact + frameTicks && workCounter >= contact)
                                PlaySound(Audio.Audio.TypeSfx.SwordSweep);
                            if (newAction ? phase == motion.Contact :
                                lastWorkCounter >= contact && workCounter < contact)
                                PlaySound(sound);
                        }
                        lastWorkAnimation = serf.Animation;
                        lastWorkCounter = workCounter;
                    }
                    if (work == null && builder == null && outdoor == null)
                        body = GetActiveSerfBody();

                    int visualCounter = AnimationCounter;
                    var animation = dataSource.GetAnimation(serf.Animation, visualCounter);
                    strideFraction = animation.Subpixel;
                    strideLift = animation.StepLift;
                    int animationX = serf.SerfType == Serf.Type.Dead
                        ? GetKnightDeathOffsetX(dataSource, serf.Animation, visualCounter) : outdoor?.X ?? animation.X;
                    x = renderPosition.X + animationX;
                    if (!sparring && serf.SerfType == Serf.Type.Dead && dataSource is ICombatMotionSource &&
                        serf.Animation is >= 169 and <= 178)
                    {
                        mirrorCombat = serf.ArrowFall is { } foot && serf.BowAssaultTarget is { } shooter
                            ? CivilianFlight.Delta(map, shooter.Position, position).X + foot.X > 0
                            : (serf.Animation < 174) != DuelPose.AttackerRight(serf);
                        var fall = DuelPose.Knockback(serf);
                        body = 0x8700 + fall.Frame;
                        int side = mirrorCombat ? 1 : -1;
                        x = renderPosition.X + side * DuelPose.Stance;
                        stepLift = fall.Lift;
                        subpixel = new(side * fall.Back, -stepLift);
                        if (serf.ArrowFall is { } hit)
                        {
                            x = renderPosition.X;
                            subpixel += hit;
                        }
                        doorwayOpacity = fall.Opacity;
                        y = renderPosition.Y;
                        if (map.HasFlag(position)) baseLineOffset += 3;
                    }
                    else y = renderPosition.Y + (outdoor?.Y ?? animation.Y);

                    if (serf.SerfState == Serf.State.Planting && work.HasValue)
                    {
                        subpixel = new(PlantingPose.FootX(serf.Animation, serf.Counter), 0);
                        baseLineOffset += 3;
                    }

                    // The waiting miner has no GetBuilding() assignment. Keep the
                    // feet on the apron outside the tunnel and clear of the flag.
                    if (serf.SerfState == Serf.State.Mining && serf.MiningSubstate == 1 && work.HasValue)
                    {
                        float offset = MinerPicket(serf.Counter).X;
                        x = renderPosition.X + (int)MathF.Round(offset);
                        subpixel.X = offset - MathF.Round(offset);
                        y = renderPosition.Y + 16;
                    }

                    // Workshop poses use the same shifted anchor as the painted facade.
                    // Keep feet and bench in the forecourt, including while idle.
                    if (dataSource is IWorkerMotionSource && (serf.SerfState == Serf.State.Building ||
                        work.HasValue && serf.SerfState != Serf.State.Digging && serf.GetBuilding() != null))
                    {
                        // The smith works at the anvil already painted in the courtyard.
                        bool smith = serf.SerfState == Serf.State.MakingWeapon;
                        bool sawing = serf.SerfState == Serf.State.Sawing;
                        bool feeding = serf.SerfState == Serf.State.PigFarming && work.HasValue;
                        if (builder is { } mason)
                        {
                            stepLift = mason.Lift;
                            subpixel = new(mason.X, mason.Y - stepLift);
                        }
                        else x += feeding ? -19 : smith ? -9 : sawing ? -7 : work.HasValue ? -5 : 0;
                        // Place the builder a step from the front rail. Keep the
                        // boots anchored here when waiting and changing stations.
                        y += serf.SerfState == Serf.State.Building ? 6 : feeding ? -7 : smith ? -1 : sawing ? 3 : 8;
                        if (game.GetBuildingAtPosition(position) is { } workplace)
                        {
                            if (serf.SerfState == Serf.State.Building && serf.BuildingBowTower)
                            {
                                // The two rear turrets rise before the front pair.
                                int bay = workplace.BuildingType == Building.Type.Castle
                                    ? workplace.BowProgress switch { < 25 => 2, < 50 => 3, < 75 => 0, _ => 1 }
                                    : workplace.BowProgress >= 50 ? 1 : 0;
                                var (gx,gy) = BowGallery(workplace, bay);
                                x = renderPosition.X + gx;
                                // Feet sit on the decking. The fascia and diagonal
                                // supports below it belong to the scaffold.
                                y = renderPosition.Y + gy - 1;
                            }
                            // A fixed foot anchor puts the end of the .62-scale ladle
                            // on the painted lip. Do not inherit native workshop sway.
                            if (serf.SerfState == Serf.State.Smelting && work.HasValue)
                            {
                                bool gold = workplace.BuildingType == Building.Type.GoldSmelter;
                                x = renderPosition.X - (gold ? 11 : 14);
                                y = renderPosition.Y - (gold ? 8 : 2);
                            }
                            if (serf.SerfState == Serf.State.Baking && work.HasValue)
                            {
                                // The brewery tap is on the copper vessel to the left of the door.
                                x = renderPosition.X + (workplace.BuildingType == Building.Type.Brewery ? -27 : 6);
                                y = renderPosition.Y + 8;
                            }
                            behindCounter = workplace.BuildingType == Building.Type.Butcher &&
                                serf.SerfState == Serf.State.Butchering && work.HasValue;
                            if (behindCounter)
                            {
                                // The sales window is left of centre. The block is
                                // fixed to the house, independent of native pose offsets.
                                x = renderPosition.X - 7;
                                y = renderPosition.Y;
                            }
                            // The painted gold ingots sit in front of the furnace.
                            // Clip the apron and boots at the bench, keeping the
                            // ladle on its own anchor and the aisle shadow-free.
                            behindCounter |= workplace.BuildingType == Building.Type.GoldSmelter &&
                                serf.SerfState == Serf.State.Smelting && work.HasValue;
                            // A landmark has its hearth and anvil elsewhere, with room
                            // for the whole figure in front of it.
                            if (work.HasValue && serf.SerfState is Serf.State.Smelting or Serf.State.MakingWeapon or Serf.State.Sawing &&
                                workplace.Monument is { } project && MonumentFacade.Station(project.Cell) is { } station)
                            {
                                x = renderPosition.X + station.X;
                                y = renderPosition.Y + station.Y;
                                behindCounter = false;
                            }
                            x += RoadCurve.FoundationX(workplace.BuildingType);
                            y += RoadCurve.FoundationY(workplace);
                        }
                    }

                    if (serf.BuildingBridge && serf.BridgeSite is { } span)
                    {
                        // Use the short map displacement also across a world seam.
                        int rows = map.DistanceY(span.Start, span.End);
                        int width = 32 * map.DistanceX(span.Start, span.End) - 16 * rows;
                        int rise = (int)map.GetHeight(span.End) - (int)map.GetHeight(span.Start);
                        // The span grows once per second. Follow the
                        // last laid boards and work across the deck on diagonals.
                        float second = game.SimulationTicks % Global.TICKS_PER_SEC / (float)Global.TICKS_PER_SEC;
                        float laid = span.Progress - (span.Working ? Bridge.Pace(game) * (1 - second) : 0);
                        float t = Math.Clamp(laid * .01f - .02f, 0, .94f);
                        float shift = builder?.X ?? 0;
                        if (rows == 0) t = Math.Clamp(t + shift / width, 0, Math.Max(0, laid * .01f));
                        float across = rows == 0 ? 0 : shift;
                        float inland = 0;
                        if (dataSource.AnimateIdleWorkers && serf.Animation == 98)
                        {
                            // Waiting for boards: pace back and forth on the laid
                            // deck, or on the bank while nothing is laid yet.
                            bool deck = t * Math.Abs(width) >= 10;
                            var pace = GetIdleWorkerPose(tick, serf.Index, deck || rows == 0 ? 10 : 6,
                                deck || rows == 0 ? -Math.Sign(width) : 0);
                            body = 0x500 + pace.Sprite;
                            if (deck) t += pace.X / (float)width;
                            else inland = pace.X;
                        }
                        float dx = width * t + across + inland;
                        float dy = (20 * rows - 4 * rise) * t - BridgeRise(t) -
                            Math.Sign(rows * width) * across * .416f - stepLift;
                        x = renderPosition.X + (int)MathF.Round(dx);
                        y = renderPosition.Y + (int)MathF.Round(dy);
                        subpixel = new(dx - MathF.Round(dx), dy - MathF.Round(dy));
                        baseLineOffset += dataSource is IBuildingMotion
                            ? BridgeRaise(20 * rows - 4 * rise, t, (int)MathF.Round(BridgeRise(t))) : 100;
                    }

                    if (dataSource.AnimateIdleWorkers && serf.SerfState == Serf.State.Building &&
                        serf.Animation is 98 or 100 && !serf.BuildingBridge)
                    {
                        var idlePose = GetIdleWorkerPose(tick, serf.Index, serf.BuildingBowTower ? 3 : 7);
                        body = 0x500 + idlePose.Sprite;
                        x += idlePose.X;
                    }

                    if (map.HasFlag(position) && (serf.SerfState == Serf.State.KnightAttacking || serf.SerfState == Serf.State.KnightAttackingFree))
                    {
                        baseLineOffset += 3; // stay in front of resources
                    }

                    // TODO: The defending serf is already drawn. What is the purpose of this?
                    // The only thing that is necessary is the fighting flash.
                    // DrawAdditionalSerf(game, tick, map, animation, renderPosition);
                    DrawFightingFlash(game, tick, map, animation, renderPosition);
                }
                /*else if(fightingEnemy != null)
                {
                    fightingEnemy.Delete();
                    fightingEnemy = null;
                }*/

                if (map.GetIdleSerf(position) && (serf.SerfState == Serf.State.IdleOnPath ||
                    sprite is IWorkerPart && serf.SerfState == Serf.State.WaitIdleOnPath))
                {
                    body = GetIdleSerfBody(map, position, out Position offset, tick);

                    x = renderPosition.X + offset.X;
                    y = renderPosition.Y + offset.Y;
                    if (dataSource.AnimateIdleWorkers && !map.IsInWater(position) && serf.SerfType != Serf.Type.Sailor)
                    {
                        var rest = CarrierRest.At(game.SimulationTicks, serf.Index);
                        if (dataSource is IWorkerMotionSource)
                        {
                            visited = true;
                            pastime.Update(game.SimulationTicks, serf.Index, position,
                                !flight.Active && serf.SerfState == Serf.State.IdleOnPath, rest, game);
                        }
                        if (dataSource is IWorkerMotionSource verge && pastime.Active)
                        {
                            if (pastime.Acting)
                            {
                                work = verge.GetPastime(serf, pastime.Kind, pastime.Phase);
                                mirrorRest = pastime.Left;
                                restFacing = pastime.Left ? 3 : 0;
                                body = -1;
                            }
                            else body = pastime.WalkFrame;
                        }
                        else if (dataSource is IWorkerMotionSource restSource && rest.Gesture >= 0)
                        {
                            work = restSource.GetCarrierRest(serf, rest.Gesture, rest.Phase);
                            mirrorRest = rest.Left;
                            restFacing = rest.Facing;
                            body = -1;
                        }
                        else
                        {
                            // On a corner, pace in place so the inside lane stays free.
                            var idlePose = GetIdleWorkerPose(rest.WalkTick, 0, IdleOnBend(map, position) || RoadCurve.OnBank(map, position) ? 0 : 3);
                            body = idlePose.Sprite;
                            x += idlePose.X;
                        }
                    }
                }
            }

            if (sprite is IWorkerPart && serf.SerfState is Serf.State.EnteringBuilding
                or Serf.State.LeavingBuilding or Serf.State.Delivering)
            {
                bool entering = serf.SerfState == Serf.State.EnteringBuilding;
                uint door = entering ? position : map.MoveUpLeft(position);
                if (game.GetBuildingAtPosition(door) is { } site)
                {
                    var threshold = RoadCurve.Entrance(site);
                    int drop = 20 + 4 * ((int)map.GetHeight(door) - (int)map.GetHeight(map.MoveDownRight(door)));
                    float t = serf.DistanceFromDoor(site);
                    walkVector = new(16 + duelFlagOffset + berth.X - threshold.X, drop + berth.Y - threshold.Y);
                    if (entering || serf.SerfState == Serf.State.Delivering && serf.WalkingWaitCounter == 0)
                        walkVector = -walkVector;
                    if (site.IsDone)
                    {
                        bool delivering = serf.SerfState == Serf.State.Delivering;
                        (doorwayLight, doorwayOpacity, cargoOpacity, handover) = EntranceAppearance(
                            site.BuildingType, delivering, t, delivering && serf.WalkingWaitCounter != 0, site.IsMonument);
                        if (!handover.HasValue) t = Math.Clamp((t - .14f) / .86f, 0, 1);
                    }
                    else if (serf.SerfState == Serf.State.Delivering)
                    {
                        handover = OpenDeliveryPose.At(t, serf.WalkingWaitCounter != 0);
                        cargoOpacity = handover.Value.Opacity;
                    }
                    if (handover is { } unloading)
                        t = unloading.Approach(walkVector.Length(), !site.IsDone);
                    float doorX = threshold.X + t * (16 + duelFlagOffset + berth.X - threshold.X);
                    float doorY = threshold.Y + t * (drop + berth.Y - threshold.Y);
                    CastleTandem.Pass(serf, site, t, entering, ref doorX, ref doorY);
                    if (site.IsDone && site.Monument is { } project)
                    {
                        // On a staircase the earth road ends before the sill.
                        // Traverse both sections at the same projected speed.
                        var facade = MonumentFacade.For(project.Cell);
                        float rise = facade.Rise;
                        if (rise > 0)
                        {
                            float walk = Math.Max(1f, walkVector.Length());
                            float remaining = t * (walk + rise) - rise;
                            float along = Math.Max(0, remaining) / walk;
                            doorX = threshold.X + along * (16 + duelFlagOffset + berth.X - threshold.X);
                            doorY = threshold.Y + along * (drop + berth.Y - threshold.Y) + Math.Min(0, remaining);
                        }
                    }
                    x = renderPosition.X - (entering ? 0 : 16) + (int)MathF.Round(doorX);
                    y = renderPosition.Y - (entering ? 0 : drop) + (int)MathF.Round(doorY);
                    subpixel = new(doorX - MathF.Round(doorX), doorY - MathF.Round(doorY));
                    baseLineOffset = Math.Max(baseLineOffset, renderPosition.Y - (entering ? 0 : drop)
                        + RoadCurve.FoundationY(site) + 8 - y);
                }
            }
            if (sprite is IWorkerPart && serf.SerfState is Serf.State.Digging or Serf.State.StoneCutting)
            {
                var step = WorkApproach.At(game, serf, ref workStation);
                int ox = (int)MathF.Round(step.Feet.X), oy = (int)MathF.Round(step.Feet.Y);
                x = renderPosition.X + ox;
                y = renderPosition.Y + oy;
                subpixel = step.Feet - new System.Numerics.Vector2(ox, oy);
                walkVector = step.Heading;
            }
            else workStation = default;
            if (fieldDuel && serf.SerfState == Serf.State.KnightPrepareDefendingFree)
            {
                // Start at the actual neighbouring tile. Shorten only the end
                // of the approach, so the defender never crosses the attacker.
                x += DuelPose.DefenderStep(serf.DuelAttackerRight, serf.Counter, serf.AnimationDuration);
            }
            bool duelWalk = fieldDuel && serf.SerfState is Serf.State.KnightEngageAttackingFree or Serf.State.KnightPrepareDefendingFree;
            if (fieldDuel && !duelWalk)
                x += RoadCurve.AtTile(game, position);
            if (!serf.WaitingForFerry && approach == Direction.None && sprite is IWorkerPart && (duelWalk || serf.SerfState is Serf.State.Walking or Serf.State.Transporting
                or Serf.State.IdleOnPath or Serf.State.WaitIdleOnPath or Serf.State.FreeWalking
                or Serf.State.KnightFreeWalking or Serf.State.StoneCutterFreeWalking))
            {
                // The engine stores the destination immediately on departure.
                // Walk the same curve backwards from that tile, preserving the
                // slope-dependent foot cadence and the local idle gestures.
                System.Numerics.Vector2 offset;
                if (serf.SerfType == Serf.Type.Sailor && serf.SerfState == Serf.State.Transporting &&
                    serf.Animation is >= 0 and < 81)
                {
                    // Replace the walking sample (including its foot lift)
                    // for the entire boat, passenger and both loads.
                    var heading = (Direction)(serf.Animation / 9 % 6);
                    x = renderPosition.X;
                    y = renderPosition.Y;
                    (offset, walkVector) = SkiffPose.Sail(game, position, heading,
                        (serf.Counter + 1f) / serf.AnimationDuration);
                    facing = new(walkVector.X, walkVector.Y / .72f);
                }
                else if (serf.Animation is >= 0 and < 81 &&
                    serf.SerfState is not (Serf.State.IdleOnPath or Serf.State.WaitIdleOnPath))
                {
                    var direction = (Direction)(serf.Animation / 9 % 6);
                    var curve = RoadCurve.Between(game, position, direction.Reverse());
                    float remaining = (serf.Counter + 1f) / serf.AnimationDuration;
                    offset = curve.Offset(remaining);
                    walkVector = curve.WalkTangent(direction, remaining, serf.Animation % 9 - 4);
                    if (serf.SerfState is Serf.State.Walking or Serf.State.Transporting)
                        facing = curve.FacingAhead(game, position, direction, remaining, serf.Animation % 9 - 4,
                            walkVector, serf.SerfState == Serf.State.Transporting && serf.GetDelivery() == 0);
                    var bypass = TreeBypass.For(game, serf, direction);
                    if (curve != default || bypass != default)
                    {
                        var before = curve.WalkTangent(direction, remaining + .3f, serf.Animation % 9 - 4);
                        var after = curve.WalkTangent(direction, remaining - .3f, serf.Animation % 9 - 4);
                        if (bypass != default)
                        {
                            var delta = default(RoadCurve).WalkTangent(direction, 0, serf.Animation % 9 - 4);
                            var arc = bypass.At(remaining, delta);
                            offset += arc.Offset;
                            walkVector += arc.Tangent;
                            before += bypass.At(remaining + .3f, delta).Tangent;
                            after += bypass.At(remaining - .3f, delta).Tangent;
                        }
                        bend = before.X * after.Y - before.Y * after.X;
                    }
                    offset += ShorePath.Offset(game, serf, direction, remaining);
                    subpixel = strideFraction;
                    stepLift = strideLift;
                }
                // StartTransporting changes state one update before the first
                // stride. Keep the same verge anchor for that last idle pose.
                else if (serf.SerfState == Serf.State.Transporting && serf.Animation is >= 110 and <= 115
                    && serf.Counter == 0 && serf.SerfType != Serf.Type.Sailor)
                {
                    x = renderPosition.X;
                    y = renderPosition.Y;
                    offset = IdleFootOffset(map, position) + new System.Numerics.Vector2(RoadCurve.AtTile(game, position), 0)
                        + RoadCurve.Corner(game, position);
                }
                else if (TreeBypass.For(game, serf, Direction.None).Arrival is var waiting && waiting != default)
                    offset = waiting;
                else if (serf.SerfType == Serf.Type.Sailor &&
                    serf.SerfState is Serf.State.Transporting or Serf.State.IdleOnPath or Serf.State.WaitIdleOnPath)
                {
                    bool idle = serf.SerfState != Serf.State.Transporting;
                    var edge = idle ? serf.IdleBoatHeading.Reverse() : (Direction)((serf.WalkingDirection + 6) % 6);
                    if (map.HasFlag(position)) offset = SkiffPose.Landing(edge);
                    else if (idle && map.IsWaterCrossing(position)) offset = default;
                    else
                    {
                        var waterway = RoadCurve.Waterway(game, position, edge);
                        offset = waterway.StartInset;
                        if (offset != default)
                        {
                            // A boat resting on the bend keeps the local tangent
                            // even after the last rowing animation has finished.
                            var tangent = waterway.WalkTangent(edge.Reverse(), 0, 0);
                            var last = default(RoadCurve).WalkTangent((Direction)(sailingHeading / 8), 0, 0);
                            if (System.Numerics.Vector2.Dot(last, tangent) < 0) tangent = -tangent;
                            facing = new(tangent.X, tangent.Y / .72f);
                        }
                    }
                }
                else offset = new System.Numerics.Vector2(RoadCurve.AtTile(game, position), 0) + RoadCurve.Corner(game, position)
                    + ShorePath.Offset(game, serf, Direction.None, 0);
                if (serf.StoneRun is { } delivery && serf.SerfState == Serf.State.FreeWalking)
                {
                    bool walking = serf.Animation is >= 0 and < 81;
                    var previous = walking ? map.Move(position, ((Direction)(serf.Animation / 9 % 6)).Reverse()) : position;
                    bool atCart = position == delivery.Target;
                    if (atCart || previous == delivery.Target)
                    {
                        var other = atCart ? walking ? previous : delivery.Origin : position;
                        if (stoneLandingSide == 0 || atCart && walking)
                        {
                            int dx = 2 * map.DistanceX(delivery.Target, other) - map.DistanceY(delivery.Target, other);
                            stoneLandingSide = dx < 0 ? -1 : 1;
                        }
                        float left = walking ? Math.Clamp((serf.Counter + 1f) / serf.AnimationDuration, 0, 1) : 0;
                        float t = atCart ? 1 - left : left;
                        var rail = new System.Numerics.Vector2(15 * stoneLandingSide, 4);
                        offset += rail * t;
                        if (walking)
                        {
                            walkVector += atCart ? rail : -rail;
                            facing = walkVector;
                        }
                        else facing = new(-stoneLandingSide, -.25f);
                    }
                    else stoneLandingSide = 0;
                }
                int ox = (int)MathF.Round(offset.X), oy = (int)MathF.Round(offset.Y);
                subpixel += offset - new System.Numerics.Vector2(ox, oy);
                x += ox;
                y += oy;
            }
            if (map.BridgeEdges.Count != 0 && !serf.OffRoadPassenger &&
                (serf.SerfState == Serf.State.Walking ||
                 serf.SerfState == Serf.State.Transporting && serf.SerfType != Serf.Type.Sailor))
            {
                bool moving = serf.Animation is >= 0 and < 81;
                var dir = moving ? (Direction)(serf.Animation / 9 % 6) : Direction.None;
                var bridge = serf.Deck ?? (moving ? game.BridgeAt(position, dir.Reverse()) : null);
                if (bridge is { Finished: true })
                {
                    float step = bridge.Step(map, position);
                    if (moving) step -= (dir == bridge.Direction ? 1 : -1) *
                        Math.Clamp((serf.Counter + 1f) / serf.AnimationDuration, 0, 1);
                    float t = step / bridge.Length;
                    float lift = BridgeRise(t);
                    int dy = (int)MathF.Round(lift);
                    y -= dy;
                    subpixel.Y += dy - lift;
                    baseLineOffset += dataSource is IBuildingMotion ? BridgeRaise(20 * map.DistanceY(bridge.Start, bridge.End) -
                        4 * ((int)map.GetHeight(bridge.End) - (int)map.GetHeight(bridge.Start)), t, dy) : 100;
                }
            }
            bool resting = serf.SerfState is Serf.State.IdleOnPath or Serf.State.WaitIdleOnPath;
            if (serf.Escape is { } run && position == run.Tile && serf.Animation == run.Animation &&
                serf.SerfState is Serf.State.Lost or Serf.State.FreeWalking or Serf.State.StoneCutterFreeWalking &&
                unchecked(game.SimulationTicks - run.Tick) < serf.AnimationDuration)
            {
                flight.Run(run, game.SimulationTicks);
                x = renderPosition.X;
                y = renderPosition.Y;
                stepLift = flight.Lift;
                subpixel = flight.Offset;
                subpixel.Y -= stepLift;
                walkVector = facing = flight.Facing;
                bend = 0;
                work = null;
                body = flight.Frame;
            }
            else if (dataSource is ICombatMotionSource scene && !serf.IsKnight && !serf.WaitingForFerry &&
                serf.SerfType is not (Serf.Type.Sailor or Serf.Type.Dead) && approach == Direction.None &&
                (resting || serf.SerfState is Serf.State.Walking or Serf.State.Transporting or
                    Serf.State.FreeWalking or Serf.State.StoneCutterFreeWalking))
            {
                if (flight.Active || scene.Duels.Count != 0)
                {
                    var feet = new System.Numerics.Vector2(x - renderPosition.X, y - renderPosition.Y + stepLift) + subpixel;
                    var post = resting ? IdleFootOffset(map, position) + RoadCurve.Corner(game, position)
                        + new System.Numerics.Vector2(RoadCurve.AtTile(game, position), 0) : feet;
                    flight.Update(game, position, serf.Index, post, walkVector, scene.Duels, game.SimulationTicks,
                        resting ? feet + pastime.Displacement - post : default);
                    if (flight.Active)
                    {
                        x = renderPosition.X;
                        y = renderPosition.Y;
                        subpixel = post + flight.Offset;
                        stepLift = flight.Lift;
                        subpixel.Y -= stepLift;
                        walkVector = facing = flight.Facing;
                        bend = 0;
                        restFacing = -1;
                        mirrorRest = false;
                        work = null;
                        body = (resting || body < 0 ? 0 : body & ~255) + flight.Frame;
                    }
                }
            }
            else flight = default;
            if (!visited && pastime.Tracking)
                pastime.Update(game.SimulationTicks, serf.Index, position, false, default, game);
            if (pastime.Active)
                vergeAnchor = new System.Numerics.Vector2(x - renderPosition.X, y - renderPosition.Y) + subpixel;
            if (!flight.Active && (pastime.Active || pastime.ShowProp))
                subpixel += pastime.Displacement;
            if (pastimeProp != null) pastimeProp.Visible = false;
            if (!flight.Active && pastime.ShowProp && dataSource is IWorkerMotionSource decoration)
            {
                var prop = decoration.GetPastimeProp(pastime);
                if (prop.Alpha > 0)
                {
                    if (pastimeProp == null)
                    {
                        pastimeProp = spriteFactory.Create(16, 16, 0, 0, false, false);
                        pastimeProp.Layer = sprite.Layer;
                    }
                    // A dropped flower stays on its original tile, even if the
                    // engine already registered the worker on the next one.
                    var origin = map.RenderMap.CoordinateSpace.ViewCoordinates(pastime.Tile);
                    pastimeProp.X = origin.X - 8;
                    pastimeProp.Y = origin.Y - 8;
                    pastimeProp.BaseLineOffset = pastime.PocketProp ? 8 : -1;
                    if (pastimeProp is IHorizontallyMirroredSprite propSprite)
                        propSprite.Mirrored = pastime.PocketProp && pastime.Left;
                    pastimeProp.TextureAtlasOffset = textureAtlas.OffsetFor(pastimeProp.TextureAtlasOffset, prop.Sprite);
                    ((IWorkerPart)pastimeProp).SetFootAnchor(origin.X, origin.Y, 0, -1, vergeAnchor + prop.Centre);
                    ((ISceneEffect)pastimeProp).Opacity = prop.Alpha;
                    pastimeProp.Visible = true;
                }
            }
            bool intercept = false;
            if (serf.SerfState == Serf.State.KnightFreeWalking && dataSource is ICombatMotionSource field &&
                field.ArcherStrikes.TryGetValue(serf, out var latest) &&
                latest.Active(game.SimulationTicks) is { } strike)
            {
                intercept = true;
                int age = strike.Age(game.SimulationTicks);
                var march = new System.Numerics.Vector2(x-renderPosition.X,y-renderPosition.Y) + subpixel;
                var step = strike.Step(map, position, march, age);
                x = renderPosition.X + (int)MathF.Round(step.Feet.X);
                y = renderPosition.Y + (int)MathF.Round(step.Feet.Y);
                subpixel = step.Feet - new System.Numerics.Vector2(x-renderPosition.X,y-renderPosition.Y);
                walkVector = facing = step.Heading;
                stepLift = bend = 0;
                if (age - strike.Impact is >= -ArcherStrike.Windup and < ArcherStrike.FollowThrough)
                {
                    int beat = strike.Beat(age);
                    var swing = field.GetCombatMotion(serf.Player, serf.IsFemale, ArcherStrike.Technique, beat);
                    // This pose supplies its own legs, sword and shield on the
                    // head layer. Never overwrite them with walking gear.
                    body = -1;
                    work = swing;
                    duelling = DuelChoreography.At(ArcherStrike.Technique, beat);
                    mirrorCombat = strike.Left;
                    if (strike.LastSound < swing.Contact && beat >= swing.Contact && swing.Sound is { } hit)
                        PlaySound(hit);
                    else if (strike.LastSound < 6 && beat is >= 6 and < DuelPose.Contact)
                        PlaySound(Audio.Audio.TypeSfx.SwordSweep);
                    strike.LastSound = beat;
                }
                else body = GetKnightBody(age / 5 & 7, serf.SerfType);
            }
            bool escorting = false;
            if (serf.IsKnight && dataSource is ICombatMotionSource siege)
            {
                var onMap = new System.Numerics.Vector2(x - renderPosition.X, y - renderPosition.Y + stepLift) + subpixel;
                if (siege.Escorts.Follow(game, serf, onMap, facing == default ? walkVector : facing,
                    (sprite as IWorkerPart)?.LaneShift ?? default) is { } stand)
                {
                    if (stand.AtWinch)
                    {
                        // Painted together with the machine, hands on the crank.
                        Visible = false;
                        return;
                    }
                    escorting = true;
                    x = renderPosition.X + (int)MathF.Round(stand.Feet.X);
                    y = renderPosition.Y + (int)MathF.Round(stand.Feet.Y);
                    subpixel = stand.Feet - new System.Numerics.Vector2(x - renderPosition.X, y - renderPosition.Y);
                    walkVector = facing = stand.Heading;
                    stepLift = bend = 0;
                    work = null;
                    duelling = null;
                    mirrorCombat = false;
                    body = GetKnightBody(Math.Max(0, stand.Step), serf.SerfType);
                }
            }
            // The web siege painter dresses the knight and moves both arms
            // around the same hilt or log. Keep a single body as ground anchor.
            bool timber = serf.IsKnight && dataSource is ICombatMotionSource &&
                (serf.SerfState == Serf.State.Logging || serf.CarryingSiegeLog);
            if (timber && serf.SerfState == Serf.State.Logging)
            {
                work = null;
                body = GetKnightBody(0, serf.SerfType);
            }
            head = (body == -1) ? -1 : GetHeadSprite(ref body);
            // Preserve the last idle orientation when a delivery interrupts a gesture.
            if (restFacing >= 0)
            {
                body = restFacing * 8;
                head = restFacing;
            }
            if (serf.Boat != 0)
            {
                // From the bow down the plank to the beach and back.
                var from = new System.Numerics.Vector2(x - renderPosition.X, y - renderPosition.Y + stepLift) + subpixel;
                if (serf.OnPlank(ref from, out float high, out var plank))
                {
                    int px = (int)MathF.Round(from.X), py = (int)MathF.Round(from.Y);
                    x = renderPosition.X + px;
                    y = renderPosition.Y + py;
                    subpixel = from - new System.Numerics.Vector2(px, py);
                    stepLift = high;
                    walkVector = facing = plank;
                    bend = 0;
                }
            }
            uint turnOffset = 0;
            if (dataSource is IWorkerMotionSource turns)
            {
                if (unloadingBoat)
                    mooredHeading = ((Direction)serf.WalkingDirection).Reverse();
                else if (mooredHeading != Direction.None)
                {
                    if (serf.SerfType == Serf.Type.Sailor && body is >= 96 and < 144)
                        turn.Reboard(mooredHeading, tick, turns.TurnFrame);
                    mooredHeading = Direction.None;
                }
                turnOffset = turn.Apply(ref body, ref head, tick, facing == default ? walkVector : facing,
                    turns.HasTurnArt, turns.TurnFrame);
            }
            // At a stop the legacy head can look independently of its body. The
            // forester's cape needs to stay on the painted shoulders even then.
            if (dataSource is IWorkerMotionSource && serf.SerfType == Serf.Type.Forester && body >= 0 && work == null)
                head = 48 + (body < 48 ? body / 8 : 4);
            if (restFacing >= 0)
            {
                if (turnOffset == 0 && body == restFacing * 8)
                    head = body = -1;
                else
                {
                    work = null;
                    mirrorRest = false;
                }
            }
            if (handover is { Walk: 0 } && body is >= 0 and < 96)
            {
                // Keep the boots planted while the heading turns independently.
                body = body / 8 * 8;
                stepLift = 0;
            }
            bool sailor = dataSource is IWorkerMotionSource && serf.SerfType == Serf.Type.Sailor && work == null;
            bool rowing = sailor && body is >= 96 and < 144;
            bool portage = sailor && !unloadingBoat && body is >= 48 and < 96 && head is >= 6 and < 12;
            if (rowing || portage)
                head = -1; // The foreground rail and paddle use this layer instead of a hand load.
            if (dataSource is IWorkerMotionSource && body is >= 48 and < 96 && head >= 0)
            {
                // Use the direction already selected by WorkerTurn, even halfway through a reversal.
                int direction = body / 8 - 6;
                int good = raisingLog ? (int)Resource.Type.Lumber : serf.GetDelivery() - 1;
                if (FlagPickupPose.OnShoulder((Resource.Type)good))
                {
                    if (handover is { } transfer)
                        liftPhase = (int)MathF.Round(transfer.Lift * FlagPickupPose.LiftSteps);
                    else if (!raisingLog && approach == Direction.None)
                    {
                        if (serf.SerfState == Serf.State.Transporting)
                            liftPhase = FlagPickupPose.RoadLiftPhase(serf);
                        else if (serf.SerfState == Serf.State.Delivering ||
                            serf.SerfState == Serf.State.LeavingBuilding && serf.LeavingBuildingNextState == Serf.State.DropResourceOut)
                            liftPhase = Math.Clamp(serf.Counter / 4, 0, FlagPickupPose.LiftSteps);
                    }
                    if (liftPhase < FlagPickupPose.LiftSteps)
                    {
                        uint view = (uint)(direction + (turnOffset == 0 ? 0 : 6));
                        separateGear = (head / 6) switch
                        {
                            10 when raisingLog => FlagPickupPose.LoggerGear,
                            53 => FlagPickupPose.SawGear + view,
                            64 => FlagPickupPose.SmelterGear + view,
                            _ => 0u
                        };
                        head = direction; // preserve the hat, draw the moving load and arm together
                        pickupCargo ??= spriteFactory.Create(0, 0, 0, 0, false, false);
                        pickupCargo.Layer = sprite.Layer;
                        int loadWidth = raisingLog ? FlagPickupPose.LoggerWidth : FlagPickupPose.LoadWidth;
                        pickupCargo.Resize(loadWidth, FlagPickupPose.LoadHeight);
                        pickupCargo.TextureAtlasOffset = textureAtlas.OffsetFor(pickupCargo.TextureAtlasOffset, raisingLog
                            ? FlagPickupPose.LoggerLift + (uint)liftPhase
                            : turnOffset + FlagPickupPose.LiftIndex(good, direction, liftPhase));
                        pickupCargo.X = x - loadWidth / 2;
                        pickupCargo.Y = y - 19;
                        pickupCargo.BaseLineOffset = y + baseLineOffset + 1 - pickupCargo.Y - pickupCargo.Height;
                        pickupCargo.Visible = true;
                    }
                }
            }
            // Separate the load from the hand before lowering it. Once set down,
            // long goods switch to the arm-free ground artwork at the same centre.
            if (!pair && handover is { Lift: < 1 } dropPose && body is >= 48 and < 96 &&
                serf.GetDelivery() is > 0 and var deliveryId && deliveryId != (int)Resource.Type.Boat + 1)
            {
                int good = deliveryId - 1;
                int view = body / 8 - 6 + (turnOffset == 0 ? 0 : 6);
                bool beam = FlagPickupPose.OnShoulder((Resource.Type)good);
                if (!beam || dropPose.Lift == 0)
                {
                    bool left = FlagPickupPose.Left(view);
                    int width = beam ? FlagPickupPose.GroundWidth : 14;
                    int height = beam ? FlagPickupPose.GroundHeight : 12;
                    float side = left ? -1 : 1;
                    float placedX = beam ? (view == 10 ? 0 : view >= 6 ? 2 : 3.2f) : 7;
                    var grip = new System.Numerics.Vector2(FlagPickupPose.HandX(view), -7);
                    var placed = new System.Numerics.Vector2(side * placedX, beam ? -4 : -3);
                    loadAdjustment = System.Numerics.Vector2.Lerp(placed, grip, dropPose.Lift) * IWorkerPart.Scale;
                    pickupCargo ??= spriteFactory.Create(width, height, 0, 0, false, false);
                    pickupCargo.Layer = sprite.Layer;
                    pickupCargo.Resize(width, height);
                    pickupCargo.TextureAtlasOffset = textureAtlas.OffsetFor(pickupCargo.TextureAtlasOffset,
                        FlagPickupPose.CargoIndex(good, left));
                    pickupCargo.X = x - width / 2;
                    pickupCargo.Y = y - height / 2;
                    pickupCargo.BaseLineOffset = y + baseLineOffset + 1 - pickupCargo.Y - height;
                    pickupCargo.Visible = true;
                    head = -1;
                }
            }
            // A shield carried away from the camera belongs behind the tunic.
            bool rearShield = dataSource is IWorkerMotionSource && head / 6 is 48 or 77 or 89 &&
                (head % 6 >= 4 || head % 6 == 3 && turnOffset != 0);
            int handView = head % 6 + (turnOffset == 0 ? 0 : 6);
            int rearGood = head >= 0 && work == null && FlagPickupPose.IsRear(handView) &&
                dataSource is IWorkerMotionSource source ? source.RearCargo(head) : -1;
            bool handLoad = body is >= 48 and < 144 && head >= 0 && work == null;
            bool beer = handLoad && serf.GetDelivery() == 1 + (int)Resource.Type.Beer;
            int freight = serf.BowReinforcement ? 0 : serf.GetDelivery() - 1 - (int)Resource.Type.Bow;
            bool carryingBowGoods = body is >= 48 and < 144 && head >= 0 && work == null && freight is 0 or 1;
            if (carryingBowGoods && rearGood >= 0) rearGood = (int)Resource.Type.Bow + freight;
            if (beer && rearGood >= 0) rearGood = (int)Resource.Type.Beer;
            if (pair && handLoad)
            {
                rearGood = -1;
                if (handover is { } stop) pairLift = stop.Lift;
                else if (approach == Direction.None && serf.SerfState == Serf.State.Transporting)
                    pairLift = FlagPickupPose.RoadLiftPhase(serf) / (float)FlagPickupPose.LiftSteps;
                else if (approach == Direction.None && serf.SerfState == Serf.State.Delivering)
                    pairLift = Math.Clamp(serf.Counter / (4f * FlagPickupPose.LiftSteps), 0, 1);
                System.Numerics.Vector2 DrawItem(ref ISprite item, bool left, float lift)
                {
                    var grip = FlagPickupPose.PairHand(handView, left);
                    var rest = approach == Direction.None
                        ? new System.Numerics.Vector2(left ? -5 : 5, -3) : new System.Numerics.Vector2(0, -7);
                    var offset = left ? loadAdjustment : secondAdjustment;
                    item ??= spriteFactory.Create(14, 12, 0, 0, false, false);
                    item.Layer = sprite.Layer;
                    item.Resize(14, 12);
                    item.TextureAtlasOffset = textureAtlas.OffsetFor(item.TextureAtlasOffset,
                        FlagPickupPose.CargoIndex((int)serf.SecondGood, left));
                    item.X = x - 7;
                    item.Y = y - 6;
                    item.Visible = true;
                    return offset + System.Numerics.Vector2.Lerp(rest, grip, lift) * IWorkerPart.Scale;
                }
                loadAdjustment = DrawItem(ref pickupCargo, true, pairLift);
                secondAdjustment = DrawItem(ref secondCargo, false, keepSecond ? 1 : pairLift);
            }
            if (beer && dataSource is not IWorkerMotionSource)
            {
                // Native heads include the old goods in their painting.
                head = (serf.SerfType == Serf.Type.Baker ? 186 : 0) + head % 6;
                pickupCargo ??= spriteFactory.Create(9, 10, 0, 0, false, false);
                pickupCargo.Layer = sprite.Layer;
                pickupCargo.TextureAtlasOffset = textureAtlas.OffsetFor(pickupCargo.TextureAtlasOffset, CustomSprites.BeerHand);
                pickupCargo.X = x + (serf.CarriesPair ? -6 : FlagPickupPose.HandX(handView)) - 4;
                if (serf.CarriesPair)
                {
                    secondCargo ??= spriteFactory.Create(9, 10, 0, 0, false, false);
                    secondCargo.Layer = sprite.Layer;
                    secondCargo.Resize(9, 10);
                    secondCargo.TextureAtlasOffset = pickupCargo.TextureAtlasOffset;
                    secondCargo.X = x + 2;
                    secondCargo.Y = y - 12;
                    secondCargo.BaseLineOffset = baseLineOffset + 4;
                    secondCargo.Visible = true;
                }
                pickupCargo.Y = y - 12;
                pickupCargo.BaseLineOffset = baseLineOffset + 4;
                pickupCargo.Visible = true;
            }
            if (rearGood >= 0)
            {
                // The load passes behind the coat. The sleeve, hand and any
                // profession or carrier gear stay on the foreground layer.
                pickupCargo ??= spriteFactory.Create(0, 0, 0, 0, false, false);
                pickupCargo.Layer = sprite.Layer;
                pickupCargo.Resize(14, 12);
                pickupCargo.TextureAtlasOffset = textureAtlas.OffsetFor(pickupCargo.TextureAtlasOffset, 
                    FlagPickupPose.CargoIndex(rearGood, FlagPickupPose.Left(handView)));
                pickupCargo.X = x - 7 + FlagPickupPose.HandX(handView);
                pickupCargo.Y = y - 13;
                pickupCargo.Visible = true;
            }
            else if (rearShield)
            {
                pickupCargo ??= spriteFactory.Create(0, 0, 0, 0, false, false);
                pickupCargo.Layer = sprite.Layer;
                pickupCargo.Resize(28, 20);
                if (head / 6 == 89)
                {
                    separateGear = FlagPickupPose.SmithGear + (uint)(head % 6 + (turnOffset == 0 ? 0 : 6));
                    head = 288 + head % 6; // bare shield behind the smith
                }
                pickupCargo.TextureAtlasOffset = textureAtlas.OffsetFor(pickupCargo.TextureAtlasOffset, turnOffset + (uint)head);
                pickupCargo.X = x - 14;
                pickupCargo.Y = y - 19;
                pickupCargo.Visible = true;
                head %= 6;
            }
            if (dataSource is IWorkerMotionSource && serf.SerfState == Serf.State.Farming &&
                serf.Animation == 135 && body is >= 0 and < 48)
                separateGear = FlagPickupPose.FarmerGear + (uint)(body / 8 + (turnOffset == 0 ? 0 : 6));
            bool advancedCarrier = serf.IsAdvancedCarrier;
            uint artworkOffset = dataSource.GetWorkerArtworkOffset(serf.IsFemale) + turnOffset;
            bool mirrorQuarry = serf.SerfState == Serf.State.StoneCutting && serf.Animation == 123
                && work.HasValue && WorkApproach.RockFoot(serf.QuarryExit).X < 0;
            if (sprite is IHorizontallyMirroredSprite mirroredBody)
                mirroredBody.Mirrored = mirrorQuarry || mirrorRest || builder?.FaceLeft == true || mirrorCombat || sparring && body >= 0 && dataSource.MirrorArenaSprite((uint)body, false, sparringX > 0);
            if (headSprite is IHorizontallyMirroredSprite mirroredHead)
                mirroredHead.Mirrored = mirrorQuarry || mirrorRest || builder?.FaceLeft == true || mirrorCombat || sparring && head >= 0 && dataSource.MirrorArenaSprite((uint)head, true, sparringX > 0);

            if (work is WorkMotion pose)
            {
                void DrawPart(ISprite part, uint atlasIndex)
                {
                    part.X = x + pose.OffsetX;
                    part.Y = y + pose.OffsetY;
                    part.Resize(pose.Width, pose.Height);
                    part.TextureAtlasOffset = textureAtlas.OffsetFor(part.TextureAtlasOffset, atlasIndex);
                    part.BaseLineOffset = baseLineOffset;
                    part.Visible = true;
                }
                DrawPart(sprite, pose.Body);
                DrawPart(headSprite, pose.Tool);
                if (duelling is { } frame)
                {
                    sprite.X += mirrorCombat ? -frame.Lean : frame.Lean;
                    sprite.Y += frame.Crouch;
                    sprite.BaseLineOffset -= frame.Crouch;
                    headSprite.Resize(DuelChoreography.Width, DuelChoreography.Height);
                    headSprite.X = x - DuelChoreography.Width / 2;
                    headSprite.Y = y - DuelChoreography.Sole;
                    headSprite.BaseLineOffset = baseLineOffset + pose.OffsetY + pose.Height
                        + DuelChoreography.Sole - DuelChoreography.Height;
                }
                shadowSprite.Visible = true;
            }
            else if (body >= 0)
            {
                uint torsoSpriteIndexWithoutColor = TorsoOffset + (uint)body;
                uint torsoSpriteIndex = TorsoIndex(serf.Player, (uint)body);

                // TODO: This commented if/else was added to avoid an exception. But since DrawAdditionalSerf is no longer called, it seems to be ok now.
                //if (torsoSpriteInfos.ContainsKey(torsoSpriteIndexWithoutColor))
                {
                    var torsoSpriteInfo = torsoSpriteInfos[torsoSpriteIndexWithoutColor];

                    bool equipped = advancedCarrier && AdvancedCarrierSprites.HasTorso((uint)body);
                    sprite.X = x + torsoSpriteInfo.Position.X;
                    sprite.Y = y + torsoSpriteInfo.Position.Y;
                    sprite.Resize(torsoSpriteInfo.Size.Width, torsoSpriteInfo.Size.Height);
                    sprite.TextureAtlasOffset = textureAtlas.OffsetFor(sprite.TextureAtlasOffset, torsoSpriteIndex + artworkOffset +
                        (equipped ? AdvancedCarrierSprites.TorsoAtlasOffset : 0u));
                    sprite.BaseLineOffset = baseLineOffset;

                    sprite.Visible = true;
                    shadowSprite.Visible = true; // TODO
                }
                /*else
                {
                    head = -1;
                    sprite.Visible = false;
                    shadowSprite.Visible = false; // TODO
                }*/
            }
            else
            {
                sprite.Visible = false;
                shadowSprite.Visible = false; // TODO
            }

            if (pair && handLoad)
            {
                headSprite.X = x - 10;
                headSprite.Y = y - 12;
                headSprite.Resize(20, 12);
                headSprite.TextureAtlasOffset = textureAtlas.OffsetFor(headSprite.TextureAtlasOffset,
                    CustomSprites.PairGrips + (uint)handView);
                headSprite.BaseLineOffset = ScreenDepth + 2 - y;
                headSprite.Visible = true;
            }
            else if (separateGear != 0)
            {
                headSprite.X = x - 8;
                headSprite.Y = y - 21;
                headSprite.Resize(16, 16);
                headSprite.TextureAtlasOffset = textureAtlas.OffsetFor(headSprite.TextureAtlasOffset, separateGear);
                headSprite.BaseLineOffset = baseLineOffset + sprite.Y + sprite.Height - headSprite.Y - headSprite.Height;
                headSprite.Visible = true;
            }
            else if (head >= 0)
            {
                uint headSpriteIndex = HeadOffset + (uint)head;
                uint torsoSpriteIndexWithoutColor = TorsoOffset + (uint)body;
                var headSpriteInfo = headSpriteInfos[headSpriteIndex];
                var torsoDelta = torsoDeltas[torsoSpriteIndexWithoutColor];

                headSprite.X = x + torsoDelta.X + headSpriteInfo.Position.X;
                headSprite.Y = y + torsoDelta.Y + headSpriteInfo.Position.Y;
                headSprite.Resize(headSpriteInfo.Size.Width, headSpriteInfo.Size.Height);
                uint image = carryingBowGoods && dataSource is IWorkerMotionSource
                    ? CustomSprites.BowHand + (uint)(handView + freight * 12 + (serf.SerfType == Serf.Type.WeaponSmith ? 24 : 0))
                    : beer && dataSource is IWorkerMotionSource
                    ? CustomSprites.BeerHand + (uint)(handView + (serf.SerfType == Serf.Type.Baker ? 12 : 0))
                    : headSpriteIndex + artworkOffset;
                headSprite.TextureAtlasOffset = textureAtlas.OffsetFor(headSprite.TextureAtlasOffset, image);

                int bodyBaseLine = sprite.Y + sprite.Height;
                int headBaseLine = headSprite.Y + headSprite.Height;

                headSprite.BaseLineOffset = baseLineOffset + (bodyBaseLine - headBaseLine); // so we have the same baseline as the body

                headSprite.Visible = true;
            }
            else if (work == null)
            {
                headSprite.Visible = false;
            }

            // adjust baseline
            if (sparring)
            {
                int arenaBaseline = GetBuildingBaseLine(position, game, dataSource, map);
                if (arenaBaseline != -1)
                    SetBaseLine(arenaBaseline + (sparringX < 0 ? 2 : 3));
            }
            else if (sprite != null)
            {
                var building = serf.GetBuilding();

                if (building != null)
                {
                    int baseLine = GetBuildingBaseLine(building, dataSource, map);

                    if (baseLine != -1)
                    {
                        // The front row of pigs sits eight units above the pen in draw order.
                        bool inPen = serf.SerfState == Serf.State.PigFarming && work.HasValue;
                        SetBaseLine(baseLine + (serf.BuildingBowTower ? 18 : inPen ? 10 : behindCounter ? 2 : 1));
                    }
                }
                else if (serf.SerfState == Serf.State.StoneCutting)
                {
                    var info = dataSource.GetSpriteInfo(Data.Resource.MapObject, 65); // biggest rock
                    uint rock = serf.ReturningFromRock ? map.Move(serf.Position, serf.QuarryExit.Reverse()) : serf.Position;
                    int rockBaseLine = map.RenderMap.CoordinateSpace.ViewCoordinates(rock).Y + info.OffsetY + info.Height;

                    SetBaseLine(rockBaseLine + 1);
                }
                else if (serf.SerfState == Serf.State.Logging)
                {
                    SetBaseLineOffset(LoggingBaseLine(dataSource is IBuildingMotion));
                }
                else if (serf.SerfState == Serf.State.Mining && serf.MiningSubstate == 1)
                {
                    int baseLine = GetBuildingBaseLine(position, game, dataSource, map);

                    if (baseLine != -1)
                    {
                        SetBaseLine(baseLine + 1);
                    }
                }
                else if (dataSource is not IBuildingMotion)
                {
                    // adjust baseline when walking around a building
                    if (map.HasBuilding(map.MoveLeft(position)) ||
                        (serf.SerfState == Serf.State.Mining && (serf.MiningSubstate == 3 || serf.MiningSubstate == 10)))
                    {
                        building = game.GetBuildingAtPosition(map.MoveLeft(position));

                        if (InFrontOfBuilding(sprite.X, sprite.Width, building, dataSource, map))
                            SetBaseLineOffset(building, BuildingOverlap(building.BuildingType, true, dataSource is IBuildingMotion), map);
                    }
                    if (map.HasBuilding(map.MoveUpLeft(position)))
                    {
                        building = game.GetBuildingAtPosition(map.MoveUpLeft(position));

                        if (InFrontOfBuilding(sprite.X, sprite.Width, building, dataSource, map))
                            SetBaseLineOffset(building, BuildingOverlap(building.BuildingType, true, dataSource is IBuildingMotion), map);
                    }
                    if (map.HasBuilding(map.MoveRight(position)))
                    {
                        building = game.GetBuildingAtPosition(map.MoveRight(position));

                        if (InFrontOfBuilding(sprite.X, sprite.Width, building, dataSource, map))
                            SetBaseLineOffset(building, BuildingOverlap(building.BuildingType, false, dataSource is IBuildingMotion), map);
                    }
                    if (map.HasBuilding(map.MoveUp(position)))
                    {
                        building = game.GetBuildingAtPosition(map.MoveUp(position));

                        if (InFrontOfBuilding(sprite.X, sprite.Width, building, dataSource, map))
                            SetBaseLineOffset(building, BuildingOverlap(building.BuildingType, false, dataSource is IBuildingMotion), map);
                    }
                }

                if (serf.SerfType == Serf.Type.Farmer)
                    DrawFarmerInFrontOfFields(dataSource, map, position, stepLift);

                if (fightingFlash != null)
                    fightingFlash.BaseLineOffset = 5 + sprite.Y + sprite.Height + sprite.BaseLineOffset - fightingFlash.Y - fightingFlash.Height;
            }

            // Use the actual approach or return slope, including after a
            // delivery reverses without changing state. Waiting and pickup
            // poses stay anchored while others walk around them.
            int travel = serf.SerfState switch
            {
                Serf.State.Walking when serf.WaitingForFerry => PassingLanes.Stationary,
                Serf.State.Walking or Serf.State.FreeWalking or Serf.State.KnightFreeWalking or Serf.State.StoneCutterFreeWalking
                    when serf.Animation is >= 81 and <= 86 => PassingLanes.Stationary,
                // A handover is a short approach and retreat, never a pass.
                // Keep its line fixed so only through traffic steers around it.
                Serf.State.Delivering when handover.HasValue => PassingLanes.Stationary,
                Serf.State.EnteringBuilding or Serf.State.Delivering or Serf.State.LeavingBuilding => serf.Animation,
                Serf.State.Walking or Serf.State.Transporting or Serf.State.FreeWalking or Serf.State.KnightFreeWalking
                    or Serf.State.StoneCutterFreeWalking or Serf.State.Digging or Serf.State.StoneCutting
                    when serf.Animation is >= 0 and < 81 => serf.Animation,
                Serf.State.Transporting or Serf.State.IdleOnPath or Serf.State.WaitIdleOnPath or Serf.State.Building
                    or Serf.State.FinishedBuilding or Serf.State.Digging or Serf.State.StoneCutting
                    or Serf.State.Logging or Serf.State.Planting or Serf.State.Farming or Serf.State.Fishing
                    or Serf.State.SamplingGeoSpot => PassingLanes.Stationary,
                _ => -1
            };
            if (flight.Active || intercept || escorting || serf.SerfState == Serf.State.Planting)
                travel = PassingLanes.Anchored;
            else if (duelFlagOffset != 0)
                travel = -1;
            else if (fieldDuel && serf.SerfState == Serf.State.KnightEngageAttackingFree && serf.Animation < 81)
                travel = serf.Animation;
            if (pair && handLoad)
            {
                pickupCargo.BaseLineOffset = secondCargo.BaseLineOffset = ScreenDepth + 1 - y - 6;
                headSprite.BaseLineOffset = ScreenDepth + 2 - y;
            }
            else if (rearShield || rearGood >= 0)
                pickupCargo.BaseLineOffset = sprite.Y + sprite.Height + sprite.BaseLineOffset - 1 - pickupCargo.Y - pickupCargo.Height;

            // At a full flag a forced exchange can put a different return load
            // in the first hand. Preserve its painting and use the free side.
            if (serf.SecondLoad != 0 && !pair && !(beer && serf.CarriesPair) && body is >= 48 and < 96 && work == null)
            {
                bool web = dataSource is IWorkerMotionSource;
                int view = body / 8 - 6 + (turnOffset == 0 ? 0 : 6);
                bool left = !FlagPickupPose.Left(view);
                bool grain = serf.SecondGood == Resource.Type.Wheat;
                int width = web ? 14 : 9, height = web ? 12 : 10;
                if (!web && grain)
                {
                    var size = dataSource.GetSpriteInfo(Data.Resource.GameObject, (uint)Resource.Type.Wheat);
                    width = size.Width;
                    height = size.Height;
                }
                secondCargo ??= spriteFactory.Create(width, height, 0, 0, false, false);
                secondCargo.Layer = sprite.Layer;
                secondCargo.Resize(width, height);
                secondCargo.TextureAtlasOffset = textureAtlas.OffsetFor(secondCargo.TextureAtlasOffset, web
                    ? FlagPickupPose.CargoIndex((int)serf.SecondGood, left) : grain ? CustomSprites.WheatHand : CustomSprites.BeerHand);
                secondCargo.X = x + (left ? -7 : 7) - width / 2;
                secondCargo.Y = y - 7 - height / 2;
                secondCargo.BaseLineOffset = ScreenDepth + 1 - secondCargo.Y - height;
                secondCargo.Visible = true;
            }

            if (unloadingBoat)
            {
                // Walking.Direction still points back along the water road on both
                // legs. Recompute from the flag even after a reload or camera pan.
                int bx = renderPosition.X + (int)berth.X, by = renderPosition.Y + (int)berth.Y;
                skiffHull ??= spriteFactory.Create(0, 0, 0, 0, false, false);
                skiffHull.Layer = sprite.Layer;
                skiffHull.Resize(SkiffPose.Width, SkiffPose.Height);
                skiffHull.TextureAtlasOffset = textureAtlas.OffsetFor(skiffHull.TextureAtlasOffset,
                    SkiffPose.Index((int)mooredHeading, SkiffPose.Moored));
                skiffHull.X = bx - SkiffPose.Width / 2;
                skiffHull.Y = by - SkiffPose.OriginY;
                skiffHull.BaseLineOffset = by - 2 - skiffHull.Y - skiffHull.Height;
                (skiffHull as IWorkerPart)?.SetFootAnchor(bx, by, 0, -1, default);
                if (skiffHull is ISceneEffect moored) moored.Light = moored.Opacity = 1;
                skiffHull.Visible = true;
            }
            else if (rowing || portage)
            {
                DrawSkiff(textureAtlas, x, y, body, turnOffset != 0, rowing);
                (skiffHull as IWorkerPart)?.SetFootAnchor(x, y, serf.Index, travel, subpixel, stepLift: stepLift);
                if (ferryGear?.Visible == true)
                    (ferryGear as IWorkerPart)?.SetFootAnchor(x, y, serf.Index, travel, subpixel, stepLift: stepLift);
                if (skiffHull is ISceneEffect hull)
                {
                    hull.Light = doorwayLight;
                    hull.Opacity = doorwayOpacity;
                }
            }
            if (sprite is ISceneEffect bodyLight && headSprite is ISceneEffect headLight)
            {
                bodyLight.Light = headLight.Light = doorwayLight;
                bodyLight.Opacity = doorwayOpacity;
                // Painted bodies include the face. Hand loads use the head layer
                // unless carried behind the coat or lowered off the shoulder.
                headLight.Opacity = pickupCargo?.Visible == true ? doorwayOpacity : cargoOpacity;
                if (secondCargo is ISceneEffect secondLight && secondCargo.Visible)
                {
                    secondLight.Light = doorwayLight;
                    secondLight.Opacity = keepSecond ? doorwayOpacity : cargoOpacity;
                }
                if (pickupCargo is ISceneEffect loadLight && pickupCargo.Visible)
                {
                    loadLight.Light = doorwayLight;
                    loadLight.Opacity = cargoOpacity;
                }
            }
            int knightView = body is >= 144 and < 192 ? (body - 144) / 8 + (turnOffset != 0 ? 6 : 0) : 0;
            if (duelling is { } fighter) knightView = DuelChoreography.Direction(fighter.View);
            if (flight.Panic > 0) knightView = body % 48 / 8 + (turnOffset != 0 ? 6 : 0);
            (sprite as IWorkerPart)?.SetFootAnchor(x, y, serf.Index, travel, subpixel, serf, knightView, work?.Lean ?? 0, behindCounter, walkVector, bend, stepLift, flight.Lean, flight.Panic, flight.RunPhase);
            (headSprite as IWorkerPart)?.SetFootAnchor(x, y, serf.Index, travel, subpixel, view: knightView, behindCounter: behindCounter, tangent: walkVector, stepLift: stepLift, runLean: flight.Lean, panic: flight.Panic, runPhase: flight.RunPhase);
            if (timber)
            {
                headSprite.Visible = false;
                if (pickupCargo != null) pickupCargo.Visible = false;
            }
            if (behindCounter || timber) shadowSprite.Visible = false;
            (shadowSprite as IWorkerPart)?.SetFootAnchor(x, y, serf.Index, travel, subpixel, stepLift: stepLift);
            if (pickupCargo?.Visible == true)
                (pickupCargo as IWorkerPart)?.SetFootAnchor(x, y, serf.Index, travel, subpixel + loadAdjustment,
                    rowing ? serf.Passenger : null, rowing ? body % 48 / 8 + (turnOffset != 0 ? 6 : 0) : 0, stepLift: stepLift - loadAdjustment.Y, runLean: flight.Lean);
            if (secondCargo?.Visible == true)
                (secondCargo as IWorkerPart)?.SetFootAnchor(x, y, serf.Index, travel, subpixel + secondAdjustment,
                    stepLift: stepLift - secondAdjustment.Y, runLean: flight.Lean);
            if (dataSource is not IWorkerMotionSource && sprite.Visible && serf.HasTavernBadge)
            {
                tavernBadge ??= spriteFactory.Create(7, 7, 0, 0, false, false);
                tavernBadge.Layer = sprite.Layer;
                tavernBadge.TextureAtlasOffset = textureAtlas.OffsetFor(tavernBadge.TextureAtlasOffset, CustomSprites.TavernBadge);
                tavernBadge.X = x - 3;
                tavernBadge.Y = Math.Min(sprite.Y, headSprite.Visible ? headSprite.Y : sprite.Y) - 8;
                tavernBadge.BaseLineOffset = ScreenDepth + 2 - tavernBadge.Y - 7;
                tavernBadge.Visible = true;
            }
            else if (tavernBadge != null) tavernBadge.Visible = false;
            DrawArenaPromotion(textureAtlas);
        }

        void DrawSkiff(ITextureAtlas atlas, int x, int y, int body, bool between, bool rowing)
        {
            int view = body % 48 / 8 + (between ? 6 : 0);
            int baseline = sprite.Y + sprite.Height + sprite.BaseLineOffset;
            void LayerAt(ISprite part, int frame, int depth)
            {
                part.Layer = sprite.Layer;
                part.Resize(SkiffPose.Width, SkiffPose.Height);
                part.TextureAtlasOffset = atlas.OffsetFor(part.TextureAtlasOffset, SkiffPose.Index(view, frame));
                part.X = x - SkiffPose.Width / 2;
                part.Y = y - SkiffPose.OriginY;
                part.BaseLineOffset = baseline + depth - part.Y - part.Height;
                part.Visible = true;
            }

            skiffHull ??= spriteFactory.Create(0, 0, 0, 0, false, false);
            bool moving = serf.SerfState is Serf.State.Transporting or Serf.State.FreeSailing or Serf.State.LostSailor &&
                serf.Animation is >= 0 and < 81;
            LayerAt(skiffHull, !rowing ? SkiffPose.CarriedHull : moving ? SkiffPose.Hull : SkiffPose.RestHull, -2);
            LayerAt(headSprite, !rowing ? SkiffPose.SupportingArm : moving ? body & 7 : 0, 2);
            if (!rowing) return;

            shadowSprite.Visible = false;
            var pose = SkiffPose.At(view);
            sprite.X += pose.SeatX;
            sprite.Y += pose.SeatY;
            sprite.BaseLineOffset -= pose.SeatY;

            if (serf.Passenger is { } rider)
            {
                // The bow berth and cargo slot are mutually exclusive. Reuse
                // the seated worker or the upper part of the armoured pose.
                uint frame = (uint)((rider.IsKnight ? 144 : 96) + view % 6 * 8);
                uint bank = dataSource.GetWorkerArtworkOffset(rider.IsFemale) + (between ? WorkerTurn.HalfStepOffset : 0u);
                pickupCargo ??= spriteFactory.Create(0, 0, 0, 0, false, false);
                pickupCargo.Layer = sprite.Layer;
                pickupCargo.Resize(rider.IsKnight ? 26 : 18, rider.IsKnight ? 17 : 14);
                pickupCargo.TextureAtlasOffset = atlas.OffsetFor(pickupCargo.TextureAtlasOffset, TorsoIndex(rider.Player, frame) + bank);
                pickupCargo.X = x + pose.HoldX - pickupCargo.Width / 2;
                pickupCargo.Y = y + pose.HoldY - pickupCargo.Height - 2;
                pickupCargo.BaseLineOffset = baseline + (pose.HoldY < 0 ? -1 : 1) - pickupCargo.Y - pickupCargo.Height;
                pickupCargo.Visible = true;
                uint gear = ((IWorkerMotionSource)dataSource).FerryGear(rider.SerfType, view);
                bool forester = rider.SerfType == Serf.Type.Forester;
                if (forester) gear = HeadOffset + 48 + (uint)(view % 6) + bank;
                if (gear != 0)
                {
                    ferryGear ??= spriteFactory.Create(0, 0, 0, 0, false, false);
                    ferryGear.Layer = sprite.Layer;
                    ferryGear.Resize(16, forester ? 13 : 16);
                    ferryGear.TextureAtlasOffset = atlas.OffsetFor(ferryGear.TextureAtlasOffset, gear);
                    ferryGear.X = x + pose.HoldX - 8;
                    ferryGear.Y = pickupCargo.Y - (forester ? 1 : 2);
                    ferryGear.BaseLineOffset = baseline + (pose.HoldY < 0 ? -1 : 1) - ferryGear.Y - ferryGear.Height;
                    ferryGear.Visible = true;
                }
                return;
            }
            int good = serf.GetDelivery() - 1;
            if (good < 0 || !Resource.Goods.IsRoadGood((Resource.Type)good)) return;
            if (serf.SecondLoad != 0)
            {
                // The first order can change at a full transfer flag.
                Stow(ref pickupCargo, good, pose.CargoSeat(true), false);
                Stow(ref secondCargo, (int)serf.SecondGood, pose.CargoSeat(false), true);
            }
            else Stow(ref pickupCargo, good, (pose.HoldX, pose.HoldY), false);

            void Stow(ref ISprite item, int type, (int X, int Y) seat, bool mirror)
            {
                bool beam = FlagPickupPose.OnShoulder((Resource.Type)type);
                item ??= spriteFactory.Create(0, 0, 0, 0, false, false);
                item.Layer = sprite.Layer;
                item.Resize(beam ? FlagPickupPose.GroundWidth : 14, beam ? SkiffPose.CargoHeight : 12);
                uint cargo = beam ? SkiffPose.Cargo(type, SkiffPose.CargoAxis(view)) : FlagPickupPose.CargoIndex(type, mirror);
                item.TextureAtlasOffset = atlas.OffsetFor(item.TextureAtlasOffset, cargo);
                item.X = x + seat.X - item.Width / 2;
                item.Y = y + seat.Y - item.Height +
                    (beam ? (SkiffPose.CargoHeight - FlagPickupPose.GroundHeight) / 2 : 0);
                item.BaseLineOffset = baseline + (seat.Y < 0 ? -1 : 1) - item.Y - item.Height;
                item.Visible = true;
            }
        }

        void DrawArenaPromotion(ITextureAtlas atlas)
        {
            int age = serf.ArenaPromotionAge;
            if (age < 0 || !sprite.Visible)
            {
                if (promotionSprite != null)
                    promotionSprite.Visible = false;
                return;
            }

            const int size = CustomSprites.ArenaPromotionSize;
            if (promotionSprite == null)
            {
                promotionSprite = spriteFactory.Create(size, size, 0, 0, false, false);
                promotionSprite.Layer = sprite.Layer;
            }

            var attachment = headSprite.Visible ? headSprite : sprite;
            uint frame = (uint)(age * CustomSprites.ArenaPromotionFrameCount / Serf.ArenaPromotionTicks);
            promotionSprite.TextureAtlasOffset = atlas.OffsetFor(promotionSprite.TextureAtlasOffset, CustomSprites.ArenaPromotionStart + frame);
            promotionSprite.X = attachment.X + (attachment.Width - size) / 2;
            promotionSprite.Y = attachment.Y - size;
            promotionSprite.BaseLineOffset = ScreenDepth + 3 - promotionSprite.Y - size;
            promotionSprite.Visible = true;
        }

        void DrawFightingFlash(Game game, int tick, Map map, Animation animation, (int X, int Y) renderPosition)
        {
            bool fightingFlashVisible = false;

            // Draw extra objects for fight
            if ((serf.SerfState == Serf.State.KnightAttacking || serf.SerfState == Serf.State.KnightAttackingFree) &&
                animation.Sprite >= 0x80 && animation.Sprite < 0xc0)
            {
                int index = serf.AttackingDefenderIndex;

                if (index != 0)
                {
                    var defendingSerf = game.GetSerf((uint)index);

                    if (serf.Animation >= 146 && serf.Animation < 156)
                    {
                        if ((serf.AttackingFieldD == 0 || serf.AttackingFieldD == 4) && serf.Counter < 32)
                        {
                            int fightAnimation;

                            if (serf.AttackingFieldD == 0)
                            {
                                fightAnimation = serf.Animation - 147;
                            }
                            else
                            {
                                fightAnimation = defendingSerf.Animation - 147;
                            }

                            var sprite = (uint)(197 + ((serf.Counter >> 3) ^ 3));

                            if (fightingFlash == null)
                            {
                                fightingFlash = spriteFactory.Create(5, 5, 0, 0, false, false);
                                fightingFlash.Layer = this.sprite.Layer;
                            }

                            var info = dataSource.GetSpriteInfo(Data.Resource.GameObject, sprite);
                            var offset = TextureAtlasManager.Instance.GetOrCreate(Layer.Serfs).GetOffset(5000u + sprite);

                            fightingFlashVisible = true;
                            fightingFlash.X = renderPosition.X + animation.X + FightingFlashOffsets[2 * fightAnimation] - 4;
                            fightingFlash.Y = renderPosition.Y + animation.Y - FightingFlashOffsets[2 * fightAnimation + 1] - 2;
                            fightingFlash.Resize(info.Width, info.Height);
                            fightingFlash.TextureAtlasOffset = offset;
                            fightingFlash.BaseLineOffset = 5 + this.sprite.Y + this.sprite.Height + this.sprite.BaseLineOffset - fightingFlash.Y - fightingFlash.Height;
                        }
                    }
                }
            }

            if (fightingFlash != null)
                fightingFlash.Visible = fightingFlashVisible;
        }

        internal static int GetKnightDeathOffsetX(DataSource dataSource, int animation, int counter)
        {
            // The original phases are played with a countdown, so their offsets accelerate
            // away from the fight. Mirror the path in space and time to reverse that cadence.
            int start = dataSource.GetAnimation(animation, Serf.KnightDeathCounter).X;
            int end = dataSource.GetAnimation(animation, 0).X;
            int reverse = dataSource.GetAnimation(animation, Serf.KnightDeathCounter - counter).X;
            return start + end - reverse;
        }

        void DrawAdditionalSerf(Game game, int tick, Map map, Animation animation, (int X, int Y) renderPosition)
        {
            if (serf.SerfState == Serf.State.KnightEngagingBuilding ||
                serf.SerfState == Serf.State.KnightPrepareAttacking ||
                serf.SerfState == Serf.State.KnightAttacking ||
                serf.SerfState == Serf.State.KnightPrepareAttackingFree ||
                serf.SerfState == Serf.State.KnightAttackingFree ||
                serf.SerfState == Serf.State.KnightAttackingVictoryFree ||
                serf.SerfState == Serf.State.KnightAttackingDefeatFree)
            {
                int index = serf.AttackingDefenderIndex;

                if (index != 0)
                {
                    var defendingSerf = game.GetSerf((uint)index);

                    if (fightingEnemy == null)
                    {
                        fightingEnemy = new RenderSerf(serf, this, defendingSerf, sprite.Layer, spriteFactory, dataSource, audio);
                    }

                    fightingEnemy.Update(game, dataSource, tick, map, defendingSerf.Position);
                }
            }
            else if (fightingEnemy != null)
            {
                fightingEnemy.Delete();
                fightingEnemy = null;
            }

            bool fightingFlashVisible = false;

            // Draw extra objects for fight
            if ((serf.SerfState == Serf.State.KnightAttacking || serf.SerfState == Serf.State.KnightAttackingFree) &&
                animation.Sprite >= 0x80 && animation.Sprite < 0xc0)
            {
                int index = serf.AttackingDefenderIndex;

                if (index != 0)
                {
                    var defendingSerf = game.GetSerf((uint)index);

                    if (serf.Animation >= 146 && serf.Animation < 156)
                    {
                        if ((serf.AttackingFieldD == 0 || serf.AttackingFieldD == 4) && serf.Counter < 32)
                        {
                            int fightAnimation;

                            if (serf.AttackingFieldD == 0)
                            {
                                fightAnimation = serf.Animation - 147;
                            }
                            else
                            {
                                fightAnimation = defendingSerf.Animation - 147;
                            }

                            var sprite = (uint)(197 + ((serf.Counter >> 3) ^ 3));

                            if (fightingFlash == null)
                            {
                                fightingFlash = spriteFactory.Create(5, 5, 0, 0, false, false);
                                fightingFlash.Layer = this.sprite.Layer;
                            }

                            var info = dataSource.GetSpriteInfo(Data.Resource.GameObject, sprite);
                            var offset = TextureAtlasManager.Instance.GetOrCreate(Layer.Serfs).GetOffset(5000u + sprite);

                            // TODO: the fighting flashs x-coordinate is too high
                            fightingFlashVisible = true;
                            fightingFlash.X = renderPosition.X + FightingFlashOffsets[2 * fightAnimation];
                            fightingFlash.Y = renderPosition.Y - FightingFlashOffsets[2 * fightAnimation + 1];
                            fightingFlash.Resize(info.Width, info.Height);
                            fightingFlash.TextureAtlasOffset = offset;
                            fightingFlash.BaseLineOffset = 1 + this.sprite.Y + this.sprite.Height - fightingFlash.Y - fightingFlash.Height;
                        }
                    }
                }
            }

            if (fightingFlash != null)
                fightingFlash.Visible = fightingFlashVisible;
        }

        static (int Sprite, int X) GetIdleWorkerPose(int tick, uint index, int distance, int side = 0)
        {
            // Always return to the tile anchor before changing direction or
            // looking around. Never borrow the neighbouring worker's slot.
            const int frameTicks = 8, walkTicks = 8 * frameTicks, turnTicks = 24, restTicks = 72;
            const int duration = 2 * walkTicks + turnTicks + restTicks;
            int time = (int)(((uint)tick + index * 29) % (3 * duration));
            int phase = time % duration;
            if (time >= 2 * duration)
                return (phase switch { < 56 => 16, < 112 => 8, < 168 => 40, _ => 0 }, 0);
            // On a deck only the finished side can be walked.
            bool left = side == 0 ? time >= duration : side < 0;
            int outFrame = left ? 24 : 0, backFrame = left ? 0 : 24;
            if (left) distance = -distance;
            if (phase < walkTicks)
                return (outFrame + phase / frameTicks, phase * distance / walkTicks);
            phase -= walkTicks;
            if (phase < turnTicks)
                return (left ? 16 : 8, distance);
            phase -= turnTicks;
            if (phase < walkTicks)
                return (backFrame + phase / frameTicks, distance - phase * distance / walkTicks);
            return (backFrame, 0);
        }

        static bool IdleOnBend(Map map, uint position)
        {
            uint paths = map.Paths(position);
            return System.Numerics.BitOperations.PopCount(paths) == 2 && (paths & (paths >> 3)) == 0;
        }

        internal static System.Numerics.Vector2 IdleFootOffset(Map map, uint position)
        {
            if (IdleOnBend(map, position) || RoadCurve.OnBank(map, position)) return default;
            int index = 2 * (int)map.Paths(position);
            return new(IdleAnimations3[index], IdleAnimations3[index + 1]);
        }

        int GetIdleSerfBody(Map map, uint position, out Position offset, int tick)
        {
            int x;
            int y;
            int body;

            if (map.IsInWater(position) || dataSource is IWorkerMotionSource && serf.SerfType == Serf.Type.Sailor)
            {
                // Sailor
                x = 0;
                y = 0;
                body = dataSource is IWorkerMotionSource ? 0x200 + sailingHeading : 0x203;
                // On the shortest channel every water tile can be a crossing.
                // Moor on the shoreward half-edge, beside the pier.
                if (serf.SerfType == Serf.Type.Sailor && map.IsWaterCrossing(position))
                {
                    var toShore = serf.IdleBoatHeading.Reverse();
                    var berth = default(RoadCurve).WalkTangent(toShore, 0, 0) - SkiffPose.Landing(toShore);
                    x = (int)berth.X;
                    y = (int)berth.Y;
                }
            }
            else
            {
                // Transporter 
                var feet = IdleFootOffset(map, position);
                x = (int)feet.X;
                y = (int)feet.Y;
                body = IdleAnimations2[((tick + IdleAnimations1[position & 0xf]) >> 3) & 0x7f];
            }

            offset = new Position(x, y);

            return body;
        }

        void PlaySound(Audio.Audio.TypeSfx type)
        {
            var game = serf.Game;
            var map = game?.Map?.RenderMap;
            if (game == null || game.IsPaused || sprite?.Visible != true || map == null)
                return;

            // Everything on the map fades towards the edge of the picture.
            var soundPosition = serf.Position;
            audio?.GetSoundPlayer()?.PlayTrack((int)type, () => map.GetBuildingSoundGain(soundPosition));
        }

        internal static Audio.Audio.TypeSfx? GetHammerCue(Serf.Type worker, int previous, int frame)
        {
            static bool IsBuilderImpact(int sprite) => sprite >= 0x80 && (sprite & 7) is 4 or 5;
            static bool IsSamplingImpact(int sprite) => sprite is 0x83 or 0x84 or 0x86;
            static bool IsDiscovery(int sprite) => sprite is 0x8c or 0x8d;

            if (worker == Serf.Type.Builder)
                return IsBuilderImpact(frame) && !IsBuilderImpact(previous) ? Audio.Audio.TypeSfx.HammerBlow : null;

            if (IsSamplingImpact(frame) && (!IsSamplingImpact(previous) || (frame == 0x83 && previous != frame)))
                return Audio.Audio.TypeSfx.GeologistSampling;

            if (IsDiscovery(frame) && (!IsDiscovery(previous) || (frame == 0x8c && previous != frame)))
                return Audio.Audio.TypeSfx.ResourceFound;

            return null;
        }

        void UpdateHammerSound(int frame)
        {
            int animation = serf.Animation;
            int counter = serf.Counter;
            int previous = -1;
            Audio.Audio.TypeSfx? cue = null;

            if (animation == previousHammerAnimation && counter <= previousHammerCounter)
            {
                previous = previousHammerFrame;
                // At higher game speeds an update can jump over a contact frame.
                for (int phase = (previousHammerCounter >> 3) - 1; phase > (counter >> 3); --phase)
                {
                    int skipped = dataSource.GetAnimation(animation, phase << 3).Sprite;
                    cue = GetHammerCue(serf.SerfType, previous, skipped) ?? cue;
                    previous = skipped;
                }
            }

            cue = GetHammerCue(serf.SerfType, previous, frame) ?? cue;
            previousHammerAnimation = animation;
            previousHammerCounter = counter;
            previousHammerFrame = frame;

            if (cue.HasValue)
                PlaySound(cue.Value);
        }

        static int GetKnightBody(int sprite, Serf.Type rank)
        {
            int level = rank - Serf.Type.Knight0;
            if (sprite < 0x80)
                return sprite + 0x7800 + 0x100 * level;

            return sprite + (sprite < 0xc0 ? 0x7cd0 : 0x7d90) + 0x200 * level;
        }

        // Keep the legacy frame timing for native sprites. The Web renderer
        // selects its own pose directly from the shared combat clock.
        int AnimationCounter
        {
            get
            {
                if (serf.SerfType != Serf.Type.Dead || serf.Animation is < 169 or > 178 ||
                    dataSource is ICombatMotionSource) return serf.Counter;
                int age = Math.Clamp(Serf.KnightDeathCounter - serf.Counter, 0, Serf.KnightDeathCounter);
                return Serf.KnightDeathCounter - (age < 110 ? age * 16 / 10 : Math.Max(11 * 16, age));
            }
        }

        int GetActiveSerfBody()
        {
            var animation = dataSource.GetAnimation(serf.Animation, AnimationCounter);
            int bodySprite = animation.Sprite;

            if (dataSource is IWorkerMotionSource && serf.SerfType == Serf.Type.Sailor &&
                serf.SerfState is Serf.State.Transporting or Serf.State.LostSailor or Serf.State.FreeSailing)
            {
                // A single rowing cycle per crossing step, including on an empty return.
                if (serf.Animation is >= 0 and < 81 && bodySprite is >= 0 and < 48)
                {
                    sailingHeading = bodySprite & ~7;
                    int duration = serf.AnimationDuration;
                    bodySprite = sailingHeading + Math.Clamp((duration - 1 - serf.Counter) * 8 / duration, 0, 7);
                }
                else bodySprite = sailingHeading;
            }

            bool enteredFrame = previousSoundAnimation != serf.Animation || previousSoundFrame != bodySprite ||
                serf.Counter > previousSoundCounter;
            previousSoundAnimation = serf.Animation;
            previousSoundCounter = serf.Counter;
            previousSoundFrame = bodySprite;

            void PlayFrameSound(Audio.Audio.TypeSfx type)
            {
                if (enteredFrame)
                    PlaySound(type);
            }

            switch (serf.SerfType)
            {
                case Serf.Type.Transporter:
                case Serf.Type.Generic:
                    if (serf.StoneRun?.Loaded == true) bodySprite += TransporterType[1 + (int)Resource.Type.Stone];
                    else if (serf.BowReinforcement)
                    {
                        bodySprite += TransporterType[1 + (int)Resource.Type.Bow];
                    }
                    else if (serf.SerfState == Serf.State.IdleOnPath)
                    {
                        return -1;
                    }
                    else if ((serf.SerfState == Serf.State.Transporting ||
                             serf.SerfState == Serf.State.Delivering) &&
                             serf.GetDelivery() != 0)
                    {
                        bodySprite += TransporterType[serf.GetDelivery()];
                    }
                    break;
                case Serf.Type.Sailor:
                    if (dataSource is IWorkerMotionSource && serf.SerfState == Serf.State.Delivering)
                    {
                        bodySprite += TransporterType[serf.GetDelivery()];
                        break;
                    }
                    if (serf.SerfState is Serf.State.Transporting or Serf.State.LostSailor or Serf.State.FreeSailing)
                    {
                        int stroke = bodySprite & 7;
                        if (bodySprite < 0x80 && stroke is 3 or 4)
                        {
                            if (!playingSfx)
                                PlayFrameSound(Audio.Audio.TypeSfx.Rowing);
                            playingSfx = true;
                        }
                        else
                        {
                            playingSfx = false;
                        }
                    }

                    if ((serf.SerfState == Serf.State.Transporting &&
                         serf.GetDelivery() == 0) ||
                        serf.SerfState == Serf.State.LostSailor ||
                        serf.SerfState == Serf.State.FreeSailing)
                    {
                        bodySprite += 0x200;
                    }
                    else if (serf.SerfState == Serf.State.Transporting)
                    {
                        bodySprite += SailorType[serf.GetDelivery()];
                    }
                    else
                    {
                        bodySprite += 0x100;
                    }
                    break;
                case Serf.Type.Digger:
                    if (bodySprite < 0x80)
                    {
                        bodySprite += 0x300;
                    }
                    else if (bodySprite == 0x83 || bodySprite == 0x84)
                    {
                        if (bodySprite == 0x83 || !playingSfx)
                        {
                            playingSfx = true;
                            PlayFrameSound(Audio.Audio.TypeSfx.Digging);
                        }

                        bodySprite += 0x380;
                    }
                    else
                    {
                        playingSfx = false;
                        bodySprite += 0x380;
                    }
                    break;
                case Serf.Type.Builder:
                    UpdateHammerSound(bodySprite);
                    bodySprite += bodySprite < 0x80 ? 0x500 : 0x580;
                    break;
                case Serf.Type.TransporterInventory:
                    if (serf.SerfState == Serf.State.BuildingCastle)
                    {
                        return -1;
                    }
                    else
                    {
                        int resource = serf.GetDelivery();

                        if (resource < 0)
                            return 0;

                        bodySprite += TransporterType[resource];
                    }
                    break;
                case Serf.Type.Lumberjack:
                    bool lumberjackWorkFrame = bodySprite >= 0x80;
                    if (!lumberjackWorkFrame)
                    {
                        if (serf.SerfState == Serf.State.FreeWalking &&
                            serf.FreeWalkingNegDistance1 == -128 &&
                            serf.FreeWalkingNegDistance2 == 1)
                        {
                            bodySprite += 0x1000;
                        }
                        else
                        {
                            bodySprite += 0xb00;
                        }
                    }
                    else if ((bodySprite == 0x86 && !playingSfx) ||
                       bodySprite == 0x85)
                    {
                        playingSfx = true;
                        PlayFrameSound(Audio.Audio.TypeSfx.AxeBlow);
                        /* TODO Dangerous reference to unknown state vars.
                           It is probably free walking. */
                        if (serf.FreeWalkingNegDistance2 == 0 &&
                            serf.Counter < 64)
                        {
                            PlayFrameSound(Audio.Audio.TypeSfx.TreeFall);
                        }
                    }
                    else if (bodySprite != 0x86)
                    {
                        playingSfx = false;
                    }

                    if (lumberjackWorkFrame)
                        bodySprite += 0xe80;
                    break;
                case Serf.Type.Sawmiller:
                    if (bodySprite < 0x80)
                    {
                        if (serf.SerfState == Serf.State.LeavingBuilding &&
                            serf.LeavingBuildingNextState == Serf.State.DropResourceOut)
                        {
                            bodySprite += 0x1700;
                        }
                        else
                        {
                            bodySprite += 0xc00;
                        }
                    }
                    else
                    {
                        // player_num += 4; ??? 
                        if (bodySprite == 0xb3 ||
                            bodySprite == 0xbb ||
                            bodySprite == 0xc3 ||
                            bodySprite == 0xcb ||
                            (!playingSfx &&
                             (bodySprite == 0xb7 ||
                              bodySprite == 0xbf ||
                              bodySprite == 0xc7 ||
                              bodySprite == 0xcf
                             )
                            )
                           )
                        {
                            playingSfx = true;
                            PlayFrameSound(Audio.Audio.TypeSfx.Sawing);
                        }
                        else if (bodySprite != 0xb7 &&
                                 bodySprite != 0xbf &&
                                 bodySprite != 0xc7 &&
                                 bodySprite != 0xcf)
                        {
                            playingSfx = false;
                        }

                        bodySprite += 0x1580;
                    }
                    break;
                case Serf.Type.Stonecutter:
                    bool stonecutterWorkFrame = bodySprite >= 0x80;
                    if (!stonecutterWorkFrame)
                    {
                        if ((serf.SerfState == Serf.State.FreeWalking &&
                             serf.FreeWalkingNegDistance1 == -128 &&
                             serf.FreeWalkingNegDistance2 == 1) ||
                            (serf.SerfState == Serf.State.StoneCutting &&
                             serf.FreeWalkingNegDistance1 == 2))
                        {
                            bodySprite += 0x1200;
                        }
                        else
                        {
                            bodySprite += 0xd00;
                        }
                    }
                    else if (bodySprite == 0x85 || (bodySprite == 0x86 && !playingSfx))
                    {
                        playingSfx = true;
                        PlayFrameSound(Audio.Audio.TypeSfx.PickBlow);
                    }
                    else if (bodySprite != 0x86)
                    {
                        playingSfx = false;
                    }

                    if (stonecutterWorkFrame)
                        bodySprite += 0x1280;
                    break;
                case Serf.Type.Forester:
                    bool foresterWorkFrame = bodySprite >= 0x80;
                    if (!foresterWorkFrame)
                    {
                        bodySprite += 0xe00;
                    }
                    else if (bodySprite == 0x86 || (bodySprite == 0x87 && !playingSfx))
                    {
                        playingSfx = true;
                        PlayFrameSound(Audio.Audio.TypeSfx.Planting);
                    }
                    else if (bodySprite != 0x87)
                    {
                        playingSfx = false;
                    }

                    if (foresterWorkFrame)
                        bodySprite += 0x1080;
                    break;
                case Serf.Type.Miner:
                    if (bodySprite < 0x80)
                    {
                        if ((serf.SerfState != Serf.State.Mining ||
                             serf.MiningResource == 0) &&
                            (serf.SerfState != Serf.State.LeavingBuilding ||
                             serf.LeavingBuildingNextState !=
                             Serf.State.DropResourceOut))
                        {
                            bodySprite += 0x1800;
                        }
                        else
                        {
                            var resource = Resource.Type.None;

                            switch (serf.SerfState)
                            {
                                case Serf.State.Mining:
                                    resource = (Resource.Type)(serf.MiningResource - 1);
                                    break;
                                case Serf.State.LeavingBuilding:
                                    resource = (Resource.Type)(serf.LeavingBuildingFieldB - 1);
                                    break;
                                default:
                                    Debug.NotReached();
                                    break;
                            }

                            switch (resource)
                            {
                                case Resource.Type.Stone: bodySprite += 0x2700; break;
                                case Resource.Type.IronOre: bodySprite += 0x2500; break;
                                case Resource.Type.Coal: bodySprite += 0x2600; break;
                                case Resource.Type.GoldOre: bodySprite += 0x2400; break;
                                default: Debug.NotReached(); break;
                            }
                        }
                    }
                    else
                    {
                        bodySprite += 0x2a80;
                    }
                    break;
                case Serf.Type.Smelter:
                    if (bodySprite < 0x80)
                    {
                        if (serf.SerfState == Serf.State.LeavingBuilding && serf.LeavingBuildingNextState == Serf.State.DropResourceOut)
                        {
                            if (serf.LeavingBuildingFieldB == 1 + (int)Resource.Type.Steel)
                            {
                                bodySprite += 0x2900;
                            }
                            else
                            {
                                bodySprite += 0x2800;
                            }
                        }
                        else
                        {
                            bodySprite += 0x1900;
                        }
                    }
                    else
                    {
                        // edi10 += 4; 
                        bodySprite += 0x2980;
                    }
                    break;
                case Serf.Type.Fisher:
                    if (bodySprite < 0x80)
                    {
                        playingSfx = false;
                        if (serf.SerfState == Serf.State.FreeWalking &&
                            serf.FreeWalkingNegDistance1 == -128 &&
                            serf.FreeWalkingNegDistance2 == 1)
                        {
                            bodySprite += 0x2f00;
                        }
                        else
                        {
                            bodySprite += 0x2c00;
                        }
                    }
                    else
                    {
                        bool reeling = bodySprite is not (0x80 or 0x87 or 0x88 or 0x8f);
                        if (reeling && !playingSfx)
                            PlayFrameSound(Audio.Audio.TypeSfx.FishingRodReel);
                        playingSfx = reeling;

                        // TODO no check for state 
                        if (serf.FreeWalkingNegDistance2 == 1)
                        {
                            bodySprite += 0x2d80;
                        }
                        else
                        {
                            bodySprite += 0x2c80;
                        }
                    }
                    break;
                case Serf.Type.PigFarmer:
                    if (bodySprite < 0x80)
                    {
                        if (serf.SerfState == Serf.State.LeavingBuilding && serf.LeavingBuildingNextState == Serf.State.DropResourceOut)
                        {
                            bodySprite += 0x3400;
                        }
                        else
                        {
                            bodySprite += 0x3200;
                        }
                    }
                    else
                    {
                        bodySprite += 0x3280;
                    }
                    break;
                case Serf.Type.Butcher:
                    if (bodySprite < 0x80)
                    {
                        if (serf.SerfState == Serf.State.LeavingBuilding && serf.LeavingBuildingNextState == Serf.State.DropResourceOut)
                        {
                            bodySprite += 0x3a00;
                        }
                        else
                        {
                            bodySprite += 0x3700;
                        }
                    }
                    else
                    {
                        // edi10 += 4; 
                        if ((bodySprite == 0xb2 || bodySprite == 0xba || bodySprite == 0xc2 || bodySprite == 0xca) && !playingSfx)
                        {
                            playingSfx = true;
                            PlayFrameSound(Audio.Audio.TypeSfx.BackswordBlow);
                        }
                        else if (bodySprite != 0xb2 && bodySprite != 0xba && bodySprite != 0xc2 && bodySprite != 0xca)
                        {
                            playingSfx = false;
                        }

                        bodySprite += 0x3780;
                    }
                    break;
                case Serf.Type.Farmer:
                    if (bodySprite < 0x80)
                    {
                        if (serf.SerfState == Serf.State.FreeWalking &&
                            serf.FreeWalkingNegDistance1 == -128 &&
                            serf.FreeWalkingNegDistance2 == 1)
                        {
                            bodySprite += 0x4000;
                        }
                        else
                        {
                            bodySprite += 0x3d00;
                        }
                    }
                    else
                    {
                        // TODO access to state without state check 
                        if (serf.FreeWalkingNegDistance1 == 0)
                        {
                            bodySprite += 0x3d80;
                        }
                        else if (bodySprite == 0x83 || (bodySprite == 0x84 && !playingSfx))
                        {
                            playingSfx = true;
                            PlayFrameSound(Audio.Audio.TypeSfx.Mowing);
                            bodySprite += 0x3e80;
                        }
                        else if (bodySprite != 0x83 && bodySprite != 0x84)
                        {
                            playingSfx = false;
                            bodySprite += 0x3e80;
                        }
                    }
                    break;
                case Serf.Type.Miller:
                    if (bodySprite < 0x80)
                    {
                        if (serf.SerfState == Serf.State.LeavingBuilding && serf.LeavingBuildingNextState == Serf.State.DropResourceOut)
                        {
                            bodySprite += 0x4500;
                        }
                        else
                        {
                            bodySprite += 0x4300;
                        }
                    }
                    else
                    {
                        // edi10 += 4; 
                        bodySprite += 0x4380;
                    }
                    break;
                case Serf.Type.Baker:
                    if (bodySprite < 0x80)
                    {
                        if (serf.SerfState == Serf.State.LeavingBuilding && serf.LeavingBuildingNextState == Serf.State.DropResourceOut)
                        {
                            bodySprite += 0x4a00;
                        }
                        else
                        {
                            bodySprite += 0x4800;
                        }
                    }
                    else
                    {
                        // edi10 += 4; 
                        bodySprite += 0x4880;
                    }
                    break;
                case Serf.Type.BoatBuilder:
                    if (bodySprite < 0x80)
                    {
                        if (serf.SerfState == Serf.State.LeavingBuilding && serf.LeavingBuildingNextState == Serf.State.DropResourceOut)
                        {
                            bodySprite += 0x5000;
                        }
                        else
                        {
                            bodySprite += 0x4e00;
                        }
                    }
                    else if (bodySprite == 0x84 || bodySprite == 0x85)
                    {
                        if (bodySprite == 0x84 || !playingSfx)
                        {
                            playingSfx = true;
                            PlayFrameSound(Audio.Audio.TypeSfx.WoodHammering);
                        }

                        bodySprite += 0x4e80;
                    }
                    else
                    {
                        playingSfx = false;
                        bodySprite += 0x4e80;
                    }
                    break;
                case Serf.Type.WeaponSmith:
                    if (bodySprite < 0x80)
                    {
                        if (serf.SerfState == Serf.State.LeavingBuilding && serf.LeavingBuildingNextState == Serf.State.DropResourceOut)
                        {
                            if (serf.LeavingBuildingFieldB == 1 + (int)Resource.Type.Sword || Resource.Goods.IsBowCargo((Resource.Type)(serf.LeavingBuildingFieldB - 1)))
                            {
                                bodySprite += 0x5500;
                            }
                            else
                            {
                                bodySprite += 0x5400;
                            }
                        }
                        else
                        {
                            bodySprite += 0x5200;
                        }
                    }
                    else
                    {
                        // edi10 += 4; 
                        if (bodySprite == 0x83 || (bodySprite == 0x84 && !playingSfx))
                        {
                            playingSfx = true;
                            PlayFrameSound(Audio.Audio.TypeSfx.MetalHammering);
                        }
                        else if (bodySprite != 0x84)
                        {
                            playingSfx = false;
                        }

                        bodySprite += 0x5280;
                    }
                    break;
                case Serf.Type.Geologist:
                    UpdateHammerSound(bodySprite);
                    bodySprite += bodySprite < 0x80 ? 0x3900 : 0x4c80;
                    break;
                case Serf.Type.Knight0:
                case Serf.Type.Knight1:
                case Serf.Type.Knight2:
                case Serf.Type.Knight3:
                case Serf.Type.Knight4:
                    {
                        if (bodySprite is >= 0x80 and < 0xc0)
                        {
                            if (serf.SerfState == Serf.State.KnightAttacking ||
                                serf.SerfState == Serf.State.KnightAttackingFree)
                            {
                                if (serf.Counter >= 24 || serf.Counter < 8)
                                {
                                    playingSfx = false;
                                }
                                else if (!playingSfx)
                                {
                                    playingSfx = true;

                                    if (serf.AttackingFieldD == 0 || serf.AttackingFieldD == 4)
                                    {
                                        PlayFrameSound(Audio.Audio.TypeSfx.Fight01);
                                    }
                                    else if (serf.AttackingFieldD == 2)
                                    {
                                        // TODO when is TypeSfxFight02 played? 
                                        PlayFrameSound(Audio.Audio.TypeSfx.Fight03);
                                    }
                                    else
                                    {
                                        PlayFrameSound(Audio.Audio.TypeSfx.Fight04);
                                    }
                                }
                            }
                        }
                        bodySprite = GetKnightBody(bodySprite, serf.SerfType);
                    }
                    break;
                case Serf.Type.Dead:
                    // The web duel already plays the winner's cheer at resolution.
                    if (dataSource is ICombatMotionSource) playingSfx = false;
                    else if ((!playingSfx && (bodySprite == 2 || bodySprite == 5)) || bodySprite == 1 || bodySprite == 4)
                    {
                        playingSfx = true;
                        PlayFrameSound(Audio.Audio.TypeSfx.SerfDying);
                    }
                    else
                    {
                        playingSfx = false;
                    }
                    bodySprite += 0x8700;
                    break;
                default:
                    Debug.NotReached();
                    break;
            }

            return bodySprite;
        }
    }
}
