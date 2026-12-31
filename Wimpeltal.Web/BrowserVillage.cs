using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.JavaScript;
using Wimpeltal.Render;

namespace Wimpeltal.Web;

internal static partial class BrowserInterop
{
    [JSImport("drawVillage", Module)]
    internal static partial void DrawVillage(float clock, float zoom, int width, int height, float wind,
        float shower, float rainbow, float bowX, float bowY, float bowWidth, [JSMarshalAs<JSType.MemoryView>] Span<byte> sprites);
}

internal sealed partial class BrowserView
{
    // All events run on simulation time. No cosmetic random choices enter a save or a replay.
    enum VillagePose { Dog, Cat, Deer, Cup, Greeting, Cheer }
    readonly float[] villageSprites = new float[7 * 48];
    int villageCount;
    uint rainbowTile, rainbowWindow = uint.MaxValue;
    float rainbowWidth;
    float villageTime, nextLook, nextDog, nextDeer, dogStart, deerStart, nextWildDeer;
    uint greetingA, greetingB;
    readonly HashSet<uint> greetingLoaded = new();
    float greetingStart, nextGreeting;
    readonly List<(uint Id, Vector2 Feet, Vector2 Heading)> neighbours = new(32);
    readonly List<uint> cats = new(8);
    readonly Dictionary<uint, float> jumps = new();
    readonly uint[] dogTrail = new uint[6];
    readonly Direction[] dogDirections = new Direction[5];
    int dogLength;
    DogExit? dogExit;
    float dogAbort, deerAbort;
    const float Retreat = .32f;
    readonly record struct DogExit(uint Cover, Map.Object Kind, Vector2 Edge, Vector2 End, float Approach, float Duration);
    DeerTrail? deer;
    uint? deerExit;
    internal bool VillageActive { get; private set; }
    // Deer and dog also live on weak devices from balanced graphics on.
    // Low graphics go without any of this.
    bool animalsActive;
    internal float VillageWind { get; private set; }
    float villageRain;
    const float LifeRate = Global.TICKS_PER_SEC * GameState.DEFAULT_GAME_SPEED;

    void BeginVillage(bool reset, bool disabled, bool simple, float scale)
    {
        villageCount = 0;
        villageRain = 0;
        cats.Clear();
        if (reset) rainbowWindow = uint.MaxValue;
        animalsActive = !disabled && RoadGame?.Map.RenderMap != null;
        VillageActive = animalsActive && !simple;
        if (!animalsActive)
        {
            cats.Clear();
            nextLook = 0;
            VillageWind = 0;
            return;
        }
        var map = RoadGame.Map;
        villageTime = RoadGame.SimulationTicks / LifeRate;
        VillageWind = simple ? 0 : .72f * MathF.Sin(.061f * villageTime + .64f) + .24f * MathF.Sin(.18f * villageTime);
        if (simple) greetingA = greetingB = 0;
        if (reset || nextLook == 0)
        {
            greetingA = greetingB = 0;
            nextLook = nextDog = nextDeer = nextGreeting = villageTime;
            nextWildDeer = villageTime + 20;
            deer = null;
            dogLength = 0;
        }
        if (villageTime < nextLook) return;
        nextLook = villageTime + .2f;
        var center = map.RenderMap.GetCenteredPosition();
        if (villageTime >= nextDog && dogLength == 0)
        {
            FindTrail(map, center);
            nextDog = villageTime + (dogLength > 0 ? System.Random.Shared.Next(20, 39) : 3);
        }
        if (VillageActive ? villageTime >= nextGreeting || villageTime >= nextDeer : deer == null && villageTime >= nextDeer)
            LookForEncounters(map, scale);
        // Woods without a lumberjack have deer too, only less often.
        if (deer == null && villageTime >= nextWildDeer)
        {
            FindDeer(map, map.PositionAddSpirally(center, (uint)System.Random.Shared.Next(91)));
            if (deer == null) nextWildDeer = villageTime + 1.5f;
        }
    }

    internal void AddHouseCat(uint position) => cats.Add(position);

