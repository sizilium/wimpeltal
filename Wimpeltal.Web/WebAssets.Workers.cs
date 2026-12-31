using Wimpeltal.Data;
using Wimpeltal.Render;
using System.Numerics;
using Cue = Wimpeltal.Audio.Audio.TypeSfx;

namespace Wimpeltal.Web;

internal sealed partial class WebAssets : IWorkerMotionSource
{
    internal const uint AlternateWorkerOffset = 20000;
    readonly int atlasLimit = BrowserInterop.AtlasLimit();
    bool compactAtlas => atlasLimit <= 4096;
    const int CharacterCount = Game.PlayerCapacity * 2;
    const int WorkerWidth = 26;
    const int WorkerHeight = 23;
    // Compact bodies are resolved immediately. Reuse one temporary full-size
    // raster of each shape rather than allocating a new one per step and team.
    readonly Dictionary<int, byte[]> poseScratch = new();
    public TurnFrame TurnFrame { get; set; }
    public bool FineTurns { get; set; }
    public bool HasTurnArt { get; private set; }
    readonly Dictionary<(int Pose, uint Team, bool Woman), Art> workerBodies = new();
    uint torsoTeam;
    int torsoBatches;
    readonly Dictionary<(int Direction, int Good), Art> workerAttachments = new();
    readonly Dictionary<(Resource.Type Good, bool Left), Art> carriedGoods = new();
    readonly Dictionary<(int Character, int Direction, uint Team), Art> standingFigures = new();

    public override uint GetWorkerArtworkOffset(bool female) => female ? AlternateWorkerOffset : 0;

    // A completed torso is only read by the atlas uploader. Once its equipment
    // variants exist, keep just the highest available density for that upload.
    void FinishTorsoBatch()
    {
        if (workerBodies.Count == 0) return;
        foreach (var body in workerBodies.Values)
            body.SealPose();
        workerBodies.Clear();
        // Reuse the discarded full-resolution buffers between sets of team
        // colours. WASM otherwise grows by a whole heap increment at startup.
        if (!compactAtlas && ++torsoBatches % 4 == 0) GC.Collect();
    }

    internal void ReleaseWorkerCache()
    {
        // The finished poses are held by the atlas builder until upload.
        // Only the four watch-post views are still needed for the next atlas.
        foreach (var key in standingFigures.Keys.ToArray())
            if (key.Character < 2 || key.Direction >= 4) standingFigures.Remove(key);
        foreach (var art in workerAttachments.Values) art.SealPose();
        foreach (var art in dressedHeads.Values) art.SealPose();
        foreach (var art in tradeGear.Values) art.SealPose();
        Array.Clear(surveyGear);
        Array.Clear(foresterGear);
        FinishTorsoBatch();
        poseScratch.Clear();
        workerAttachments.Clear();
        dressedHeads.Clear();
        tradeGear.Clear();
        carriedGoods.Clear();
    }

    public async Task AddAlternateWorkerArtwork(TextureAtlasManager atlases, Func<Task> pause)
    {
        FinishTorsoBatch();
        HasTurnArt = BrowserInterop.HasTurnArt();
        if (HasTurnArt) await AddTurnFrames(atlases, pause);
        FinishTorsoBatch();
        GC.Collect();
        await pause();
        AddSkiffs(atlases);
        // The regular head layer is temporarily detached when the worker
        // lowers a load, carries a shield on the far side, or trims branches.
        for (int phase = 0; phase < FlagPickupPose.LiftSteps; ++phase)
            atlases.AddSprite(Layer.Serfs, FlagPickupPose.LoggerLift + (uint)phase,
                ProjectedGood(Resource.Type.Lumber, 12, phase / (double)FlagPickupPose.LiftSteps,
                    FlagPickupPose.LoggerWidth, FlagPickupPose.LoadHeight, -FlagPickupPose.LoggerWidth / 2, -3));
        atlases.AddSprite(Layer.Serfs, FlagPickupPose.LoggerGear, TradeGear(TaskPose.Fell, 0));
        for (int d = 0; d < (HasTurnArt ? 12 : 6); ++d)
        {
            atlases.AddSprite(Layer.Serfs, CustomSprites.PairGrips + (uint)d, PairGrips(d));
            atlases.AddSprite(Layer.Serfs, FlagPickupPose.SmithGear + (uint)d, TradeGear(TaskPose.Forge, d));
            atlases.AddSprite(Layer.Serfs, FlagPickupPose.SawGear + (uint)d, TradeGear(TaskPose.Saw, d));
            atlases.AddSprite(Layer.Serfs, FlagPickupPose.SmelterGear + (uint)d, TradeGear(TaskPose.Smelt, d));
            atlases.AddSprite(Layer.Serfs, FlagPickupPose.FarmerGear + (uint)d, TradeGear(TaskPose.Sow, d));
            foreach (var (type, job) in ferryOutfits)
                atlases.AddSprite(Layer.Serfs, FerryGear(type, d), TradeGear(job, d));
        }
        await pause();
        AddTavernGuests(atlases);
        // Use the existing hand-load body poses. Replace just the attachment
        // for each facing, retaining the brewer's normal baker outfit.
        for (int view = 0; view < (HasTurnArt ? 12 : 6); ++view)
        for (int brewer = 0; brewer < 2; ++brewer)
            atlases.AddSprite(Layer.Serfs, CustomSprites.BeerHand + (uint)(view + brewer * 12),
                PaintedHead((brewer == 0 ? 192 : 414) + view % 6, view >= 6, beer: true));
        for (int view = 0; view < (HasTurnArt ? 12 : 6); ++view)
        for (int item = 0; item < 2; ++item)
        for (int smith = 0; smith < 2; ++smith)
            atlases.AddSprite(Layer.Serfs, CustomSprites.BowHand + (uint)(view + item * 12 + smith * 24),
                PaintedHead((smith == 0 ? 192 : 528) + view % 6, view >= 6, cargo: (int)Resource.Type.Bow + item));
        await AddJobAnimations(atlases, pause);
        GC.Collect();
        await AddCarrierGestures(atlases, pause);
        await AddFlightFrames(atlases, pause);
        if (!compactAtlas) GC.Collect();
        for (int good = 0; good <= (int)Resource.Type.ArrowBundle; ++good)
        {
            // Profession tools also need a rear image even though they are not traded.
            if (good is (int)Resource.Type.Boat or (int)Resource.Type.GroupFood) continue;
            if (FlagPickupPose.OnShoulder((Resource.Type)good))
            {
                for (int d = 0; d < 6; d++)
                    for (int phase = 0; phase < FlagPickupPose.LiftSteps; phase++)
                        atlases.AddSprite(Layer.Serfs, FlagPickupPose.LiftIndex(good, d, phase),
                            ShoulderLoad((Resource.Type)good, d, phase));
                for (int axis = 0; axis < 6; axis++)
                    atlases.AddSprite(Layer.Serfs, SkiffPose.Cargo(good, axis),
                        ProjectedGood((Resource.Type)good, -2-axis, 0, FlagPickupPose.GroundWidth, SkiffPose.CargoHeight, 0, 0));
                var resting = GameObject(good);
                atlases.AddSprite(Layer.Serfs, FlagPickupPose.CargoIndex(good, false), resting);
                atlases.AddSprite(Layer.Serfs, FlagPickupPose.CargoIndex(good, true), resting);
                continue;
            }
            atlases.AddSprite(Layer.Serfs, FlagPickupPose.CargoIndex(good, false), CarriedGood((Resource.Type)good, false));
            atlases.AddSprite(Layer.Serfs, FlagPickupPose.CargoIndex(good, true), CarriedGood((Resource.Type)good, true));
        }
        var boots = new Dictionary<Sprite, Sprite>();
        for (uint id = 0; id < 630; id++)
        {
            if (id % 48 == 0) await pause();
            var head = PaintedHead((int)id, woman: true);
            atlases.AddSprite(Layer.Serfs, AlternateWorkerOffset + id, head);
        }
        for (uint player = 0; player < Game.PlayerCapacity; player++)
        {
            uint team = TeamColor((int)player);
            for (uint id = 0; id < RenderSerf.TorsoFrameCount; id++)
            {
                if (id % 48 == 0) await pause();
                var body = PaintedTorso((int)id, team, true);
                uint index = AlternateWorkerOffset + RenderSerf.TorsoIndex(player, id);
                atlases.AddSprite(Layer.Serfs, index, body);
                if (AdvancedCarrierSprites.HasTorso(id))
                {
                    if (!boots.TryGetValue(body, out var equipped))
                        boots[body] = equipped = AdvancedCarrierSprites.CreateTorso(body);
                    atlases.AddSprite(Layer.Serfs, index + AdvancedCarrierSprites.TorsoAtlasOffset, equipped);
                }
            }
            FinishTorsoBatch();
        }
    }

    // Same offsets and footprints as the six standard views. The second bank only
    // contains moving figures, attachments and the seven stages of a shoulder lift.
    async Task AddTurnFrames(TextureAtlasManager atlas, Func<Task> pause)
    {
        const uint bank = WorkerTurn.HalfStepOffset;
        foreach (var good in new[] { Resource.Type.Lumber, Resource.Type.Plank, Resource.Type.Steel })
            for (int d = 0; d < 6; ++d)
                for (int phase = 0; phase < FlagPickupPose.LiftSteps; ++phase)
                    atlas.AddSprite(Layer.Serfs, bank + FlagPickupPose.LiftIndex((int)good, d, phase),
                        ShoulderLoad(good, d + 6, phase));

        for (uint id = 0; id < 630; ++id)
        {
            if (id % 48 == 0) await pause();
            foreach (uint gender in new uint[] { 0, AlternateWorkerOffset })
            {
                var head = PaintedHead((int)id, half: true, woman: gender != 0);
                atlas.AddSprite(Layer.Serfs, bank + gender + id, head);
            }
        }

        for (uint player = 0; player < Game.PlayerCapacity; player++)
        for (int gender = 0; gender < 2; gender++)
        {
            for (uint id = 0; id < 192; id++)
            {
                if (id % 48 == 0) await pause();
                var body = PaintedTorso((int)id, TeamColor((int)player), gender == 1, half: true);
                uint key = bank + (gender == 1 ? AlternateWorkerOffset : 0) + RenderSerf.TorsoIndex(player, id);
                atlas.AddSprite(Layer.Serfs, key, body);
                if (AdvancedCarrierSprites.HasTorso(id))
                    atlas.AddSprite(Layer.Serfs, key + AdvancedCarrierSprites.TorsoAtlasOffset,
                        AdvancedCarrierSprites.CreateTorso(body));
            }
            FinishTorsoBatch();
        }
    }

    // Native heads combine a face and its load or tool. Our directional paintings already
    // include the face, so this layer holds just what the engine selected for that hand.
    readonly Art[] surveyGear = new Art[12];
    readonly Art[,] foresterGear = new Art[12,2];

