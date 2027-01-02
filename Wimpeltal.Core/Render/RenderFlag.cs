/*
 * RenderFlag.cs - Handles flag rendering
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

namespace Wimpeltal.Render
{
    using Data = Data.Data;
    using MapPos = UInt32;

    // World stock shares its artwork with UI icons and cargo. Only the
    // renderer knows whether its carriers use a different world scale.
    internal interface IWorldGood
    {
        bool IsWorldGood { set; }
    }

    internal class RenderFlag : RenderObject
    {
        const int SpriteHeight = 20;
        internal const int DepotWidth = 18, DepotHeight = 24, StackWidth = 16, StackHeight = 13;
        ISprite depotStack;

        readonly Flag flag = null;
        readonly IBuildingMotion waving;
        // The road's course only changes with these revisions.
        (uint, uint, bool, uint)? anchorState;
        Position anchor = new(0, 0);
        static Position[] spriteOffsets = null;
        static Position[] shadowSpriteOffsets = null;
        static int flagBaseLine;
        static int shadowBaseLine;
        readonly ISprite[] resources = new ISprite[8];
        readonly Resource.Type[] resourceTypes = new Resource.Type[8];
        readonly ISpriteFactory spriteFactory = null;
        static Rect[] resourceSpriteInfos = null;

        static readonly int[] ResPos = new int[]
        {
             6, -4,
            10, -2,
            -4, -4,
            10,  2,
            -8, -2,
             6,  4,
            -8,  2,
            -4,  4
        };

        internal static Size ResourceSize(Resource.Type good) => resourceSpriteInfos[(int)good].Size;

        internal static System.Numerics.Vector2 ResourceOffset(int slot) =>
            new(ResPos[2 * slot], ResPos[2 * slot + 1]);

        public RenderFlag(Flag flag, IRenderLayer renderLayer, ISpriteFactory spriteFactory, DataSource dataSource)
            : base(renderLayer, spriteFactory, dataSource)
        {
            this.flag = flag;
            waving = dataSource as IBuildingMotion;
            this.spriteFactory = spriteFactory;

            Initialize();

            InitOffsets(dataSource);
        }

        static void InitOffsets(DataSource dataSource)
        {
            if (spriteOffsets == null)
            {
                spriteOffsets = new Position[4];
                shadowSpriteOffsets = new Position[4];
                flagBaseLine = int.MinValue;

                // Use the lowest baseline throughout the flag animation, including its first frame.
                for (int i = 0; i < spriteOffsets.Length; ++i)
                {
                    var spriteInfo = dataSource.GetSpriteInfo(Data.Resource.MapObject, 128u + (uint)i);

                    spriteOffsets[i] = new Position(spriteInfo.OffsetX, spriteInfo.OffsetY);
                    flagBaseLine = Math.Max(flagBaseLine, spriteInfo.OffsetY + SpriteHeight);

                    spriteInfo = dataSource.GetSpriteInfo(Data.Resource.MapShadow, 128u + (uint)i);

                    shadowSpriteOffsets[i] = new Position(spriteInfo.OffsetX, spriteInfo.OffsetY);
                }
            }

            if (resourceSpriteInfos == null)
            {
                resourceSpriteInfos = new Rect[(int)Resource.Type.ArrowBundle + 1];
                int firstWareBaseLine = int.MaxValue;

                for (uint i = 0; i < resourceSpriteInfos.Length; ++i)
                {
                    if (!Resource.Goods.IsRoadGood((Resource.Type)i)) continue;
                    var spriteInfo = dataSource.GetSpriteInfo(Data.Resource.GameObject, i);

                    if (spriteInfo != null)
                    {
                        resourceSpriteInfos[i] = new Rect(spriteInfo.OffsetX, spriteInfo.OffsetY, spriteInfo.Width, spriteInfo.Height);
                        firstWareBaseLine = Math.Min(firstWareBaseLine, spriteInfo.OffsetY + spriteInfo.Height);
                    }
                }

                int firstSlotBaseLine = int.MaxValue;
                for (int i = 0; i < ResPos.Length / 2; ++i)
                    firstSlotBaseLine = Math.Min(firstSlotBaseLine, ResPos[i * 2 + 1] + GetResourceBaseLineOffset(i));

                // Atlas padding must not move the ground shadow in front of the flag or its wares.
                shadowBaseLine = Math.Min(flagBaseLine, firstWareBaseLine + firstSlotBaseLine) - 1;
            }
        }

        // The painted pole above the ground line of its tile.
        internal const int PoleDepth = 5;

        // Just in front of the near handrail. A level span sorts at its lower bank.
        internal static int BankRaise(Map map, uint bank, Bridge span)
        {
            uint far = span.Start == bank ? span.End : span.Start;
            int above = map.DistanceY(bank, far) == 0 ? 4 * ((int)map.GetHeight(bank) - (int)map.GetHeight(far)) : 0;
            return RenderSerf.BridgeRailDepth + 1 - PoleDepth + Math.Max(0, above);
        }

        static int GetResourceBaseLineOffset(int slot) => slot < 3 ? -2 : 2;

        protected override void Create(ISpriteFactory spriteFactory, DataSource dataSource)
        {
            // max sprite size is 16x19 pixels but we use 16x20 for better base line matching
            sprite = spriteFactory.Create(16, SpriteHeight, 0, 0, false, false);
            shadowSprite = spriteFactory.Create(16, SpriteHeight, 0, 0, false, false);
        }

        public override void Delete()
        {
            base.Delete();
            depotStack?.Delete();
            depotStack = null;

            for (int i = 0; i < 8; ++i)
            {
                resources[i]?.Delete();
                resources[i] = null;
            }
        }

        public void Update(uint tick, RenderMap map, MapPos position)
        {
            Positioned = true;
            var textureAtlas = TextureAtlasManager.Instance.GetOrCreate(Layer.Objects);
            uint offset = (tick >> 3) & 3;
            uint spriteIndex = 128u + offset;

            StoneDepot depot = null;
            if (waving != null)
                foreach (var store in flag.Game.Depots)
                    if (store.Enabled && store.Flag == flag.Index && store.Owner == flag.Player && store.Position == position)
                    {
                        depot = store;
                        break;
                    }
            uint flagSpriteIndex = waving?.RoadFlagFrame(flag.Player, tick, position, depot != null) ?? spriteIndex + flag.Player * 16u;

            var renderPosition = map.CoordinateSpace.ViewCoordinates(position);
            if (waving != null)
            {
                // Stand on the drawn road, which may bow around a building.
                var state = (flag.Game.Map.RoadRevision, flag.Game.Map.TerrainRevision, flag.Game.RoundRoadCorners, position);
                if (anchorState != state)
                {
                    anchorState = state;
                    var point = RoadCurve.Anchor(flag.Game, position);
                    anchor = new((int)MathF.Round(point.X), (int)MathF.Round(point.Y));
                }
                renderPosition.X += anchor.X;
                renderPosition.Y += anchor.Y;
            }

            // Keep the taller mast anchored at the same point as an ordinary road flag.
            int height = depot == null ? SpriteHeight : DepotHeight;
            if (sprite.Height != height) sprite.Resize(depot == null ? 16 : DepotWidth, height);
            sprite.X = renderPosition.X + spriteOffsets[(int)offset].X;
            sprite.Y = renderPosition.Y + spriteOffsets[(int)offset].Y - (height - SpriteHeight);
            shadowSprite.X = renderPosition.X + shadowSpriteOffsets[(int)offset].X;
            shadowSprite.Y = renderPosition.Y + shadowSpriteOffsets[(int)offset].Y;

            sprite.TextureAtlasOffset = textureAtlas.OffsetFor(sprite.TextureAtlasOffset, flagSpriteIndex);
            shadowSprite.TextureAtlasOffset = textureAtlas.OffsetFor(shadowSprite.TextureAtlasOffset, 1000u + spriteIndex);

            // The pennant at the near abutment projects over the walkable deck.
            int bank = 0;
            if (flag.Game.Map.BridgeEdges.Count != 0)
                for (var dir = Direction.Right; dir <= Direction.Up; ++dir)
                {
                    if (dir is Direction.DownRight or Direction.Down) continue;
                    if (flag.Game.BridgeAt(position, dir) is { } span)
                    {
                        bank = waving == null ? 128 : Math.Max(bank, BankRaise(flag.Game.Map, position, span));
                        if (waving == null) break;
                    }
                }

            sprite.BaseLineOffset = bank + flagBaseLine - spriteOffsets[(int)offset].Y - SpriteHeight;
            shadowSprite.BaseLineOffset = shadowBaseLine - shadowSpriteOffsets[(int)offset].Y - shadowSprite.Height;

            // The rack is behind the pole and passing carriers. Only landed stones count.
            if (depot != null)
            {
                uint stack = waving.DepotStack(depot.Stones);
                if (depotStack == null)
                {
                    var at = textureAtlas.GetOffset(stack);
                    depotStack = spriteFactory.Create(StackWidth, StackHeight, at.X, at.Y, false, false);
                    depotStack.Layer = sprite.Layer;
                }
                else depotStack.TextureAtlasOffset = textureAtlas.OffsetFor(depotStack.TextureAtlasOffset, stack);
                // Leave the road and its waiting spot clear. On the right the
                // rack sits just below the tips of the longer pennant.
                bool right = flag.HasPath(Direction.Left) && !flag.HasPath(Direction.Right);
                depotStack.X = renderPosition.X + (right ? 1 : -16);
                depotStack.Y = renderPosition.Y - StackHeight + (right ? 5 : -2);
                depotStack.BaseLineOffset = bank - 2;
                depotStack.Visible = true;
            }
            else if (depotStack != null)
            {
                depotStack.Delete();
                depotStack = null;
            }

            // resources
            for (int i = 0; i < 8; ++i)
            {
                var resource = flag.GetResourceAtSlot(i);

                if (Resource.Goods.IsRoadGood(resource) && !flag.IsFalling(i))
                {
                    int baselineOffset = GetResourceBaseLineOffset(i);
                    var info = resourceSpriteInfos[(int)resource];

                    var resourceSprite = resources[i];
                    if (resourceSprite == null || resourceTypes[i] != resource)
                    {
                        var spriteOffset = textureAtlas.GetOffset(2000u + (uint)resource);
                        if (resourceSprite == null)
                        {
                            resourceSprite = spriteFactory.Create(info.Size.Width, info.Size.Height, spriteOffset.X, spriteOffset.Y, false, false);
                            if (resourceSprite is IWorldGood good)
                                good.IsWorldGood = true;
                            resourceSprite.Layer = sprite.Layer;
                            resources[i] = resourceSprite;
                        }
                        else
                        {
                            resourceSprite.Resize(info.Size.Width, info.Size.Height);
                            resourceSprite.TextureAtlasOffset = spriteOffset;
                        }

                        resourceTypes[i] = resource;
                    }

                    // resource at slot 2 may be hidden by castle/stock so adjust baseline in this case
                    if (i == 2 && flag.HasBuilding)
                    {
                        switch (flag.Building.BuildingType)
                        {
                            case Building.Type.Castle:
                            case Building.Type.Stock:
                            case Building.Type.Harbour:
                                baselineOffset += 4;
                                break;
                        }
                    }

                    resourceSprite.X = renderPosition.X + info.Position.X + ResPos[i * 2];
                    resourceSprite.Y = renderPosition.Y + info.Position.Y + ResPos[i * 2 + 1];
                    // On a painted bank all wares sort with the pole: in front
                    // of the rail, behind the trees of the next row.
                    resourceSprite.BaseLineOffset = bank + baselineOffset + (bank != 0 && waving != null ? i < 3 ? 2 : -2 : 0);
                    resourceSprite.Visible = true;
                }
                else
                {
                    resources[i]?.Delete();
                    resources[i] = null;
                }
            }
        }
    }
}