    void LookForEncounters(Map map, float scale)
    {
        neighbours.Clear();
        var screen = VirtualScreen.Size;
        foreach (var node in ((BrowserLayer)layers[Layer.Serfs]).Nodes)
        {
            if (!node.Visible || node.Opacity < .95f || node.Walker is not { } actor ||
                node.BehindCounter || node.Feet is not { } feet) continue;
            float x = feet.X * scale + MapScreenX, y = feet.Y * scale + MapScreenY;
            if (x < CropX || y < CropY || x > screen.Width - CropX || y > screen.Height - CropY) continue;
            if (villageTime >= nextDeer && deer == null && actor.SerfType == Serf.Type.Lumberjack &&
                actor.SerfState is Serf.State.FreeWalking or Serf.State.Logging)
                FindDeer(map, actor.Position);
            if (!VillageActive || villageTime < nextGreeting || actor.IsKnight || node.Travel < 0 ||
                actor.SerfState is not (Serf.State.Walking or Serf.State.Transporting) ||
                node.Tangent.LengthSquared() < .01f) continue;
            var p = new Vector2(feet.X, feet.Y) + node.Subpixel + Lanes.Offset(actor.Index);
            var heading = Vector2.Normalize(node.Tangent);
            foreach (var other in neighbours)
            {
                var gap = other.Feet - p;
                if (gap.LengthSquared() is < 80 or > 380 || Vector2.Dot(heading, other.Heading) > -.55f ||
                    Vector2.Dot(gap, heading) < 6 || Vector2.Dot(gap, other.Heading) > -6) continue;
                greetingA = actor.Index;
                greetingB = other.Id;
                greetingLoaded.Clear();
                if (actor.SerfState == Serf.State.Transporting) greetingLoaded.Add(greetingA);
                if (RoadGame.GetSerf(greetingB)?.SerfState == Serf.State.Transporting) greetingLoaded.Add(greetingB);
                greetingStart = villageTime;
                nextGreeting = villageTime + System.Random.Shared.Next(9, 22);
                break;
            }
            if (neighbours.Count < 32) neighbours.Add((actor.Index, p, heading));
        }
        if (nextDeer <= villageTime) nextDeer = villageTime + .7f;
    }

    static Vector2 Travel(Map map, uint from, uint to)
    {
        int row = map.DistanceY(from, to);
        return new Vector2(32 * map.DistanceX(from, to) - 16 * row,
            20 * row + 4 * ((int)map.GetHeight(from) - (int)map.GetHeight(to)));
    }

    static Vector2 Roadside(Vector2 d) => Vector2.Normalize(new Vector2(-d.Y,d.X)) * 5.6f;

    DogExit? FindDogExit(Map map, uint previous, uint last)
    {
        // Pick once per trail. All offsets stay relative to the final tile,
        // so a pan, zoom or map seam cannot move the hiding place.
        var forward = Travel(map, previous, last);
        var start = Roadside(forward);
        DogExit? best = null;
        float cost = float.MaxValue;
        for (int i = 0; i < 6; ++i)
        {
            var dir = (Direction)i;
            uint tile = map.Move(last, dir);
            if (map.RoadSegmentInWater(last, dir)) continue;
            var kind = map.GetObject(tile);
            var end = Travel(map, last, tile);
            float radius;
            if (kind is >= Map.Object.Tree0 and <= Map.Object.Pine7)
            {
                end.Y -= 17; // broad lower canopy, above the bare trunk
                radius = 13;
            }
            else if (kind is >= Map.Object.LargeRock and <= Map.Object.Stone2)
            {
                end.Y -= 4;
                radius = 14;
            }
            else if (map.HasBuilding(tile) && RoadGame.GetBuildingAtPosition(tile) is { IsDone:true, IsBurning:false } house &&
                house.BuildingType is not (Building.Type.Sawmill or Building.Type.PigFarm or Building.Type.Boatbuilder))
            {
                end.X += RoadCurve.FoundationX(house.BuildingType);
                end.Y += RoadCurve.FoundationY(house) - 13;
                radius = kind == Map.Object.Castle ? 37 : kind == Map.Object.LargeBuilding ? 26 : 17;
            }
            else continue;
            // Reach the side before going behind the facade. Walking straight
            // towards its centre would switch depth in full view of the player.
            float side = end.X > start.X ? -1 : 1;
            var edge = end + new Vector2(side * (radius + 7), 0);
            var approach = Vector2.Distance(start, edge);
            float score = approach + radius + Math.Max(0, -Vector2.Dot(forward, edge-start)/forward.Length());
            if (score >= cost) continue;
            cost = score;
            best = new(tile, kind, edge, end, approach/28, (approach + radius + 7)/28);
        }
        return best;
    }