    static int HandGood(int id) => (id - id % 6) switch
        {
            126 or 132 or 426 => (int)Resource.Type.Fish,
            144 or 390 or 432 => (int)Resource.Type.Pig,
            150 or 402 or 438 => (int)Resource.Type.Meat,
            162 or 168 or 444 => (int)Resource.Type.Wheat,
            180 or 408 or 450 => (int)Resource.Type.Flour,
            192 or 414 or 456 => (int)Resource.Type.Bread,
            60 or 66 or 312 => (int)Resource.Type.Lumber,
            12 or 306 or 318 => (int)Resource.Type.Plank,
            6 or 612 => (int)Resource.Type.Boat,
            18 or 42 or 300 or 372 => (int)Resource.Type.Stone,
            102 or 336 or 360 => (int)Resource.Type.IronOre,
            108 or 342 or 384 => (int)Resource.Type.Steel,
            114 or 348 or 366 => (int)Resource.Type.Coal,
            90 or 324 or 354 => (int)Resource.Type.GoldOre,
            96 or 330 or 378 => (int)Resource.Type.GoldBar,
            24 or 246 or 474 or 540 => (int)Resource.Type.Shovel,
            30 or 210 or 216 or 222 or 276 or 480 or 546 => (int)Resource.Type.Hammer,
            120 or 228 or 486 or 552 => (int)Resource.Type.Rod,
            198 or 240 or 492 or 558 => (int)Resource.Type.Cleaver,
            156 or 264 or 498 or 564 => (int)Resource.Type.Scythe,
            54 or 258 or 504 or 570 => (int)Resource.Type.Axe,
            72 or 234 or 510 or 576 => (int)Resource.Type.Saw,
            36 or 78 or 252 or 516 or 582 => (int)Resource.Type.Pick,
            270 or 396 or 522 => (int)Resource.Type.Pincer,
            282 or 468 or 528 => (int)Resource.Type.Sword,
            288 or 462 or 534 => (int)Resource.Type.Shield,
            _ => -1
        };

    static bool BehindCoat(int good) => good >= 0 && good != (int)Resource.Type.Boat &&
        good != (int)Resource.Type.Shield && !FlagPickupPose.OnShoulder((Resource.Type)good);

    public int RearCargo(int head)
    {
        int good = HandGood(head);
        return BehindCoat(good) ? good : -1;
    }

    Art PaintedHead(int id, bool half = false, bool woman = false, bool beer = false, int cargo = -1)
    {
        // Foresters use the six head slots of appearance 0x0e, plus the
        // intermediate turns. One upper layer serves all teams and gait phases.
        if (id is >= 48 and < 54)
        {
            int view = id - 48 + (half ? 6 : 0);
            int variant = woman ? 1 : 0;
            if (foresterGear[view,variant] != null) return foresterGear[view,variant];
            var layer = new Art(16, 13, -8, -4);
            layer.ApplyPainting(0, 0, 64, 52, BrowserInterop.ForesterPixels(view, woman), null, false, false, 4);
            return foresterGear[view,variant] = layer;
        }
        // AppearanceIndex1 slot 0x39 is the geologist, in six directions.
        if (id is >= 204 and < 210)
        {
            int view = id - 204 + (half ? 6 : 0);
            if (surveyGear[view] != null) return surveyGear[view];
            var layer = new Art(WorkerWidth, WorkerHeight + 2, -13, -5);
            layer.ApplyPainting(0, 0, 104, 100, BrowserInterop.SurveyPixels(view, true), null, false, false, 4);
            return surveyGear[view] = layer;
        }
        int direction = id % 6;
        int good = cargo >= 0 ? cargo : beer ? (int)Resource.Type.Beer : HandGood(id);
        if (half) direction += 6;
        var attachment = HandLayer(direction, good);
        // Tools and goods on the return path have different appearance slots.
        // Ordinary road carriers use other slots even with identical cargo.
        var job = (id - id % 6) switch
        {
            24 => TaskPose.Dig, 30 => TaskPose.Build, 54 or 60 => TaskPose.Fell,
            36 or 42 => TaskPose.CutStone, 72 or 318 => TaskPose.Saw,
            78 or 354 or 360 or 366 or 372 => TaskPose.Hungry,
            84 or 378 or 384 => TaskPose.Smelt, 120 or 126 => TaskPose.FishRight,
            138 or 390 => TaskPose.Feed, 198 or 402 => TaskPose.Butcher,
            156 or 162 => TaskPose.Sow, 174 or 408 => TaskPose.Mill,
            186 or 414 => TaskPose.Bake, 216 or 528 or 534 => TaskPose.Forge,
            _ => TaskPose.None
        };
        if (job == TaskPose.None) return attachment;
        var key = (direction, good, job);
        if (dressedHeads.TryGetValue(key, out var dressed)) return dressed;
        var gear = TradeGear(job, direction);
        if (good < 0) return gear;
        var art = new Art((int)attachment.Width, (int)attachment.Height + 2, attachment.OffsetX, -5);
        art.Blit(gear, 2 * (-attachment.OffsetX - 8), 0, copyZoom: true);
        art.Blit(attachment, 0, 4, copyZoom: true);
        if (compactAtlas) art.CompactFrame();
        return dressedHeads[key] = art;
    }

    readonly Dictionary<(int Direction, int Good, TaskPose Outfit), Art> dressedHeads = new();
    readonly Dictionary<(TaskPose, int), Art> tradeGear = new();

    Art TradeGear(TaskPose job, int direction)
    {
        if (tradeGear.TryGetValue((job, direction), out var cached)) return cached;
        var art = new Art(16, 16, -8, -5);
        art.ApplyPainting(0, 0, 64, 64, BrowserInterop.TradePixels(job.ToString(), direction), null, false, false, 4);
        return tradeGear[(job, direction)] = art;
    }

    Art HandLayer(int direction, int good)
    {
        var key = (direction, good);
        if (workerAttachments.TryGetValue(key, out var cached))
            return cached;

        if (FlagPickupPose.OnShoulder((Resource.Type)good))
            return workerAttachments[key] = ShoulderLoad((Resource.Type)good, direction, FlagPickupPose.LiftSteps);

        if (good == (int)Resource.Type.Shield)
            return workerAttachments[key] = ProjectedGood(Resource.Type.Shield, direction, 1, 28, 20, -14, -3);

        var art = good < 0 ? new Art(11, 7, -5, -3) : new Art(28, 20, -14, -3);
        if (good >= 0)
        {
            // Keep the transfer and the walking pose on the same hand.
            bool left = FlagPickupPose.Left(direction);
            var load = (Resource.Type)good;
            if (!FlagPickupPose.IsRear(direction) || !BehindCoat(good))
                art.Blit(CarriedGood(load, left), 14 + 2 * FlagPickupPose.HandX(direction), 12, copyZoom: true);
            DrawGrip(art, direction, load, left);
        }
        return workerAttachments[key] = art;
    }

    static Art ShoulderLoad(Resource.Type good, int direction, int phase)
    {
        var load = ProjectedGood(good, direction, phase / (double)FlagPickupPose.LiftSteps,
            FlagPickupPose.LoadWidth, FlagPickupPose.LoadHeight, -FlagPickupPose.LoadWidth / 2, -3);
        // The final position is still composited with the hand and head.
        if (phase < FlagPickupPose.LiftSteps) load.SealPose();
        return load;
    }

    static Art ProjectedGood(Resource.Type good, int direction, double lift, int width, int height, int x, int y)
    {
        var result = new Art(width, height, x, y);
        var pixels = BrowserInterop.CargoPixels((int)good, direction, lift, width * 4, height * 4);
        result.ApplyPainting(0, 0, width * 4, height * 4, pixels, null, false, false, 4);
        return result;
    }

    Art CarriedGood(Resource.Type good, bool left)
    {
        if (carriedGoods.TryGetValue((good, left), out var cached))
            return cached;
        // The inventory drawings put some handles at the top right. Turn
        // these end for end before reflecting for the opposite direction.
        bool invert = good is Resource.Type.Shovel or Resource.Type.Saw or Resource.Type.Sword;
        bool reverse = invert || good is Resource.Type.Scythe or Resource.Type.Pig or Resource.Type.Fish or Resource.Type.Beer;
        var art = GameObject((int)good);
        art.OrientCargo(reverse != left, invert);
        return carriedGoods[(good, left)] = art;
    }

    static Art PairGrips(int view)
    {
        var art = new Art(20, 12, -10, -3);
        for (int side = -1; side <= 1; side += 2)
        {
            var centre = FlagPickupPose.PairHand(view, side < 0);
            bool far = centre.Y < -7;
            float sleeve = view is 0 or 3 ? 1.5f : view is 6 or 8 or 9 or 11 ? 3.6f : 4.45f;
            var cuff = new Vector2(10 + side * sleeve, view < 6 ? 4.35f : 3.65f);
            var grip = centre + new Vector2(10 - 2.5f * side, 12);
            var elbow = new Vector2((cuff.X + grip.X) * .5f + side * .45f, cuff.Y + 1.9f);
            art.PaintArm(cuff, elbow, grip, grip + new Vector2(side * .45f, -.75f), far);
        }
        return art;
    }

    static void DrawGrip(Art art, int direction, Resource.Type good, bool left)
    {
        // Grip coordinates inside the right-facing 14x12 painting. The
        // fingers wrap over the near edge.
        var (gripX, gripY) = good switch
        {
            Resource.Type.Shovel => (5, 7),
            Resource.Type.Saw or Resource.Type.Sword => (3, 9),
            Resource.Type.Rod or Resource.Type.Cleaver => (3, 8),
            Resource.Type.Scythe => (6, 7),
            Resource.Type.Hammer or Resource.Type.Pick or Resource.Type.Axe or Resource.Type.Pincer => (4, 8),
            Resource.Type.Pig or Resource.Type.Fish => (5, 6),
            Resource.Type.Wheat => (5, 7),
            Resource.Type.Beer => (4, 6),
            Resource.Type.Meat or Resource.Type.Bread or Resource.Type.Flour => (4, 9),
            Resource.Type.Boat or Resource.Type.GoldBar => (4, 8),
            _ => (4, 9) // stacks of stone, ores, coal and ingots
        };
        // Project the near arm from the same cuff as Walk / WalkBetween.
        // On the far side of a turn the fingers curl around the outside edge.
        float sign = left ? -1 : 1;
        bool rear = FlagPickupPose.IsRear(direction);
        float sleeve = direction switch
        {
            0 or 3 => -1.25f, 1 or 2 => -4.5f, 4 or 5 => 4.5f,
            7 => -4.45f, 10 => 4.45f, 6 or 8 => -3.85f, _ => 3.5f
        };
        var cuff = new Vector2(14 + sign * sleeve, direction < 6 ? 11.35f : 10.65f);
        var elbow = cuff + new Vector2(sign * (rear ? .65f : .12f), 1.9f);
        float x = 14 + FlagPickupPose.HandX(direction) + sign * (gripX - 6.5f);
        var hand = rear
            ? new Vector2(14 + sign * (direction is 4 or 10 ? 5 : 6), 12.75f)
            : new Vector2(x, Math.Clamp(6 + gripY - .6f, 12, 14.5f));
        // Handles and bulky stacks have different contact points, but the
        // forearm must never stretch through the load to reach its centre.
        var reach = hand - elbow;
        if (reach.LengthSquared() > 12.25f)
            hand = elbow + Vector2.Normalize(reach) * 3.5f;
        art.PaintArm(cuff, elbow, hand, hand + new Vector2(sign * .45f, -.75f), false);
    }

