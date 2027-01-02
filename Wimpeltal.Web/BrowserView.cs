using Wimpeltal.Audio;
using Wimpeltal.Data;
using Wimpeltal.Render;
using RenderColor = Wimpeltal.Render.Color;
using Wimpeltal.UI;
using Button = Wimpeltal.Event.Button;
using EventArgs = Wimpeltal.Event.EventArgs;
using EventHandler = Wimpeltal.Event.EventHandler;
using Texture = Wimpeltal.Render.Texture;

namespace Wimpeltal.Web;

internal sealed partial class BrowserView : IRenderView, IAudioInterface, ISpriteFactory, ITriangleFactory,
    IColoredRectFactory, IMinimapTextureFactory, IAudioFactory
{
    readonly List<(uint Tick, uint Tile, Resource.Type Good, System.Numerics.Vector2 Offset, int Drop)> goodsEffects = new();
    bool newDelivery;
    long nextDeliverySound;
    Game castleFireGame;
    bool? ownCastleFire;

    // A loaded game can lose its castle in the first update, before the first
    // map frame attaches the handlers for walkers and dropped goods.
    void ListenForCastleFire(Game game)
    {
        if (game == castleFireGame) return;
        if (castleFireGame != null) castleFireGame.CastleCaughtFire -= OnCastleFire;
        castleFireGame = game;
        ownCastleFire = null;
        if (game != null) game.CastleCaughtFire += OnCastleFire;
    }

    void OnCastleFire(uint owner)
    {
        if (gui.ActiveViewer.MainInterface?.Player is not { } player) return;
        // Several castles can fall together when a border recedes. The loss of
        // our own takes priority over overlapping calls from other realms.
        ownCastleFire = ownCastleFire == true || owner == player.Index;
    }

    void OnBonusDelivery(uint tile, Resource.Type good)
    {
        goodsEffects.Add((RoadGame.SimulationTicks, tile, good, default, 0));
        newDelivery = true;
    }

    void OnGoodsDropped(uint tile, System.Numerics.Vector2 offset, Resource.Type good, Resource.Type second)
    {
        if (RoadGame.Online is { } match && match.Tick < match.ReplayUntil) return;
        goodsEffects.Add((RoadGame.SimulationTicks, tile, good, offset, 1));
        if (second != Resource.Type.None) goodsEffects.Add((RoadGame.SimulationTicks, tile, second, offset, -1));
    }

    void DrawDeliveries(BrowserLayer objects, float scale, bool paused)
    {
        if (RoadGame?.Map.RenderMap is not { } render) return;
        var screen = VirtualScreen.Size;
        float gain = 0;
        for (int i = goodsEffects.Count - 1; i >= 0; --i)
        {
            var (tick, tile, good, offset, drop) = goodsEffects[i];
            uint age = unchecked(RoadGame.SimulationTicks - tick);
            if (age >= (drop == 0 ? 70u : Game.DropDuration))
            {
                goodsEffects.RemoveAt(i);
                continue;
            }
            var (x, y) = render.CoordinateSpace.ViewCoordinates(tile);
            for (int n = -1; n < render.RepeatOffsets.Count; ++n)
            {
                float px = x + offset.X, py = y + offset.Y;
                if (n >= 0)
                {
                    px += render.RepeatOffsets[n].X;
                    py += render.RepeatOffsets[n].Y;
                }
                float sx = px * scale + MapScreenX, sy = py * scale + MapScreenY;
                if (sx < CropX || sy < CropY || sx > screen.Width - CropX || sy > screen.Height - CropY) continue;
                if (drop != 0)
                {
                    objects.DrawDroppedGood(good, sx, sy, scale, .05f + (py + 4) * .00001f, age, drop);
                    continue;
                }
                objects.DrawBonusGood(good, sx, sy, scale, .05f + (py + 14) * .00001f, age / 70f);
                if (newDelivery && age < 15)
                {
                    float dx = 2 * sx / screen.Width - 1, dy = 2 * sy / screen.Height - 1;
                    gain = Math.Max(gain, 1 - dx * dx - dy * dy);
                }
            }
        }
        newDelivery = false;
        if (!paused && gain > 0 && Environment.TickCount64 >= nextDeliverySound)
        {
            audio.GetSoundPlayer().PlayTrack((int)Wimpeltal.Audio.Audio.TypeSfx.BonusDelivery, .65f * gain);
            nextDeliverySound = Environment.TickCount64 + 450;
        }
    }

    const float MaxZoom = 4;
    internal readonly PassingLanes Lanes = new();
    readonly SortedDictionary<Layer, IRenderLayer> layers = new();
    readonly BrowserTexture minimap = new(128, 128);
    readonly BrowserAudio audio;
    readonly Gui gui;

    internal static async Task<BrowserView> Create(WebAssets data)
    {
        // Give the browser a turn between CPU-heavy groups. The setup menu
        // can receive input while the atlas manager is still being populated.
        long nextBreak = Environment.TickCount64;
        Task Pause()
        {
            long now = Environment.TickCount64;
            if (now < nextBreak) return Task.CompletedTask;
            nextBreak = now + 32;
            return Task.Delay(1);
        }
        TextureAtlasManager.RegisterFactory(new BrowserAtlasFactory());
        var atlases = TextureAtlasManager.Instance;
        // Finish the largest sheet before painting any terrain or buildings.
        // This lets the next group reuse the same WebAssembly heap pages.
        await Task.Delay(1);
        await atlases.AddWorkers(data, Pause);
        await Task.Delay(1);
        await data.AddAlternateWorkerArtwork(atlases, Pause);
        if (BrowserInterop.AtlasLimit() > 4096) GC.Collect();
        await data.AddCombatArtwork(atlases, Pause);
        data.ReleaseWorkerCache();
        BrowserInterop.FinishWorkerArt();
        data.ReleasePaintingCache();
        GC.Collect();
        await Task.Delay(1);
        atlases.GetOrCreate(Layer.Serfs);
        GC.Collect();
        await Task.Delay(1);
        await atlases.AddWorld(data, includeWorkers: false, Pause);
        // WASM memory can grow but cannot shrink. Finish each group before
        // generating the next. Only these layers receive more sprites later.
        foreach (var layer in Enum.GetValues<Layer>())
            if (layer is not (Layer.None or Layer.Serfs or Layer.Minimap or Layer.Waves or Layer.Objects or Layer.Buildings or Layer.GuiBuildings or Layer.Gui or Layer.GuiFont))
                atlases.GetOrCreate(layer);
        GC.Collect();
        await Task.Delay(1);
        await data.AddBuildingArtwork(atlases, Pause);
        data.ReleasePaintingCache();
        await Pause();
        atlases.GetOrCreate(Layer.Objects);
        atlases.GetOrCreate(Layer.Buildings);
        GC.Collect();
        // Reuse the world artwork's heap pages for the interface. Its
        // temporary paintings must not coexist with the buildings' source art.
        await Task.Delay(1);
        atlases.AddInterface(data);
        data.ReleasePaintingCache();
        await Pause();
        atlases.GetOrCreate(Layer.Gui);
        atlases.GetOrCreate(Layer.GuiFont);
        WebAssets.AddShoreArtwork(atlases);
        await Task.Delay(1);
        return new BrowserView(data);
    }

    BrowserView(WebAssets data)
    {
        DataSource = data;
        audio = new BrowserAudio();
        var atlases = TextureAtlasManager.Instance;
        foreach (var layer in Enum.GetValues<Layer>())
        {
            if (layer == Layer.None)
                continue;

            var texture = layer == Layer.Minimap ? minimap : atlases.GetOrCreate(layer).Texture;
            AddLayer(Create(layer, texture, colorOverlay: null));
        }
        minimap.Upload(new byte[128 * 128 * 4]);
        gui = new Gui(this, this);
    }

    public bool SelectMapTileOnPress => true;
    public bool ShowInitialCastleSites => true;
    public bool UseExternalPanel => true;
    public bool IsMapPointVisible(double x, double y) => BrowserInterop.IsMapPointVisible(x, y);
    public bool UsePixelMapDrag => true;
    public bool UseExternalPopupMenus => true;
    public int UnlockedMissions => BrowserInterop.UnlockedMissions();
    public void RememberMission(int number) => BrowserInterop.RememberMission(number);
    public GuiScaling InterfaceScaling => new(VirtualScreen.Size, 1.50f);
    public int BuildMarkerClipBottom => gui.BuildMarkerClipBottom;
    public Rect VirtualScreen { get; } = new(0, 0, 960, 640);
    public DataSource DataSource { get; }
    public ISpriteFactory SpriteFactory => this;
    public ITriangleFactory TriangleFactory => this;
    public IColoredRectFactory ColoredRectFactory => this;
    public IMinimapTextureFactory MinimapTextureFactory => this;
    public IAudioFactory AudioFactory => this;
    public Wimpeltal.Audio.Audio GetAudio() => audio;
    public float Zoom { get; private set; }
    public float MapScreenX { get; private set; }
    internal (int X, int Y) GroundOrigin { get; private set; }
    internal Game RoadGame { get; private set; }
    public float MapScreenY { get; private set; }

    float AlignMap()
    {
        float scale = 1 + Zoom * 0.5f;
        var (scrollX, scrollY) = gui.GetPixelAlignedMapScroll(scale, scale);
        MapScreenX = (1 - scale) * VirtualScreen.Size.Width / 2 - (float)scrollX * scale;
        MapScreenY = (1 - scale) * VirtualScreen.Size.Height / 2 - (float)scrollY * scale;
        return scale;
    }
    public bool Fullscreen { get => fullscreen; set => BrowserInterop.Fullscreen(value); }
    bool fullscreen;
    string gameMenu = "";
    int menuDemolitionType;
    int menuWinner = -1;
    long nextProductionUpdate;
    bool siegeMusic;

    public event EventHandler Click, DoubleClick, SpecialClick, Drag, KeyPress, SystemKeyPress, StopDrag, Wheel;
    public event System.EventHandler ZoomChanged;

    public void SetZoom(float zoom)
    {
        zoom = Math.Clamp(zoom, 0, MaxZoom);
        if (Zoom == zoom)
            return;
        Zoom = zoom;
        audio.ZoomGain = Wimpeltal.Audio.Audio.GetZoomEffectGain(zoom, MaxZoom);
        ZoomChanged?.Invoke(this, System.EventArgs.Empty);
        KeepOnIsland();
    }

    public void ResetZoom() => SetZoom(0);
    public void SetFullscreenState(bool value) => fullscreen = value;
    public Position ScreenToView(Position position) => new(position);
    public Size ScreenToView(Size size) => new(size);
    public Rect ScreenToView(Rect rect) => new(rect);
    public void SetCursorPosition(int x, int y) { } // The browser draws the pointer.
    public void Resize(int width, int height) { } // CSS fits the fixed virtual resolution.
    public void Close() => GameManager.Instance.CloseGame();

    int keyboardX, keyboardY;
    readonly System.Diagnostics.Stopwatch frameClock = System.Diagnostics.Stopwatch.StartNew();
    readonly System.Diagnostics.Stopwatch tabClock = new();
    bool tabShortcut, tabReturns;

    public void Keyboard(int x, int y, int tabAction)
    {
        if (tabAction is 1 or 2 or 5) GameManager.Instance.ContinuePlaying();
        AdvanceKeyboard();
        keyboardX = x;
        keyboardY = y;
        switch (tabAction)
        {
            case 1: // Plain Tab
            case 2: // Shift+Tab
                tabReturns = tabAction == 1 && gui.CanReturnFromMessageWithTab;
                tabShortcut = tabReturns || (tabAction == 1 && gui.CanUseTabShortcut);
                tabClock.Restart();
                break;
            case 3: // Released without modifiers
                bool tapped = tabClock.IsRunning && tabShortcut && tabClock.Elapsed < Gui.TabHoldThreshold;
                tabClock.Reset();
                if (tapped)
                    gui.HandleTabShortcut(tabReturns);
                break;
            case 4: // Cancel on blur or modifier
                tabClock.Reset();
                break;
            case 5: // Ctrl+Tab
                tabClock.Reset();
                gui.HandleTabShortcut(true);
                break;
        }
        UpdateKeyboard(0);
    }

    void UpdateKeyboard(double seconds) => gui.UpdateKeyboardControls(keyboardX, keyboardY,
        tabClock.IsRunning && tabClock.Elapsed >= Gui.TabHoldThreshold, seconds);

    void AdvanceKeyboard()
    {
        UpdateKeyboard(frameClock.Elapsed.TotalSeconds);
        frameClock.Restart();
    }

    internal bool LowDetail { get; private set; }
    internal bool ShowShadows { get; private set; }
    public bool TracksWalkersOnGround => !LowDetail;
    internal int CropX { get; private set; }
    internal int CropY { get; private set; }

    internal bool Paused => gui.IsGamePaused;
    public void Render() => Render(2, false, 0, 0);

    public void Render(int quality, bool weak, int cropX, int cropY)
    {
        LowDetail = quality == 0;
        ShowShadows = quality >= 2;
        var art = (WebAssets)DataSource;
        art.TurnFrame = new(unchecked(art.TurnFrame.Index + 1), Environment.TickCount);
        art.FineTurns = quality >= 2 && art.HasTurnArt;
        CropX = cropX;
        CropY = cropY;
        KeepOnIsland();
        if (gui.ActiveViewer.MainInterface is { } active)
        {
            active.SetWebSpeedLimit(quality, weak);
            active.GameInitBox?.SetDeviceLimit(weak);
            if (active.Game != null) active.Game.RoundRoadCorners = !LowDetail;
        }
        AdvanceKeyboard();
        FollowShip();
        // A game that is no longer the interface's game (quit, loaded over,
        // replaced by the next one) must not stay reachable from web state:
        // on phones the old and the new game would share peak memory.
        ReleaseOldGame(gui.ActiveViewer.MainInterface?.Game);
        ListenForCastleFire(gui.ActiveViewer.MainInterface is { Ingame: true } playing ? playing.Game : null);
        // The chronicle sees a newly loaded game before its first update runs.
        if (gui.ActiveViewer.MainInterface is { } before)
            UpdateChronicle(before.GameInitBox?.Displayed == true ? null : before);
        gui.Draw();
        float scale = AlignMap();
        var ui = gui.ActiveViewer.MainInterface;
        bool menu = ui?.GameInitBox?.Displayed == true;
        // Map's == compares every tile of two maps. Here only the identity counts,
        // and this runs for each drawn frame.
        bool newMap = !ReferenceEquals(RoadGame?.Map, ui?.Game?.Map);
        var nextRoadGame = menu ? null : ui?.Game;
        if (RoadGame != nextRoadGame)
        {
            ForgetBridgeTaps();
            if (RoadGame != null)
            {
                RoadGame.ArcherFell -= OnArcherFall;
                RoadGame.CaravanFell -= OnCaravanFall;
                RoadGame.BonusDelivered -= OnBonusDelivery;
                RoadGame.GoodsDropped -= OnGoodsDropped;
            }
            if (nextRoadGame != null)
            {
                nextRoadGame.ArcherFell += OnArcherFall;
                nextRoadGame.CaravanFell += OnCaravanFall;
                nextRoadGame.BonusDelivered += OnBonusDelivery;
                nextRoadGame.GoodsDropped += OnGoodsDropped;
            }
            ListenForCastleFire(nextRoadGame);
            goodsEffects.Clear();
            fallenArchers.Clear();
            art.ArcherStrikes.Clear();
            art.Escorts.Clear();
            fallenCaravans.Clear();
            bowWalkers.Clear();
            lastBowTick = nextRoadGame?.SimulationTicks ?? 0;
            lastSiegeTick = lastBowTick;
        }
        bool changedGame = RoadGame != nextRoadGame;
        RoadGame = nextRoadGame;
        if (changedGame) ShowHomeIsland(ui);
        UpdateAdvisor(ui, changedGame);
        GroundOrigin = !menu && ui?.Game?.Map?.RenderMap is { } map
            ? ((int)map.ScrollX * RenderMap.TILE_WIDTH, (int)map.ScrollY * RenderMap.TILE_HEIGHT)
            : default;
        UpdateHud(ui);
        UpdateChronicle(menu ? null : ui);
        UpdateSurveys(RoadGame, RoadGame == null ? null : ui.Player);
        UpdateTutorialGuide(menu ? null : ui);
        string nextGameMenu = menu && choosingSave ? "load" : ui?.PopupBox?.ExternalMenu ?? "";
        int demolitionType = nextGameMenu.Length == 0 ? 0 : ui?.PopupBox?.DemolitionType ?? 0;
        // A team can finish while a fallen player's watch dialog is open.
        int winner = nextGameMenu == "result" ? ui.Game.WinningPlayer : -1;
        if (gameMenu != nextGameMenu || menuDemolitionType != demolitionType || menuWinner != winner)
        {
            gameMenu = nextGameMenu;
            menuDemolitionType = demolitionType;
            menuWinner = winner;
            var color = menu ? null : ui?.Player?.Color;
            BrowserInterop.ShowGameMenu(gameMenu, color == null ? -1 : color.Red << 16 | color.Green << 8 | color.Blue,
                demolitionType, ui?.PopupBox?.FlagEffect ?? "");
            nextOverviewUpdate = 0;
            nextProductionUpdate = 0;
        }
        UpdateOverview(menu ? null : ui);
        if (gameMenu == "report" && Environment.TickCount64 >= nextProductionUpdate)
        {
            UpdateRealmReport(ui);
            nextProductionUpdate = Environment.TickCount64 + 500;
        }
        if (gameMenu == "local-stocks" && Environment.TickCount64 >= nextProductionUpdate)
        {
            var counts = ui.PopupBox.StockCounts(out var ranks, out bool warehouse);
            BrowserInterop.StockCounts(counts, ranks, warehouse);
            nextProductionUpdate = Environment.TickCount64 + 500;
        }
        if (gameMenu == "people" && Environment.TickCount64 >= nextProductionUpdate)
        {
            BrowserInterop.WorkforceCounts(ui.PopupBox.WorkforceCounts());
            nextProductionUpdate = Environment.TickCount64 + 500;
        }
        bool options = menu && ui.PopupBox is { Displayed: true, Box: PopupBox.Type.GameInitOptions
            or PopupBox.Type.ExtendedGameInitOptions or PopupBox.Type.GameInitScrollOptions };
        BrowserInterop.BeginFrame(menu, menu && ui.GameInitBox.ShowsPlayerBars && ui.PopupBox?.Displayed != true,
            options, menu ? ui.GameInitBox.SetupSelection : 0, (int)GameInfo.GetMissionCount(), menu ? ui.GameInitBox.CustomMapLimit : 0);
        UpdateBridgeCursor(menu ? null : ui, scale);
        UpdateSiegePins(menu ? null : ui,newMap);
        UpdateShipPins(menu ? null : ui,newMap);
        if (newMap || LowDetail) groundTrails = null;
        jumps.Clear();
        Lanes.Clear();
        // The next animation frame sees one stable set, independent of sprite order.
        art.Duels.Clear();
        PrepareCaravans(scale, newMap, art.TurnFrame);
        PrepareBowyers(scale, art.TurnFrame, menu);
        PrepareBowWalkers(scale);
        if (!menu && layers.TryGetValue(Layer.Serfs, out var serfs) && serfs is BrowserLayer actors)
        {
            uint followed = trackedAdvice?.Key is "tribockTip" or "tribockTrapped" || AdviceShip != null ? 0 : trackedAdvice?.Subject ?? 0;
            BrowserNode carrier = null;
            foreach (var node in actors.Nodes)
                if (node.Walker != null && node.Visible && !node.BehindCounter && node.Opacity > .1f && node.Feet is { } feet)
                {
                    if (!LowDetail && !weak && node.Walker.CelebrationTick is uint tick)
                    {
                        float age = unchecked(RoadGame.SimulationTicks - tick) / LifeRate;
                        if (age < .56f) jumps[node.WorkerId] = 4 * MathF.Sin(MathF.PI * age / .56f);
                    }
                    var walker = node.Walker;
                    if (followed != 0 && node.WorkerId == followed) carrier = node;
                    // Inside the arena both fighters use a fixed floor behind the gate.
                    // Their simulation state is still Walking. Smoothing from the last
                    // road step would pull the new arrival (and its depth) over the arch.
                    if (walker.IsInsideTrainingArena) continue;
                    // The passenger node shares the sailor's id and movement.
                    if (walker.OffRoadPassenger && !walker.WaitingForFerry) continue;
                    if (walker.SerfType == Serf.Type.Sailor && walker.SerfState is Serf.State.Transporting
                        or Serf.State.IdleOnPath or Serf.State.WaitIdleOnPath)
                    {
                        bool moving = walker.SerfState == Serf.State.Transporting && node.Travel is >= 0 and < 81;
                        var heading = moving ? (Direction)(node.Travel / 9 % 6) :
                            walker.SerfState == Serf.State.Transporting ? (Direction)((walker.WalkingDirection + 6) % 6) :
                            walker.IdleBoatHeading;
                        var waterMap = RoadGame.Map;
                        float mobility = walker.SerfState != Serf.State.Transporting || waterMap.HasFlag(walker.Position) ? 0 : 1;
                        if (moving)
                        {
                            float remaining = Math.Clamp((walker.Counter + 1f) / walker.AnimationDuration, 0, 1);
                            if (mobility == 0) mobility = remaining;
                            else if (waterMap.HasFlag(waterMap.Move(walker.Position, heading.Reverse()))) mobility = 1 - remaining;
                        }
                        Lanes.AddBoat(node.WorkerId, new System.Numerics.Vector2(feet.X, feet.Y) + node.Subpixel,
                            heading, mobility, node.Tangent);
                        continue;
                    }
                    if (walker.SerfState is Serf.State.KnightEngagingBuilding or Serf.State.KnightEngageAttackingFreeJoin
                        or Serf.State.KnightPrepareAttacking or Serf.State.KnightPrepareAttackingFree
                        or Serf.State.KnightAttacking or Serf.State.KnightAttackingFree or Serf.State.KnightAttackingVictory
                        or Serf.State.KnightAttackingVictoryFree or Serf.State.KnightAttackingDefeat or Serf.State.KnightAttackingDefeatFree)
                        art.Duels.Add(walker.Position);
                    // The destination is registered at the start of the final stride.
                    // Clear the gate before the attacker visually reaches the flag.
                    else if (walker.SerfState is Serf.State.KnightFreeWalking or Serf.State.KnightOccupyEnemyBuilding &&
                        walker.ActiveAssault is { } target &&
                        RoadGame.Map.MoveDownRight(target.Position) == walker.Position)
                        art.Duels.Add(walker.Position);
                    bool land = walker.SerfState == Serf.State.Walking || walker.RoamsFree ||
                        walker.SerfState == Serf.State.Transporting && walker.SerfType != Serf.Type.Sailor;
                    Lanes.Add(node.WorkerId, feet.X + GroundOrigin.X + node.Subpixel.X,
                        feet.Y + GroundOrigin.Y + RenderSerf.WalkDepth(node.Subpixel.Y, node.StepLift),
                        walker.SerfState == Serf.State.Logging ? PassingLanes.Anchored : node.Travel, node.Tangent, node.Bend,
                        walker.SerfState is Serf.State.IdleOnPath or Serf.State.WaitIdleOnPath ||
                        node.Travel == PassingLanes.Stationary && land ? walker.Position : null,
                        node.Travel == PassingLanes.Stationary ? walker.Position : null,
                        land && node.Travel is >= 0 and < 81 ? walker.Position : null);
                }
            Lanes.Resolve(RoadGame?.SimulationTicks ?? 0, RoadGame, GroundOrigin.X, GroundOrigin.Y);
            if (followed != 0) TrackCarrier(carrier, scale);
        }
        BeginVillage(newMap, menu || LowDetail, weak, scale);
        UpdateShore(menu || LowDetail ? null : ui?.Game?.Map, quality >= 2);
        UpdateScenery(!menu && quality >= 2 && !weak, scale);
        foreach (var layer in layers.Values)
        {
            if (menu && layer.Layer < Layer.Gui) continue;
            if (layer.Layer == Layer.Objects)
            {
                // A translucent lantern, guard or visitor must blend with
                // the facade beneath it. Drawing it first would seal the
                // depth buffer with the grass colour behind the building.
                var buildings = (BrowserLayer)layers[Layer.Buildings];
                var objects = (BrowserLayer)layer;
                var workers = (BrowserLayer)layers[Layer.Serfs];
                siegePoses.Clear();
                buildings.Prepare();
                objects.Prepare();
                workers.Prepare();
                if (!LowDetail && RoadGame?.Map.RenderMap != null)
                    DrawGroundTrails(workers, scale);
                buildings.DrawShadows();
                objects.DrawShadows();
                workers.DrawShadows();
                bool sea = !menu && RoadGame?.Map is { Island: true };
                if (sea)
                {
                    SendShips(RoadGame.Map);
                    BrowserInterop.DrawShips(false);
                }
                else if (seaFires.Count != 0) seaFires.Clear(); // They would hold the last world of islands in memory.
                buildings.DrawSprites();
                objects.DrawSprites();
                if (!LowDetail) DrawSquirrel(scale, newMap);
                DrawCaravans(scale);
                DrawBowyers(scale);
                if (naps.Count > 0) BrowserInterop.DrawNaps(scale, VirtualScreen.Size.Height,
                    System.Runtime.InteropServices.MemoryMarshal.AsBytes(
                        System.Runtime.InteropServices.CollectionsMarshal.AsSpan(naps)));
                if (surveys.Count != 0) BrowserInterop.DrawSurveyMarkers();
                workers.DrawSprites();
                DrawBridges(scale);
                bool arrows = DrawArchery(scale, gui.IsGamePaused || menu, gui.IsFastForwarding);
                DrawSiegeArt(scale, quality, gui.IsGamePaused || menu, gui.IsFastForwarding);
                // Draw the translucent glow over the wood. Drawing it first
                // would seal the depth buffer with the meadow behind it.
                if (arrows) BrowserInterop.DrawArrows(VirtualScreen.Size.Height);
                if (goodsEffects.Count > 0) DrawDeliveries(objects, scale, gui.IsGamePaused);
                BrowserLayer.DrawTranslucent(buildings, objects);
                if (sea) BrowserInterop.DrawShips(true);
                if (!LowDetail) DrawBirds(scale, newMap);
                DrawVillage(scale);
            }
            else if (layer.Layer is not (Layer.Buildings or Layer.Serfs))
                layer.Render();
            if (layer.Layer == Layer.Waves && RoadGame?.Map is { Island: true }) DrawSea(scale);
        }
        bool siege = !menu && ui?.Ingame == true && ui.AccessRights == Viewer.Access.Player &&
            ui.Player?.CastleUnderSiege == true;
        if (siege != siegeMusic)
        {
            siegeMusic = siege;
            BrowserInterop.SiegeMusic(siege);
        }
        audio.Update(gui.IsGamePaused, gui.IsFastForwarding, ui?.Ingame == true ? ui.Game.Map : null,
            RoadGame is { WinningPlayer: < 0 } && gameMenu != "result" ? villageRain : 0);
        // Start after Update so an automatic defeat pause cannot cut off the drums.
        // The short call at ignition precedes the later victory celebration.
        if (ownCastleFire is { } own)
        {
            ownCastleFire = null;
            audio.CastleFire(own, gameMenu == "result" || ui.Game.WinningPlayer >= 0);
        }
    }

    static void UpdateRealmReport(Interface ui)
    {
        var (names, values) = RealmReportData(ui);
        BrowserInterop.RealmReport(names, values);
    }

    // Also read by the result page (RealmReportValues), so both draw the same data.
    static (string[] Names, int[] Values) RealmReportData(Interface ui)
    {
        // The four Core rings record percentage shares at 1x, 4x, 20x and
        // 100x the base interval. Use the finest ring that spans the match.
        const int capacity = 112;
        ReadOnlySpan<int> scales = [1, 4, 20, 100];
        const int interval = Game.PlayerHistoryTicks / Global.TICKS_PER_SEC;
        int now = (int)ui.Game.GameTime;
        int scale = 0;
        while (scale + 1 < scales.Length && now / (interval * scales[scale]) >= capacity)
            scale++;
        int step = interval * scales[scale];
        int latest = ui.Game.GetPlayerHistoryIndex((uint)scale);
        int count = Math.Min(capacity, now / step + 1);
        int first = latest - count + 1 + capacity;
        var players = ui.Game.Players.ToArray();
        var scores = players.Select(p => new[] { p.Score, p.LandArea, p.BuildingScore, p.MilitaryScore }).ToArray();
        Span<long> totals = stackalloc long[4];
        totals.Clear();
        foreach (var row in scores)
            for (int metric = 0; metric < 4; metric++)
                totals[metric] += row[metric];
        List<string> names = [];
        // Each metric ends with a live point, including between two samples.
        List<int> values = [now, step, count];
        for (int i = 0; i < players.Length; i++)
        {
            var player = players[i];
            names.Add(Name(player, ui.Player));
            var color = player.Color;
            values.AddRange([Portrait(player, ui.Player), color.Red, color.Green, color.Blue]);
            for (int metric = 0; metric < 4; metric++)
            {
                int mode = (metric << 2) | scale;
                for (int sample = 0; sample < count; sample++)
                    values.Add((int)player.PlayerStatAt(mode, (first + sample) % capacity));
                values.Add((int)(100L * scores[i][metric] / Math.Max(1, totals[metric])));
            }
            // What the military score consists of: morale in percent, strength by
            // rank and the knights of each rank. An opponent's ranks stay unknown
            // until the game is decided.
            bool open = ui.Player == null || ui.Game.WinningPlayer >= 0 || player == ui.Player ||
                ui.Game.AreAllies(player.Index, ui.Player.Index);
            values.AddRange([(int)(100 * player.KnightMorale / 0x1000), (int)player.TotalMilitaryScore]);
            for (var rank = Serf.Type.Knight0; rank <= Serf.Type.Knight4; rank++)
                values.Add(open ? (int)player.GetSerfCount(rank) : -1);
        }
        return (names.ToArray(), values.ToArray());
    }

    public bool Input(Event.Type type, int x, int y, int dx, int dy, Button button)
    {
        if (type is Event.Type.Click or Event.Type.SpecialClick or Event.Type.DoubleClick ||
            type == Event.Type.KeyPressed && dx != 'Q')
            GameManager.Instance.ContinuePlaying();
        var handler = type switch
        {
            Event.Type.Click or Event.Type.DelayedClick => Click,
            Event.Type.DoubleClick => DoubleClick,
            Event.Type.SpecialClick => SpecialClick,
            Event.Type.Drag => Drag,
            Event.Type.KeyPressed => KeyPress,
            Event.Type.SystemKeyPressed => SystemKeyPress,
            Event.Type.StopDrag => StopDrag,
            Event.Type.Wheel => Wheel,
            _ => null
        };
        var args = new EventArgs(type, x, y, dx, dy, button);
        bool bridgeTap = listenForBridges && type == Event.Type.Click && button == Button.Left &&
            CanHearBridgeTap(gui.ActiveViewer.MainInterface);
        var handled = handler?.Invoke(this, args) == true || args.Done;
        if (bridgeTap && handled) HearBridgeTap(x, y);
        if (!handled && type == Event.Type.Wheel && gui.CanZoom)
        {
            SetZoom(Zoom + dy * 0.5f);
            return true;
        }
        if (type == Event.Type.KeyPressed && (dx == '<' || dx == '>') && gui.CanZoom)
        {
            SetZoom(Zoom + (dx == '>' ? 0.5f : -0.5f));
            return true;
        }
        return handled;
    }

    public bool ChooseMenu(string choice)
    {
        var ui = gui.ActiveViewer.MainInterface;
        if (ui?.GameInitBox is not { Displayed: true } menu)
            return false;

        ui.ClosePopup();
        switch (choice)
        {
            case "start":
                if (menu.MissionLocked) return false;
                CaptureCustomStart(menu);
                menu.HandleAction(GameInitBox.Action.StartGame);
                TieCustomStart(gui.ActiveViewer.MainInterface);
                break;
            case "increase": menu.HandleAction(GameInitBox.Action.Increment); break;
            case "decrease": menu.HandleAction(GameInitBox.Action.Decrement); break;
            case "new": menu.SelectGameType(GameInitBox.GameType.Custom); break;
            case "missions": menu.SelectGameType(GameInitBox.GameType.Mission); break;
            case "load": choosingSave = true; break;
            case "tutorial": return StartTutorial(ui);
            case "options": menu.HandleAction(GameInitBox.Action.ShowOptions); break;
            default: return false;
        }
        return true;
    }

    public bool ChooseGameMenu(string action)
    {
        if (action is not ("ShowQuit" or "CloseBox")) GameManager.Instance.ContinuePlaying();
        if (choosingSave && action == "CloseBox")
        {
            choosingSave = false;
            return true;
        }
        return gui.ActiveViewer.MainInterface?.PopupBox?.ChooseExternalMenuAction(action) == true;
    }
    public int BeerInterval => (int)(gui.ActiveViewer.MainInterface?.Game?.BeerInterval ?? 0);

    public int[] DistributionValues(string menu) =>
        gui.ActiveViewer.MainInterface?.PopupBox?.DistributionValues(menu) ?? [];

    public bool SetDistributionValue(string menu, int index, int value) =>
        gui.ActiveViewer.MainInterface?.PopupBox?.SetDistributionValue(menu, index, value) == true;

    public void AddLayer(IRenderLayer layer) => layers.Add(layer.Layer, layer);
    public IRenderLayer GetLayer(Layer layer) => layers[layer];

    public IRenderLayer Create(Layer layer, Texture texture, bool supportColoredRects = false, RenderColor colorKey = null,
        RenderColor colorOverlay = null)
    {
        var result = new BrowserLayer(this, layer, (BrowserTexture)texture, colorOverlay ?? RenderColor.White);
        if (layer is Layer.Gui or Layer.GuiBuildings or Layer.GuiFont or Layer.Minimap)
        {
            var scaling = InterfaceScaling;
            result.PositionTransformation = p => new Position(
                (int)Math.Round(p.X * scaling.Scale + scaling.OffsetX), (int)Math.Round(p.Y * scaling.Scale + scaling.OffsetY));
            float fontX = layer == Layer.GuiFont ? 8f / Global.UIFontCharacterWidth : 1;
            float fontY = layer == Layer.GuiFont ? 8f / Global.UIFontCharacterHeight : 1;
            result.SizeTransformation = s => new Size(
                (int)Math.Round(s.Width * scaling.Scale * fontX), (int)Math.Round(s.Height * scaling.Scale * fontY));
        }
        return result;
    }

    ISprite ISpriteFactory.Create(int width, int height, int x, int y, bool masked, bool layered, byte displayLayer) =>
        new BrowserNode(width, height) { TextureAtlasOffset = new Position(x, y), Masked = masked, DisplayLayer = displayLayer };

    ITriangle ITriangleFactory.Create(int width, int height, int x, int y) =>
        new BrowserNode(width, height) { TextureAtlasOffset = new Position(x, y), Masked = true };

    IColoredRect IColoredRectFactory.Create(int width, int height, RenderColor color, byte displayLayer) =>
        new BrowserNode(width, height) { Colored = true, Color = color, DisplayLayer = displayLayer };

    public Texture GetMinimapTexture() => minimap;
    public void ResizeMinimapTexture(int width, int height) => minimap.Resize(width, height);
    public void FillMinimapTexture(byte[] colorData) => minimap.UploadBgra(colorData);
}