    void FindTrail(Map map, uint center)
    {
        int seed = System.Random.Shared.Next(217);
        for (int i = 0; i < 217; i++)
        {
            uint start = map.PositionAddSpirally(center, (uint)((seed + i) % 217));
            if (!map.HasFlag(start) || !map.HasOwner(start) || !map.TypesWithin(start, Map.Terrain.Grass0, Map.Terrain.Snow1)) continue;
            for (int j = 0; j < 6; j++)
            {
                Direction dir = (Direction)((j + seed) % 6);
                if (!map.HasPath(start, dir)) continue;
                uint tile = start;
                dogTrail[0] = start;
                int n = 1;
                while (n < dogTrail.Length)
                {
                    if (map.RoadSegmentInWater(tile, dir)) break;
                    dogDirections[n - 1] = dir;
                    tile = map.Move(tile, dir);
                    if (map.HasBuilding(tile) || !map.TypesWithin(tile, Map.Terrain.Grass0, Map.Terrain.Snow1)) break;
                    dogTrail[n++] = tile;
                    if (map.HasFlag(tile)) break;
                    int onward = (int)map.Paths(tile) & ~(1 << (int)dir.Reverse());
                    if (onward == 0) break;
                    dir = (Direction)BitOperations.TrailingZeroCount((uint)onward);
                }
                if (n < 3) continue;
                dogLength = n;
                dogExit = FindDogExit(map, dogTrail[n-2], dogTrail[n-1]);
                if (dogExit == null && FindDogExit(map, dogTrail[1], dogTrail[0]) is { } reverse)
                {
                    // Use the same road in reverse when only its start offers cover.
                    Array.Reverse(dogTrail, 0, n);
                    Array.Reverse(dogDirections, 0, n-1);
                    for (int k = 0; k < n-1; ++k) dogDirections[k] = dogDirections[k].Reverse();
                    dogExit = reverse;
                }
                dogStart = villageTime;
                dogAbort = float.PositiveInfinity;
                return;
            }
        }
    }

    void FindDeer(Map map, uint worker)
    {
        deer = DeerTrail.Find(map, worker, System.Random.Shared.Next(114));
        if (!deer.HasValue) return;
        deerExit = null;
        deerStart = villageTime;
        deerAbort = float.PositiveInfinity;
        nextDeer = villageTime + System.Random.Shared.Next(26, 55);
        nextWildDeer = villageTime + System.Random.Shared.Next(45, 90);
    }

    void AddLife(VillagePose pose, float x, float y, float phase, float facing, float depth, float alpha = 1)
    {
        if (villageCount == villageSprites.Length || alpha <= 0) return;
        villageSprites[villageCount++] = (int)pose;
        villageSprites[villageCount++] = x;
        villageSprites[villageCount++] = y;
        villageSprites[villageCount++] = phase;
        villageSprites[villageCount++] = facing;
        villageSprites[villageCount++] = depth;
        villageSprites[villageCount++] = Math.Min(1, alpha);
    }

    internal static float SipTime(uint ticks, uint id) => (ticks / LifeRate + id * 13.17f) % 47;

    internal void DrawTankard(uint id, float x, float y, float scale, float depth)
    {
        float t = SipTime(RoadGame.SimulationTicks, id);
        if (t >= 2.6f) return;
        AddLife(VillagePose.Cup, x + 3 * scale, y + 3.8f * scale, t / 2.6f, 1, depth + .000003f);
    }