    Art StandingFigure(int character, int direction, uint team)
    {
        var key = (character, direction, team);
        if (standingFigures.TryGetValue(key, out var cached))
            return cached;
        int view = direction switch { 0 or 3 => 0, 1 or 2 or 6 or 7 or 8 => 1, _ => 2 };
        bool mirror = direction is 2 or 3 or 4 or 8 or 9;
        if (character == 3)
            return standingFigures[key] = Art.ArmouredWoman(StandingFigure(2, direction, team),
                StandingFigure(1, direction, team), view, mirror);
        int width = (view == 0 ? 10 : 13) + (character == 2 ? 3 : 0);
        var art = WorkerCanvas();
        bool half = direction >= 6;
        if (half)
            width = (direction switch { 7 or 10 => 12, 9 or 11 => 10, _ => 11 }) + (character == 2 ? 2 : 0);
        int cell = half ? character * 4 + (direction switch { 6 or 8 => 0, 7 => 1, 9 or 11 => 2, _ => 3 })
            : character * 3 + view;
        Paint(art, half ? 19 : 11, cell, mirror, team,
            area: (WorkerWidth - width, 0, width * 2, 42));
        return standingFigures[key] = art;
    }

    static Art WorkerCanvas() => new(WorkerWidth, WorkerHeight, -13, -19, 0, -16);

    Art PaintedTorso(int id, uint team, bool woman = false, bool half = false)
    {
        // The base atlas requests all equipment variants of a team together.
        // By the time the next team starts, the previous team's full set of
        // 1x, 2x and 4x buffers can be reduced to the final packed rows.
        if (workerBodies.Count != 0 && team != torsoTeam) FinishTorsoBatch();
        torsoTeam = team;
        // The appearance lookup uses six groups of EIGHT walking frames for each body.
        // Keep 48..95 separate. Their hands support the load on the attachment layer.
        int pose = id switch
        {
            >= 192 and < 197 or >= 202 and < 240 => 192,
            >= 197 and < 202 => 197,
            // Active work is composed from reusable stances and tool layers.
            // Fallback for stale poses during transitions to/from a building.
            >= 240 and < 352 or >= 500 => 192,
            >= 352 and < 401 => 352 + (id - 352) % 8,
            >= 401 and < 450 => 401 + (id - 401) % 8,
            >= 466 and < 500 => 450,
            _ => id
        };
        bool knight = pose is >= 144 and < 192 or >= 352 and < 500;
        // One seated torso per view and player. Only the paddle and arms animate.
        if (pose is >= 96 and < 144) pose &= ~7;
        var key = (half ? pose + 1000 : pose, team, woman);
        if (workerBodies.TryGetValue(key, out var cached))
            return cached;

        bool walking = pose < 192;
        bool boat = pose is >= 96 and < 144;
        int direction = walking ? (pose % 48) / 8 : pose == 192 ? 4 :
            pose == 197 ? 1 : pose is >= 352 and < 360 ? 3 : 0;
        if (half) direction += 6;
        int phase = pose & 7;
        int character = (knight ? 2 : 0) + (woman ? 1 : 0);
        var source = StandingFigure(character, direction, team);
        // A carrier never reaches the side margins needed for an axe swing.
        // Avoid storing those empty columns in every team, gender and shoe variant.
        var art = boat ? new Art(18, 14, -9, -16, 0, -16) :
            pose < 96 ? new Art(18, WorkerHeight, -9, -19, 0, -16) : WorkerCanvas();
        if (compactAtlas) art.UsePoseScratch(poseScratch);
        if (pose is >= 352 and < 450)
        {
            int beat = (pose - (direction == 3 ? 352 : 401)) & 7;
            int lean = Math.Min(beat, 7 - beat);
            art.Lean(source, direction == 3 ? -lean : lean);
        }
        else if (pose is >= 450 and < 466)
            art.Fall(source, pose - 450);
        else if (walking && !boat)
        {
            if (half) art.WalkBetween(source, direction, phase, knight, pose is >= 48 and < 96);
            else art.Walk(source, direction, phase, knight, pose is >= 48 and < 96, woman);
        }
        else if (boat)
        {
            var passenger = new Art(18, WorkerHeight);
            if (half) passenger.WalkBetween(source, direction, 0, false, true);
            else passenger.Walk(source, direction, 0, false, true, woman);
            art.Blit(passenger, 0, 0, copyZoom: true);
        }
        else art.Blit(source, 0, 0, copyZoom: true);
        art.FinishWorker();
        // After a failed start, keep all poses but use native-sized body slots.
        if (compactAtlas) art.CompactFrame(doubleSlot: atlasLimit > 1024);
        return workerBodies[key] = art;
    }

    static readonly Dictionary<Serf.Type, TaskPose> ferryOutfits = new()
    {
        [Serf.Type.Lumberjack] = TaskPose.Fell, [Serf.Type.Stonecutter] = TaskPose.CutStone,
        [Serf.Type.Sawmiller] = TaskPose.Saw, [Serf.Type.Digger] = TaskPose.Dig,
        [Serf.Type.Builder] = TaskPose.Build, [Serf.Type.Miner] = TaskPose.Hungry,
        [Serf.Type.Smelter] = TaskPose.Smelt, [Serf.Type.Fisher] = TaskPose.FishRight,
        [Serf.Type.PigFarmer] = TaskPose.Feed, [Serf.Type.Butcher] = TaskPose.Butcher,
        [Serf.Type.Farmer] = TaskPose.Sow, [Serf.Type.Miller] = TaskPose.Mill,
        [Serf.Type.Baker] = TaskPose.Bake, [Serf.Type.WeaponSmith] = TaskPose.Forge
    };

    public uint FerryGear(Serf.Type type, int view) =>
        ferryOutfits.ContainsKey(type) ? 97000u + (uint)type * 12 + (uint)view : 0;

    void AddSkiffs(TextureAtlasManager atlas)
    {
        const int w = SkiffPose.Width * 4, h = SkiffPose.Height * 4;
        for (int view = 0; view < (HasTurnArt ? 12 : 6); ++view)
        {
            var pose = SkiffPose.At(view);
            for (int frame = SkiffPose.Moored; frame < SkiffPose.Strokes; ++frame)
            {
                var layer = new Art(SkiffPose.Width, SkiffPose.Height);
                var pixels = BrowserInterop.SkiffPixels(view, frame, w, h, pose.SeatX, pose.SeatY);
                layer.ApplyPainting(0, 0, w, h, pixels, null, false, false, 4);
                if (compactAtlas) layer.CompactFrame();
                layer.SealPose();
                atlas.AddSprite(Layer.Serfs, SkiffPose.Index(view, frame), layer);
            }
        }
    }

    enum TaskPose
    {
        None, Dig, Build, Fell, Plant, CutStone, Saw, Smelt, FishLeft, FishRight,
        Sow, Mill, Bake, Feed, Butcher, Sample, Discover, Forge, Boat, Hungry, GoldPour, Brew, Water, Reap
    }

    const int ReapFrames = 24;
    const int ReapStart = (int)TaskPose.Reap * 24;
    readonly WorkMotion[,] jobFrames = new WorkMotion[CharacterCount, ReapStart + 3 * ReapFrames];

    public WorkMotion? GetWorkMotion(Serf worker, int cycle, int phase, OutdoorWorkPose? outdoor)
    {
        // Check state as well as animation. A completed job can retain the last
        // animation number when a resource is already on its way to the flag.
        var job = (worker.SerfState, worker.Animation) switch
        {
            (Serf.State.Digging, 87 or 88) => TaskPose.Dig,
            (Serf.State.Mining, 98) when worker.MiningSubstate == 1 => TaskPose.Hungry,
            (Serf.State.Building, >= 102 and <= 109) => TaskPose.Build,
            (Serf.State.Logging, >= 116 and <= 120) => TaskPose.Fell,
            (Serf.State.Planting, 121 or 122) => TaskPose.Plant,
            (Serf.State.StoneCutting, 123) => TaskPose.CutStone,
            (Serf.State.Sawing, 124) => TaskPose.Saw,
            (Serf.State.Smelting, 129) => TaskPose.GoldPour,
            (Serf.State.Smelting, 130) => TaskPose.Smelt,
            (Serf.State.Fishing, 131 or 133) => TaskPose.FishLeft,
            (Serf.State.Fishing, 132 or 134) => TaskPose.FishRight,
            (Serf.State.Farming, 135) => outdoor is { WaterFrame: >= 0 } ? TaskPose.Water : TaskPose.Sow,
            (Serf.State.Farming, 136) => TaskPose.Reap,
            (Serf.State.Milling, 137) => TaskPose.Mill,
            (Serf.State.Baking, 138) => worker.Game.GetBuildingAtPosition(worker.Position)?.BuildingType ==
                Building.Type.Brewery ? TaskPose.Brew : TaskPose.Bake,
            (Serf.State.PigFarming, 139) => TaskPose.Feed,
            (Serf.State.Butchering, 140) => TaskPose.Butcher,
            (Serf.State.SamplingGeoSpot, 141) => TaskPose.Sample,
            (Serf.State.SamplingGeoSpot, 142) => TaskPose.Discover,
            (Serf.State.MakingWeapon, 143) => TaskPose.Forge,
            (Serf.State.BuildingBoat, 145 or 146) => TaskPose.Boat,
            _ => TaskPose.None
        };
        if (job == TaskPose.None) return null;
        if (job is TaskPose.Smelt or TaskPose.GoldPour)
            cycle = PourVariant(worker);
        int character = (int)worker.Player * 2 + (worker.IsFemale ? 1 : 0);
        if (job == TaskPose.Water && outdoor is { } watering)
        {
            var pour = jobFrames[character, (int)job * 24 + watering.WaterFrame];
            return watering.FrameTicks > 0 ? pour : pour with { Sound = null };
        }
        if (job == TaskPose.Reap)
        {
            if (outdoor is not { FrameTicks: > 0 } stroke) return null;
            // Keep the eight sound phases, but sample the continuous arc more finely.
            int length = 8 * stroke.FrameTicks;
            int elapsed = Math.Clamp(length - 1 - (worker.Counter - stroke.SwingEnd), 0, length - 1);
            return jobFrames[character, ReapStart + cycle * ReapFrames + elapsed * ReapFrames / length];
        }
        var motion = jobFrames[character, (int)job * 24 + cycle * 8 + phase];
        if (job == TaskPose.Discover && cycle != 0)
            motion = motion with { OffsetY = motion.OffsetY - DiscoveryPose.Lift(phase) };
        // The logger stands clear while the crown tilts. No axe stroke here.
        if (job == TaskPose.Fell && worker.Animation == 117)
            motion = motion with { Sound = null };
        // The last part of the feed only clears the boards. The teeth
        // stop throwing shavings at 88% in work-Sawmill.js.
        if (job == TaskPose.Saw && worker.Counter < .12 * worker.AnimationDuration)
            motion = motion with { Sound = null };
        return motion;
    }

