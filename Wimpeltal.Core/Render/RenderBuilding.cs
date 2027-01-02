/*
 * RenderBuilding.cs - Handles building rendering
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

    internal interface IWatchDetail
    {
        Building Facade { get; set; }
        uint DrinkingGuard { get; set; }
        uint? CatHome { get; set; }
        int ReplacedRoofRows { get; set; }
    }

    internal interface ISceneEffect
    {
        (int Front, float Depth) ShadowBase { get; set; }
        System.Numerics.Vector2 Subpixel { get; set; }
        float Light { get; set; }
        float Opacity { get; set; }
        // Share left of a building that hides the build cursor, 1 otherwise.
        float Veil { get; set; }
        // Wall: height of a finished facade in map pixels, 0 for a building site.
        void SetFire(float phase, float seconds, float seed, float wall);
        void SetEntrance(float x, float y, float width, float opening, float height = 0, float arch = 0);
    }

    // The mill must not jump back to the first sail whenever its grain runs out.
    // Count only time spent turning, including across the 16-bit game clock wrap.
    internal struct MillRotation
    {
        ushort previous, rotation;
        bool turning;

        internal int At(int tick, bool active)
        {
            if (active && turning) rotation = unchecked((ushort)(rotation + tick - previous));
            previous = unchecked((ushort)tick);
            turning = active;
            return rotation;
        }
    }

    internal class RenderBuilding : RenderObject
    {
        // A bow takes 100 game seconds and a batch of arrows 50 from rule 24.
        // In the final two seconds the smith puts the tool down and stands up.
        internal static float BowLiftPhase(Building shop)
        {
            if (shop.BowProduct == 0 || !shop.Game.BowRulesV24) return -1;
            int seconds = (100 - shop.BowWorkPercent) / (shop.BowProduct == 1 ? 1 : 2);
            if (seconds > 2) return -1;
            float fraction = shop.Game.SimulationTicks % Global.TICKS_PER_SEC / (float)Global.TICKS_PER_SEC;
            return (2 - seconds + fraction) * .5f;
        }

        static readonly Random RenderRandom = new Random();
        // Sound effects are only played for visible buildings. So this must not be
        // part of the game state (which must be equal for all multiplayer participants).
        MillRotation millRotation;
        bool burningSoundRegistered;
        readonly bool millSoundRegistered;
        int lastSoundCycle = -1;
        ISprite workshop, arenaGate;
        Paddock paddock;
        PigCalls pigCalls;

        internal static readonly uint[] MapBuildingFrameSprite = new uint[]
        {
            0, 0xba, 0xba, 0xba, 0xba,
            0xb9, 0xb9, 0xb9, 0xb9,
            0xba, 0xc1, 0xba, 0xb1, 0xb8, 0xb1, 0xbb,
            0xb7, 0xb5, 0xb6, 0xb0, 0xb8, 0xb3, 0xaf, 0xb4,
            0,    0xba, CustomSprites.ArenaFrameIndex, 0xb1, 0xc1, 0xba, 0xba, 0xc1, 0xc1
        };

        internal static uint FrameIndex(Building.Type type, bool painted) => (type, painted) switch
        {
            (Building.Type.Lumberjack, true) => CustomSprites.LumberjackFrameIndex,
            (Building.Type.Forester, true) => CustomSprites.ForesterFrameIndex,
            (Building.Type.Merchant or Building.Type.Bowyer, true) => CustomSprites.MerchantFrameIndex,
            _ => MapBuildingFrameSprite[(int)type]
        };

        uint CurrentFrameIndex => FrameIndex(building.BuildingType, dataSource is IBuildingMotion);

        internal static readonly uint[] MapBuildingSprite = new uint[]
        {
            0, 0xa7, 0xa8, 0xae, 0xa9,
            0xa3, 0xa4, 0xa5, 0xa6,
            0xaa, 0xc0, 0xab, 0x9a, 0x9c, 0x9b, 0xbc,
            0xa2, 0xa0, 0xa1, 0x99, 0x9d, 0x9e, 0x98, 0x9f, 0xb2, CustomSprites.ResidenceIndex,
            CustomSprites.ArenaIndex, CustomSprites.BreweryIndex, CustomSprites.TavernIndex, CustomSprites.MerchantIndex,
            CustomSprites.BowyerIndex, 0xc0, 0xc0
        };

        static readonly int[] BuildingAnimationOffsetFromType = new int[]
        {
            0, 10, 26, 39, 49, 62, 78, 97, 97, 116,
            129, 157, 167, 198, 211, 236, 255, 277, 305, 324,
            349, 362, 381, 418, 446, 10, 381, 255, 129, 10, 10, 129, 129
        };

        static readonly int[] BuildingBurnAnimation = new int[]
        {
            // Unfinished 
            0, -8, 2,
            8, 0, 4,
            0, 8, 2, -1,

            // Fisher 
            0, -8, -10,
            0, 4, -12,
            8, -8, 4,
            8, 7, 4,
            0, -2, 8, -1,

            // Lumberjack 
            0, 3, -13,
            0, -8, -10,
            8, 9, 3,
            8, -6, 3, -1,

            // Boat builder 
            0, -1, -12,
            8, -8, 11,
            8, 7, 5, -1,

            // Stone cutter 
            0, 6, -14,
            0, -9, -11,
            8, -8, 5,
            8, 6, 5, -1,

            // Stone mine 
            8, -4, -40,
            8, -8, -15,
            8, 3, -14,
            8, -9, 4,
            8, 6, 5, -1,

            // Coal mine 
            8, -4, -40,
            8, -1, -18,
            8, -8, -15,
            8, 6, 2,
            8, 0, 8,
            8, -8, 9, -1,

            // Iron mine, gold mine 
            8, -4, -40,
            8, -2, -19,
            8, -9, -14,
            8, -8, 2,
            8, 6, 2,
            0, -4, 8, -1,

            // Forester 
            0, 8, -11,
            0, -6, -8,
            8, -8, 4,
            8, 6, 4, -1,

            // Stock 
            0, -2, -25,
            0, 6, -17,
            0, -9, -16,
            8, -21, 1,
            8, 21, 2,
            0, 15, 18,
            0, -16, 10,
            8, -8, 15,
            8, 5, 15, -1,

            // Hut 
            0, 0, -11,
            8, -8, 5,
            8, 8, 5, -1,

            // Farm 
            8, 22, -2,
            8, 7, -5,
            8, -3, -1,
            8, -23, 0,
            8, -12, 4,
            0, 25, 5,
            0, 21, 13,
            0, -17, 8,
            0, -10, 15,
            0, -2, 15, -1,

            // Butcher 
            8, -15, 3,
            8, 20, 3,
            8, 7, 3,
            8, -4, 3, -1,

            // Pig farm 
            8, 0, -2,
            8, 22, 1,
            8, 15, 5,
            8, -20, -1,
            8, -11, 3,
            0, 20, 12,
            0, -16, 7,
            0, -12, 14, -1,

            // Mill 
            0, 7, -33,
            0, 5, -20,
            8, -2, -24,
            8, -6, 1,
            8, 4, 2,
            0, -3, 6, -1,

            // Baker 
            0, -15, -16,
            0, -4, -19,
            0, 3, -16,
            8, -13, 2,
            8, -9, 7,
            8, 6, 7,
            0, 17, 1, -1,

            // Saw mill 
            0, 7, -19,
            0, -1, -14,
            0, 16, -13,
            0, 5, -8,
            8, 14, 4,
            0, 10, 9,
            0, -17, 8,
            8, -11, 10,
            8, -1, 12, -1,

            // Steel smelter 
            0, 5, -19,
            0, 16, -16,
            8, -14, 2,
            8, -10, 5,
            8, 15, 5,
            8, 2, 5, -1,

            // Tool maker 
            8, 7, -19,
            0, -11, -17,
            0, -4, -11,
            0, 12, -10,
            8, -20, 0,
            8, -15, 7,
            8, 1, 7,
            8, 15, 7, -1,

            // Weapon smith 
            8, -15, 1,
            8, -10, 3,
            8, 20, 3,
            8, 5, 3, -1,

            // Tower 
            0, -6, -30,
            0, 7, -14,
            8, -11, -3,
            0, -8, 4,
            8, 9, 5,
            8, -4, 5, -1,

            // Fortress 
            0, -3, -30,
            0, -15, -26,
            0, 21, -29,
            0, -13, -17,
            8, 4, -11,
            8, -2, -6,
            8, -22, 0,
            8, -17, 8,
            8, 20, 1,
            8, 10, 8,
            8, 4, 13,
            8, -11, 15, -1,

            // Gold smelter 
            0, -15, -20,
            0, 10, -22,
            0, -3, -25,
            0, -8, -10,
            0, 7, -10,
            0, -13, 2,
            8, -8, 5,
            8, 6, 5,
            0, 16, 6, -1,

            // Castle 
            0, 11, -46,
            0, -19, -42,
            8, 1, -27,
            8, 10, -13,
            0, -7, -24,
            8, -16, -6,
            0, -23, 4,
            8, -2, 0,
            8, 12, 12,
            8, -14, 17,
            8, -4, 19,
            0, 13, 19, -1
        };

        const uint CrossSprite = 0x90;
        const uint CornerStoneSprite = 0x91;
        const uint ShadowOffset = 1000u;
        const uint BuildProgressMaskIndex = 5000u;
        internal const int BuildMaskHeight = 112;

        ISprite guildBanner;
        Building building = null;
        IMaskedSprite frameSprite = null;
        IMaskedSprite frameShadowSprite = null;
        IMaskedSprite crossOrStoneSprite = null;
        IMaskedSprite[] burningSprites = null;
        List<ISprite> stones = new List<ISprite>(5);
        List<ISprite> planks = new List<ISprite>(5);
        readonly ISpriteFactory spriteFactory = null;
        readonly DataSource dataSource = null;
        readonly IRenderLayer materialLayer = null;
        readonly List<ISprite> additionalSprites = new List<ISprite>();

        static readonly Dictionary<uint, Position> spriteOffsets = new Dictionary<uint, Position>();
        static readonly Dictionary<uint, Position> shadowSpriteOffsets = new Dictionary<uint, Position>();
        static readonly Dictionary<uint, Position> frameSpriteOffsets = new Dictionary<uint, Position>();
        static readonly Dictionary<uint, Position> frameShadowSpriteOffsets = new Dictionary<uint, Position>();
        static Position crossOrStoneSpriteOffset = null;
        static Rect[] materialSpriteInfos = null;
        static Position[] materialTextureOffsets = null;
        static Rect[] burningSpriteInfos = null;

        Audio.Audio audio = null;

        public RenderBuilding(Building building, IRenderLayer renderLayer, IRenderLayer materialLayer, ISpriteFactory spriteFactory, DataSource dataSource, Audio.Audio audio)
            : base(renderLayer, spriteFactory, dataSource)
        {
            this.building = building;
            this.spriteFactory = spriteFactory;
            this.dataSource = dataSource;
            this.materialLayer = materialLayer;
            this.audio = audio;

            Initialize();

            if (sprite is IWatchDetail detail) detail.Facade = building;
            if (frameSprite != null)
            {
                frameSprite.Layer = renderLayer;
                frameSprite.BaseLineOffset = -4;
            }

            if (frameShadowSprite != null)
            {
                frameShadowSprite.Layer = renderLayer;
                frameShadowSprite.BaseLineOffset = -4;
            }

            if (crossOrStoneSprite != null)
            {
                crossOrStoneSprite.Layer = renderLayer;
                crossOrStoneSprite.BaseLineOffset = 0;
            }

            if (burningSprites != null)
            {
                for (int i = 0; i < burningSprites.Length; ++i)
                    burningSprites[i].Layer = renderLayer;
            }

            var textureAtlas = TextureAtlasManager.Instance.GetOrCreate(Layer.Buildings);

            sprite.TextureAtlasOffset = textureAtlas.OffsetFor(sprite.TextureAtlasOffset, MapBuildingSprite[(int)building.BuildingType]);
            (sprite as IMaskedSprite).MaskTextureAtlasOffset = GetBuildingMaskOffset(textureAtlas, sprite.Height);
            shadowSprite.TextureAtlasOffset = textureAtlas.OffsetFor(shadowSprite.TextureAtlasOffset, ShadowOffset + MapBuildingSprite[(int)building.BuildingType]);
            (shadowSprite as IMaskedSprite).MaskTextureAtlasOffset = GetBuildingMaskOffset(textureAtlas, sprite.Height);

            if (frameSprite != null)
                frameSprite.TextureAtlasOffset = textureAtlas.OffsetFor(frameSprite.TextureAtlasOffset, CurrentFrameIndex);

            if (building.IsMonument)
            {
                var facade = MonumentFacade.For(building.Monument.Cell);
                // Native embedded sprites retain their original square raster.
                int size = CampaignProject.Size(building.Monument.Cell);
                int width = dataSource is IBuildingMotion ? facade.Width : size;
                int height = dataSource is IBuildingMotion ? facade.Height : size;
                sprite.Resize(width, height);
                sprite.TextureAtlasOffset = textureAtlas.OffsetFor(sprite.TextureAtlasOffset, MonumentArt);
                if (frameSprite != null)
                {
                    frameSprite.Resize(width, height);
                    frameSprite.TextureAtlasOffset = textureAtlas.OffsetFor(frameSprite.TextureAtlasOffset, MonumentArt + CampaignProject.Count);
                }
            }

            if (frameShadowSprite != null)
                frameShadowSprite.TextureAtlasOffset = textureAtlas.OffsetFor(frameShadowSprite.TextureAtlasOffset, ShadowOffset + CurrentFrameIndex);

            if (crossOrStoneSprite != null)
            {
                var offset = textureAtlas.GetOffset(BuildProgressMaskIndex);
                offset.Y += BuildMaskHeight; // make it full visible

                crossOrStoneSprite.MaskTextureAtlasOffset = offset;
            }

            if (burningSprites != null)
            {
                var offset = textureAtlas.GetOffset(BuildProgressMaskIndex);
                offset.Y += BuildMaskHeight; // make it full visible

                for (int i = 0; i < burningSprites.Length; ++i)
                    burningSprites[i].MaskTextureAtlasOffset = offset;
            }

            InitOffsets(dataSource);

            CreateSpecialBuildingSprites();

            if (building.BuildingType == Building.Type.Mill)
                millSoundRegistered = audio?.GetSoundPlayer()?.SetMillSound(this,
                    () => building.IsDone && building.IsActive && !building.IsBurning ? SoundGain : 0f) == true;
        }

        public override bool Visible
        {
            get => sprite.Visible;
            set
            {
                base.Visible = value;
                foreach (var material in stones) material.Visible = value;
                foreach (var material in planks) material.Visible = value;
                if (!value && guildBanner != null) guildBanner.Visible = false;
                if (!value && arenaGate != null) arenaGate.Visible = false;
                if (!value && workshop != null) workshop.Visible = false;
                if (!value)
                    foreach (var detail in additionalSprites)
                        detail.Visible = false;

                if (frameSprite != null)
                    frameSprite.Visible = value;

                if (frameShadowSprite != null)
                    frameShadowSprite.Visible = value;

                if (crossOrStoneSprite != null)
                    crossOrStoneSprite.Visible = value;

                if (burningSprites != null)
                {
                    for (int i = 0; i < burningSprites.Length; ++i)
                        burningSprites[i].Visible = value;
                }
            }
        }

        // See-through as a whole: walls, scaffold, flags, guards and smoke alike.
        internal void SetVeil(float veil)
        {
            void Apply(ISprite part)
            {
                if (part is ISceneEffect effect) effect.Veil = veil;
            }
            Apply(sprite);
            Apply(frameSprite);
            Apply(crossOrStoneSprite);
            Apply(guildBanner);
            Apply(workshop);
            Apply(arenaGate);
            foreach (var part in additionalSprites) Apply(part);
            foreach (var part in stones) Apply(part);
            foreach (var part in planks) Apply(part);
        }

        uint MonumentArt => CampaignProject.ArtIndex + (uint)building.Monument.Cell;

        internal bool HitTest(int x, int y, out int depth)
        {
            depth = sprite.Y + sprite.Height + sprite.BaseLineOffset;
            if (building.IsBurning || dataSource is not IBuildingMotion art) return false;
            int type = (int)building.BuildingType;
            return Contains(sprite, building.IsMonument ? MonumentArt : MapBuildingSprite[type]) ||
                frameSprite != null && Contains(frameSprite, building.IsMonument ? MonumentArt + CampaignProject.Count : CurrentFrameIndex);

            bool Contains(ISprite part, uint image)
            {
                int dx = x - part.X, dy = y - part.Y;
                if (!part.Visible || (uint)dx >= part.Width || (uint)dy >= part.Height) return false;
                int missing = 0;
                if (!building.IsDone && part is IMaskedSprite masked)
                {
                    var atlas = TextureAtlasManager.Instance.GetOrCreate(Layer.Buildings);
                    missing = atlas.GetOffset(BuildProgressMaskIndex).Y + BuildMaskHeight - masked.MaskTextureAtlasOffset.Y;
                    if (missing >= part.Height) return false;
                }
                // In the painted view a rear wall can stand well above the near lintel.
                return art.BuildingPixel(image, dx, dy, missing);
            }
        }

        void InitOffsets(DataSource dataSource)
        {
            SpriteInfo spriteInfo;

            if (crossOrStoneSpriteOffset == null)
            {
                spriteInfo = dataSource.GetSpriteInfo(Data.Resource.MapObject, CrossSprite);
                crossOrStoneSpriteOffset = new Position(spriteInfo.OffsetX, spriteInfo.OffsetY);
            }

            uint spriteIndex = MapBuildingSprite[(int)building.BuildingType];

            if (!spriteOffsets.ContainsKey(spriteIndex))
            {
                spriteInfo = dataSource.GetSpriteInfo(Data.Resource.MapObject, spriteIndex);
                spriteOffsets.Add(spriteIndex, new Position(spriteInfo.OffsetX, spriteInfo.OffsetY));

                spriteInfo = dataSource.GetSpriteInfo(Data.Resource.MapShadow, spriteIndex);
                shadowSpriteOffsets.Add(spriteIndex, new Position(spriteInfo.OffsetX, spriteInfo.OffsetY));

                // the mill has 3 additional sprites
                if (building.BuildingType == Building.Type.Mill)
                {
                    for (uint i = 1; i <= 3; ++i)
                    {
                        spriteInfo = dataSource.GetSpriteInfo(Data.Resource.MapObject, spriteIndex + i);
                        spriteOffsets.Add(spriteIndex + i, new Position(spriteInfo.OffsetX, spriteInfo.OffsetY));

                        spriteInfo = dataSource.GetSpriteInfo(Data.Resource.MapShadow, spriteIndex + i);
                        shadowSpriteOffsets.Add(spriteIndex + i, new Position(spriteInfo.OffsetX, spriteInfo.OffsetY));
                    }
                }
            }

            if (building.BuildingType != Building.Type.Castle)
            {
                uint frameSpriteIndex = CurrentFrameIndex;

                if (!frameSpriteOffsets.ContainsKey(frameSpriteIndex))
                {
                    spriteInfo = dataSource.GetSpriteInfo(Data.Resource.MapObject, frameSpriteIndex);
                    frameSpriteOffsets.Add(frameSpriteIndex, new Position(spriteInfo.OffsetX, spriteInfo.OffsetY));

                    spriteInfo = dataSource.GetSpriteInfo(Data.Resource.MapShadow, frameSpriteIndex);
                    frameShadowSpriteOffsets.Add(frameSpriteIndex, new Position(spriteInfo.OffsetX, spriteInfo.OffsetY));
                }
            }

            if (materialSpriteInfos == null)
            {
                materialSpriteInfos = new Rect[2];

                spriteInfo = dataSource.GetSpriteInfo(Data.Resource.GameObject, (uint)Resource.Type.Stone);
                materialSpriteInfos[0] = new Rect(spriteInfo.OffsetX, spriteInfo.OffsetY, spriteInfo.Width, spriteInfo.Height);

                spriteInfo = dataSource.GetSpriteInfo(Data.Resource.GameObject, (uint)Resource.Type.Plank);
                materialSpriteInfos[1] = new Rect(spriteInfo.OffsetX, spriteInfo.OffsetY, spriteInfo.Width, spriteInfo.Height);
            }

            if (materialTextureOffsets == null)
            {
                var textureAtlas = TextureAtlasManager.Instance.GetOrCreate(Layer.Objects);
                materialTextureOffsets = new Position[2];

                materialTextureOffsets[0] = textureAtlas.GetOffset(2000u + (uint)Resource.Type.Stone);
                materialTextureOffsets[1] = textureAtlas.GetOffset(2000u + (uint)Resource.Type.Plank);
            }

            if (burningSpriteInfos == null)
            {
                burningSpriteInfos = new Rect[16];

                for (uint i = 0; i < 16; ++i)
                {
                    spriteInfo = dataSource.GetSpriteInfo(Data.Resource.GameObject, 135u + i);
                    burningSpriteInfos[i] = new Rect(spriteInfo.OffsetX, spriteInfo.OffsetY, spriteInfo.Width, spriteInfo.Height);
                }
            }
        }

        protected override void Create(ISpriteFactory spriteFactory, DataSource dataSource)
        {
            uint spriteIndex = MapBuildingSprite[(int)building.BuildingType];

            var spriteInfo = dataSource.GetSpriteInfo(Data.Resource.MapObject, spriteIndex);
            var spriteShadowInfo = dataSource.GetSpriteInfo(Data.Resource.MapShadow, spriteIndex);

            sprite = spriteFactory.Create(spriteInfo.Width, spriteInfo.Height, 0, 0, true, false);
            shadowSprite = spriteFactory.Create(spriteShadowInfo.Width, spriteShadowInfo.Height, 0, 0, true, false);

            if (!building.IsDone && building.BuildingType != Building.Type.Castle)
            {
                uint frameSpriteIndex = CurrentFrameIndex;

                var frameSpriteInfo = dataSource.GetSpriteInfo(Data.Resource.MapObject, frameSpriteIndex);
                var frameSpriteShadowInfo = dataSource.GetSpriteInfo(Data.Resource.MapShadow, frameSpriteIndex);

                frameSprite = spriteFactory.Create(frameSpriteInfo.Width, frameSpriteInfo.Height, 0, 0, true, false) as IMaskedSprite;
                frameShadowSprite = spriteFactory.Create(frameSpriteShadowInfo.Width, frameSpriteShadowInfo.Height, 0, 0, true, false) as IMaskedSprite;

                // we expect the same sprite size for cross and corner stone!
                var crossOrStoneSpriteInfo = dataSource.GetSpriteInfo(Data.Resource.MapObject, CrossSprite);

                // Note: Even the sprite doesn't have to be masked it is important to use similar sprite types in the same layer.
                crossOrStoneSprite = spriteFactory.Create(crossOrStoneSpriteInfo.Width, crossOrStoneSpriteInfo.Height, 0, 0, true, false) as IMaskedSprite;
            }

            burningSprites = new IMaskedSprite[12];

            for (int i = 0; i < 12; ++i)
                burningSprites[i] = spriteFactory.Create(0, 0, 0, 0, true, false) as IMaskedSprite;

            if (building.IsDone)
            {
                var textureAtlas = TextureAtlasManager.Instance.GetOrCreate(Layer.Buildings);

                (sprite as IMaskedSprite).MaskTextureAtlasOffset = GetBuildingMaskOffset(textureAtlas, sprite.Height);
            }
        }

        public override void Delete()
        {
            if (millSoundRegistered)
                audio?.GetSoundPlayer()?.SetMillSound(this, null);

            if (burningSoundRegistered)
            {
                audio?.GetSoundPlayer()?.SetBurningSound(this, null);
                burningSoundRegistered = false;
            }

            workshop?.Delete();
            arenaGate?.Delete();
            base.Delete();

            frameSprite?.Delete();
            frameSprite = null;

            frameShadowSprite?.Delete();
            frameShadowSprite = null;

            crossOrStoneSprite?.Delete();
            crossOrStoneSprite = null;

            if (burningSprites != null)
            {
                for (int i = 0; i < burningSprites.Length; ++i)
                    burningSprites[i]?.Delete();

                burningSprites = null;
            }

            for (int i = 0; i < stones.Count; ++i)
            {
                stones[i]?.Delete();
                stones[i] = null;
            }

            for (int i = 0; i < planks.Count; ++i)
            {
                planks[i]?.Delete();
                planks[i] = null;
            }

            foreach (var sprite in additionalSprites)
                sprite?.Delete();

            guildBanner?.Delete();
            additionalSprites?.Clear();

            building = null;
        }

        // The first material is consumed before the first progress increment.
        // Show the anchored front tie from that stroke onwards, then grow the
        // remaining scaffold in proportion to the actual construction stage.
        internal static int ScaffoldFootingRows(Building.Type type, uint progress, bool hammering)
        {
            if (progress == 0 || (progress == 1 && !hammering)) return 0;
            // The oval foundation reaches row 12 of the 49-row scaffold.
            return type == Building.Type.TrainingArena ? 37 : 11;
        }

        Position GetBuildingMaskOffset(ITextureAtlas textureAtlas, int spriteHeight, int footingRows = 0)
        {
            var offset = textureAtlas.GetOffset(BuildProgressMaskIndex);

            if (building.IsDone)
            {
                offset.Y += BuildMaskHeight;
                return offset;
            }
            else
            {
                float progress;
                var buildingProgess = building.Progress;

                if (buildingProgess <= 1 && footingRows == 0)
                {
                    return offset;
                }
                else if (building.BuildingType == Building.Type.Castle)
                {
                    // The castle has a single sprite across the entire construction cycle.
                    progress = buildingProgess / 65535.0f;
                }
                else
                {
                    progress = (buildingProgess & 0x7fffu) / 32767.0f;
                }

                int pixelOffset = BuildMaskHeight - spriteHeight;

                offset.Y += pixelOffset;
                offset.Y += footingRows + Misc.Round(progress * (spriteHeight - footingRows));

                return offset;
            }
        }

        internal static bool StartsSoundCycle(ref int lastSoundCycle, int tick, int period, bool active, int firstPhaseTicks = 8)
        {
            if (!active)
            {
                lastSoundCycle = -1;
                return false;
            }

            int wrappedTick = unchecked((ushort)tick);
            int cycle = wrappedTick / period;
            bool starts = lastSoundCycle < 0 ? wrappedTick % period < firstPhaseTicks : lastSoundCycle != cycle;
            lastSoundCycle = cycle;
            return starts;
        }

        // IsActive persists between mining cycles, including while the miner
        // walks to the inn. Neither the hoist nor its audio should run then.
        internal static bool MineRunning(Building mine, Serf miner) =>
            !mine.MinePaused && mine.HasSerf && (mine.IsActive || mine.IsPlayingSfx) && miner?.IsVisitingTavern != true &&
            !(miner?.SerfState == Serf.State.Mining && miner.MiningSubstate == 1);

        internal static uint GetResidenceSpriteIndex(Building house) =>
            house.AssignedRoadCarrier == null ? CustomSprites.ResidenceIndex : CustomSprites.ResidenceOccupiedIndex;

        // The painted keep turns the corner at x=26 relative to the gate.
        // The side wall recedes, not the people walking alongside it.
        internal const int CastleCorner = 26 + 26;
        internal const int CastleRecess = 13;

        // The front wall rests on the painted threshold. The visible side
        // recedes towards the back corner, including while the frame is up.
        (int Front, float Depth) ShadowBase(ISprite part, int originY)
        {
            var type = building.BuildingType;
            float depth = type switch
            {
                Building.Type.Castle => CastleRecess,
                Building.Type.Fortress or Building.Type.Stock => 9f,
                Building.Type.TrainingArena => 7f,
                _ => System.Math.Min(part.Width * .14f, part.Height * .16f)
            };
            return (originY + RoadCurve.PaintedDoor(building).Y - part.Y, depth);
        }

        // World depth is the bottom of each sprite plus its baseline offset.
        // The animation frame can change height without overtaking a passer-by.
        internal static int DetailOffset(int foundation, int top, int height) =>
            foundation + 1 - top - height;

        void UpdateMaterials(List<ISprite> items, int type, uint count)
        {
            while (items.Count > count)
            {
                items[^1].Delete();
                items.RemoveAt(items.Count - 1);
            }
            while (items.Count < count)
            {
                var size = materialSpriteInfos[type].Size;
                var texture = materialTextureOffsets[type];
                var item = spriteFactory.Create(size.Width, size.Height, texture.X, texture.Y, false, false);
                if (item is IWorldGood good) good.IsWorldGood = true;
                item.Layer = materialLayer;
                item.Visible = sprite.Visible;
                items.Add(item);
            }
        }

        // Out of sight nothing is heard. Back in the picture a running cycle must
        // not start its sound in the middle, just like a freshly loaded building.
        internal void RestartSounds()
        {
            lastSoundCycle = lastBenchTick = -1;
            pigCalls = default;
        }

        public void Update(int tick, RenderMap map, MapPos position)
        {
            Positioned = true;
            var renderPosition = map.CoordinateSpace.ViewCoordinates(position);
            if (dataSource is IBuildingMotion)
            {
                renderPosition.X += RoadCurve.FoundationX(building.BuildingType);
                renderPosition.Y += RoadCurve.FoundationY(building);
            }

            uint spriteIndex = MapBuildingSprite[(int)building.BuildingType];

            sprite.X = renderPosition.X + spriteOffsets[spriteIndex].X;
            sprite.Y = renderPosition.Y + spriteOffsets[spriteIndex].Y;
            if (building.IsMonument)
            {
                sprite.X = renderPosition.X - sprite.Width / 2;
                sprite.Y = renderPosition.Y - sprite.Height + 7;
            }
            if (!building.IsMonument && building.BuildingType is Building.Type.Baker or Building.Type.SteelSmelter &&
                building.IsDone && !building.IsBurning &&
                building.Game.IsMissionLandmark(building.Player, building.BuildingType))
            {
                bool bakery = building.BuildingType == Building.Type.Baker;
                guildBanner ??= spriteFactory.Create(GuildBanner.Width, GuildBanner.Height, 0, 0, false, false);
                guildBanner.Layer = sprite.Layer;
                guildBanner.TextureAtlasOffset = TextureAtlasManager.Instance.GetOrCreate(Layer.Buildings)
                    .OffsetFor(guildBanner.TextureAtlasOffset, bakery ? GuildBanner.Wheat : GuildBanner.Crown);
                guildBanner.X = sprite.X + (bakery ? sprite.Width * 7 / 10 : sprite.Width / 4) - GuildBanner.Width / 2;
                guildBanner.Y = sprite.Y + sprite.Height * (bakery ? 15 : 32) / 100;
                guildBanner.BaseLineOffset = sprite.Y + sprite.Height + sprite.BaseLineOffset + 2 - guildBanner.Y - GuildBanner.Height;
                guildBanner.Visible = sprite.Visible;
            }
            else if (guildBanner != null) guildBanner.Visible = false;
            if (sprite is ISceneEffect facade)
                facade.ShadowBase = ShadowBase(sprite, renderPosition.Y);
            shadowSprite.X = renderPosition.X + shadowSpriteOffsets[spriteIndex].X;
            shadowSprite.Y = renderPosition.Y + shadowSpriteOffsets[spriteIndex].Y;

            if (frameSprite != null)
            {
                uint frameSpriteIndex = CurrentFrameIndex;

                frameSprite.X = renderPosition.X + frameSpriteOffsets[frameSpriteIndex].X;
                frameSprite.Y = renderPosition.Y + frameSpriteOffsets[frameSpriteIndex].Y;
                if (building.IsMonument)
                {
                    frameSprite.X = sprite.X;
                    frameSprite.Y = sprite.Y;
                }
                if (frameSprite is ISceneEffect scaffold)
                    scaffold.ShadowBase = ShadowBase(frameSprite, renderPosition.Y);

                if (frameShadowSprite != null)
                {
                    frameShadowSprite.X = renderPosition.X + frameShadowSpriteOffsets[frameSpriteIndex].X;
                    frameShadowSprite.Y = renderPosition.Y + frameShadowSpriteOffsets[frameSpriteIndex].Y;
                }
            }

            if (crossOrStoneSprite != null)
            {
                crossOrStoneSprite.X = renderPosition.X + crossOrStoneSpriteOffset.X;
                crossOrStoneSprite.Y = renderPosition.Y + crossOrStoneSpriteOffset.Y;
                crossOrStoneSprite.BaseLineOffset = System.Math.Min(0, (frameSprite.Y + frameSprite.Height + frameSprite.BaseLineOffset - 2) - (crossOrStoneSprite.Y + crossOrStoneSprite.Height));
            }

            var textureAtlas = TextureAtlasManager.Instance.GetOrCreate(Layer.Buildings);

            if (sprite is IWatchDetail post && building.BuildingType is Building.Type.Hut or Building.Type.Tower)
                post.ReplacedRoofRows = RaisedRoof ? (building.BuildingType == Building.Type.Hut ? 15 : 22) : 0;
            if (building.BuildingType == Building.Type.Residence)
            {
                uint residence = GetResidenceSpriteIndex(building);
                sprite.TextureAtlasOffset = textureAtlas.OffsetFor(sprite.TextureAtlasOffset, residence);
                if (sprite is IWatchDetail house)
                    house.CatHome = building.IsDone && !building.IsBurning && residence == CustomSprites.ResidenceOccupiedIndex
                        ? building.Position : null;
            }
            else if (building.BuildingType == Building.Type.Castle && dataSource is IBuildingMotion artwork)
                sprite.TextureAtlasOffset = textureAtlas.OffsetFor(sprite.TextureAtlasOffset, artwork.CastleFrame(building.Player));


            (sprite as IMaskedSprite).MaskTextureAtlasOffset = GetBuildingMaskOffset(textureAtlas, sprite.Height);

            // Synchronise before positioning. UpdateProgress runs afterwards, so
            // creating a new stack there left it at (0, 0) for the first frame.
            bool construction = !building.IsDone && !building.IsBurning && building.BuildingType != Building.Type.Castle;
            if (construction || stones.Count != 0 || planks.Count != 0)
            {
                UpdateMaterials(stones, 0, construction ? building.WaitingStone : 0);
                UpdateMaterials(planks, 1, construction ? building.WaitingPlanks : 0);
            }

            // Stones waiting
            for (int i = 0; i < stones.Count; ++i)
            {
                stones[i].X = renderPosition.X + materialSpriteInfos[0].Position.X + 10 - i * 3;
                stones[i].Y = renderPosition.Y + materialSpriteInfos[0].Position.Y - 8 + i;

                if (frameSprite != null)
                    stones[i].BaseLineOffset = System.Math.Min(0, (frameSprite.Y + frameSprite.Height + frameSprite.BaseLineOffset - 2) - (stones[i].Y + stones[i].Height));
            }

            // Planks waiting
            for (int i = 0; i < planks.Count; ++i)
            {
                planks[i].X = renderPosition.X + materialSpriteInfos[1].Position.X + 12 - i * 3;
                planks[i].Y = renderPosition.Y + materialSpriteInfos[1].Position.Y - 6 + i;

                if (frameSprite != null)
                    planks[i].BaseLineOffset = System.Math.Min(0, (frameSprite.Y + frameSprite.Height + frameSprite.BaseLineOffset - 2) - (planks[i].Y + planks[i].Height));
            }

            if (workshop != null) workshop.Visible = false;
            if (arenaGate != null) arenaGate.Visible = false;
            if (building.IsBurning)
            {
                // Special objects like the mine elevator are no longer updated.
                // They would stay at their old screen position (#127).
                foreach (var additionalSprite in additionalSprites)
                    additionalSprite.Visible = false;

                DrawBurningSprite(renderPosition);
            }
            else
            {
                // Use the ordinary work cycle and plume for smoking landmarks,
                // the terrace with its guests for the two landmark inns.
                if (!building.IsMonument || building.BuildingType == Building.Type.Tavern || dataSource is IBuildingMotion &&
                    MonumentFacade.For(building.Monument.Cell).Chimney.HasValue)
                    UpdateSpecialBuilding(renderPosition, tick);
                if (sprite is ISceneEffect effect && building.IsDone)
                    UpdateEntrance(renderPosition, effect);
            }
            if (Game.IsSeaHouse(building.BuildingType)) LeaveToShips();
        }

        // Harbour and yard are solids like the ships, see ship.js. Only the goods of the
        // site, its cross or corner stone and the fire are painted here.
        void LeaveToShips()
        {
            foreach (var part in new[] { sprite, frameSprite })
                if (part is ISceneEffect effect) effect.Opacity = 0;
            shadowSprite.Visible = false;
            if (frameShadowSprite != null) frameShadowSprite.Visible = false;
            // Their charred remains are painted too.
            if (building.IsBurning && burningSprites != null) burningSprites[0].Visible = false;
        }

        /// <summary>
        /// Returns true as long as further progress updating is necessary.
        /// 
        /// This is mostly true for building in progress but also for burning.
        /// </summary>
        /// <returns></returns>
        public bool UpdateProgress()
        {
            if (building == null || building.BuildingType == Building.Type.None) // the building was deleted or is not valid
                return false;

            // Note: While building we have 3 stages:
            // 1: Nothing is build, only the corner stone (or cross while leveling)
            // 2: The frame is being built (0-100%)
            // 3: The building is being built on top of the frame (0-100%)

            // To display building progress we have to draw only parts of sprites.
            // Therefore we need to adjust positioning and texture coords beforehand.
            // We use a mask to display only parts. The mask is added as sprite index 5000
            // in the buildings atlas. Each half must fit the tallest building.
            // Move from the transparent half into the opaque half as work proceeds.

            var textureAtlas = TextureAtlasManager.Instance.GetOrCreate(Layer.Buildings);

            if (building.IsDone)
            {
                // If the building is finished we no longer need
                // updates and we no longer need the frame sprites.

                frameSprite?.Delete();
                frameSprite = null;

                frameShadowSprite?.Delete();
                frameShadowSprite = null;

                crossOrStoneSprite?.Delete();
                crossOrStoneSprite = null;

                (sprite as IMaskedSprite).MaskTextureAtlasOffset = GetBuildingMaskOffset(textureAtlas, sprite.Height);

                if (!building.IsBurning) // we need updates while burning
                    return false;
            }
            else
            {
                if (building.BuildingType == Building.Type.Castle)
                {
                    (sprite as IMaskedSprite).MaskTextureAtlasOffset = GetBuildingMaskOffset(textureAtlas, sprite.Height);

                    if (shadowSprite != null)
                        (shadowSprite as IMaskedSprite).MaskTextureAtlasOffset = GetBuildingMaskOffset(textureAtlas, sprite.Height); // it is correct to use sprite.Height here
                }
                else
                {
                    // Progress = 0: Leveling is active
                    // Progress = 1: Leveling is done (or not necessary)
                    // BitTest(Progress, 15) = true: Frame finished         [This means Progress >= 32768]
                    // Progress = 0xffff: Building finished                 [This means Progress == 65535]

                    var progress = building.Progress;

                    if (progress == 0)
                        crossOrStoneSprite.TextureAtlasOffset = textureAtlas.OffsetFor(crossOrStoneSprite.TextureAtlasOffset, CrossSprite);
                    else if (!Misc.BitTest(progress, 15))
                        crossOrStoneSprite.TextureAtlasOffset = textureAtlas.OffsetFor(crossOrStoneSprite.TextureAtlasOffset, CornerStoneSprite);
                    else if (crossOrStoneSprite != null)
                    {
                        crossOrStoneSprite?.Delete();
                        crossOrStoneSprite = null;
                    }

                    if (!Misc.BitTest(progress, 15)) // building frame
                    {
                        (sprite as IMaskedSprite).MaskTextureAtlasOffset = textureAtlas.GetOffset(BuildProgressMaskIndex); // the sprite is not visible

                        if (shadowSprite != null)
                            (shadowSprite as IMaskedSprite).MaskTextureAtlasOffset = textureAtlas.GetOffset(BuildProgressMaskIndex); // the sprite is not visible

                        int footing = dataSource is IBuildingMotion ? ScaffoldFootingRows(building.BuildingType, progress,
                            progress == 1 && building.Game.GetSerfAtPosition(building.Position) is
                                { SerfState: Serf.State.Building, Animation: >= 102 and <= 109 }) : 0;
                        var frameMask = GetBuildingMaskOffset(textureAtlas, frameSprite.Height, footing);
                        (frameSprite as IMaskedSprite).MaskTextureAtlasOffset = frameMask;

                        if (frameShadowSprite != null)
                            (frameShadowSprite as IMaskedSprite).MaskTextureAtlasOffset = frameMask;
                    }
                    else // building on top of frame
                    {
                        (sprite as IMaskedSprite).MaskTextureAtlasOffset = GetBuildingMaskOffset(textureAtlas, sprite.Height);

                        if (shadowSprite != null)
                            (shadowSprite as IMaskedSprite).MaskTextureAtlasOffset = GetBuildingMaskOffset(textureAtlas, sprite.Height); // it is correct to use sprite.Height here

                        var offset = textureAtlas.GetOffset(BuildProgressMaskIndex);
                        offset.Y += BuildMaskHeight;

                        (frameSprite as IMaskedSprite).MaskTextureAtlasOffset = offset;

                        if (frameShadowSprite != null)
                            (frameShadowSprite as IMaskedSprite).MaskTextureAtlasOffset = offset;
                    }
                }
            }

            return true;
        }

        uint lastVisit;
        uint lastDoorUpdate;
        bool visited;
        float opening;

        void UpdateEntrance((int X, int Y) anchor, ISceneEffect effect)
        {
            // A mine mouth, open work bay or uncovered jetty already has an
            // open passage. Never draw a wooden leaf across these openings.
            // Inset leaf measurements exclude the arch stones and sill.
            // Negative height selects a single panel hinged on the left.
            (float width, float height, float arch, float insetX, float insetY) = building.BuildingType switch
            {
                Building.Type.Castle => (10.5f, 18.8f, 6.6f, .2f, -.95f),
                Building.Type.Tower => (9.2f, 15.1f, 4.6f, -.15f, -.55f),
                Building.Type.Residence => (5.7f, -15f, 3.8f, 0f, .25f),
                Building.Type.Mill => (5.3f, -11.1f, 3.1f, .25f, -.1f),
                Building.Type.Baker => (9.9f, -19.2f, 4.2f, -.35f, .1f),
                Building.Type.Brewery => (9.8f, -19.2f, 5.1f, .45f, .2f),
                Building.Type.Tavern => (8f, -14.6f, 4f, -.4f, -.2f),
                Building.Type.Merchant => (7.4f, -15.5f, 3.8f, 0f, -.6f),
                Building.Type.Bowyer => (7.6f, -14.4f, 3.8f, 0f, -.4f),
                Building.Type.Forester => (4.6f, -7.1f, .2f, .1f, -.5f),
                Building.Type.TrainingArena => (8.4f, 15.1f, 2.7f, .75f, 1.1f),
                Building.Type.PigFarm => (-15f, 8f, 0f, 0f, 0f),
                _ => default
            };
            var door = RoadCurve.PaintedDoor(building);
            if (building.Monument is { } project)
            {
                var gate = MonumentFacade.For(project.Cell);
                (width, height, arch) = (gate.LeafWidth, gate.LeafHeight, gate.Arch);
                (insetX, insetY) = (gate.X - door.X, gate.Y - gate.Rise - door.Y);
            }
            if (width == 0) return;
            var game = building.Game;
            uint now = game.SimulationTicks;
            var inside = game.GetSerfAtPosition(building.Position)?.SerfState;
            var outside = game.GetSerfAtPosition(game.Map.MoveDownRight(building.Position))?.SerfState;
            bool arrival = inside == Serf.State.EnteringBuilding || outside is Serf.State.Delivering or Serf.State.ReadyToEnter;
            bool exit = outside == Serf.State.LeavingBuilding;
            if (arrival || exit || inside is Serf.State.ReadyToLeave or Serf.State.MoveResourceOut)
            {
                visited = true;
                lastVisit = now;
            }
            if (!visited) return;
            // Open while the visitor is approaching. Hold for the next visitor.
            float dt = Math.Min(20u, now - lastDoorUpdate);
            lastDoorUpdate = now;
            opening = exit ? 1 : Math.Clamp(opening + (now - lastVisit < 65 ? dt / 9 : -dt / 17), 0, 1);
            effect.SetEntrance(anchor.X + door.X - sprite.X + insetX, anchor.Y + door.Y - sprite.Y + insetY,
                width, opening, height, arch);
            visited = opening > 0 || arrival;
        }

        static float Smooth(float from, float to, float value)
        {
            float u = Math.Clamp((value - from) / (to - from), 0, 1);
            return u * u * (3 - 2 * u);
        }

        void DrawFire(ISceneEffect facade)
        {
            int duration = building.BuildingType == Building.Type.Castle && building.IsDone ? 8191 : 2047;
            float p = Math.Clamp(1 - building.BurningCounter / (float)duration, 0, 1);
            facade.SetEntrance(0, 0, 0, 0);
            facade.Light = 1 - .83f * Smooth(0, .49f, p);
            facade.Opacity = 1 - Smooth(.43f, .66f, p);
            if (frameSprite is ISceneEffect frame)
            {
                frame.Light = facade.Light;
                frame.Opacity = 1 - Smooth(.63f, .98f, p);
            }
            if (crossOrStoneSprite is ISceneEffect marker) marker.Opacity = facade.Opacity;

            foreach (var part in burningSprites) part.Visible = false;
            int bottom = sprite.Y + sprite.Height;
            int baseline = bottom + sprite.BaseLineOffset;
            if (building.IsDone && p > .42f)
            {
                uint id = CurrentFrameIndex;
                if (id == 0) id = MapBuildingFrameSprite[(int)Building.Type.Fortress];
                var info = dataSource.GetSpriteInfo(Data.Resource.MapObject, id);
                var ruin = burningSprites[0];
                ruin.Resize(info.Width, info.Height);
                ruin.X = sprite.X + (sprite.Width - info.Width) / 2;
                ruin.Y = bottom - info.Height;
                ruin.TextureAtlasOffset = TextureAtlasManager.Instance.GetOrCreate(Layer.Buildings).OffsetFor(ruin.TextureAtlasOffset, id);
                ruin.BaseLineOffset = baseline + 1 - bottom;
                ((ISceneEffect)ruin).Light = .24f;
                ((ISceneEffect)ruin).Opacity = Smooth(.42f, .64f, p) * (1 - Smooth(.78f, 1, p));
                ruin.Visible = true;
            }

            var flame = burningSprites[1];
            float built = building.IsDone ? 1 : Math.Clamp(building.Progress / 65535f, .24f, 1);
            int height = (int)((sprite.Height * built + 9) * 1.36f);
            flame.Resize(sprite.Width + 8, height);
            flame.X = sprite.X - 4;
            flame.Y = bottom - height;
            flame.TextureAtlasOffset = sprite.TextureAtlasOffset;
            // Harbour and yard are painted in depth, up to their front wall.
            flame.BaseLineOffset = baseline + (Game.IsSeaHouse(building.BuildingType) ? 16 : 2) - bottom;
            ((ISceneEffect)flame).SetFire(p, (duration - building.BurningCounter) / (float)Global.TICKS_PER_SEC, building.Position % 127, building.IsDone ? sprite.Height : 0);
            flame.Visible = true;
        }

        void DrawBurningSprite((int X, int Y) renderPosition)
        {
            if (!burningSoundRegistered && audio?.GetSoundPlayer() is { } sound)
            {
                sound.SetBurningSound(this, () => building.IsBurning ? SoundGain : 0.0f);
                burningSoundRegistered = true;
            }

            if (sprite is ISceneEffect facade)
            {
                DrawFire(facade);
                return;
            }

            // Note: The burning counter is decreased by the game (see Building.Update).
            {
                int type = 0;

                if (building.IsDone ||
                    building.Progress >= 16000)
                {
                    type = (int)building.BuildingType;
                }

                int offset = ((building.BurningCounter >> 3) & 7) ^ 7;
                int animationIndex = BuildingAnimationOffsetFromType[type];
                int burningSpriteIndex = 0;

                while (BuildingBurnAnimation[animationIndex] >= 0)
                {
                    int x = renderPosition.X;
                    int y = renderPosition.Y;
                    var textureAtlas = TextureAtlasManager.Instance.GetOrCreate(Layer.Buildings);
                    int index = BuildingBurnAnimation[animationIndex] + offset;
                    var spriteInfo = burningSpriteInfos[index];

                    var burningSprite = burningSprites[burningSpriteIndex++];

                    burningSprite.X = x + spriteInfo.Position.X + BuildingBurnAnimation[animationIndex + 1];
                    burningSprite.Y = y + spriteInfo.Position.Y + BuildingBurnAnimation[animationIndex + 2];
                    burningSprite.Resize(spriteInfo.Size.Width, spriteInfo.Size.Height);
                    burningSprite.TextureAtlasOffset = textureAtlas.OffsetFor(burningSprite.TextureAtlasOffset, (dataSource as IBuildingMotion)?.FlameFrame(index, building.BurningCounter, building.Position) ?? 2000u + (uint)index);
                    burningSprite.BaseLineOffset = System.Math.Max(0, (sprite.Y + sprite.Height) - (burningSprite.Y + burningSprite.Height) + 1);
                    burningSprite.Visible = true;

                    offset = (offset + 3) & 7;
                    animationIndex += 3;
                }

                while (burningSpriteIndex < 12)
                {
                    burningSprites[burningSpriteIndex++].Visible = false;
                }
            }
        }

        void AddDummySprites(int n)
        {
            for (int i = 0; i < n; ++i)
                additionalSprites.Add(spriteFactory.Create(0, 0, 0, 0, false, false));
        }

        void CreateSpecialBuildingSprites()
        {
            if (dataSource is IBuildingMotion && building.Monument is { } project &&
                MonumentFacade.For(project.Cell).SecondStackX != 0)
            {
                AddDummySprites(2);
                return;
            }
            if (dataSource is IBuildingMotion && WatchSlots(building.BuildingType) > 0)
            {
                AddDummySprites(FlagSlots + WatchSlots(building.BuildingType));
                return;
            }
            switch (building.BuildingType)
            {
                case Building.Type.Tavern:
                    AddDummySprites(2 * Building.TavernSeats);
                    break;
                case Building.Type.Brewery:
                case Building.Type.Baker:
                case Building.Type.Boatbuilder:
                case Building.Type.GoldSmelter:
                case Building.Type.Hut:
                case Building.Type.SteelSmelter:
                case Building.Type.Tower:
                case Building.Type.WeaponSmith:
                    AddDummySprites(1);
                    break;
                case Building.Type.Fortress:
                    // two flags
                    AddDummySprites(2);
                    break;
                case Building.Type.Mill:
                    // no additional sprites needed
                    break;
                case Building.Type.PigFarm:
                    // max 8 pigs
                    AddDummySprites(8);
                    break;
                case Building.Type.StoneMine:
                case Building.Type.CoalMine:
                case Building.Type.IronMine:
                case Building.Type.GoldMine:
                    // elevator and the rope
                    AddDummySprites(2);
                    break;
            }
        }

        float SoundGain => sprite?.Visible == true && building.Game?.IsPaused == false
            ? building.Game.Map?.RenderMap?.GetBuildingSoundGain(building.Position) ?? 0.0f
            : 0.0f;

        bool clinking;
        int lastBenchTick = -1;
#if !WIMPELTAL_BROWSER
        int lastLuteNote = -1;
        // D minor, two answering phrases. Play one pluck at a time so a guest
        // leaving the table, pausing or moving the camera stops the tune.
        static readonly int[] TavernNotes = [0, 1, 3, 2, 1, -1, 3, 4, 5, 3, 0, -1];
#endif

        void PlayTavernSounds()
        {
#if !WIMPELTAL_BROWSER
            int beat = (int)Math.Floor(TavernScene.MusicSeconds(building) * 2);
            if (beat >= 0 && beat != lastLuteNote && TavernNotes[beat] >= 0)
                PlaySound(Audio.Audio.TypeSfx.LuteD + TavernNotes[beat]);
            lastLuteNote = beat;
#endif
            bool contact = TavernScene.ClinkSeconds(building) >= 0;
            if (contact && !clinking) PlaySound(Audio.Audio.TypeSfx.TavernClink);
            clinking = contact;
        }

        void PlaySound(Audio.Audio.TypeSfx type)
        {
            audio?.GetSoundPlayer()?.PlayTrack((int)type, () => SoundGain);
        }

        static readonly int[] PigfarmAnimation = new int[]
        {
            0xa2, 0, 0xa2, 0, 0xa2, 0, 0xa2, 0, 0xa2, 0, 0xa3, 0,
            0xa2, 1, 0xa3, 1, 0xa2, 2, 0xa3, 2, 0xa2, 3, 0xa3, 3,
            0xa2, 4, 0xa3, 4, 0xa6, 4, 0xa6, 4, 0xa6, 4, 0xa6, 4,
            0xa4, 4, 0xa5, 4, 0xa4, 3, 0xa5, 3, 0xa4, 2, 0xa5, 2,
            0xa4, 1, 0xa5, 1, 0xa4, 0, 0xa5, 0, 0xa2, 0, 0xa2, 0,
            0xa6, 0, 0xa6, 0, 0xa6, 0, 0xa2, 0, 0xa7, 0, 0xa8, 0,
            0xa7, 0, 0xa8, 0, 0xa7, 0, 0xa8, 0, 0xa7, 0, 0xa8, 0,
            0xa7, 0, 0xa8, 0, 0xa7, 0, 0xa8, 0, 0xa7, 0, 0xa8, 0,
            0xa7, 0, 0xa8, 0, 0xa7, 0, 0xa2, 0, 0xa2, 0, 0xa2, 0,
            0xa2, 0, 0xa6, 0, 0xa6, 0, 0xa6, 0, 0xa6, 0, 0xa6, 0,
            0xa6, 0, 0xa2, 0, 0xa2, 0, 0xa7, 0, 0xa8, 0, 0xa9, 0,
            0xaa, 0, 0xab, 0, 0xac, 0, 0xad, 0, 0xac, 0, 0xad, 0,
            0xac, 0, 0xad, 0, 0xac, 0, 0xad, 0, 0xac, 0, 0xad, 0,
            0xac, 0, 0xad, 0, 0xac, 0, 0xad, 0, 0xac, 0, 0xab, 0,
            0xaa, 0, 0xa9, 0, 0xa8, 0, 0xa7, 0, 0xa2, 0, 0xa2, 0,
            0xa2, 0, 0xa2, 0, 0xa3, 0, 0xa2, 1, 0xa3, 1, 0xa2, 1,
            0xa3, 2, 0xa2, 2, 0xa3, 2, 0xa7, 2, 0xa8, 2, 0xa7, 2,
            0xa8, 2, 0xa7, 2, 0xa8, 2, 0xa7, 2, 0xa8, 2, 0xa7, 2,
            0xa8, 2, 0xa7, 2, 0xa8, 2, 0xa7, 2, 0xa8, 2, 0xa7, 2,
            0xa2, 2, 0xa2, 2, 0xa6, 2, 0xa6, 2, 0xa6, 2, 0xa6, 2,
            0xa4, 2, 0xa5, 2, 0xa4, 1, 0xa5, 1, 0xa4, 0, 0xa5, 0,
            0xa2, 0, 0xa2, 0
        };

        static int[] PigsLayout = new int[]
        {
             40,   2, 11,
            460,   0, 17,
            420, -11,  8,
             90, -11, 19,
            280,   8,  8,
            140,  -2,  6,
            180,  -8, 13,
            320,  13, 14,
        };

        void UpdateSpecialBuilding((int X, int Y) renderPosition, int tick)
        {
            if (!building.IsDone)
                return;

            if (!sprite.Visible)
            {
                foreach (var additionalSprite in additionalSprites)
                    additionalSprite.Visible = false;

                return;
            }

            const uint SpecialObjectOffset = 10000u;
            var motion = dataSource as IBuildingMotion;
            (int X, int Y) Attachment(int fallbackX, int fallbackY)
            {
                if (motion == null) return (fallbackX, fallbackY);
                var anchor = building.Monument is { } project && MonumentFacade.For(project.Cell).Chimney is { } rim
                    ? rim : motion.Attachment(building.BuildingType, sprite.Width, sprite.Height);
                return (sprite.X + anchor.X - renderPosition.X, sprite.Y + anchor.Y - renderPosition.Y);
            }
            uint ObjectFrame(uint id) => motion?.ObjectFrame(id, tick, building.Position) ?? SpecialObjectOffset + id;
            if (motion != null)
            {
                void Place(ref ISprite part, (uint Frame, int X, int Y, int Width, int Height) overlay, int depth)
                {
                    if (overlay.Frame == 0) return;
                    part ??= spriteFactory.Create(overlay.Width, overlay.Height, 0, 0, false, false);
                    part.Layer = materialLayer;
                    if (part.Width != overlay.Width || part.Height != overlay.Height)
                        part.Resize(overlay.Width, overlay.Height);
                    part.TextureAtlasOffset = TextureAtlasManager.Instance.GetOrCreate(Layer.Objects).OffsetFor(part.TextureAtlasOffset, overlay.Frame);
                    part.X = sprite.X + overlay.X;
                    part.Y = sprite.Y + overlay.Y;
                    part.BaseLineOffset = sprite.Y + sprite.Height + sprite.BaseLineOffset + depth - part.Y - part.Height;
                    part.Visible = true;
                }

                // Ordinary tools, workbenches and hinges are not registered
                // to the landmark's painting. Only its chimney is shared. The
                // tables of an inn stand free on the ground in front of the wall.
                var overlay = building.IsMonument && building.BuildingType != Building.Type.Tavern
                    ? default : motion.Workshop(building);
                Place(ref workshop, overlay, 1);
                // Spectators sit behind the two combatants (depths 3 and 4).
                if (building.BuildingType == Building.Type.TrainingArena && overlay.Frame != 0)
                    Place(ref arenaGate, motion.ArenaGate, 6);
                // Offset identical workplaces so their tools and sounds are not synchronised.
                tick += (int)(building.Position * 37 & 0xff);
                var cue = building.BuildingType switch
                {
                    Building.Type.Baker => Audio.Audio.TypeSfx.Oven,
                    Building.Type.Boatbuilder => Audio.Audio.TypeSfx.BoatWork,
                    _ => (Audio.Audio.TypeSfx)0
                };
                if (cue != 0 && StartsSoundCycle(ref lastSoundCycle, tick, 128,
                    building.BuildingType == Building.Type.Boatbuilder ? building.GetResourceCountInStock(1) > 0 : building.IsActive))
                    PlaySound(cue);
            }
            // Use a persistent generator: a new Random is seeded from time() and
            // gives the same values for a whole second. It must not be the game's
            // generator as rendering depends on the visible area. This would change
            // the game state differently for each multiplayer participant.
            var random = RenderRandom;
            var textureAtlasBuildings = TextureAtlasManager.Instance.GetOrCreate(Layer.Buildings);
            var textureAtlasObjects = TextureAtlasManager.Instance.GetOrCreate(Layer.Objects);

            void DrawSmoke(int fallbackX, int fallbackY, uint frame = 127)
            {
                if (!building.IsActive)
                {
                    foreach (var plume in additionalSprites) plume.Visible = false;
                    return;
                }
                var (x, y) = Attachment(fallbackX, fallbackY);
                for (int i = 0; i < additionalSprites.Count; ++i)
                {
                    // The two stacks on the same roof do not puff in lockstep.
                    uint id = frame + (uint)(((tick >> 3) + i * 3) & 7);
                    var info = dataSource.GetSpriteInfo(Data.Resource.GameObject, id);
                    var plume = additionalSprites[i];
                    if (i > 0)
                    {
                        var facade = MonumentFacade.For(building.Monument.Cell);
                        x = (facade.SecondStackX * facade.Width + 192) / 384 - sprite.Width / 2;
                    }
                    plume.X = renderPosition.X + info.OffsetX + x;
                    plume.Y = renderPosition.Y + info.OffsetY + y;
                    plume.TextureAtlasOffset = textureAtlasObjects.OffsetFor(plume.TextureAtlasOffset, ObjectFrame(id));
                    plume.Layer = materialLayer;
                    plume.BaseLineOffset = DetailOffset(sprite.Y + sprite.Height + sprite.BaseLineOffset, plume.Y, info.Height);
                    plume.Resize(info.Width, info.Height);
                    plume.Visible = true;
                }
            }

            switch (building.BuildingType)
            {
                case Building.Type.Castle when motion != null:
                    // Finials measured on the original 62 × 88 crop, independent of scale.
                    for (int i = 0; i < 3; i++)
                    {
                        var (x, y) = i switch { 0 => (36, 1), 1 => (10, 27), _ => (42, 30) };
                        var pennant = additionalSprites[i];
                        pennant.Layer = materialLayer;
                        pennant.Resize(12, 13);
                        pennant.X = sprite.X + (x * sprite.Width + 31) / 62 - 1;
                        pennant.Y = sprite.Y + (y * sprite.Height + 44) / 88 - 13;
                        // Transfer each side pennant to the tall scaffold
                        // as its handrail goes up, then to the rear merlon.
                        if (i > 0 && (building.BowProgress >= (i - 1) * 25 + 5 || building.BowBurnSeconds >= 5))
                        {
                            var (tx, ty) = RenderSerf.BowGallery(building, i + 1);
                            pennant.X = sprite.X + 26 + tx - 8;
                            bool onRail = building.BowProgress < i * 25 && building.BowBurnSeconds <= 0;
                            pennant.Y = sprite.Y + 107 + ty - (onRail ? 23 : 22);
                        }
                        pennant.BaseLineOffset = sprite.Y + sprite.Height + sprite.BaseLineOffset + 1 - pennant.Y - 13;
                        pennant.TextureAtlasOffset = textureAtlasObjects.OffsetFor(pennant.TextureAtlasOffset, 
                            motion.PennantFrame(building.Player, tick, building.Position, i));
                        pennant.Visible = true;
                    }
                    DrawWatchPosts(motion, textureAtlasObjects, tick);
                    break;
                case Building.Type.Bowyer when motion != null:
                    // The hand advances across the stave in the first half of
                    // each 144 tick cycle. A finished stave gets a string or tip.
                    int stroke = (int)((building.Game.SimulationTicks + building.Index * 47) % 144);
                    if (building.CanWorkBowyer && building.BowProduct != 0 && BowLiftPhase(building) < 0 &&
                        lastBenchTick >= 0 && lastBenchTick < 24 && stroke >= 24)
                        PlaySound(building.BowWorkPercent < 50 ? Audio.Audio.TypeSfx.BowShave : Audio.Audio.TypeSfx.BowTap);
                    lastBenchTick = stroke;
                    break;
                case Building.Type.Tavern:
                    DrawGuests(motion, textureAtlasObjects);
                    if (motion != null) PlayTavernSounds();
                    break;
                case Building.Type.Brewery:
                case Building.Type.Baker:
                    if (building.BuildingType == Building.Type.Brewery) DrawSmoke(14, -46, 153);
                    else DrawSmoke(5, -21, 153);
                    break;
                case Building.Type.Boatbuilder:
                    // draw the boat that is built
                    if (building.GetResourceCountInStock(1) > 0)
                    {
                        uint spriteIndex = 173u + building.GetResourceCountInStock(1);
                        var info = dataSource.GetSpriteInfo(Data.Resource.GameObject, spriteIndex);

                        var (skidX, skidY) = Attachment(3, 13);
                        additionalSprites[0].X = renderPosition.X + skidX;
                        additionalSprites[0].Y = renderPosition.Y + skidY;
                        additionalSprites[0].TextureAtlasOffset = textureAtlasObjects.OffsetFor(additionalSprites[0].TextureAtlasOffset, ObjectFrame(spriteIndex));
                        additionalSprites[0].Layer = materialLayer; // we use the material layer for special objects (it is the map object layer)
                        additionalSprites[0].BaseLineOffset = DetailOffset(sprite.Y + sprite.Height + sprite.BaseLineOffset, additionalSprites[0].Y, info.Height);
                        additionalSprites[0].Resize(info.Width, info.Height);
                        additionalSprites[0].Visible = true;
                    }
                    else
                    {
                        additionalSprites[0].Visible = false;
                    }
                    break;
                case Building.Type.Fortress:
                    // draw two flags
                    DrawOccupationFlag(renderPosition.X - 12, renderPosition.Y - 21, 0.5f, textureAtlasObjects, SpecialObjectOffset, tick);
                    DrawOccupationFlag(renderPosition.X + 22, renderPosition.Y - 34, 0.5f, textureAtlasObjects, SpecialObjectOffset, tick, true);
                    if (motion != null) DrawWatchPosts(motion, textureAtlasObjects, tick);
                    break;
                case Building.Type.GoldSmelter:
                    if (StartsSoundCycle(ref lastSoundCycle, tick, 64, building.IsActive))
                        PlaySound(Audio.Audio.TypeSfx.GoldBoils);
                    DrawSmoke(-7, -33);
                    break;
                case Building.Type.Hut:
                    // draw the flag
                    DrawOccupationFlag(renderPosition.X - 14, renderPosition.Y + 2, 2.0f, textureAtlasObjects, SpecialObjectOffset, tick);
                    if (motion != null) DrawWatchPosts(motion, textureAtlasObjects, tick);
                    break;
                case Building.Type.Mill:
                    {
                        uint spriteIndex = MapBuildingSprite[(int)Building.Type.Mill];

                        // draw the mill rotation
                        if (!millSoundRegistered && StartsSoundCycle(ref lastSoundCycle, tick, 64, building.IsActive, firstPhaseTicks: 16))
                            PlaySound(Audio.Audio.TypeSfx.MillGrinding);

                        int rotation = millRotation.At(tick, building.IsActive);
                        spriteIndex += ((uint)rotation >> 4) & 3u;
                        sprite.TextureAtlasOffset = textureAtlasBuildings.OffsetFor(sprite.TextureAtlasOffset, motion != null
                            ? motion.MillFrame(rotation, building.Position) : spriteIndex);
                        shadowSprite.TextureAtlasOffset = textureAtlasBuildings.OffsetFor(shadowSprite.TextureAtlasOffset, ShadowOffset + spriteIndex);
                        sprite.X = renderPosition.X + spriteOffsets[spriteIndex].X;
                        sprite.Y = renderPosition.Y + spriteOffsets[spriteIndex].Y;
                        shadowSprite.X = renderPosition.X + shadowSpriteOffsets[spriteIndex].X;
                        shadowSprite.Y = renderPosition.Y + shadowSpriteOffsets[spriteIndex].Y;
                    }
                    break;
                case Building.Type.PigFarm:
                    {
                        // draw the pigs
                        int pigCount = System.Math.Min(8, (int)building.GetResourceCountInStock(1));

                        if (motion != null && pigCount > 0) paddock ??= new Paddock(building.Position);
                        paddock?.Update(building.Game.SimulationTicks, pigCount);
                        if (pigCalls.Due(building.Game.SimulationTicks, pigCount, building.Position))
                            PlaySound(Audio.Audio.TypeSfx.PigOink);
                        if (pigCount > 0)
                        {
                            for (int p = 0; p < pigCount; ++p)
                            {
                                uint spriteIndex = 161;
                                uint frame;
                                int dx, dy;
                                if (motion == null)
                                {
                                    int i = (PigsLayout[p * 3] + (tick >> 3)) & 0xfe;
                                    spriteIndex = (uint)PigfarmAnimation[i] - 1u;
                                    frame = ObjectFrame(spriteIndex);
                                    dx = PigfarmAnimation[i + 1] + PigsLayout[p * 3 + 1];
                                    dy = PigsLayout[p * 3 + 2];
                                }
                                else
                                {
                                    var (point, pose) = paddock.Pose(p);
                                    frame = motion.PigFrame(pose);
                                    dx = (int)MathF.Round(point.X);
                                    dy = (int)MathF.Round(point.Y);
                                    if (additionalSprites[p] is ISceneEffect animal)
                                        animal.Subpixel = point - new System.Numerics.Vector2(dx, dy);
                                }

                                var info = dataSource.GetSpriteInfo(Data.Resource.GameObject, spriteIndex);
                                additionalSprites[p].X = renderPosition.X + dx;
                                additionalSprites[p].Y = renderPosition.Y + dy;
                                additionalSprites[p].TextureAtlasOffset = textureAtlasObjects.OffsetFor(additionalSprites[p].TextureAtlasOffset, frame);
                                additionalSprites[p].Layer = materialLayer; // we use the material layer for special objects (it is the map object layer)
                                additionalSprites[p].BaseLineOffset = DetailOffset(sprite.Y + sprite.Height + sprite.BaseLineOffset, additionalSprites[p].Y, info.Height);
                                additionalSprites[p].Resize(info.Width, info.Height);
                                additionalSprites[p].Visible = true;
                            }
                        }

                        // hide the rest
                        for (int p = pigCount; p < 8; ++p)
                            additionalSprites[p].Visible = false;
                    }
                    break;
                case Building.Type.StoneMine:
                case Building.Type.CoalMine:
                case Building.Type.IronMine:
                case Building.Type.GoldMine:
                    // draw the elevator
                    if (motion == null && building.IsActive)
                    {
                        uint spriteIndex = 151u;

                        var info = dataSource.GetSpriteInfo(Data.Resource.GameObject, spriteIndex);

                        var (shaftX, shaftY) = Attachment(-6, -39);
                        additionalSprites[0].X = renderPosition.X + info.OffsetX + shaftX;
                        additionalSprites[0].Y = renderPosition.Y + info.OffsetY + shaftY;
                        additionalSprites[0].TextureAtlasOffset = textureAtlasObjects.OffsetFor(additionalSprites[0].TextureAtlasOffset, ObjectFrame(spriteIndex));
                        additionalSprites[0].Layer = materialLayer; // we use the material layer for special objects (it is the map object layer)
                        additionalSprites[0].BaseLineOffset = 0; // the elevator should be hidden by the mine
                        additionalSprites[0].Resize(info.Width, info.Height);
                        additionalSprites[0].Visible = true;
                    }
                    else
                    {
                        additionalSprites[0].Visible = false;
                    }
                    // draw the rope
                    bool hoisting = !building.MinePaused && building.IsPlayingSfx && (motion == null || MineRunning(building, building.AssignedWorker));
                    bool elevatorCycle = StartsSoundCycle(ref lastSoundCycle, tick + (int)(building.Position & 0xff), 64, hoisting);
                    if (motion != null && elevatorCycle) PlaySound(Audio.Audio.TypeSfx.Elevator);
                    if (motion == null && hoisting) // set by the mining serf (elevator is used)
                    {
                        uint spriteIndex = 152u;

                        var info = dataSource.GetSpriteInfo(Data.Resource.GameObject, spriteIndex);

                        additionalSprites[1].X = renderPosition.X + info.OffsetX - 6;
                        additionalSprites[1].Y = renderPosition.Y + info.OffsetY - (motion == null ? 39 : 19);
                        additionalSprites[1].TextureAtlasOffset = textureAtlasObjects.OffsetFor(additionalSprites[1].TextureAtlasOffset, ObjectFrame(spriteIndex));
                        additionalSprites[1].Layer = materialLayer; // we use the material layer for special objects (it is the map object layer)
                        additionalSprites[1].BaseLineOffset = 0; // the elevator should be hidden by the mine
                        additionalSprites[1].Resize(info.Width, info.Height);
                        additionalSprites[1].Visible = true;

                        if (elevatorCycle && random.Next() < 40000)
                        {
                            PlaySound(Audio.Audio.TypeSfx.Elevator);
                        }
                    }
                    else
                    {
                        additionalSprites[1].Visible = false;
                    }
                    break;
                case Building.Type.SteelSmelter:
                    if (StartsSoundCycle(ref lastSoundCycle, tick, 64, building.IsActive))
                        PlaySound(Audio.Audio.TypeSfx.GoldBoils);
                    DrawSmoke(6, -32);
                    break;
                case Building.Type.Tower:
                    // draw flag
                    DrawOccupationFlag(renderPosition.X + 13, renderPosition.Y - 18, 1.0f, textureAtlasObjects, SpecialObjectOffset, tick);
                    if (motion != null) DrawWatchPosts(motion, textureAtlasObjects, tick);
                    break;
                case Building.Type.WeaponSmith:
                    DrawSmoke(-16, -21);
                    break;
            }
        }

        int FlagSlots => building.BuildingType switch { Building.Type.Castle => 3, Building.Type.Fortress => 2, _ => 1 };

        internal static int WatchSlots(Building.Type type) => type switch
        {
            Building.Type.Hut => 3,
            Building.Type.Tower => 6,
            Building.Type.Fortress => 4,
            Building.Type.Castle => 5,
            _ => 0
        };

        internal static int PresentGuards(Building post, Span<uint> occupants)
        {
            int slots = WatchSlots(post.BuildingType);
            if (!post.IsDone || post.IsBurning || slots == 0) return 0;
            occupants = occupants[..Math.Min(slots, occupants.Length)];
            var expected = post.BuildingType switch
            {
                Building.Type.Hut => Serf.State.DefendingHut,
                Building.Type.Tower => Serf.State.DefendingTower,
                Building.Type.Castle => Serf.State.DefendingCastle,
                _ => Serf.State.DefendingFortress
            };
            int count = 0;
            // Only the linked defenders are inside. Patrol, training and
            // travelling knights may still reserve places in the garrison.
            for (uint id = post.FirstKnight; id != 0 && count < occupants.Length;)
            {
                var guard = post.Game.GetSerf(id);
                if (guard == null || !guard.IsKnight || guard.SerfState != expected || guard.Player != post.Player ||
                    guard.Position != post.Position || occupants[..count].Contains(id))
                    break;
                occupants[count++] = id;
                id = guard.NextKnight;
            }
            return count;
        }

        internal Serf GuardAt(int x, int y)
        {
            if (!sprite.Visible || additionalSprites.Count <= FlagSlots) return null;
            Span<uint> guards = stackalloc uint[6];
            int count = Math.Min(PresentGuards(building, guards), additionalSprites.Count - FlagSlots);
            for (int slot = 0; slot < count; slot++)
            {
                var head = additionalSprites[slot + FlagSlots];
                if (head.Visible && (uint)(x - head.X) < head.Width && (uint)(y - head.Y) < head.Height)
                    return building.Game.GetSerf(guards[slot]);
            }
            return null;
        }

        void DrawGuests(IBuildingMotion motion, ITextureAtlas atlas)
        {
            if (motion == null)
            {
                workshop ??= spriteFactory.Create(70, 20, 0, 0, false, false);
                workshop.Layer = materialLayer;
                workshop.X = sprite.X;
                workshop.Y = sprite.Y + sprite.Height - 20;
                workshop.BaseLineOffset = sprite.BaseLineOffset + 1;
                workshop.TextureAtlasOffset = atlas.OffsetFor(workshop.TextureAtlasOffset, CustomSprites.Table);
                workshop.Visible = true;
            }
            var (leftTable, rightTable) = motion == null ? (13, 52) : TavernScene.Tables(building, sprite.Width);
            for (int seat = 0; seat < Building.TavernSeats; seat++)
            {
                var guest = building.TavernGuest(seat);
                var body = additionalSprites[2 * seat];
                var arms = additionalSprites[2 * seat + 1];
                body.Visible = arms.Visible = false;
                if (guest == null) continue;
                var (gesture, frame) = TavernScene.Pose(building, seat);
                bool left = seat % 2 != 0;
                // Keep the native table sheet and the web terrace aligned with their seats.
                int x = sprite.X + (seat < 2 ? leftTable : rightTable) + (left ? 6 : -6);
                int y = sprite.Y + sprite.Height - (motion == null ? 3 : 0);
                PlaceGuest(body, false);
                PlaceGuest(arms, true);

                void PlaceGuest(ISprite part, bool hands)
                {
#if WIMPELTAL_BROWSER
                    var art = motion.Guest(guest, left, hands, gesture, frame);
#else
                    var art = motion?.Guest(guest, left, hands, gesture, frame) ??
                        CustomSprites.NativeGuest(guest, left, hands, gesture, frame);
#endif
                    part.Layer = materialLayer;
                    part.Resize(art.Width, art.Height);
                    part.X = x + art.X;
                    part.Y = y + art.Y;
                    part.TextureAtlasOffset = atlas.OffsetFor(part.TextureAtlasOffset, art.Frame);
                    part.BaseLineOffset = sprite.Y + sprite.Height + sprite.BaseLineOffset + (hands ? 3 : 2)
                        - part.Y - part.Height;
                    part.Visible = true;
                }
            }
        }

        void DrawWatchPosts(IBuildingMotion motion, ITextureAtlas atlas, int tick)
        {
            Span<uint> guards = stackalloc uint[additionalSprites.Count - FlagSlots];
            int count = PresentGuards(building, guards);
            bool lookout = building.BowProgress >= 0 || building.BowBurnSeconds > 0;
            for (int slot = 0; slot < guards.Length; slot++)
            {
                var detail = additionalSprites[slot + FlagSlots];
                detail.Visible = slot < count;
                if (!detail.Visible) continue;
                var guard = building.Game.GetSerf(guards[slot]);
                var frame = motion.WatchPost(building.BuildingType, slot, guard, tick, lookout);
                if (detail is IWatchDetail watch)
                    watch.DrinkingGuard = frame.CanDrink ? guard.Index : 0;
                detail.Layer = materialLayer;
                detail.Resize(6, 4);
                detail.X = sprite.X + frame.X;
                detail.Y = sprite.Y + frame.Y;
                detail.TextureAtlasOffset = atlas.OffsetFor(detail.TextureAtlasOffset, frame.Frame);
                detail.BaseLineOffset = sprite.Y + sprite.Height + sprite.BaseLineOffset + 1 - detail.Y - detail.Height;
            }
        }

        // The original roof comes off once the scaffold is standing.
        // Restore it under the fading embers when the gallery burns down.
        bool RaisedRoof => building.BowProgress >= 16 || building.BowBurnSeconds >= 5;

        void DrawOccupationFlag(int x, int y, float mul, ITextureAtlas textureAtlas, uint spriteIndexOffset, int tick, bool second = false)
        {
            int index = (second) ? 1 : 0;

            if (building.HasKnight())
            {
                uint tickBase = (second) ? ((((uint)tick >> 3) + 2) & 3) : (((uint)tick >> 3) & 3);
                // The source has four threat levels. IDs 197–200 are combat flashes.
                uint spriteIndex = 181u + tickBase + 4 * building.ThreatLevel;
                var info = dataSource.GetSpriteInfo(Data.Resource.GameObject, spriteIndex);
                uint frame = spriteIndexOffset + spriteIndex;

                if (dataSource is IBuildingMotion painted)
                {
                    frame = painted.PennantFrame(building.Player, tick, building.Position, index);
                    var mast = painted.Attachment(building.BuildingType, sprite.Width, sprite.Height, second);
                    if (RaisedRoof)
                    {
                        // Follow the last roof courses in archery.js. At
                        // step 22 the ridge already covers the old mast.
                        int step = building.BowBurnSeconds >= 5 ? 24 : (building.BowProgress * 24 + 50) / 100;
                        int lift = Math.Clamp(step - 17, 0, 5);
                        if (building.BuildingType == Building.Type.Hut) mast.Y -= 5 + (lift * 7 + 2) / 5;
                        if (building.BuildingType == Building.Type.Tower) mast = (mast.X - 2, mast.Y + 2 - (lift * 9 + 2) / 5);
                    }
                    additionalSprites[index].X = sprite.X + mast.X - 1;
                    additionalSprites[index].Y = sprite.Y + mast.Y - info.Height;
                }
                else
                {
                    additionalSprites[index].X = x;
                    additionalSprites[index].Y = second ? y - ((int)building.KnightCount + 1) / 2
                        : y - Misc.Round(mul * building.KnightCount);
                }
                additionalSprites[index].TextureAtlasOffset = textureAtlas.OffsetFor(additionalSprites[index].TextureAtlasOffset, frame);
                additionalSprites[index].Layer = materialLayer; // we use the material layer for special objects (it is the map object layer)
                additionalSprites[index].BaseLineOffset = DetailOffset(sprite.Y + sprite.Height + sprite.BaseLineOffset, additionalSprites[index].Y, info.Height);
                additionalSprites[index].Resize(info.Width, info.Height);
                additionalSprites[index].Visible = true;
            }
            else
            {
                additionalSprites[index].Visible = false;
            }
        }
    }
}