    internal void AnimateVillager(BrowserNode node, float x, float foot, float scale, float depth, ref float y, ref float h)
    {
        uint id = node.WorkerId;
        if (id == greetingA || id == greetingB)
        {
            float t = (villageTime - greetingStart - (id == greetingB ? .24f : 0)) / .68f;
            if (t is >= 0 and <= 1)
            {
                float nod = greetingLoaded.Contains(id) ? 0 : .045f * MathF.Sin(MathF.PI * t);
                y += (foot - y) * nod;
                h *= 1 - nod;
                if (node.Walker != null) AddLife(VillagePose.Greeting, x, foot, t, id == greetingA ? 1 : -1, depth + .000001f);
            }
        }
        if (jumps.Count > 0 && jumps.TryGetValue(id, out float lift))
        {
            y -= scale * lift;
            foot -= scale * lift;
        }
        if (node.Walker?.TavernCheerTick is uint cheerTick)
        {
            float elapsed = unchecked(RoadGame.SimulationTicks - cheerTick) / LifeRate;
            if (elapsed is > 0 and < 1.65f)
                AddLife(VillagePose.Cheer, x, foot, elapsed / 1.65f, 1, depth + .000003f);
        }
        if (node.Walker is not { SerfType: Serf.Type.Builder, CelebrationTick: uint tick }) return;
        float age = unchecked(RoadGame.SimulationTicks - tick) / LifeRate;
        if (age >= 1.2f) return;
        AddLife(VillagePose.Cheer, x, foot, age / 1.2f, 1, depth + .000001f);
    }