    async Task AddJobAnimations(TextureAtlasManager atlas, Func<Task> pause)
    {
        // Share all characters' motion layers. The stance carries the
        // player's colour, the hand/tool layer carries the action and the cue.
        var stances = new Dictionary<(int Character, int Direction, int Lean, TaskPose Outfit, int Step), uint>();
        var samplingGear = BrowserInterop.SurveyPixels(0, false);
        var harvestGear = new Art[6];
        // Both layers need identical padding for the extra hair or survey hat.
        static Art PaddedCanvas() => new(WorkerWidth, WorkerHeight + 2, -13, -21);
        foreach (var job in Enum.GetValues<TaskPose>())
        {
            await pause();
            if (job == TaskPose.None) continue;
            int direction = job == TaskPose.CutStone ? 4 : job == TaskPose.FishLeft ? 3 : 0;
            var outfit = job is TaskPose.Sample or TaskPose.Discover ? TaskPose.Sample :
                job == TaskPose.Plant ? TaskPose.Plant : TaskPose.None;
            var trade = job switch
            {
                TaskPose.Reap => TaskPose.None, TaskPose.Water => TaskPose.Sow, TaskPose.FishLeft => TaskPose.FishRight,
                TaskPose.GoldPour => TaskPose.Smelt, TaskPose.Brew => TaskPose.Bake,
                TaskPose.Plant or TaskPose.Sample or TaskPose.Discover or TaskPose.Boat => TaskPose.None,
                _ => job
            };
            // Keep the swinging arm in front, sharing the outfit across teams
            // and both sexes instead of duplicating the full body atlas.
            var clothing = trade == TaskPose.None ? null : PaddedCanvas();
            clothing?.Blit(TradeGear(trade, direction), 10, 0, copyZoom: true);
            // Reserve room above the lamp for the food placard. Other
            // professions keep their original, tightly packed cells.
            int extra = job == TaskPose.Hungry ? 13 : 0;
            int frames = job == TaskPose.Reap ? ReapFrames : 8;
            for (int cycle = 0; cycle < 3; cycle++)
            for (int phase = 0; phase < frames; phase++)
            {
                if (job == TaskPose.Reap)
                {
                    direction = ((phase + 2) / 4) % 6;
                    outfit = TaskPose.Reap;
                    if (harvestGear[direction] == null)
                    {
                        harvestGear[direction] = PaddedCanvas();
                        harvestGear[direction].Blit(TradeGear(TaskPose.Sow, direction), 10, 0, copyZoom: true);
                    }
                }
                int frame = (int)job * 24 + cycle * frames + phase;
                var overlay = Art.WorkOverlay(extra == 0 ? 0 : extra + 2);
                var (lean, contact, cue) = DressAction(overlay, job, cycle, phase);
                overlay.FinishWorker();
                var action = new Art(WorkerWidth, WorkerHeight + 2 + extra, -13, -21 - extra);
                if (clothing != null && extra > 0)
                {
                    var uniform = PaddedCanvas();
                    uniform.Lean(clothing, lean, topPadding: 4);
                    action.Blit(uniform, 0, 2 * extra, copyZoom: true);
                }
                else if (clothing != null) action.Lean(clothing, lean, topPadding: 4);
                action.Blit(overlay, 0, extra > 0 ? 0 : 4, copyZoom: true);
                overlay = action;
                uint tool = 42000u + (uint)frame;
                if (compactAtlas) overlay.CompactFrame();
                overlay.SealPose();
                atlas.AddSprite(Layer.Serfs, tool, overlay);
                for (int character = 0; character < CharacterCount; character++)
                {
                    int step = job == TaskPose.Hungry && cycle == 1 ? phase :
                        job == TaskPose.Water && cycle == 2 ? phase : -1;
                    var key = (character, direction, lean, extra > 0 ? TaskPose.Hungry : outfit, step);
                    if (!stances.TryGetValue(key, out uint body))
                    {
                        uint team = TeamColor(character / 2);
                        var pose = new Art(WorkerWidth, WorkerHeight + 2 + extra, -13, -21 - extra);
                        var figure = StandingFigure(character & 1, direction, team);
                        if (outfit != TaskPose.None && outfit != TaskPose.Reap)
                        {
                            var dressed = WorkerCanvas();
                            dressed.Blit(figure, 0, 0, copyZoom: true);
                            dressed.CoverRestingArm(direction, 0, (character & 1) != 0);
                            var padded = PaddedCanvas();
                            padded.Blit(dressed, 0, 4, copyZoom: true);
                            if (outfit == TaskPose.Plant)
                                padded.Blit(PaintedHead(48, woman: (character & 1) != 0), 10, 2, copyZoom: true);
                            else
                                padded.ApplyPainting(0, 0, 104, 100, samplingGear, null, true, false, 4);
                            pose.Lean(padded, lean, topPadding: 4);
                        }
                        else
                        {
                            var plain = WorkerCanvas();
                            if (step >= 0)
                                plain.Walk(figure, direction, step, false, true, (character & 1) != 0, bothHandsBusy: true);
                            else
                            {
                                plain.Lean(figure, lean);
                                plain.CoverRestingArm(direction, lean, (character & 1) != 0);
                            }
                            pose.Blit(plain, 0, 4 + 2 * extra, copyZoom: true);
                            if (outfit == TaskPose.Reap)
                                pose.Blit(harvestGear[direction], 0, 0, copyZoom: true);
                        }
                        body = 40000u + (uint)stances.Count;
                        stances.Add(key, body);
                        if (compactAtlas) pose.CompactFrame();
                        pose.SealPose();
                        atlas.AddSprite(Layer.Serfs, body, pose);
                    }
                    // On the far half of the turn the torso occludes the shaft.
                    bool behind = job == TaskPose.Reap && phase is > 12 and < 24;
                    jobFrames[character, frame] = new WorkMotion(behind ? tool : body, behind ? body : tool, WorkerWidth, (int)overlay.Height,
                        -13, -21 - extra, contact, cue);
                }
            }
        }
    }

