/*
 * Viewport.cs - Viewport GUI component
 *
 * Copyright (C) 2013       Jon Lund Steffensen
 * Copyright (C) 2018-2020  Robert Schneckenhaus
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
using Wimpeltal.Render;
using System;
using System.Collections.Generic;

namespace Wimpeltal.UI
{
    using Data = Data.Data;
    using MapPos = UInt32;

    // The viewport controls the visible part of the map.
    // It transforms and forwards mouse clicks to the game.
    internal class Viewport : GuiObject
    {
        static SpriteInfo[] buildSpriteInfos = null;

        readonly Interface interf = null;
        readonly Map map = null;
        MapDrag drag;
        readonly IRenderLayer buildsLayer = null;
        readonly ILayerSprite[] builds;
        readonly uint buildMarkerRows;
        readonly ILayerSprite[] mapCursorSprites = new ILayerSprite[7];
        readonly record struct MapClick(MapPos Target, bool NewPosition, Serf Carrier, Map.Object Object, PopupBox.Type Popup);
        MapClick? pendingClick;
        internal bool ClickPending => pendingClick != null;
        PopupBox.Type VisiblePopup => interf.PopupBox?.Displayed == true ? interf.PopupBox.Box : PopupBox.Type.None;
        Map.Object cursorObject;
        bool recheckMapCursorSprites = true;
        bool recheckPossibleBuilds = true;
        int updatesSincePossibleBuildsCheck = 0;
        // Check the possible builds every few updates as the map changes (e.g. new flags and buildings).
        const int PossibleBuildsCheckInterval = 10;
        bool showPossibleBuilds = false;

        public bool ShowPossibleBuilds
        {
            get => showPossibleBuilds;
            set
            {
                if (showPossibleBuilds == value)
                    return;

                showPossibleBuilds = value;
                recheckPossibleBuilds = true;
            }
        }

        public void UpdateMapCursor()
        {
            cursorObject = map.GetObject(interf.MapCursorPosition);
            recheckMapCursorSprites = true;
        }

        public Viewport(Interface interf, Map map)
            : base(interf)
        {
            this.interf = interf;
            this.map = map;

            buildsLayer = interf.RenderView.GetLayer(Wimpeltal.Layer.Builds);

            buildMarkerRows = map.RenderMap.NumVisibleRows;
            builds = new ILayerSprite[map.RenderMap.NumVisibleColumns * buildMarkerRows];

            if (buildSpriteInfos == null)
            {
                buildSpriteInfos = new SpriteInfo[22];
                var data = interf.RenderView.DataSource;

                for (uint i = 0; i < 22u; ++i)
                {
                    buildSpriteInfos[i] = data.GetSpriteInfo(Data.Resource.GameObject, 31u + i);
                }

            }

            // create map cursor sprites
            var textureAtlas = TextureAtlasManager.Instance.GetOrCreate(Wimpeltal.Layer.Builds);
            var offset = textureAtlas.GetOffset(31u);
            // Passive site indicators occupy layer zero. Keep the selected tile and
            // its six neighbouring road actions legible when the overview is on.
            mapCursorSprites[0] = interf.RenderView.SpriteFactory.Create(16, 9, offset.X, offset.Y, false, true, 2) as ILayerSprite;
            mapCursorSprites[0].Layer = buildsLayer;
            mapCursorSprites[0].Visible = true;
            offset = textureAtlas.GetOffset(32u);

            for (int i = 1; i < 7; ++i)
            {
                mapCursorSprites[i] = interf.RenderView.SpriteFactory.Create(5, 5, offset.X, offset.Y, false, true, 1) as ILayerSprite;
                mapCursorSprites[i].Layer = buildsLayer;
                mapCursorSprites[i].Visible = true;
            }
        }

        public void CleanUp()
        {
            for (int i = 0; i < builds.Length; ++i)
            {
                builds[i]?.Delete();
                builds[i] = null;
            }

            // destroy map cursor sprites
            for (int i = 0; i < 7; ++i)
            {
                mapCursorSprites[i]?.Delete();
                mapCursorSprites[i] = null;
            }
        }

        // Called periodically when the game progresses. 
        public void Update()
        {
            // update map zoom factor
            if (map?.RenderMap != null && interf?.RenderView != null)
                map.RenderMap.ZoomFactor = 1.0f + interf.RenderView.Zoom * 0.5f;

            // A burning building can disappear while the map cursor is still on its tile.
            if (map.GetObject(interf.MapCursorPosition) != cursorObject)
            {
                interf.UpdateMapCursorPosition(interf.MapCursorPosition);
                recheckPossibleBuilds = true;
            }

            // The possible builds change with the map, e.g. when the player
            // builds something while they are shown (#131).
            if (ShowPossibleBuilds && ++updatesSincePossibleBuildsCheck >= PossibleBuildsCheckInterval)
            {
                updatesSincePossibleBuildsCheck = 0;
                recheckPossibleBuilds = true;
            }

            // view redraw the viewport permanently
            SetRedraw();
        }

        internal readonly record struct CameraPosition(uint Column, uint Row, double OffsetX, double OffsetY);

        internal CameraPosition GetCameraPosition()
        {
            var renderMap = map.RenderMap;
            var (offsetX, offsetY) = renderMap.ScrollRemainder;
            return new CameraPosition(renderMap.ScrollX, renderMap.ScrollY, offsetX, offsetY);
        }

        internal void RestoreCameraPosition(CameraPosition position)
        {
            var renderMap = map.RenderMap;
            renderMap.ScrollTo(position.Column, position.Row);
            renderMap.ScrollByPixels(position.OffsetX, position.OffsetY);
            OnMapScrolled();
        }

        internal bool IsMapPositionVisible(MapPos position) =>
            map.RenderMap.IsTileOnScreen(position, 1.0 + interf.RenderView.Zoom * 0.5,
                visible: interf.RenderView.IsMapPointVisible);

        public void MoveToMapPosition(MapPos position, bool center)
        {
            if (center)
                map.RenderMap.CenterMapPosition(position);
            else
                map.RenderMap.ScrollToMapPosition(position);

            OnMapScrolled();
        }

        protected override void InternalHide()
        {
            base.InternalHide();

            // TODO
        }

        protected override void InternalDraw()
        {
            if (map.RenderMap == null) // no more viewport rendering
                return;

            DrawMapCursor();
        }


        #region Cursor and Builds

        internal bool SiegeSelected { get; set; }

        void DrawMapCursor()
        {
            if (recheckPossibleBuilds)
            {
                if (ShowPossibleBuilds)
                    DrawMapCursorPossibleBuild();
                else
                    ClearMapCursorPossibleBuild();

                recheckPossibleBuilds = false;
            }

            if (recheckMapCursorSprites)
            {
                var position = interf.MapCursorPosition;

                DrawMapCursorSprite(position, 0, interf.GetMapCursorSprite(0));

                var cycle = DirectionCycleCW.CreateDefault();

                foreach (var direction in cycle)
                {
                    DrawMapCursorSprite(map.Move(position, direction), 1 + (int)direction, interf.GetMapCursorSprite(1 + (int)direction));
                }

                recheckMapCursorSprites = false;
            }

            // Hide map cursor sprites if the viewport is not enabled
            foreach (var mapCursorSprite in mapCursorSprites)
            {
                if (mapCursorSprite != null)
                    mapCursorSprite.Visible = Visible && Enabled && !interf.AwaitingTutorialSite && !SiegeSelected;
            }

            RevealCursor(mapCursorSprites[0]?.Visible == true);
        }

        HashSet<Building> hiding = new(), hidingNow = new();
        MapPos revealed = Global.INVALID_MAPPOS;
        long lastReveal;
        int revealAge, revealMisses;
        // Buildings grow, burn and scroll under a resting cursor.
        const int RevealInterval = 8;

        // A building in front of the build cursor becomes see-through, so that the
        // ground, roads and people behind it can be seen.
        void RevealCursor(bool shown)
        {
            if (!interf.RenderView.UseExternalPanel || interf.Game == null) return;
            long now = Environment.TickCount64;
            float elapsed = Math.Clamp(now - lastReveal, 0, 1000);
            lastReveal = now;
            var centre = interf.MapCursorPosition;
            if (!shown || !interf.Ingame)
            {
                hiding.Clear();
                revealed = Global.INVALID_MAPPOS;
            }
            else if (revealed != centre || ++revealAge >= RevealInterval)
            {
                bool moved = revealed != centre;
                revealed = centre;
                revealAge = 0;
                hidingNow.Clear();
                Look(centre);
                // While a road is drawn its next step matters as much.
                if (interf.IsBuildingRoad)
                    foreach (var direction in DirectionCycleCW.CreateDefault())
                        Look(map.Move(centre, direction));
                // One miss can come from sprites that have not followed a scroll yet.
                if (moved || hidingNow.IsSupersetOf(hiding) || ++revealMisses > 1)
                {
                    revealMisses = 0;
                    (hiding, hidingNow) = (hidingNow, hiding);
                }
            }
            interf.Game.AdvanceVeil(hiding, elapsed);

            void Look(MapPos tile)
            {
                var point = map.RenderMap.CoordinateSpace.TileSpaceToViewSpace(tile);
                var shift = !interf.IsBuildingRoad && interf.Game.GetBuildingAtPosition(tile) is { } building
                    ? RoadCurve.Entrance(building) : RoadMarkerShift(tile);
                interf.Game.FindHiding(tile, point.X + shift.X, point.Y + shift.Y, hidingNow);
            }
        }

        void DrawMapCursorSprite(MapPos position, int index, uint spriteIndex)
        {
            var renderPos = map.RenderMap.CoordinateSpace.TileSpaceToViewSpace(position);
            var spriteInfo = buildSpriteInfos[spriteIndex - 31u];
            var textureAtlas = TextureAtlasManager.Instance.GetOrCreate(Wimpeltal.Layer.Builds);

            mapCursorSprites[index].Resize((int)spriteInfo.Width, (int)spriteInfo.Height);
            var shift = RoadMarkerShift(position);
            if (index == 0 && interf.RenderView.UseExternalPanel)
            {
                mapCursorSprites[0].DisplayLayer = 2;
                if (!interf.IsBuildingRoad && interf.Game.GetBuildingAtPosition(position) is { } building)
                {
                    // Pin the selection to the visible threshold, above the foundation.
                    shift = RoadCurve.Entrance(building);
                    mapCursorSprites[0].DisplayLayer = 3;
                }
            }
            mapCursorSprites[index].X = TotalX + renderPos.X + spriteInfo.OffsetX + shift.X;
            mapCursorSprites[index].Y = TotalY + renderPos.Y + spriteInfo.OffsetY + shift.Y;
            mapCursorSprites[index].TextureAtlasOffset = textureAtlas.GetOffset(spriteIndex);
        }

        (int X, int Y) RoadMarkerShift(MapPos tile)
        {
            if (!interf.RenderView.UseExternalPanel || !interf.IsBuildingRoad && map.Paths(tile) == 0 && !map.HasFlag(tile))
                return default;
            var anchor = RoadCurve.Anchor(interf.Game, tile);
            return ((int)MathF.Round(anchor.X), (int)MathF.Round(anchor.Y));
        }

        // Resolve the seven displayed centres together. A finger may land beyond a
        // tile boundary, especially on a slope or beside a curved castle road.
        internal MapPos? PickRoadButton(int x, int y)
        {
            var render = map.RenderMap;
            var (panX, panY) = render.ScrollRemainder;
            var centre = interf.MapCursorPosition;
            double radius = Math.Max(16, 24 / (1 + interf.RenderView.Zoom * .5));
            double best = radius * radius;
            MapPos? hit = null;
            CheckMarker(centre);
            foreach (var direction in DirectionCycleCW.CreateDefault())
                CheckMarker(map.Move(centre, direction));
            return hit;

            void CheckMarker(MapPos tile)
            {
                var point = render.CoordinateSpace.TileSpaceToViewSpace(tile);
                var shift = RoadMarkerShift(tile);
                // The marker artwork is centred two pixels above its ground anchor.
                Check(point.X + shift.X - panX, point.Y + shift.Y - panY - 2);
                foreach (var repeat in render.RepeatOffsets)
                    Check(point.X + shift.X + repeat.X - panX, point.Y + shift.Y + repeat.Y - panY - 2);

                void Check(double px, double py)
                {
                    double distance = (px - x) * (px - x) + (py - y) * (py - y);
                    if (distance >= best) return;
                    best = distance;
                    hit = tile;
                }
            }
        }

        (double X, double Y) cursorGrip;

        // Hold the build cursor and carry it to another tile. The terrain below the
        // pointer counts, not the building drawn over it, so the ground behind the
        // castle can be reached. Returns the cursor's tile, or null if not held.
        internal MapPos? DragCursor(int x, int y, bool start)
        {
            if (!interf.Ingame || !Enabled || interf.IsBuildingRoad || interf.AwaitingTutorialSite ||
                interf.AccessRights != Viewer.Access.Player || interf.Player == null || VisiblePopup != PopupBox.Type.None)
                return null;
            if (start)
            {
                var render = map.RenderMap;
                var (panX, panY) = render.ScrollRemainder;
                var tile = interf.MapCursorPosition;
                var point = render.CoordinateSpace.TileSpaceToViewSpace(tile);
                var shift = interf.RenderView.UseExternalPanel && interf.Game.GetBuildingAtPosition(tile) is { } building
                    ? RoadCurve.Entrance(building) : RoadMarkerShift(tile);
                double radius = Math.Max(16, 24 / (1 + interf.RenderView.Zoom * .5));
                double best = radius * radius;
                bool held = false;
                Check(0, 0);
                foreach (var repeat in render.RepeatOffsets)
                    Check(repeat.X, repeat.Y);
                if (!held) return null;
                pendingClick = null;
                PlaySound(Wimpeltal.Audio.Audio.TypeSfx.Click);
                return tile;

                void Check(int dx, int dy)
                {
                    double gx = point.X + dx + shift.X - panX - x, gy = point.Y + dy + shift.Y - panY - y;
                    double distance = gx * gx + gy * gy;
                    if (distance >= best) return;
                    best = distance;
                    cursorGrip = (gx, gy);
                    held = true;
                }
            }
            var target = PickTile((int)Math.Round(x + cursorGrip.X), (int)Math.Round(y + cursorGrip.Y));
            if (target != interf.MapCursorPosition)
                interf.UpdateMapCursorPosition(target);
            return target;
        }

        // A wide facade can push a road node into the neighbour's hit area.
        // Snap only close to the displaced marker, preserving terrain picking
        // everywhere else, including unmodified Windows graphics.
        internal MapPos PickObject(int x, int y)
        {
            var tile = PickTile(x, y);
            if (!interf.RenderView.UseExternalPanel || interf.IsBuildingRoad || map.HasFlag(tile) ||
                interf.Player?.HasCastle != true) return tile;
            return interf.Game.PickBuilding(tile, x, y);
        }

        internal MapPos PickTile(int x, int y)
        {
            var render = map.RenderMap;
            var tile = render.PickTile(x, y);
            if (!interf.RenderView.UseExternalPanel) return tile;
            var (panX, panY) = render.ScrollRemainder;
            double best = 9 * 9;
            var result = tile;
            foreach (var direction in DirectionCycleCW.CreateDefault())
            {
                uint candidate = map.Move(tile, direction);
                var shift = RoadMarkerShift(candidate);
                if (shift == default) continue;
                var point = render.CoordinateSpace.TileSpaceToViewSpace(candidate);
                Check(0, 0);
                foreach (var repeat in render.RepeatOffsets)
                    Check(repeat.X, repeat.Y);

                void Check(int dx, int dy)
                {
                    double rx = point.X + dx + shift.X - panX - x;
                    double ry = point.Y + dy + shift.Y - panY - y;
                    double distance = rx * rx + ry * ry;
                    // A flag beside its tile stays as easy to hit as any other.
                    if (distance >= (result == tile && map.HasFlag(candidate) ? 12 * 12 : best)) return;
                    best = distance;
                    result = candidate;
                }
            }
            return result;
        }

        void SetBuildSprite(uint column, uint row, MapPos position, int spriteIndex)
        {
            uint index = column * buildMarkerRows + row;
            if (spriteIndex >= 0)
            {
                var textureAtlas = TextureAtlasManager.Instance.GetOrCreate(Wimpeltal.Layer.Builds);
                var offset = textureAtlas.GetOffset((uint)spriteIndex);
                var spriteInfo = buildSpriteInfos[spriteIndex - 31];

                if (builds[index] == null)
                {
                    builds[index] = (ILayerSprite)interf.RenderView.SpriteFactory.Create(spriteInfo.Width, spriteInfo.Height, offset.X, offset.Y, false, true);
                    builds[index].Layer = buildsLayer;
                }
                else
                {
                    builds[index].Resize(spriteInfo.Width, spriteInfo.Height);
                    builds[index].TextureAtlasOffset = offset;
                }

                var renderPos = map.RenderMap.CoordinateSpace.TileSpaceToViewSpace(position);

                // On a road the marker shows where the flag is going to stand.
                var shift = RoadMarkerShift(position);
                builds[index].X = TotalX + renderPos.X + spriteInfo.OffsetX + shift.X;
                builds[index].Y = TotalY + renderPos.Y + spriteInfo.OffsetY + shift.Y;
                builds[index].Visible = true;
            }
            else
            {
                if (builds[index] != null)
                    builds[index].Visible = false;
            }
        }

        readonly SeaSigns seaSigns = new();

        void ClearMapCursorPossibleBuild()
        {
            seaSigns.Forget();
            for (uint row = 0; row < map.RenderMap.NumVisibleRows; ++row)
            {
                for (uint column = 0; column < map.RenderMap.NumVisibleColumns; ++column)
                {
                    SetBuildSprite(column, row, 0u, -1);
                }
            }
        }

        void DrawMapCursorPossibleBuild()
        {
            var game = interf.Game;
            var columnStart = map.RenderMap.GetMapOffset();
            seaSigns.Begin(game);
            var drawnPositions = map.RenderMap.RepeatOffsets.Count == 0 ? null : new System.Collections.Generic.HashSet<MapPos>();

            for (uint column = 0; column < map.RenderMap.NumVisibleColumns; ++column)
            {
                bool down = map.RenderMap.ScrollY % 2 == 0;
                var position = columnStart;

                for (uint row = 0; row < map.RenderMap.NumVisibleRows; ++row)
                {
                    int sprite = -1;
                    if (drawnPositions?.Add(position) != false)
                    {
                        var possibility = Interface.ClassifyBuildSite(game, position, interf.Player);
                        if (possibility != Interface.BuildPossibility.Flag)
                            sprite = possibility == Interface.BuildPossibility.Large && buildSpriteInfos[^1] != null && seaSigns.Fits(position, interf.Player)
                                ? SeaSigns.Marker : Interface.BuildSiteMarker(possibility);
                    }

                    SetBuildSprite(column, row, position, sprite);

                    if (down)
                        position = map.MoveDown(position);
                    else
                        position = map.MoveDownRight(position);

                    down = !down;
                }

                columnStart = map.MoveRight(columnStart);
            }
        }

        #endregion


        public override bool HandleEvent(Event.EventArgs e)
        {
            if (!Enabled || !Displayed)
            {
                return false;
            }

            bool result = false;

            switch (e.Type)
            {
                case Event.Type.Click:
                    if (e.Button == Event.Button.Left)
                        result = HandleClickLeft(e.X, e.Y, false);
                    break;
                case Event.Type.DelayedClick:
                    if (e.Button == Event.Button.Left)
                        result = HandleClickLeft(e.X, e.Y, true);
                    break;
                case Event.Type.Drag:
                    result = HandleDrag(e.X, e.Y, e.Dx, e.Dy, e.Button);
                    break;
                case Event.Type.DoubleClick:
                    result = HandleDoubleClick(e.X, e.Y, e.Button);
                    break;
                case Event.Type.SpecialClick:
                    result = HandleDoubleClick(e.X, e.Y, e.Button, specialClick: true);
                    break;
                case Event.Type.KeyPressed:
                    result = HandleKeyPressed((char)e.Dx, e.Dy);
                    break;
                case Event.Type.SystemKeyPressed:
                    result = HandleSystemKeyPressed((Event.SystemKey)e.Dx, e.Dy);
                    break;
                default:
                    break;
            }

            return result;
        }

        protected override bool HandleClickLeft(int x, int y, bool delayed)
        {
            if (!interf.Ingame)
                return false;

            if (delayed)
            {
                // The camera may have moved during the double-click interval. A
                // road click is already complete, even if it ended road mode.
                if (pendingClick is not { } click)
                    return true;
                pendingClick = null;
                var target = click.Target;
                // Do not act on a new menu or object produced by a keyboard shortcut.
                if (interf.IsBuildingRoad || VisiblePopup != click.Popup ||
                    (click.Carrier == null && (map.GetObject(target) != click.Object ||
                        (interf.RenderView.SelectMapTileOnPress && interf.MapCursorPosition != target))))
                    return true;

                // if clicked into the viewport, close notifications and other popups
                interf.CloseMessage();
                interf.ClosePopup();

                if (click.Carrier is { } carrier)
                {
                    if (interf.Player?.Index == carrier.Player && interf.Game.GetSerf(carrier.Index) == carrier)
                    {
                        interf.OpenCarrierPopup(carrier);
                        PlaySound(Wimpeltal.Audio.Audio.TypeSfx.Click);
                    }
                    return true;
                }

                if (interf.Game.GetBuildingAtPosition(target) is { } building)
                {
                    OpenBuilding(building, specialClick: false);
                    return true;
                }

                // A flag stays selectable for road building and demolition.
                // Its transport details are available via the context click.
                if (interf.AccessRights == Viewer.Access.Player && interf.Game.TakesOrders(interf.Player) &&
                    interf.GetOption(Option.FastBuilding) && !click.NewPosition &&
                    interf.MapCursorPosition == target)
                {
                    if (!interf.Player.HasCastle)
                    {
                        if (interf.Game.CanBuildCastle(target, interf.Player))
                            interf.BuildCastle();
                    }
                    else if (map.HasFlag(target))
                        interf.BuildRoadBegin();
                    else if (interf.Game.CanBuildAnyBuilding(target, interf.Player))
                    {
                        if (interf.Game.CanBuildMine(target))
                            interf.OpenPopup(PopupBox.Type.MineBuilding);
                        else
                            interf.OpenPopup(interf.Game.CanBuildLarge(target) ? PopupBox.Type.BasicBldFlip : PopupBox.Type.BasicBld);
                    }
                    else if (interf.Game.CanBuildFlag(target, interf.Player))
                        interf.BuildFlag();
                }
                else if (click.NewPosition && !interf.RenderView.SelectMapTileOnPress)
                {
                    interf.UpdateMapCursorPosition(target);
                    PlaySound(Wimpeltal.Audio.Audio.TypeSfx.Click);
                }

                return true;
            }

            var mapPosition = PickObject(x, y);
            pendingClick = null;
            if (!interf.IsBuildingRoad)
            {
                var hit = interf.AccessRights == Viewer.Access.Player && interf.Player != null
                    ? interf.Game.GetCarrierAtViewPosition(x, y, interf.Player)
                    : null;
                bool moved = interf.AwaitingTutorialSite || interf.MapCursorPosition != mapPosition;
                pendingClick = new MapClick(mapPosition, moved, hit, map.GetObject(mapPosition), VisiblePopup);
                if (interf.RenderView.SelectMapTileOnPress && moved && hit == null)
                {
                    interf.UpdateMapCursorPosition(mapPosition);
                    if (!map.HasBuilding(mapPosition))
                        PlaySound(Wimpeltal.Audio.Audio.TypeSfx.Click);
                }
                return true;
            }

            if (!interf.RenderView.UseExternalPanel)
                return TraceRoad(mapPosition);

            // Own roads and flags remain direct destinations. A missed button
            // cancels the preview without selecting or activating the tile below.
            if ((map.HasFlag(mapPosition) || map.Paths(mapPosition) != 0) &&
                map.Distance(interf.MapCursorPosition, mapPosition) > 1 && TraceRoad(mapPosition))
                return true;
            if (PickRoadButton(x, y) is { } marker && marker != interf.MapCursorPosition)
                return TraceRoad(marker);
            interf.BuildRoadEnd();
            return true;
        }

        bool TraceRoad(MapPos mapPosition)
        {
            if (interf.AccessRights == Viewer.Access.Player &&
                FindRoadRoute(interf.Player, interf.GetBuildingRoad(), mapPosition) is { } route)
            {
                bool joined = route.Length > 0 && interf.ExtendRoad(route) == 1;
                PlaySound(joined ? Wimpeltal.Audio.Audio.TypeSfx.Accepted : Wimpeltal.Audio.Audio.TypeSfx.NotAccepted);
                return true;
            }

            int distanceX = map.DistanceX(interf.MapCursorPosition, mapPosition) + 1;
            int distanceY = map.DistanceY(interf.MapCursorPosition, mapPosition) + 1;
            Direction direction;

            if (distanceX == 0)
            {
                if (distanceY == 1)
                {
                    direction = Direction.Left;
                }
                else if (distanceY == 0)
                {
                    direction = Direction.UpLeft;
                }
                else
                {
                    return false;
                }
            }
            else if (distanceX == 1)
            {
                if (distanceY == 2)
                {
                    direction = Direction.Down;
                }
                else if (distanceY == 0)
                {
                    direction = Direction.Up;
                }
                else
                {
                    return false;
                }
            }
            else if (distanceX == 2)
            {
                if (distanceY == 1)
                {
                    direction = Direction.Right;
                }
                else if (distanceY == 2)
                {
                    direction = Direction.DownRight;
                }
                else
                {
                    return false;
                }
            }
            else
            {
                return false;
            }

            if (interf.BuildRoadIsValidDirection(direction))
            {
                var road = interf.GetBuildingRoad();

                if (road.IsUndo(direction))
                {
                    // Delete existing path
                    int result = interf.RemoveRoadSegment();

                    if (result < 0)
                    {
                        PlaySound(Wimpeltal.Audio.Audio.TypeSfx.NotAccepted);
                    }
                    else
                    {
                        PlaySound(Wimpeltal.Audio.Audio.TypeSfx.Click);
                    }

                    if (!interf.GetBuildingRoad().Valid)
                        interf.BuildRoadBegin();
                }
                else
                {
                    // Build new road segment
                    int result = interf.BuildRoadSegment(direction, map.Paths(mapPosition) != 0);

                    if (result < 0)
                    {
                        PlaySound(Wimpeltal.Audio.Audio.TypeSfx.NotAccepted);
                    }
                    else if (result == 0)
                    {
                        PlaySound(Wimpeltal.Audio.Audio.TypeSfx.Click);
                    }
                    else
                    {
                        PlaySound(Wimpeltal.Audio.Audio.TypeSfx.Accepted);
                    }
                }
            }

            return true;
        }

        // Leave adjacent tiles to manual tracing, including undo at the starting flag.
        internal static Road FindRoadRoute(Player player, Road current, MapPos target)
        {
            var map = player.Game.Map;
            if (target == current.StartPosition || map.Distance(current.EndPosition, target) <= 1)
                return null;

            // A distant click can finish at a flag or make a junction. Empty
            // ground still uses manual tracing and never creates a flag here.
            if (map.HasFlag(target) ? player.Game.GetFlagAtPosition(target)?.Player != player.Index
                : map.Paths(target) == 0 || !player.Game.CanBuildFlag(target, player))
                return null;

            return Pathfinder.FindShortestPath(map, current.EndPosition, target, current, endThere: true,
                joinOwner: player.Index);
        }

        protected override bool HandleDoubleClick(int x, int y, Event.Button button) => HandleDoubleClick(x, y, button, specialClick: false);

        bool HandleDoubleClick(int x, int y, Event.Button button, bool specialClick)
        {
            if (!interf.Ingame)
                return false;

            if (button == Event.Button.Right && interf.GetOption(Option.FastMapClick))
            {
                // Perform fast map click
                interf.PanelBar.ToggleMiniMap();
                return true;
            }

            if (button != Event.Button.Left)
                return false;

            pendingClick = null;
            // if clicked into the viewport, close notifications and other popups
            interf.CloseMessage();
            interf.ClosePopup();

            var mapPosition = PickObject(x, y);
            var player = interf.Player;

            if (interf.IsBuildingRoad)
            {
                if (mapPosition != interf.MapCursorPosition)
                {
                    var roadEndPosition = interf.GetBuildingRoad().EndPosition;
                    var road = FindRoadRoute(player, interf.GetBuildingRoad(), mapPosition) ??
                        Pathfinder.FindShortestPath(map, roadEndPosition, mapPosition, interf.GetBuildingRoad(), endThere: true);

                    if (road.Length != 0)
                    {
                        int result = interf.ExtendRoad(road);

                        if (result < 0)
                        {
                            PlaySound(Wimpeltal.Audio.Audio.TypeSfx.NotAccepted);
                        }
                        else if (result == 1)
                        {
                            PlaySound(Wimpeltal.Audio.Audio.TypeSfx.Accepted);
                        }
                        else
                        {
                            interf.UpdateMapCursorPosition(interf.GetBuildingRoad().EndPosition);

                            if (mapPosition == interf.MapCursorPosition && (interf.Game.Online == null ? interf.Game.BuildFlag(mapPosition, player) : interf.Game.CanBuildFlag(mapPosition, player)))
                            {
                                if (interf.Viewer is ClientViewer clientViewer)
                                    clientViewer.SendUserAction(Network.UserActionData.CreatePlaceFlagUserAction(Network.Global.SpontaneousMessage, interf.Game, interf.MapCursorPosition));
                                else if (interf.Viewer.ViewerType == Viewer.Type.Server)
                                    interf.Server.GameDirty = true;

                                if (!interf.BuildRoad())
                                    interf.UpdateMapCursorPosition(interf.GetBuildingRoad().EndPosition);
                            }
                            else
                            {
                                PlaySound(Wimpeltal.Audio.Audio.TypeSfx.NotAccepted);
                            }
                        }
                    }
                    else
                    {
                        PlaySound(Wimpeltal.Audio.Audio.TypeSfx.NotAccepted);
                    }
                }
                else
                {
                    bool result = interf.Game.Online == null ? interf.Game.BuildFlag(interf.MapCursorPosition, player) : interf.Game.CanBuildFlag(interf.MapCursorPosition, player);

                    if (result)
                    {
                        if (interf.Viewer is ClientViewer clientViewer)
                            clientViewer.SendUserAction(Network.UserActionData.CreatePlaceFlagUserAction(Network.Global.SpontaneousMessage, interf.Game, interf.MapCursorPosition));
                        else if (interf.Viewer.ViewerType == Viewer.Type.Server)
                            interf.Server.GameDirty = true;

                        if (!interf.BuildRoad())
                            interf.UpdateMapCursorPosition(interf.GetBuildingRoad().EndPosition);
                    }
                    else
                    {
                        PlaySound(Wimpeltal.Audio.Audio.TypeSfx.NotAccepted);
                    }
                }
            }
            else
            {
                if (interf.Game.GetBuildingAtPosition(mapPosition) is { } building)
                {
                    OpenBuilding(building, specialClick);
                    return true;
                }

                interf.UpdateMapCursorPosition(mapPosition);
                if (interf.Game.GetFlagAtPosition(mapPosition) is { } flag && flag.Player == player?.Index)
                {
                    player.SelectedObjectIndex = flag.Index;
                    interf.OpenPopup(PopupBox.Type.TransportInfo);
                }
                PlaySound(Wimpeltal.Audio.Audio.TypeSfx.Click);
            }

            return true;
        }

        void OpenBuilding(Building building, bool specialClick)
        {
            var player = interf.Player;
            if (player == null)
                return;

            interf.UpdateMapCursorPosition(building.Position);
            var menu = BuildingMenu(player, building, interf.AccessRights, specialClick);
            if (menu == PopupBox.Type.None)
            {
                PlaySound(Wimpeltal.Audio.Audio.TypeSfx.NotAccepted);
                return;
            }

            if (menu != PopupBox.Type.StartAttack)
                player.SelectedObjectIndex = building.Index;
            interf.OpenPopup(menu);
            PlaySound(menu == PopupBox.Type.StartAttack
                ? Wimpeltal.Audio.Audio.TypeSfx.Accepted : Wimpeltal.Audio.Audio.TypeSfx.Click);
        }

        internal static PopupBox.Type BuildingMenu(Player player, Building building, Viewer.Access access, bool specialClick)
        {
            if (building.IsBurning)
                return PopupBox.Type.None;

            if (access == Viewer.Access.Player && building.Player != player.Index)
            {
                // Preparing the selection never sends knights. The menu confirms the order.
                return (building.IsColonySite || building.IsDone && (building.IsMilitary() || building.IsOpenHarbour)) && player.PrepareAttack(building.Position)
                    ? PopupBox.Type.StartAttack : PopupBox.Type.None;
            }

            return building.BuildingType switch
            {
                Building.Type.Castle => specialClick && access == Viewer.Access.Player
                    ? PopupBox.Type.ResourceDirections : PopupBox.Type.CastleResources,
                _ when !building.IsDone => PopupBox.Type.OrderedBld,
                Building.Type.Residence => PopupBox.Type.Residence,
                Building.Type.TrainingArena => PopupBox.Type.TrainingArena,
                Building.Type.Stock => building.IsActive ? PopupBox.Type.CastleResources : PopupBox.Type.None,
                Building.Type.Hut or Building.Type.Tower or Building.Type.Fortress => PopupBox.Type.Defenders,
                Building.Type.StoneMine or Building.Type.CoalMine or Building.Type.IronMine or Building.Type.GoldMine
                    => PopupBox.Type.MineOutput,
                _ => PopupBox.Type.BuildingStock
            };
        }

        internal struct MapDrag
        {
            int remainingX;
            int remainingY;

            public (int X, int Y) Move(int dx, int dy)
            {
                remainingX += dx;
                remainingY += dy;
                int columns = remainingX / RenderMap.TILE_WIDTH;
                int rows = remainingY / RenderMap.TILE_HEIGHT;
                remainingX %= RenderMap.TILE_WIDTH;
                remainingY %= RenderMap.TILE_HEIGHT;
                return (columns, rows);
            }
        }

        internal void ResetDrag() => drag = default;

        protected override bool HandleDrag(int x, int y, int dx, int dy, Event.Button button)
        {
            if (!interf.Ingame)
                return false;

            if (button != Event.Button.Right)
                return false;

            if (interf.RenderView.UsePixelMapDrag)
            {
                // Match pointer speed at every zoom and move the view opposite the old drag.
                const double gain = 1.6; // Interface.HandleEvent already accounts for zoom.
                double direction = interf.GetOption(Option.InvertScrolling) ? 1 : -1;
                ScrollMapByPixels(direction * gain * dx, direction * gain * dy);
                return true;
            }

            var (scrollX, scrollY) = drag.Move(dx, dy);

            if (interf.GetOption(Option.InvertScrolling))
                ScrollMap(-scrollX, -scrollY);
            else
                ScrollMap(scrollX, scrollY);
            return true;
        }

        internal void ScrollMap(int columns, int rows)
        {
            if (columns == 0 && rows == 0)
                return;

            map.Scroll(columns, rows);
            OnMapScrolled();
        }

        internal void ScrollMapByPixels(double dx, double dy)
        {
            if (map.RenderMap.ScrollByPixels(dx, dy))
                OnMapScrolled();
        }

        void OnMapScrolled()
        {
            interf.UpdateMinimap();
            recheckMapCursorSprites = true;
            recheckPossibleBuilds = true;
        }
    }
}