    void DrawVillage(float scale)
    {
        if (!animalsActive) return;
        var map = RoadGame.Map;
        var screen = VirtualScreen.Size;
        void Animal(VillagePose pose, uint tile, Vector2 offset, float phase, float facing, float opacity)
        {
            var point = map.RenderMap.CoordinateSpace.TileSpaceToViewSpace(tile);
            float x = (point.X + offset.X) * scale + MapScreenX, y = point.Y + offset.Y;
            float sy = y * scale + MapScreenY;
            if (x < CropX - 14 * scale || x > screen.Width - CropX + 14 * scale ||
                sy < CropY || sy > screen.Height - CropY + 24 * scale) return;
            AddLife(pose, x, sy, phase, facing, .05f + (y + RenderSerf.PaintedFootDepth) * .00001f, opacity);
        }

        Vector2 TravelLeg(uint from, uint to) => Travel(map, from, to);
        // Signed atlas views: profile, coming towards us, going away. Pick
        // the row from the map, so a steep incline cannot reverse the view.
        static int Facing(float dx, float dy) => (dx < 0 ? -1 : 1) * (dy == 0 ? 1 : dy > 0 ? 2 : 3);
        int Heading(uint from, uint to) => Facing(TravelLeg(from, to).X, map.DistanceY(from, to));

        foreach (uint home in cats)
            Animal(VillagePose.Cat, home, new Vector2(8, 7), villageTime + home % 17, 1, 1);

        float step = (villageTime - dogStart) * 1.14f;
        if (dogLength != 0 && dogExit is { } cover && (map.GetObject(cover.Cover) != cover.Kind ||
            map.HasBuilding(cover.Cover) && RoadGame.GetBuildingAtPosition(cover.Cover) is not { IsDone:true, IsBurning:false }))
            dogAbort = Math.Min(dogAbort, villageTime);
        float tail = step - (dogLength - 1);
        float dogAlpha = 1 - (villageTime - dogAbort) / Retreat;
        if (dogAlpha <= 0) dogLength = 0;
        if (dogLength != 0 && tail >= 0)
        {
            if (dogExit is not { } exit || tail >= exit.Duration) dogLength = 0;
            else
            {
                uint last = dogTrail[dogLength-1];
                var initial = Roadside(TravelLeg(dogTrail[dogLength-2], last));
                var delta = tail < exit.Approach ? exit.Edge - initial : exit.End - exit.Edge;
                var offset = tail < exit.Approach
                    ? Vector2.Lerp(initial, exit.Edge, tail / exit.Approach)
                    : Vector2.Lerp(exit.Edge, exit.End, (tail-exit.Approach)/(exit.Duration-exit.Approach));
                Animal(VillagePose.Dog, last, offset, 3 * step, Facing(delta.X, Math.Abs(delta.Y) < .5f * Math.Abs(delta.X) ? 0 : delta.Y),
                    Math.Min(dogAlpha, float.IsFinite(dogAbort) ? (exit.Duration-tail)*4 : 1));
            }
        }
        else if (dogLength != 0)
        {
            int i = (int)step;
            uint a = dogTrail[i], b = dogTrail[i + 1];
            var leg = TravelLeg(a, b);
            if (map.HasBuilding(b) || !map.HasPath(a, dogDirections[i]) || !map.HasPath(b, dogDirections[i].Reverse()))
                dogAbort = Math.Min(dogAbort, villageTime);
            float u = step - i;
            Vector2 Verge(int index) => Roadside(TravelLeg(dogTrail[Math.Max(0,index-1)], dogTrail[Math.Min(dogLength-1,index+1)]));
            Animal(VillagePose.Dog, a, leg * u + Vector2.Lerp(Verge(i), Verge(i+1), u),
                3 * step, Heading(a, b), Math.Min(dogAlpha, (dogExit.HasValue ? step : Math.Min(step, -tail)) * 3));
        }
        if (deer is { } trail)
        {
            const float emerge = .95f;
            float t = villageTime - deerStart - emerge;
            uint start = map.Move(trail.Shelter, trail.Heading);
            uint middle = map.Move(start, trail.Heading), end = map.Move(middle, trail.Heading);
            int passed = t >= 1.9f ? 2 : t >= 1.1f ? 1 : 0;
            if (t >= 2.3f) deerExit ??= trail.Exit(map, end);
            bool returning = deerExit == trail.Shelter;
            float finish = (returning ? 3.9f : 2.3f) + emerge;
            if (returning) passed = t < 2.7f ? 2 : t < 3.5f ? 1 : 0;
            if (!trail.Clear(map, t < 0 || returning, passed) ||
                (deerExit is uint destination && map.GetObject(destination) is not (>= Map.Object.Tree0 and <= Map.Object.Pine7)))
                deerAbort = Math.Min(deerAbort, villageTime);
            float deerAlpha = 1 - (villageTime - deerAbort) / Retreat;
            if (t >= finish || deerAlpha <= 0) deer = null;
            else
            {
                var leg = TravelLeg(start, middle);
                float run = returning ? Math.Max(0, (3.9f-t)/.8f) : Math.Clamp((t-.7f)/.8f, 0, 2);
                int facing = returning ? Heading(middle, start) : Heading(start, middle);
                var offset = leg * Math.Min(1, run) + TravelLeg(middle, end) * Math.Max(0, run - 1);
                float phase = (t - .7f) * 2.5f;
                if (t < 0)
                {
                    // Keep the hooves behind the trunk until the head clears the foliage.
                    float u = 1 + t / emerge;
                    offset = TravelLeg(start, trail.Shelter) * (1-u);
                    offset.Y -= 13 * Math.Clamp((.65f-u)/.35f, 0, 1);
                    phase = u * 2;
                }
                else if (deerExit is uint tree && t >= finish-emerge)
                {
                    // Reverse the emergence path. Move under the canopy before
                    // removing the sprite, including when crossing a map seam.
                    float u = 1 - (finish-t)/emerge;
                    var approach = TravelLeg(returning ? start : end, tree);
                    facing = Heading(returning ? start : end, tree);
                    offset += approach * u;
                    offset.Y -= 13 * Math.Clamp((u-.35f)/.35f, 0, 1);
                    deerAlpha = Math.Min(deerAlpha, (1-u)*6);
                }
                Animal(VillagePose.Deer, start, offset, phase, facing, deerAlpha);
            }
        }
        var (rain, rainbow) = !VillageActive ? default : VillageWeather.At(villageTime, map.GetHeight(map.Position(0,0)));
        villageRain = rain;
        if (villageCount == 0 && rain <= 0 && rainbow <= 0) return;
        float bowX = 0, bowY = 0;
        if (rainbow > 0)
        {
            uint window = (uint)(villageTime / 240);
            uint centre = map.RenderMap.GetCenteredPosition();
            if (rainbowWindow != window)
            {
                rainbowTile = centre;
                rainbowWindow = window;
                rainbowWidth = Math.Min((screen.Width - 2 * CropX) * .82f, (screen.Height - 2 * CropY) * 1.25f) / scale;
            }
            // Resolve relative to the centre so the wide arc clips naturally
            // even when its origin lies outside the sprite wrap margin.
            var point = map.RenderMap.CoordinateSpace.ViewCoordinates(centre);
            var offset = TravelLeg(centre, rainbowTile);
            bowX = (point.X + offset.X) * scale + MapScreenX;
            bowY = (point.Y + offset.Y) * scale + MapScreenY;
        }
        BrowserInterop.DrawVillage(villageTime, scale, screen.Width, screen.Height, VillageWind,
            rain, rainbow, bowX, bowY, rainbowWidth, MemoryMarshal.AsBytes(villageSprites.AsSpan(0, villageCount)));
    }
}