    // The three arcs share planted feet and return to the same neutral stance.
    // Short strokes, overhead swings and low sweeps have different contact times.
    static (int Lean, int Contact, Cue Cue) DressAction(Art art, TaskPose job, int cycle, int phase)
    {
        if (job == TaskPose.Discover)
        {
            // Inspect a small sample quietly. For a rich seam, wind up, spring
            // off the ground, hold the pick high, then absorb the landing.
            bool cheer = cycle != 0;
            ReadOnlySpan<int> fistY = cheer ? [14,14,11,8,8,10,13,14] : [14,13,12,11,11,12,13,14];
            ReadOnlySpan<int> fistX = [16,16,18,18,18,18,16,16];
            int x = fistX[phase], y = fistY[phase];
            int tilt = phase is 1 or 6 && cheer ? 1 : 0;
            int tipX = x + (cycle == 2 ? 3 : 4), tipY = y - (cheer ? 5 : 4);
            art.Stroke(x - 1, y + 1, tipX, tipY, 0x56301b, 2);
            art.Stroke(x, y, tipX, tipY, 0xda995c);
            art.Stroke(tipX - 2, tipY - 1, tipX + 2, tipY + 1, 0x3c5059, 2);
            art.Stroke(tipX - 2, tipY - 1, tipX + 2, tipY + 1, 0xe2f2f2);
            art.WorkArm(tilt, 1, x + .25f, y + .25f);
            if (cheer && phase is >= 2 and <= 5)
            {
                int ray = phase is 3 or 4 ? 2 : 1;
                art.Stroke(4, 5, 4 - ray, 5 - ray, 0xffdf77);
                art.Stroke(4, 7, 4 - ray, 7, 0xfff4a8);
                art.Stroke(5, 3, 5, 3 - ray, 0xffdf77);
            }
            return (tilt, 2, Cue.ResourceFound);
        }
        if (job is TaskPose.Dig or TaskPose.Hungry)
        {
            bool dig = job == TaskPose.Dig;
            var pixels = BrowserInterop.WorkshopPixels(dig ? "Shovel" : "FoodSign", WorkerWidth, (int)art.Height, phase, 8, cycle);
            art.ApplyPainting(4 * pixels[0], 4 * pixels[1], 4 * pixels[2], 4 * pixels[3],
                pixels[4..], null, false, false, 4);
            if (!dig) return (cycle != 1 && phase is >= 3 and <= 5 ? 1 : 0, 4, Cue.EmptyBowl);
            ReadOnlySpan<int> bend = [0,1,2,3,3,2,1,0];
            return (bend[phase], 3, Cue.Digging);
        }
        if (job == TaskPose.Water)
        {
            // Two groups of eight for a full pour and one for the step
            // between pours. The lean also moves the sleeve in work-arm.js.
            int frame = cycle * 8 + phase;
            int tilt = frame is >= 4 and <= 11 ? 2 : frame is >= 2 and <= 13 ? 1 : 0;
            var pixels = BrowserInterop.WorkshopPixels("Water", WorkerWidth, WorkerHeight, frame, 24, tilt);
            art.ApplyPainting(4 * pixels[0], 4 * pixels[1], 4 * pixels[2], 4 * pixels[3],
                pixels[4..], null, false, false, 4);
            return (tilt, 2, Cue.Watering);
        }
        if (job == TaskPose.Reap)
        {
            const int tilt = 0;
            var pixels = BrowserInterop.WorkshopPixels("Reap", WorkerWidth, WorkerHeight, phase, ReapFrames, cycle * 3 + tilt);
            art.ApplyPainting(4 * pixels[0], 4 * pixels[1], 4 * pixels[2], 4 * pixels[3],
                pixels[4..], null, false, false, 4);
            return (tilt, 3, Cue.Mowing);
        }
        ReadOnlySpan<int> extension = cycle switch
        {
            0 => [0, 1, 2, 3, 4, 3, 1, 0],
            1 => [0, 0, 1, 2, 4, 5, 2, 0],
            _ => [0, 2, 3, 4, 3, 2, 1, 0]
        };
        int contact = OutdoorWorkPose.StrokeContact(cycle);
        int reach = extension[phase], lean = Math.Min(3, reach);
        int sign = job is TaskPose.CutStone or TaskPose.FishLeft ? -1 : 1;
        int X(int x) => sign < 0 ? WorkerWidth - 1 - x : x;
        void Arm(int x, int y)
        {
            art.WorkArm(lean, sign, X(x) + .25f, y + .25f, rear: job == TaskPose.CutStone);
        }
        void Handle(int hx, int hy, int tx, int ty)
        {
            art.Stroke(X(hx), hy, X(tx), ty, 0x59311c, 2);
            art.Stroke(X(hx), hy, X(tx), ty, 0xd59050);
        }
        void Bench(uint top)
        {
            art.Stroke(19, 16, 19, 20, Wood, 2);
            art.Stroke(24, 16, 24, 20, Wood, 2);
            art.Stroke(18, 16, 24, 16, Ink, 3);
            art.Stroke(18, 15, 24, 15, top, 2);
        }
        if (job is TaskPose.FishLeft or TaskPose.FishRight)
        {
            // The rod pivots at the wrist. The angler's shoulders stay level.
            lean = 0;
            int hx = 16, hy = 11;
            int tipX = 20 + (phase + 1) / 3;
            int tipY = 4 + (phase * (cycle + 4) + 3) / 7;
            int floatY = 15 + (phase + 1) / 2;
            Arm(hx, hy);
            Handle(hx, hy, tipX, tipY);
            art.Stroke(X(tipX), tipY, X(24), floatY, Linen);
            art.Stroke(X(24), floatY, X(24), floatY + 1, 0xf24a29, 2);
            return (sign * lean, contact, Cue.FishingRodReel);
        }
        if (job == TaskPose.Sow)
        {
            Arm(15 + reach, 14 - reach);
            if (phase >= contact - 1 && phase < 7)
            {
                int t = phase - contact + 1;
                art.Dot(19 + t, Math.Min(20, 10 + t * t), Brass);
                art.Dot(18 + t, Math.Min(20, 12 + t * t), Linen);
            }
            return (lean, contact, Cue.Sowing);
        }
        if (job == TaskPose.Feed)
        {
            var pixels = BrowserInterop.WorkshopPixels("Feeding", WorkerWidth, WorkerHeight, phase, 8, cycle);
            art.ApplyPainting(4 * pixels[0], 4 * pixels[1], 4 * pixels[2], 4 * pixels[3],
                pixels[4..], null, false, false, 4);
            return (phase is >= 2 and <= 5 ? 1 : 0, 4, Cue.FeedTrough);
        }
        if (job is TaskPose.Smelt or TaskPose.GoldPour)
        {
            var pixels = BrowserInterop.WorkshopPixels(job == TaskPose.Smelt ? "SteelPour" : "GoldPour",
                WorkerWidth, WorkerHeight, phase, 8, cycle);
            art.ApplyPainting(4 * pixels[0], 4 * pixels[1], 4 * pixels[2], 4 * pixels[3],
                pixels[4..], null, false, false, 4);
            return (phase is >= 2 and <= 5 ? 2 : 0, 3, Cue.FurnaceBellows);
        }
        if (job == TaskPose.Brew)
        {
            var pixels = BrowserInterop.WorkshopPixels("Mash", WorkerWidth, WorkerHeight, phase, 8, cycle);
            art.ApplyPainting(4 * pixels[0], 4 * pixels[1], 4 * pixels[2], 4 * pixels[3],
                pixels[4..], null, false, false, 4);
            return (0, 4, Cue.GrainPour);
        }
        if (job is TaskPose.Mill or TaskPose.Bake)
        {
            bool baking = job == TaskPose.Bake;
            int x = 16 + reach, y = baking ? 12 + reach / 2 : 14 - reach;
            Bench(PaleWood);
            if (baking)
            {
                art.Stroke(19, 14, 21 + reach / 2, 14, Linen, 3);
                art.Stroke(18 + reach / 2, 12, 20 + reach / 2, 12, Wood, 2);
            }
            else
            {
                art.Stroke(x, y + 1, x + 2, y, 0x74442a, 4);
                art.Stroke(x, y, x + 2, y - 1, Brass, 2);
                if (reach >= 3)
                    for (int i = y; i < 15; ++i)
                        art.Dot(x + 2 + (i + phase) % 2, i, Linen);
            }
            Arm(x, y);
            return (lean, contact, baking ? Cue.Kneading : Cue.GrainPour);
        }
        if (job == TaskPose.Saw)
        {
            // Feed the log on the sawmill's own bed.
            int x = 15 + reach;
            int y = phase is 5 or 6 ? 12 : 11;
            lean = reach / 2;
            Arm(x, y);
            return (lean, 1, Cue.Sawing);
        }

        if (job == TaskPose.Plant)
            return (art.Planting(cycle * 8 + phase), PlantingPose.Strike, Cue.Planting);

        if (job == TaskPose.Build)
        {
            // A brace at shoulder height, a raised nail in the jamb, and a
            // downward blow on the sill. Each arc returns to the same grip.
            ReadOnlySpan<(int HandX, int HandY, int HeadX, int HeadY, int Lean)> blows = cycle switch
            {
                0 => [(16,12,17,7,0), (15,11,15,6,0), (15,10,13,5,-1), (16,11,16,6,0),
                      (18,11,19,6,2), (17,11,17,6,2), (16,12,16,7,1), (16,12,17,7,0)],
                1 => [(16,12,17,7,0), (16,11,16,6,0), (15,10,14,5,-1), (15,9,13,4,-1),
                      (16,9,16,4,0), (18,9,19,4,2), (17,10,16,5,1), (16,12,17,7,0)],
                _ => [(16,12,17,7,0), (16,10,17,5,-1), (17,11,21,8,1), (18,14,23,14,3),
                      (17,13,21,10,3), (16,13,21,11,2), (16,12,19,8,1), (16,12,17,7,0)]
            };
            var blow = blows[phase];
            lean = blow.Lean;
            art.Hammer(blow.HandX, blow.HandY, blow.HeadX, blow.HeadY);
            Arm(blow.HandX, blow.HandY);
            if (phase == contact || phase == contact + 1)
            {
                int chip = phase - contact;
                int px = cycle == 2 ? 23 : 21;
                int py = cycle == 2 ? 16 : blows[contact].HeadY;
                art.Dot(px + 1 + chip, py - 1 - chip, PaleWood);
                art.Dot(px - 1 - chip, py + 1 + 2 * chip, 0xad733c);
            }
            return (lean, contact, Cue.HammerBlow);
        }

        bool chopping = job is TaskPose.Fell or TaskPose.Butcher;
        bool pick = job is TaskPose.Sample or TaskPose.CutStone;
        // At the site work directly against the frame. A portable bench
        // would appear and disappear at every stop along the facade.
        if (job == TaskPose.Boat)
            Bench(PaleWood);

        // Angular keyframes in degrees above horizontal. The wrist leads the
        // downswing, the head rebounds while the shoulder still leans in.
        ReadOnlySpan<int> arc = cycle switch
        {
            0 => [32, 69, 104, 71, 0, 27, 15, 32],
            1 => [32, 58, 93, 119, 82, 0, 24, 32],
            _ => [32, 86, 55, 0, 20, 11, 22, 32]
        };
        int lift = arc[phase];
        bool impact = phase == contact;
        bool follow = phase == contact + 1;
        lean = impact || follow ? 2 : lift > 80 ? -1 : lift > 42 ? 0 : 1;
        if (job == TaskPose.Forge)
        {
            var pixels = BrowserInterop.WorkshopPixels("Forging", WorkerWidth, WorkerHeight,
                lift, 180, impact ? 1 : follow ? 2 : 0);
            art.ApplyPainting(4 * pixels[0], 4 * pixels[1], 4 * pixels[2], 4 * pixels[3],
                pixels[4..], null, false, false, 4);
            return (lean, contact, Cue.MetalHammering);
        }
        int handX = lift > 80 ? 15 : lift > 42 ? 16 : 17;
        int handY = 12 - Math.Min(4, (lift + 12) / 25);
        if (job == TaskPose.Sample)
            handY += impact || follow ? 3 : 1;
        if (job == TaskPose.Fell && (impact || follow)) handY++;
        double angle = (lift - (job == TaskPose.Sample ? 21 : 0)) * Math.PI / 180;
        double dx = Math.Cos(angle), dy = -Math.Sin(angle);
        int length = pick ? 6 : 5;
        int tx = handX + (int)Math.Round(length * dx);
        int ty = handY + (int)Math.Round(length * dy);
        int HeadX(int along, int across) => X(tx + (int)Math.Round(along * dx - across * dy));
        int HeadY(int along, int across) => ty + (int)Math.Round(along * dy + across * dx);
        void Edge(int a, int b, int c, int d, uint color, int size = 1) =>
            art.Stroke(HeadX(a,b), HeadY(a,b), HeadX(c,d), HeadY(c,d), color, size);

        if (!chopping && !pick)
            art.Hammer(X(handX), handY, X(tx), ty);
        else
        {
            Handle(handX, handY, tx, ty);
            if (pick)
            {
                Edge(-1,-2,0,0,0x48595e,2);
                Edge(0,0,-1,3,0x74888e,2);
                Edge(0,0,-1,3,0xdce9e9);
            }
            else
            {
                Edge(0,-1,0,1,0x48595e,3);
                Edge(-1,1,1,1,0x9babad,2);
                Edge(-1,2,1,2,Linen);
            }
        }
        Arm(handX, handY);
        if ((pick || job == TaskPose.Fell) && (impact || follow))
        {
            int drift = follow ? 2 : 0;
            art.Dot(X(23 + drift), 12 - drift, Linen);
            art.Dot(X(20 - drift), 13 - drift, PaleWood);
        }
        return (sign * lean, contact, job switch
        {
            TaskPose.Fell => Cue.AxeBlow,
            TaskPose.CutStone => Cue.PickBlow, TaskPose.Butcher => Cue.ChoppingBlock,
            TaskPose.Sample => Cue.GeologistSampling,
            TaskPose.Boat => Cue.WoodHammering,
            _ => Cue.HammerBlow
        });
    }

    internal sealed partial class Art : ICarrierArtwork
    {
        public static Art WorkOverlay(int extra = 0) => new(WorkerWidth, WorkerHeight + extra, -13, -19 - extra)
        {
            ZoomPixels = new byte[WorkerWidth * (WorkerHeight + extra) * 64]
        };

        public void CoverRestingArm(int direction, int lean, bool woman)
        {
            // Copy the neighbouring fabric and belt over the resting hand.
            // Stay inside the existing contour, even on the rear-facing figure.
            if (ZoomPixels == null) return;
            int facing = direction == 0 ? 1 : -1;
            int width = (int)Width * 4;
            int first = direction == 4 ? 44 : woman ? 45 : 43;
            for (int y = first + Math.Abs(lean); y < 62; y++)
            {
                int shift = (int)Math.Round(lean * (72 - y) / 14.0);
                int center = width / 2 + shift;
                int donor = center + (direction == 4 ? -6 : 9 * facing);
                int begin = direction == 4 ? -24 : woman ? -9 : -15;
                int end = direction == 4 ? -10 : woman ? 7 : 5;
                for (int i = begin; i <= end; i++)
                {
                    int x = center + (direction == 4 ? i : i * facing);
                    int offset = (y * width + x) * 4;
                    if (ZoomPixels[offset + 3] < 128) continue;
                    int pixel = (y * width + donor) * 4;
                    if (ZoomPixels[pixel + 3] < 128) continue;
                    int light = 180 + 75 * (i - begin) / (end - begin);
                    for (int channel = 0; channel < 3; channel++)
                        ZoomPixels[offset + channel] = (byte)(ZoomPixels[pixel + channel] * light / 255);
                }
            }
        }

        internal void UsePoseScratch(Dictionary<int, byte[]> scratch)
        {
            int size = (int)(Width * Height) * 64;
            if (!scratch.TryGetValue(size, out var bytes))
                scratch[size] = bytes = new byte[size];
            else Array.Clear(bytes);
            ZoomPixels = bytes;
        }

        // The atlas needs only the final raster. Trim zero margins per row
        // without changing the logical frame, its anchors or any colour values.
        internal bool PackedRows { get; private set; }
        internal FrameCrop Crop { get; private set; }
        internal FrameCrop NativeCrop { get; private set; }

