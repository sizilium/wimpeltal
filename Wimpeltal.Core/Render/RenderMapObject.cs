/*
 * RenderMapObject.cs - Handles map object rendering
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
using System.Collections.Generic;

namespace Wimpeltal.Render
{
    using Data = Data.Data;

    internal interface ITreeWindSprite
    {
        void SetWind(uint tick, uint tile, uint species);
        void ClearWind();
    }

    internal interface ILoggingMotion
    {
        uint LandscapeFrame(uint source, uint tile);
        uint LogFrame(uint source, Serf worker, uint tile);
    }

    internal class RenderMapObject : RenderObject
    {
        Map.Object objectType = Map.Object.None;
        DataSource dataSource = null;
        static Dictionary<uint, Position> spriteOffsets = null;
        static Dictionary<uint, Position> shadowSpriteOffsets = null;
        uint lastSpriteIndex = uint.MaxValue;
        uint lastLogFrame = uint.MaxValue;

        public RenderMapObject(Map.Object objectType, IRenderLayer renderLayer, ISpriteFactory spriteFactory, DataSource dataSource)
            : base(renderLayer, spriteFactory, dataSource)
        {
            this.objectType = objectType;
            this.dataSource = dataSource;

            Initialize();

            InitOffsets(dataSource);
        }

        static void InitOffsets(DataSource dataSource)
        {
            if (spriteOffsets == null)
            {
                spriteOffsets = new Dictionary<uint, Position>(79);
                shadowSpriteOffsets = new Dictionary<uint, Position>(79);

                SpriteInfo spriteInfo;

                for (uint i = 0; i <= 118; ++i)
                {
                    spriteInfo = dataSource.GetSpriteInfo(Data.Resource.MapObject, i);

                    if (spriteInfo != null)
                        spriteOffsets.Add(i, new Position(spriteInfo.OffsetX, spriteInfo.OffsetY));

                    spriteInfo = dataSource.GetSpriteInfo(Data.Resource.MapShadow, i);

                    if (spriteInfo != null)
                        shadowSpriteOffsets.Add(i, new Position(spriteInfo.OffsetX, spriteInfo.OffsetY));
                }
            }
        }

        protected override void Create(ISpriteFactory spriteFactory, DataSource dataSource)
        {
            uint spriteIndex = (uint)objectType - 8;

            var spriteInfo = dataSource.GetSpriteInfo(Data.Resource.MapObject, spriteIndex);
            var shadowInfo = dataSource.GetSpriteInfo(Data.Resource.MapShadow, spriteIndex);

            sprite = spriteFactory.Create(spriteInfo.Width, spriteInfo.Height, 0, 0, false, false);
            shadowSprite = spriteFactory.Create(shadowInfo.Width, shadowInfo.Height, 0, 0, false, false);
        }

        // Keep the entire crop, through sowing, ripening and stubble, on
        // one small offset inside its tile. Camera movement never reseeds it.
        internal static (int X, int Y) CropOffset(uint tile)
        {
            uint n = unchecked((tile ^ 0x915e17u) * 2654435761u);
            n = unchecked((n ^ (n >> 15)) * 2246822519u);
            return ((int)((n >> 9) % 5) - 2, (int)((n >> 19) % 5) - 2);
        }

        // The position only has to be updated if the map was scrolled. Otherwise
        // only the animation of trees changes the sprite.
        public void Update(uint tick, RenderMap map, uint position, bool updatePosition, Game game = null)
        {
            uint spriteIndex = (uint)objectType - 8;

            // The simulation chooses the species at the start of the second
            // stroke. Lower that very sprite, keeping its roots on the tile.
            if (objectType is Map.Object.NewPine or Map.Object.NewTree && sprite is ISceneEffect sapling)
            {
                float lift = game?.GetSerfAtPosition(position) is { SerfState: Serf.State.Planting, Animation: 122 } worker
                    ? PlantingPose.Lift(worker.Counter) : 0;
                sapling.Subpixel = new(0, -lift);
            }

            if (spriteIndex < 24 && sprite is ITreeWindSprite canopy)
            {
                // Keep a stable silhouette. The web renderer bends the crown
                // continuously and leaves the foot and shadow in place.
                canopy.SetWind(tick, position, spriteIndex);
            }
            else if (spriteIndex < 24) // tree
            {
                /* Adding sprite number to animation ensures
                   that the tree animation won't be synchronized
                   for all trees on the map. */
                uint treeAnim = (tick + spriteIndex) >> 4;

                if (spriteIndex < 16) // pine and normal tree (8 sprites each)
                {
                    spriteIndex = (uint)((spriteIndex & ~7) + (treeAnim & 7));
                }
                else // palm and water tree (4 sprites each)
                {
                    spriteIndex = (uint)((spriteIndex & ~3) + (treeAnim & 3));
                }
            }

            if (!updatePosition && spriteIndex == lastSpriteIndex)
                return;

            lastSpriteIndex = spriteIndex;

            // the tree sprite sizes are the same per tree type, so no resize is necessary

            var textureAtlas = TextureAtlasManager.Instance.GetOrCreate(Layer.Objects);

            var renderPosition = map.CoordinateSpace.ViewCoordinates(position);

            sprite.X = renderPosition.X + spriteOffsets[spriteIndex].X;
            sprite.Y = renderPosition.Y + spriteOffsets[spriteIndex].Y;
            if (sprite is ITreeWindSprite)
                sprite.BaseLineOffset = spriteIndex is < 24 or 95 or 96
                    ? renderPosition.Y + RenderSerf.PaintedFootDepth - sprite.Y - sprite.Height : 0;
            shadowSprite.X = renderPosition.X + shadowSpriteOffsets[spriteIndex].X;
            shadowSprite.Y = renderPosition.Y + shadowSpriteOffsets[spriteIndex].Y;

            if (objectType is >= Map.Object.Seeds0 and <= Map.Object.FieldExpired or >= Map.Object.Field0 and <= Map.Object.Field5)
            {
                var (dx, dy) = CropOffset(position);
                sprite.X += dx;
                sprite.Y += dy;
                shadowSprite.X += dx;
                shadowSprite.Y += dy;
            }

            uint image = dataSource is ILoggingMotion motion ? motion.LandscapeFrame(spriteIndex, position) : spriteIndex;
            sprite.TextureAtlasOffset = textureAtlas.OffsetFor(sprite.TextureAtlasOffset, image);
            lastLogFrame = image;
            shadowSprite.TextureAtlasOffset = textureAtlas.OffsetFor(shadowSprite.TextureAtlasOffset, 1000u + spriteIndex);
        }

        internal void UpdateLimbs(Serf worker)
        {
            // The trunk retains its original dimensions, foot and shadow.
            if (objectType is Map.Object.FelledPine1 or Map.Object.FelledTree1 or
                Map.Object.FelledPine3 or Map.Object.FelledTree3 && dataSource is ILoggingMotion logging)
            {
                uint frame = logging.LogFrame((uint)objectType - 8, worker, worker.Position);
                if (frame == lastLogFrame) return;
                sprite.TextureAtlasOffset = TextureAtlasManager.Instance.GetOrCreate(Layer.Objects).OffsetFor(sprite.TextureAtlasOffset, frame);
                lastLogFrame = frame;
            }
        }

        // Note: this is not used for tree animations!
        // Only if objects types change (like logging a tree, digging stones and so on).
        public void ChangeObjectType(Map.Object objectType)
        {
            if (objectType == this.objectType)
                return; // nothing changed

            if (this.objectType == Map.Object.None) // from None to something valid
            {
                // this is handled by Game so this should not happen at all
                Debug.NotReached();
                return;
            }

            if (objectType < Map.Object.Tree0) // from something valid to None (or something we don't need to draw here)
            {
                // this is handled by Game so this should not happen at all
                Debug.NotReached();
                return;
            }

            this.objectType = objectType;
            if (sprite is ISceneEffect effect) effect.Subpixel = default;
            if (sprite is ITreeWindSprite canopy)
                canopy.ClearWind();
            lastSpriteIndex = uint.MaxValue;

            uint spriteIndex = (uint)objectType - 8;

            var spriteInfo = dataSource.GetSpriteInfo(Data.Resource.MapObject, spriteIndex);
            var shadowInfo = dataSource.GetSpriteInfo(Data.Resource.MapShadow, spriteIndex);

            sprite.Resize(spriteInfo.Width, spriteInfo.Height);
            shadowSprite.Resize(shadowInfo.Width, shadowInfo.Height);
        }
    }
}