        internal void SealPose()
        {
            if (PackedRows) return;
            // Equipment and hit masks are complete. The browser atlas only
            // reads the final 2x/4x raster, never the base Sprite buffer.
            data = null;
            if (ZoomPixels != null) DetailedPixels = null;
            var pixels = ZoomPixels ?? DetailedPixels;
            int scale = ZoomPixels == null ? 2 : 4;
            int width = (int)Width * scale, height = (int)Height * scale;
            if (width > 255 || height > 255) return;
            // WebKit's WASM interpreter intermittently failed in the row
            // packing loop. Keep the bounds in a managed array across the
            // allocation below and only copy nonempty runs by byte offset.
            var bounds = new byte[height * 2];
            int size = bounds.Length;
            int left = width, top = height, right = 0, bottom = 0;
            for (int y = 0; y < height; y++)
            {
                int row = y * width * 4;
                int first = 0, end = width;
                while (first < width && BitConverter.ToUInt32(pixels, row + first * 4) == 0) first++;
                if (first == width) continue;
                while (end > first && BitConverter.ToUInt32(pixels, row + (end - 1) * 4) == 0) end--;
                int count = end - first;
                bounds[2*y] = (byte)first;
                bounds[2*y+1] = (byte)count;
                size += count * 4;
                left = Math.Min(left, first);
                right = Math.Max(right, end);
                top = Math.Min(top, y);
                bottom = y + 1;
            }
            if (size >= pixels.Length) return;
            // Work in whole logical pixels. Retain a transparent rim for
            // bilinear filtering and the penumbra of the projected shadow.
            if (right > 0)
            {
                Crop = new FrameCrop(Math.Max(0, left / scale - 1), Math.Max(0, top / scale - 1),
                    Math.Max(0, (width - right) / scale - 1), Math.Max(0, (height - bottom) / scale - 1));
                // At native density a single transparent texel is enough for
                // bilinear filtering. Round inwards to whole world units.
                NativeCrop = new FrameCrop((left-1)/scale, (top-1)/scale,
                    (width-right-1)/scale, (height-bottom-1)/scale);
            }
            var trimmed = new byte[size];
            System.Buffer.BlockCopy(bounds, 0, trimmed, 0, bounds.Length);
            int offset = bounds.Length;
            for (int y = 0; y < height; y++)
            {
                int length = bounds[2*y+1] * 4;
                if (length == 0) continue;
                System.Buffer.BlockCopy(pixels, (y * width + bounds[2*y]) * 4, trimmed, offset, length);
                offset += length;
            }
            if (ZoomPixels != null) ZoomPixels = trimmed;
            else DetailedPixels = trimmed;
            PackedRows = true;
        }

        internal ReadOnlySpan<byte> Raster(ref byte[] scratch)
        {
            if (!PackedRows) return ZoomPixels ?? DetailedPixels;
            int size = (int)(Width * Height) * (ZoomPixels == null ? 16 : 64);
            return ExpandRows(ref scratch).AsSpan(0, size);
        }

        internal byte[] ExpandRows(ref byte[] scratch)
        {
            int scale = ZoomPixels == null ? 2 : 4;
            int width = (int)Width * scale, height = (int)Height * scale;
            var packed = ZoomPixels ?? DetailedPixels;
            int size = width * height * 4;
            if (scratch == null || scratch.Length < size) scratch = new byte[size];
            else scratch.AsSpan(0, size).Clear();
            int offset = height * 2;
            for (int y = 0; y < height; y++)
            {
                int length = packed[2*y+1] * 4;
                if (length == 0) continue;
                System.Buffer.BlockCopy(packed, offset, scratch, (y * width + packed[2*y]) * 4, length);
                offset += length;
            }
            return scratch;
        }

        Sprite ICarrierArtwork.WithBoots()
        {
            var result = PaintBoots();
            result.SealPose();
            return result;
        }

        internal Art PaintBoots()
        {
            var result = new Art((int)Width, (int)Height) { DoubleSlot = DoubleSlot };
            data.CopyTo(result.data, 0);
            DetailedPixels.CopyTo(result.DetailedPixels, 0);
            result.ZoomPixels = (byte[])ZoomPixels?.Clone();

            // Preserve fine seams and alpha at each density.
            void Equip(byte[] pixels, int scale)
            {
                if (pixels == null) return;
                int width = (int)result.Width * scale, height = (int)result.Height * scale;
                // The cap moves with the stride and lean. Locate its crown after
                // posing, then follow the cloth above the eyes at every density.
                int crown = 0;
                for (; crown < 6 * scale; crown++)
                {
                    int n = 0;
                    for (int x = 0; x < width; x++)
                        if (pixels[(crown * width + x) * 4 + 3] > 128) n++;
                    if (n >= 2 * scale) break;
                }
                if (crown < 6 * scale)
                {
                    for (int x = 0; x < width; x++)
                    {
                        double u = (double)x / width - .5;
                        int top = crown + (int)Math.Round((1.55 - 4 * u * u) * scale);
                        for (int j = 0; j < scale * 1.25; j++)
                        {
                            int at = ((top + j) * width + x) * 4;
                            if (pixels[at+3] == 0) continue;
                            uint dye = j >= scale ? 0x8e470eu : j < .45 * scale ? 0xffea72u : 0xffb311u;
                            pixels[at] = (byte)dye;
                            pixels[at+1] = (byte)(dye >> 8);
                            pixels[at+2] = (byte)(dye >> 16);
                        }
                    }
                }
                // Follow the silhouette of each raised boot independently.
                // Russet leather, a brass cuff and a dark stitched sole.
                for (int x = 0; x < width; x++)
                {
                    int bottom = -1;
                    for (int y = height - 1; y >= 16 * scale; y--)
                    {
                        int offset = (y * width + x) * 4;
                        if (pixels[offset + 3] < 16) continue;
                        if (bottom < 0) bottom = y;
                        int fromSole = bottom - y;
                        if (fromSole >= 4 * scale) break;
                        int light = (pixels[offset] + 2 * pixels[offset+1] + pixels[offset+2]) / 4;
                        bool sole = fromSole * 2 < scale;
                        bool brass = fromSole * 4 >= 9 * scale && fromSole < 3 * scale;
                        uint colour = sole ? 0x291916u : brass ? 0xffc257u : 0xba4923u;
                        int brightness = Math.Clamp((brass ? 174 : 65) + light, 60, 285);
                        for (int c = 0; c < 3; c++)
                            pixels[offset+c] = (byte)Math.Min(255, ((colour >> (8 * c)) & 255) * brightness / 200);
                    }
                }
            }
            Equip(result.data, 1);
            Equip(result.DetailedPixels, 2);
            Equip(result.ZoomPixels, 4);
            return result;
        }

        public void OrientCargo(bool mirror, bool invert)
        {
            if (!mirror && !invert) return;
            void Orient(byte[] pixels, int density)
            {
                if (pixels == null) return;
                var rgba = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(pixels.AsSpan());
                int w = (int)Width * density, h = (int)Height * density;
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        int a = y * w + x;
                        int b = (invert ? h - y - 1 : y) * w + (mirror ? w - x - 1 : x);
                        if (a < b) (rgba[a], rgba[b]) = (rgba[b], rgba[a]);
                    }
            }
            Orient(data, 1);
            Orient(DetailedPixels, 2);
            Orient(ZoomPixels, 4);
        }

        // Poses are expressed in half-pixels. Keep all four source texels inside
        // that sample when the browser uses a high-density atlas.
        void CopySample(Art source, int sx, int sy, int x, int y, bool copyZoom = true)
        {
            if ((uint)x >= Width * 2 || (uint)y >= Height * 2)
                return;
            int src = (sy * (int)source.Width * 2 + sx) * 4;
            var bytes = source.DetailedPixels;
            if (copyZoom && source.ZoomPixels != null)
            {
                ZoomPixels ??= new byte[(int)(Width * Height) * 64];
                int read = (sy * (int)source.Width * 4 + sx) * 8;
                int write = (y * (int)Width * 4 + x) * 8;
                for (int row = 0; row < 2; row++)
                {
                    for (int col = 0; col <= 4; col += 4)
                        if (source.ZoomPixels[read + col + 3] != 0)
                            source.ZoomPixels.AsSpan(read + col, 4).CopyTo(ZoomPixels.AsSpan(write + col, 4));
                    read += (int)source.Width * 16;
                    write += (int)Width * 16;
                }
            }
            if (bytes[src + 3] < 128)
                return;
            int dest = (y * (int)Width * 2 + x) * 4;
            bytes.AsSpan(src, 4).CopyTo(DetailedPixels.AsSpan(dest, 4));
            if ((x & 1) == 0 && (y & 1) == 0)
                bytes.AsSpan(src, 4).CopyTo(data.AsSpan(((y / 2) * (int)Width + x / 2) * 4, 4));
        }

        // Draw moving handles and forearms directly into the HD image. Round
        // caps keep elbows and shafts joined during diagonal movements.
        public void Stroke(int ax, int ay, int bx, int by, uint color, int thickness = 1)
        {
            if (ZoomPixels == null)
            {
                Line(ax, ay, bx, by, color, thickness);
                return;
            }
            int width = (int)Width * 4, height = (int)Height * 4;
            int x0 = 4 * ax + 1, y0 = 4 * ay + 1, x1 = 4 * bx + 1, y1 = 4 * by + 1;
            int dx = x1 - x0, dy = y1 - y0;
            float inverse = 1f / Math.Max(1, dx * dx + dy * dy);
            int radius = 2 * thickness - 1;
            for (int y = Math.Max(0, Math.Min(y0, y1) - radius); y <= Math.Min(height - 1, Math.Max(y0, y1) + radius); ++y)
                for (int x = Math.Max(0, Math.Min(x0, x1) - radius); x <= Math.Min(width - 1, Math.Max(x0, x1) + radius); ++x)
                {
                    float t = Math.Clamp(((x - x0) * dx + (y - y0) * dy) * inverse, 0, 1);
                    float sx = x - x0 - t * dx, sy = y - y0 - t * dy;
                    if (sx * sx + sy * sy > radius * radius) continue;
                    Write(ZoomPixels, width, x, y, color, 255);
                    if ((x & 1) == 0 && (y & 1) == 0)
                        HighDot(x / 2, y / 2, color);
                    if ((x & 3) == 0 && (y & 3) == 0)
                        Write(data, (int)Width, x / 4, y / 4, color, 255);
                }
        }

        internal bool DoubleSlot { get; private set; }

        // Resolve finished 4× paintings into their 2× samples right away.
        // Reserve a double slot for the main poses on a 1× worker atlas.
        public void CompactFrame(bool doubleSlot = true)
        {
            if (ZoomPixels == null) return;
            int stride = (int)Width * 16;
            for (int y = 0; y < Height * 2; y++)
            for (int x = 0; x < Width * 2; x++)
                BrowserAtlasFactory.Sample(ZoomPixels, y * stride * 2 + x * 8, stride,
                    DetailedPixels, y * stride / 2 + x * 4, swap: false);
            ZoomPixels = null;
            DoubleSlot = doubleSlot;
        }

        // The hand-drawn tool strokes, leather and hats are applied after posing.
        // Only promote changed samples so the original painting stays sharp.
        public void FinishWorker()
        {
            if (ZoomPixels == null) return;
            int stride = (int)Width * 16;
            for (int y = 0; y < Height * 2; y++)
                for (int x = 0; x < Width * 2; x++)
                {
                    int src = (y * (int)Width * 2 + x) * 4;
                    if (DetailedPixels[src + 3] < 128) continue;
                    var ink = DetailedPixels.AsSpan(src, 4);
                    int dest = y * 2 * stride + x * 8;
                    if (ink.SequenceEqual(ZoomPixels.AsSpan(dest, 4))) continue;
                    ink.CopyTo(ZoomPixels.AsSpan(dest, 4));
                    ink.CopyTo(ZoomPixels.AsSpan(dest + 4, 4));
                    ink.CopyTo(ZoomPixels.AsSpan(dest + stride, 4));
                    ink.CopyTo(ZoomPixels.AsSpan(dest + stride + 4, 4));
                }
        }

        public void Blit(Art source, int dx, int dy, bool copyZoom = false)
        {
            for (int y = 0; y < source.Height * 2; y++)
                for (int x = 0; x < source.Width * 2; x++)
                    CopySample(source, x, y, x + dx, y + dy, copyZoom);
        }

        public void Lean(Art source, int lean, int topPadding = 0, bool brace = false)
        {
            int drop = Math.Abs(lean);
            int head = 8 + topPadding, hips = 36 + topPadding;
            for (int y = 0; y < Height * 2; y++)
            {
                // Sample backwards so both left and right swings lower the head
                // without skipping rows, cutting off the cap or moving the feet.
                int sy = y >= hips ? y : y <= head + drop ? y - drop :
                    head + (int)Math.Round((y - head - drop) * 28.0 / (28 - drop));
                if (sy < 0) continue;
                float weight = Math.Clamp((hips - sy) / 28f, 0, 1);
                int dx = (int)Math.Round(2 * lean * weight);
                for (int x = 0; x < source.Width * 2; x++)
                {
                    // In a lunge extend just the leading boot below the knee,
                    // or plant the rear boot when recoiling. Keep the sole level.
                    int step = brace && (lean > 0) == (x >= WorkerWidth) && Math.Abs(lean) >= 2
                        ? Math.Sign(lean) * Math.Clamp(y - 33, 0, Math.Abs(lean) - 1) : 0;
                    CopySample(source, x, sy, x + dx + step, y);
                }
            }
        }

        // The upper-body layer and the painted torso share the hip transform.
        internal readonly record struct FallFrame(float X, float Y, float Radians);
        internal static readonly FallFrame[] FallFrames = new FallFrame[16];

        public void Fall(Art source, int phase)
        {
            // The shoulders lead the recoil. The boots trail, then swing up
            // on impact. The entire silhouette fades together after the bounce.
            ReadOnlySpan<int> torso = [0,-12,-25,-38,-49,-59,-67,-73,-78,-82,-87,-96,-91,-86,-89,-90];
            ReadOnlySpan<int> legs = [0,5,7,2,-9,-24,-39,-53,-65,-76,-85,-100,-105,-94,-83,-88];
            const int w = WorkerWidth * 4, h = WorkerHeight * 4, hip = 56, floor = 83;
            var pixels = new byte[w * h * 4];
            double upper = torso[phase] * Math.PI / 180;
            double lower = legs[phase] * Math.PI / 180;
            double centre = w * .5 - 15 * Math.Sin(upper);
            double drop = 0;
            var pose = DuelStance(source);
            if (pose.ZoomPixels == null) return;
            var guard = DuelChoreography.At(0,0);
            (int hx, int hy, int tx, int ty) = phase switch
            {
                0 => (13 + guard.HandX, 19 + guard.HandY, 13 + guard.TipX, 19 + guard.TipY),
                1 => (16, 11, 22, 5),
                2 => (16, 12, 24, 9),
                3 => (15, 14, 23, 15),
                _ => (14, 15, 21, 19)
            };
            pose.Arm(10, 10, hx, hy);
            if (phase < 3) pose.Blade(hx, hy, tx, ty);
            var image = pose.ZoomPixels;
            // The lowest opaque boot, shoulder or helmet touches the ground.
            for (int y = 0; y < h; y++)
            {
                double angle = y >= hip ? lower : upper;
                double sin = Math.Sin(angle), cos = Math.Cos(angle);
                for (int x = 0; x < w; x++)
                    if (image[(y * w + x) * 4 + 3] >= 128)
                        drop = Math.Max(drop, (x - w * .5) * sin + (y - hip) * cos);
            }
            FallFrames[phase] = new((float)centre / 4, (float)(floor - drop) / 4, (float)upper);
            for (int pass = 0; pass < 2; pass++)
            {
                double angle = pass == 0 ? lower : upper;
                double sin = Math.Sin(angle), cos = Math.Cos(angle);
                for (int y = 0; y <= floor; y++)
                for (int x = 0; x < w; x++)
                {
                    double dx = x - centre, dy = y - floor + drop;
                    int sx = (int)Math.Round(dx * cos + dy * sin) + w / 2;
                    int sy = (int)Math.Round(-dx * sin + dy * cos) + hip;
                    if ((uint)sx >= w || (uint)sy >= h || (pass == 0 ? sy < hip - 4 : sy > hip + 4))
                        continue;
                    int src = (sy * w + sx) * 4, dest = (y * w + x) * 4;
                    if (image[src + 3] == 0) continue;
                    image.AsSpan(src, 4).CopyTo(pixels.AsSpan(dest, 4));
                }
            }
            if (phase >= 3)
            {
                // Place it behind the fallen figure once the shoulder lands.
                var blade = WorkOverlay();
                (int x, int y, int tipY) = phase switch
                {
                    3 => (16, 11, 6),
                    4 => (16, 10, 7),
                    5 => (16, 10, 9),
                    6 => (16, 11, 13),
                    7 => (16, 12, 16),
                    8 => (16, 14, 18),
                    9 => (16, 16, 19),
                    10 or 12 => (16, 18, 20),
                    _ => (16, 20, 20)
                };
                blade.Blade(x, y, x + 8, tipY, loose: true);
                for (int i = 0; i < pixels.Length; i += 4)
                    if (blade.ZoomPixels[i + 3] > 0 && (phase < 7 || pixels[i + 3] == 0))
                        blade.ZoomPixels.AsSpan(i, 4).CopyTo(pixels.AsSpan(i, 4));
            }
            ApplyPainting(0, 0, w, h, pixels, null, false, false, 4);
        }

        public void PlantingSpade(Vector2 hand, float angle)
        {
            var shaft = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
            var side = new Vector2(-shaft.Y, shaft.X);
            Vector2 At(float along, float across = 0) => hand + along * shaft + across * side;
            PaintLimb(At(-2), At(5), .57f, .46f, 0x522917);
            PaintLimb(At(-2,-.1f), At(5,-.1f), .31f, .22f, 0xdd9b51);
            PaintLimb(At(-2,-.88f), At(-2,.88f), .57f, .57f, 0x522917);
            PaintLimb(At(-2.1f,-.8f), At(-2.1f,.8f), .27f, .27f, 0xe7a352);
            // The steel socket widens into a shallow scoop with a central rib.
            PaintLimb(At(3.5f), At(5.2f), .49f, 1.36f, 0x273c42);
            PaintLimb(At(5.2f), At(7.25f), 1.36f, .23f, 0x273c42);
            PaintLimb(At(4), At(5.2f), .4f, 1.1f, 0x73909a);
            PaintLimb(At(5.2f), At(6.96f), 1.1f, .18f, 0xb8d4d5);
            PaintLimb(At(4.75f,-.58f), At(6.78f), .39f, .12f, 0xf4f1d5);
            PaintLimb(At(3.6f), At(6.24f), .24f, .08f, 0x445762);
        }

        public void Hammer(int hx, int hy, int tx, int ty)
        {
            double dx = tx - hx, dy = ty - hy;
            double length = Math.Sqrt(dx * dx + dy * dy);
            double ux = dx / length, uy = dy / length;
            for (int y = Math.Min(hy, ty) * 2 - 5; y <= Math.Max(hy, ty) * 2 + 5; y++)
            {
                for (int x = Math.Min(hx, tx) * 2 - 5; x <= Math.Max(hx, tx) * 2 + 5; x++)
                {
                    if ((uint)x >= Width * 2 || (uint)y >= Height * 2) continue;
                    double ax = x * .5 - hx, ay = y * .5 - hy;
                    double along = ax * ux + ay * uy, across = ax * uy - ay * ux;
                    uint color;
                    // Narrow the peen on one end and give the striking face a square poll.
                    if (across >= -2.3 && across <= 1.9 &&
                        Math.Abs(along - length) <= (across > .7 ? .6 : 1.0))
                        color = along > length + .45 || across < -1.8 ? 0x43555au :
                            along < length - .5 ? 0x8c9d9du : 0x667b80u;
                    else if (along >= -.8 && along <= length && Math.Abs(across) <= .8)
                        color = across < 0 ? 0xb1834au : 0x654229u;
                    else continue;
                    HighDot(x, y, color);
                    if ((x & 1) == 0 && (y & 1) == 0)
                        Write(data, (int)Width, x / 2, y / 2, color, 255);
                }
            }
            Dot(hx, hy, 0xe5b180);
        }

        // The four new paintings have independent limb silhouettes. Coordinates
        // below are half pixels about the centre line of the 26 x 23 canvas.
        public void WalkBetween(Art source, int view, int phase, bool knight, bool loaded, bool bothHandsBusy = false)
        {
            bool axial = view is 7 or 10;
            int facing = view is 8 or 9 ? -1 : 1;
            int depth = view >= 9 ? -1 : 1;
            float along = axial ? 0 : .84f;
            float cycle = phase * MathF.PI / 4;
            float stride = MathF.Sin(cycle);
            int mid = (int)source.Width;
            int origin = (int)Width - mid;
            float cuff = axial ? 4.45f : depth > 0 ? 3.85f : 3.5f;
            void Arm(bool near)
            {
                float side = facing * depth * (near ? -1 : 1);
                float swing = side * MathF.Sin(cycle - .22f) * (loaded ? .5f : 1);
                var start = new Vector2(Width * .5f + side * cuff, 10.65f);
                var elbow = start + new Vector2(along * swing, 1.65f + depth * swing * .32f);
                var fist = elbow + new Vector2(along * (swing + facing * .45f), 1.55f + depth * swing * .5f);
                PaintArm(start, elbow, fist, fist + new Vector2(.48f * facing, -.25f), !near);
            }
            if (!knight && !axial && !bothHandsBusy) Arm(false);
            for (int y = 0; y < 46; y++)
            for (int x = 0; x < mid * 2; ++x)
            {
                int side = facing > 0 ? x - mid : mid - 1 - x;
                int sy = y, sx = x;
                if (y >= 32)
                {
                    float leg = x < mid ? 1 : -1;
                    float bend = Math.Clamp((y - 32) / 8f, 0, 1);
                    float lift = MathF.Max(0, leg * MathF.Cos(cycle));
                    sy -= (int)MathF.Round((leg * stride * depth * (axial ? 2 : 1) - 2 * lift) * bend);
                    if ((uint)sy >= 46) continue;
                    sx -= (int)MathF.Round(leg * stride * facing * along * 3 * bend);
                    if ((x < mid) != (sx < mid) || (uint)sx >= 2 * mid) continue;
                }
                if (!knight && y is >= 21 and <= 31)
                {
                    // Replace the painted forearms below the cuffs. Preserve the belt.
                    if (Math.Abs(side) > 6) continue;
                    // In the oblique paintings the fist reaches almost to
                    // the centre below the belt. The raised arms uncover it.
                    if (bothHandsBusy && !axial)
                    {
                        int inner = y < 26 ? -3 : -1;
                        int donor = Math.Clamp(side * depth, inner, 4) * depth;
                        sx = mid + (facing > 0 ? donor : -1 - donor);
                    }
                    else if (side * depth <= -5) sx = mid - facing * depth * 4;
                }
                if (knight && y is >= 20 and < 36)
                {
                    // Move the attached gauntlet and sword with their shoulder.
                    bool blade = depth > 0 ? side < -3 : side > 5;
                    float amount = Math.Min(1, (y - 20) / 9f) * stride;
                    if (blade) sx = x + (int)MathF.Round(facing * along * amount * 2);
                    if (axial && Math.Abs(side) > 7)
                        sy = y + (int)MathF.Round(Math.Sign(side) * amount);
                }
                if ((uint)sx < 2 * mid) CopySample(source, sx, sy, x + origin, y);
            }
            if (!knight && axial && !bothHandsBusy)
            {
                // Both arms cradle the load through the back view, so the
                // supporting hand can change sides without a dangling frame.
                if (loaded && view == 10)
                    PaintArm(new(Width * .5f - cuff, 10.65f), new(Width * .5f - 5, 12.55f),
                        new(Width * .5f - 4, 12.75f), new(Width * .5f - 4, 12), true);
                else Arm(false);
            }
            if (!knight && !loaded && !bothHandsBusy) Arm(true);
        }

        public void Walk(Art source, int direction, int phase, bool knight, bool loaded, bool woman, bool bothHandsBusy = false)
        {
            ReadOnlySpan<int> swing = [0, 3, 5, 3, 0, -3, -5, -3];
            ReadOnlySpan<int> lift = [3, 2, 0, 0, 0, 0, 0, 2];
            int facing = direction is 2 or 3 or 4 ? -1 : 1;
            int depth = direction is 1 or 2 ? 1 : direction is 4 or 5 ? -1 : 0;
            int mid = (int)source.Width;
            int origin = (int)Width - mid;
            int nearLeg = (depth >= 0) == (facing > 0) ? 0 : 1;
            // The shoulders lead the wrist slightly. Keep each arm opposite
            // its own boot, including after a turn or a change of load.
            float cycle = (phase + nearLeg * 4) * (MathF.PI / 4);
            float stride = MathF.Sin(cycle);
            float follow = MathF.Sin(cycle - .24f);
            if (!knight && !bothHandsBusy)
                SwingArm(facing, depth, stride, follow, far: true, loaded);
            for (int pass = 0; pass < 2; pass++)
            {
                // In profile most of the far boot is hidden. Reuse the complete
                // near boot and put the far one a step behind, rather than
                // tearing the visible boot apart at the vertical centreline.
                int leg = depth == 0 && facing > 0 ? 1 - pass : pass;
                int f = (phase + leg * 4) & 7;
                bool farBoot = depth == 0 && pass == 0;
                double footY = depth * swing[f] * .55 - lift[f] - (farBoot ? 2 : 0);
                int pivot = knight ? 34 : 29;
                if (knight) footY *= .55;
                for (int y = 0; y < Height * 2; y++)
                {
                    // Sample the stretched leg backwards from each output scanline. This
                    // keeps calves continuous on diagonals as one foot approaches the camera.
                    int sy = (int)Math.Round(y <= pivot ? y : y >= 40 + footY ? y - footY :
                        pivot + (y - pivot) / (1 + footY / (40 - pivot)));
                    if ((uint)sy >= source.Height * 2) continue;
                    if (knight && (sy < 35 || y < 34)) continue;
                    float weight = Math.Clamp((sy - pivot) / (float)(40 - pivot), 0, 1);
                    // Flex the knee on the advancing leg. The supporting
                    // foot moves backward at the speed of the ground.
                    double knee = lift[f] * .65 * Math.Sin(Math.PI * weight);
                    int dx = (int)Math.Round(facing * (swing[f] * weight * (depth == 0 ? 1.0 : .54) + knee));
                    int seam = mid - (depth < 0 ? 2 * facing : 0);
                    int start = leg == 0 ? 0 : seam, end = leg == 0 ? seam : mid * 2;
                    if (depth == 0 && sy >= 31)
                    {
                        int toe = Math.Clamp(1 + (sy - 36) * 2, 1, 5);
                        start = facing > 0 ? 0 : mid - toe;
                        end = facing > 0 ? mid + toe : mid * 2;
                        if (farBoot) dx += facing;
                    }
                    for (int x = start; x < end; x++)
                    {
                        // The resting tip extends down past the hem.
                        if (knight && sy < 38 && IsSwordPixel(x * 2, sy * 2, facing, depth)) continue;
                        int sample = x;
                        if (!knight && sy is >= 20 and <= 30)
                        {
                            int side = facing > 0 ? x - mid : mid - 1 - x;
                            if (TunicSample(side, sy, depth, woman) is not int donor) continue;
                            sample = mid + (facing > 0 ? donor : -1 - donor);
                        }
                        CopySample(source, sample, sy, x + dx + origin, y);
                    }
                }
            }
            if (!knight && !loaded)
                SwingArm(facing, depth, -stride, -follow, far: false, loaded);
            if (knight)
                March(source, facing, depth, -follow);
        }

        // Half-pixel masks for the three painted views, before mirroring.
        // Remove both resting fists and extend cloth or belt across the gap.
        // In profile the two paintings have different braid and buckle positions.
        static int? TunicSample(int side, int row, int depth, bool woman)
        {
            if (depth == 0)
            {
                if (row < 21 || side < (woman ? -4 : -7) || side > 3) return side;
                if (woman && row is 23 or 24) return 1;
                return row <= 26 ? 4 : 5;
            }
            if (depth > 0)
            {
                if (row < 29 && side >= (row == 20 ? 9 : 7)) return null;
                if (row >= 22 && side < -7) return null;
                if (row >= 22 && side <= -5) return -4;
                if (row < 29 && side >= 6) return 5;
            }
            else
            {
                if (row is >= 22 and <= 27 && side < -8) return null;
                if (row >= 23 && side >= 7) return null;
                if (row >= 23 && side >= 4) return 3;
            }
            return side;
        }

        // Rotate the two rigid segments in the plane of travel before projecting
        // into the six views. The elbow stays flexed towards the walking direction.
        void SwingArm(int facing, int depth, float swing, float follow, bool far, bool loaded)
        {
            float offset = depth == 0 ? (far ? 1.65f : -1.25f) : depth * (far ? 4.15f : -4.5f);
            var cuff = new Vector2(Width * .5f + facing * offset, far ? 10.25f : 11.35f);
            Vector2 Project(float angle, float length)
            {
                float reach = length * MathF.Sin(angle);
                return new Vector2(facing * reach * (depth == 0 ? 1 : .54f),
                    length * MathF.Cos(angle) + depth * reach * .45f);
            }
            float amplitude = loaded ? .57f : 1;
            float angle = -.22f + swing * .61f * amplitude;
            cuff += Project(angle, .74f) - new Vector2(0, .74f);
            var elbow = cuff + Project(angle, 1.67f);
            var fist = elbow + Project(.36f + follow * .76f * amplitude, 1.7f);
            var thumb = fist + new Vector2(.72f * facing, -.27f);
            PaintArm(cuff, elbow, fist, thumb, far);
        }

        public void WorkArm(int lean, int facing, float x, float y, bool rear = false)
        {
            // Match the shear at the sleeve in Lean, not the larger head displacement.
            float shift = MathF.Round(lean * 1.1f) * .5f;
            var cuff = new Vector2(13 + facing * ((rear ? 3.8f : -1.65f) + shift),
                11.25f + Math.Abs(lean) * .25f);
            var hand = new Vector2(x, y);
            var delta = hand - cuff;
            float distance = Math.Max(.1f, delta.Length());
            float bend = Math.Min(2.35f, MathF.Sqrt(Math.Max(0, 3.55f * 3.55f - distance * distance / 4)));
            var elbow = cuff + delta * .47f + new Vector2(-delta.Y, delta.X) *
                (bend / distance * facing);
            PaintArm(cuff, elbow, hand, hand + new Vector2(-.45f * facing, -.4f), false);
        }

        public void PaintArm(Vector2 cuff, Vector2 elbow, Vector2 fist, Vector2 thumb, bool far)
        {
            ZoomPixels ??= new byte[(int)(Width * Height) * 64];
            // Taper towards the wrist. The hand, thumb and knuckles sit on
            // the same joint, even when the forearm points into the screen.
            const uint edge = 0x583323;
            float sleeve = far ? 1.17f : 1.35f;
            // Set the joint just inside the painted sleeve, leaving its trim visible.
            PaintLimb(cuff, elbow, sleeve, 1.22f, edge);
            PaintLimb(elbow, fist, 1.22f, .91f, edge);
            PaintLimb(fist, fist, 1.31f, 1.31f, edge);
            PaintLimb(thumb, thumb, .83f, .83f, edge);
            PaintLimb(cuff, elbow, sleeve - .38f, .84f, far ? 0xb96840u : 0xdb8952u);
            PaintLimb(elbow, fist, .84f, .58f, far ? 0xc67749u : 0xf1a968u);
            PaintLimb(fist, fist, .94f, .94f, far ? 0xd0834eu : 0xf4b273u);
            var light = new Vector2(-.27f, -.18f);
            PaintLimb(elbow + light, fist + light, .36f, .26f, far ? 0xd88c53u : 0xffbc7du);
            PaintLimb(thumb, thumb, .64f, .64f, far ? 0xac5a38u : 0xc07144u);
            PaintLimb(thumb + light * .6f, thumb, .45f, .41f, far ? 0xe79660u : 0xffca8eu);
        }

        void PaintLimb(Vector2 start, Vector2 end, float r0, float r1, uint colour)
        {
            var delta = end - start;
            float inverse = 1 / MathF.Max(.001f, delta.LengthSquared());
            float padding = MathF.Max(r0, r1) + .125f;
            var min = Vector2.Max(Vector2.Zero, (Vector2.Min(start, end) - new Vector2(padding)) * 4);
            var max = Vector2.Min(new Vector2(Width, Height) * 4, (Vector2.Max(start, end) + new Vector2(padding)) * 4);
            for (int y = (int)min.Y; y < max.Y; y++)
                for (int x = (int)min.X; x < max.X; x++)
                {
                    var point = new Vector2(x + .5f, y + .5f) * .25f - start;
                    float t = Math.Clamp(Vector2.Dot(point, delta) * inverse, 0, 1);
                    float radius = r0 + (r1 - r0) * t;
                    float cover = (radius - (point - t * delta).Length()) * 4 + .5f;
                    if (cover <= 0) continue;
                    int index = (y * (int)Width * 4 + x) * 4;
                    int opacity = (int)(Math.Min(1, cover) * 255);
                    int under = ZoomPixels[index + 3] * (255 - opacity) / 255;
                    int alpha = opacity + under;
                    if (alpha == 0) continue;
                    for (int channel = 0; channel < 3; channel++)
                        ZoomPixels[index + channel] = (byte)((((colour >> (channel * 8)) & 255) * opacity
                            + ZoomPixels[index + channel] * under) / alpha);
                    ZoomPixels[index + 3] = (byte)alpha;
                    if ((x & 1) == 0 && (y & 1) == 0)
                        ZoomPixels.AsSpan(index, 4).CopyTo(DetailedPixels.AsSpan((y * (int)Width + x / 2) * 4, 4));
                    if ((x & 3) == 0 && (y & 3) == 0)
                        ZoomPixels.AsSpan(index, 4).CopyTo(data.AsSpan((y / 4 * (int)Width + x / 4) * 4, 4));
                }
        }
    }
}
