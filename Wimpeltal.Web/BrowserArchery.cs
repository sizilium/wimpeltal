using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.JavaScript;
using Wimpeltal.Render;

namespace Wimpeltal.Web;

internal static partial class BrowserInterop
{
    [JSImport("arrowSound", Module)]
    internal static partial void ArrowSound(int stage, bool fire, float gain, float from, float to, bool fast);

    [JSImport("drawArchery", Module)]
    internal static partial bool DrawArchery(float zoom, int height, bool reduced,
        [JSMarshalAs<JSType.MemoryView>] Span<byte> poses, bool coarse, bool deferArrows);

    [JSImport("drawArrows", Module)]
    internal static partial void DrawArrows(int height);
}

internal sealed partial class BrowserView
{
    readonly List<float> bowPoses = new();

    uint lastBowTick;
    // Freeze the local release point during flight, including at map seams.
    readonly System.Runtime.CompilerServices.ConditionalWeakTable<Bowman,Release> releases = new();
    sealed class Release
    {
        public Release() { }
        internal uint Tick, Tile, Merchant, ImpactTile;
        internal Serf Marcher;
        internal Vector2 Offset, Impact;
        internal float Bearing;
        internal FieldPose LastPose;
        internal bool Fixed;
    }
    readonly Dictionary<Bowman,(uint Id,ArcherStride Step)> bowWalkers = new();

    // Snapshot the last displayed position, including any passing-lane offset.
    // These short-lived poses own no units and never enter the simulation or a save.
    readonly record struct FieldPose(uint Tile, Vector2 Feet, float Facing, int Color, int Rank, int Ammo);
    readonly List<(uint Tick, FieldPose Pose, Serf Attacker, ArcherStrike Strike)> fallenArchers = new();

    void OnArcherFall(Bowman bow)
    {
        if (!bowWalkers.ContainsKey(bow) || !releases.TryGetValue(bow, out var shown)) return;
        var pose = shown.LastPose;
        var attacks = ((WebAssets)DataSource).ArcherStrikes;
        var map = RoadGame.Map;
        uint now = RoadGame.SimulationTicks;
        Serf nearest = null;
        float distance = float.MaxValue;
        Vector2 attackerFeet = default;
        void Check(uint tile)
        {
            if (RoadGame.GetSerfAtPosition(tile) is not { IsKnight: true, SerfState: Serf.State.KnightFreeWalking } knight ||
                RoadGame.AreAllies(knight.Player,bow.Home.Player)) return;
            var feet = ArcherStrike.Delta(map, pose.Tile, tile) - pose.Feet;
            if (knight.Animation is >= 0 and < 81)
            {
                var heading = (Direction)(knight.Animation / 9 % 6);
                var previous = map.Move(tile,heading.Reverse());
                feet += ArcherStrike.Delta(map,tile,previous) * ((knight.Counter+1f)/knight.AnimationDuration);
            }
            float cost = feet.LengthSquared() + (attacks.ContainsKey(knight) ? 10000 : 0);
            if (cost >= distance) return;
            nearest = knight;
            distance = cost;
            attackerFeet = feet;
        }
        Check(bow.ExposedAt);
        foreach (var d in DirectionCycleCW.CreateDefault())
            if (!map.RoadSegmentInWater(bow.ExposedAt,d)) Check(map.Move(bow.ExposedAt,d));
        ArcherStrike strike = null;
        if (nearest != null)
        {
            strike = new ArcherStrike(now, map, pose.Tile, pose.Feet, attackerFeet, attacks.GetValueOrDefault(nearest));
            attacks[nearest] = strike;
        }
        fallenArchers.Add((now,pose,nearest,strike));
    }

    static bool OnFoot(Bowman bow) => bow.Position != bow.Home.Position ||
        bow.Previous != bow.Position && bow.Progress < 1;

    void PrepareBowWalkers(float scale)
    {
        bowWalkers.Clear();
        if (RoadGame?.Map.RenderMap is not { } render) return;
        var screen = VirtualScreen.Size;
        foreach (var post in RoadGame.Buildings)
        {
            if (post.ArcherCount == 0 || post.IsBurning) continue;
            for (int slot=0;slot<post.ArcherCount;slot++)
            {
                var bow = post.Archers[slot];
                if (bow.Aboard || !OnFoot(bow)) continue;
                var (x,y) = render.CoordinateSpace.ViewCoordinates(bow.Position);
                for (int n=-1;n<render.RepeatOffsets.Count;n++)
                {
                    var anchor = new Vector2(x,y);
                    if (n>=0) anchor += new Vector2(render.RepeatOffsets[n].X,render.RepeatOffsets[n].Y);
                    var sx = anchor.X*scale+MapScreenX;
                    var sy = anchor.Y*scale+MapScreenY;
                    if (sx<CropX-90*scale || sx>screen.Width-CropX+90*scale ||
                        sy<CropY-90*scale || sy>screen.Height-CropY+90*scale) continue;
                    var step = ArcherStride.At(RoadGame,bow.Previous,bow.Position,bow.Progress);
                    var feet = anchor+step.Feet;
                    uint key = 0x60000000u + 4*post.Index + (uint)slot;
                    bool moving = step.Direction != Direction.None;
                    Lanes.Add(key,feet.X+GroundOrigin.X,feet.Y+GroundOrigin.Y,
                        moving ? (int)step.Direction*9+4 : PassingLanes.Stationary,step.Tangent,
                        workTile: moving ? null : bow.Position,destination: moving ? bow.Position : null);
                    bowWalkers.Add(bow,(key,step));
                    break;
                }
            }
        }
    }

    // Samples per map pixel of the painted houses on this device. The tower is
    // part of a house and must never look sharper than the walls below it.
    int HouseDensity => LowDetail ? 2 : 2 * ((TextureAtlasManager.Instance.GetOrCreate(Layer.Buildings).Texture as BrowserTexture)?.Density ?? 2);

    bool DrawArchery(float scale, bool paused, bool fast)
    {
        if (RoadGame?.Map.RenderMap is not { } render) return false;
        var map = RoadGame.Map;
        var turnFrame = ((WebAssets)DataSource).TurnFrame;
        var screen = VirtualScreen.Size;
        var repeats = render.RepeatOffsets;
        bowPoses.Clear();
        // Sound events follow the same simulation clock as the arrow sprites.
        // Consume each threshold once even at map seams or when skipping frames.
        uint now = RoadGame.SimulationTicks;
        uint elapsed = now - lastBowTick;
        bool audible = !paused && elapsed is > 0 and <= 50;
        lastBowTick = now;
        var centre = new Vector2(screen.Width * .5f, screen.Height * .5f);
        var radius = Vector2.Max(Vector2.One, centre - new Vector2(CropX, CropY));
        float galleryFire = 0;
        float Gain(Vector2 point) => Math.Max(0, 1 - ((point - centre) / radius).Length());
        float Pan(Vector2 point) => .86f * Math.Clamp((point.X - centre.X) / radius.X, -1, 1);

        // Project locally so that a shot fired across a seam always flies the short way.
        Vector2 Delta(uint from, uint to)
        {
            int dx = map.DistanceX(from, to), dy = map.DistanceY(from, to);
            return new(32 * dx - 16 * dy, 20 * dy + 4 * ((int)map.GetHeight(from) - (int)map.GetHeight(to)));
        }
        static Vector2 Gallery(Building post, int slot = 0)
        {
            var (x,y) = RenderSerf.BowGallery(post, slot);
            return new(x + RoadCurve.FoundationX(post.BuildingType), y + RoadCurve.FoundationY(post));
        }
        Vector2 FieldFeet(Bowman bow)
        {
            if (!bowWalkers.TryGetValue(bow, out var walker))
                return Delta(bow.Position, bow.Previous) * (1 - bow.Progress);
            var feet = walker.Step.Feet + Lanes.Offset(walker.Id);
            // Follow the doorway itself while crossing the building threshold.
            return bow.Position != bow.Home.Position && (bow.Previous != bow.Home.Position || bow.Progress >= 1)
                ? ArcherStride.Clear(RoadGame, bow.Position, feet) : feet;
        }
        Vector2 FireImpact(Bowman shooter)
        {
            if (shooter.EngineTarget is { } engine)
            {
                var hit = Delta(shooter.Target, engine.Position) + new Vector2(0, -11);
                if (engine.To != Global.INVALID_MAPPOS) hit += engine.DrivePose().Offset;
                return hit;
            }
            // Several volleys may begin on the same tick, even from the same tile.
            var partner = shooter.FirePartner;
            // Older exchanges used reciprocal endpoints and the same birth tick.
            bool Opposite(Bowman other) => other.FireArrow && other.VisualShotAge == shooter.VisualShotAge &&
                other.Origin == shooter.Target && other.Target == shooter.Origin;
            if (map.HasBuilding(shooter.Target) && RoadGame.GetBuildingAtPosition(shooter.Target) is { } tower)
            {
                var seats = tower.Archers;
                if (shooter.InFireExchange)
                {
                    for (int j = 0; j < seats.Count; j++)
                        if (partner == null ? seats[j].AtHome : seats[j] == partner) return Gallery(tower, j);
                }
                for (int j = 0; j < seats.Count; j++)
                    if (Opposite(seats[j])) return Gallery(tower, j);
                return Gallery(tower);
            }
            if (partner != null) return Delta(shooter.Target, partner.Position) + FieldFeet(partner);
            foreach (var other in bowWalkers.Keys)
                if (Opposite(other)) return Delta(shooter.Target, other.Position) + FieldFeet(other);
            return default;
        }
        // Where the merchant is seen, measured from the field the archer shoots at.
        Vector2 MerchantImpact(uint id, uint target)
        {
            foreach (var seen in travellers)
                if (seen.Trip.Id == id) return Delta(target, seen.Trip.From) + seen.Feet + Lanes.Offset(seen.Lane);
            return default;
        }
        float fraction = RoadGame.SimulationTicks % Global.TICKS_PER_SEC / (float)Global.TICKS_PER_SEC;
        foreach (var post in RoadGame.Buildings)
        {
            if (post.Index == 0 || !post.IsDone || post.IsBurning ||
                post.BowProgress < 0 && post.BowBurnSeconds <= 0 && post.ArcherCount == 0) continue;
            var color = RoadGame.GetPlayer(post.Player).Color;
            int rgb = color.Red << 16 | color.Green << 8 | color.Blue;
            var gallery = Gallery(post);
            var archers = post.Archers;
            // Entries are independent. A patrol can remain visible a map away from its post.
            for (int slot = -1; slot < archers.Count; slot++)
            {
                var actor = slot < 0 ? null : archers[slot];
                if (actor?.Aboard == true) continue;
                // Follow orders precede the actual exit, which can be delayed
                // until the knight clears the flag. Stay on the gallery until then.
                bool field = actor != null && OnFoot(actor);
                if (slot < 0 ? post.BowProgress < 0 && post.BowBurnSeconds <= 0 :
                    !field && post.BowCapacity == 0) continue;
                uint tile = field ? actor.Position : post.Position;
                var (x,y) = render.CoordinateSpace.ViewCoordinates(tile);
                var seat = post.BuildingType switch
                {
                    Building.Type.Fortress when slot == 1 => Gallery(post, 1),
                    Building.Type.Castle when slot >= 0 => Gallery(post, slot),
                    _ => gallery
                };
                var offset = slot < 0 ? gallery : seat;
                int age = actor?.VisualShotAge ?? 1000;
                // Negative phases encode an idle breath. Use simulation time
                // so a paused game and repeated map edges share one pose.
                float phase = -1 - ((now + post.Index * 37 + (uint)(slot + 1) * 91) % 211) / 211f;
                float angle = slot % 2 == 1 ? 4 : 2;
                if (field)
                {
                    var back = Delta(tile, actor.Previous);
                    offset = FieldFeet(actor);
                    if (back != Vector2.Zero)
                    {
                        if (actor.Progress < 1) phase = actor.Progress * 3;
                        angle = MathF.Atan2(map.DistanceY(actor.Previous, tile) * 28, -back.X) * 6 / MathF.PI;
                    }
                }
                float planked = 0;
                if (field && actor.OnPlank(out planked, out var plank) is { } board)
                {
                    offset = board;
                    if (plank != default) angle = MathF.Atan2(plank.Y / .625f * .875f, plank.X) * 6 / MathF.PI;
                }
                Vector2 origin = default, target = default;
                // Both bastions are one painting. A landmark castle has its
                // second tower elsewhere, send the difference along.
                if (slot < 0 && post.BuildingType == Building.Type.Fortress)
                {
                    var (ax, ay) = RenderSerf.BowGallery(post.BuildingType, 0);
                    var (bx, by) = RenderSerf.BowGallery(post.BuildingType, 1);
                    origin = Gallery(post, 1) - new Vector2(bx - ax, by - ay);
                }
                // The gallery entry has no projectile. Its origin locates the
                // rear pair on the very same decks as the builder and archers.
                else if (slot < 0 && post.BuildingType == Building.Type.Castle)
                    origin = Gallery(post, 2);
                if (age is >= 0 and <= Bowman.ShotEnd)
                {
                    var release = releases.GetOrCreateValue(actor);
                    uint shotTick = now - (uint)age;
                    bool drawing = release.Tick != shotTick || age <= 12 || !release.Fixed;
                    if (drawing)
                    {
                        release.Marcher = actor.Marcher;
                        if (actor.AimsAtMerchant) release.Merchant = actor.DrawingFor & ~Bowman.MerchantAim;
                        else if (release.Tick != shotTick) release.Merchant = 0;
                        release.Tick = shotTick;
                        release.Tile = age <= 18 ? tile : actor.Origin;
                        release.Offset = age <= 18 ? offset : actor.Origin == post.Position ? seat : default;
                        release.Fixed = age >= 12;
                    }
                    origin = Delta(tile,release.Tile) + release.Offset;
                    // Keep the final footprint when the impact clears the salvo.
                    // A surviving knight can start another step during the rebound.
                    if (drawing || age < 45 || release.Marcher != null && (long)age - elapsed < 45)
                    {
                        release.ImpactTile = actor.Target;
                        release.Impact = release.Marcher is { } approaching ?
                            Delta(actor.Target, approaching.Position) + (approaching.ArrowFall ?? approaching.MarchOffset) :
                            actor.ImpactX == Bowman.MerchantMark ? MerchantImpact(release.Merchant, actor.Target) :
                            actor.FireArrow ? FireImpact(actor) : new Vector2(actor.ImpactX
                            + RoadCurve.AtTile(RoadGame, actor.Target) - RoadCurve.RecordedCentre(RoadGame, actor.Target), 0);
                    }
                    target = Delta(tile, release.ImpactTile) + release.Impact;
                    if (drawing)
                    {
                        var aim = target - origin;
                        release.Bearing = MathF.Atan2(aim.Y, aim.X) * 6 / MathF.PI;
                    }
                    angle = release.Bearing;
                }
                else if (actor != null && phase < 0 && releases.TryGetValue(actor, out var watch) &&
                    (actor.DuelVolley ? now - watch.Tick <= actor.ShotAge :
                    actor.ShotAge < Bowman.ThirdDraw && watch.Tick == now - (uint)(actor.ShotAge % Bowman.SecondDraw)))
                {
                    // Hold the opponent in view between arrows while stationary.
                    angle = watch.Bearing;
                }
                // Follow the same painted turn sequence as other pedestrians.
                // During the shot the bow must already face the release bearing.
                if (field && bowWalkers.TryGetValue(actor, out var walk))
                {
                    recentTurns.TryGetValue(walk.Id, out var turn);
                    bool aiming = age <= Bowman.ShotEnd;
                    if (aiming) turn = default;
                    var direction = !aiming && planked == 0 && phase >= 0 && walk.Step.Tangent != Vector2.Zero
                        ? walk.Step.Tangent : new Vector2(MathF.Cos(angle * MathF.PI / 6), MathF.Sin(angle * MathF.PI / 6));
                    angle = turn.Facing(unchecked((int)now), direction, turnFrame);
                    caravanTurns[walk.Id] = turn;
                    releases.GetOrCreateValue(actor).LastPose = new(tile, offset, angle, rgb, actor.Rank, actor.Ammo);
                }
                int stage = -1;
                if (audible && age <= Bowman.ShotEnd)
                {
                    long before = age - elapsed;
                    if (age >= 45 && before < 45) stage = 3;
                    else if (age >= 21 && before < 21 && !fast) stage = 2;
                    else if (age >= 12 && before < 12) stage = 1;
                    else if (before < 0 && !fast) stage = 0;
                }
                float loudest = 0, from = 0, to = 0;
                for (int n = -1; n < repeats.Count; n++)
                {
                    var anchor = new Vector2(x,y);
                    if (n >= 0) anchor += new Vector2(repeats[n].X, repeats[n].Y);
                    var feet = anchor + offset;
                    float sx = feet.X * scale + MapScreenX, sy = feet.Y * scale + MapScreenY;
                    float margin = (age <= Bowman.ShotEnd ? 275 : 74) * scale;
                    if (sx < CropX - margin || sx > screen.Width - CropX + margin ||
                        sy < CropY - margin || sy > screen.Height - CropY + margin) continue;
                    if (slot < 0 && post.BowBurnSeconds > 0)
                        galleryFire = Math.Max(galleryFire, .64f * Gain(new Vector2(sx, sy)));
                    if (stage >= 0)
                    {
                        var basePoint = anchor * scale + new Vector2(MapScreenX, MapScreenY);
                        var start = basePoint + origin * scale;
                        var end = basePoint + target * scale;
                        var at = stage == 3 ? end : stage == 2 ? Vector2.Lerp(start, end, .52f) : start;
                        float gain = Gain(at);
                        if (gain > loudest)
                        {
                            loudest = gain;
                            from = Pan(stage == 2 ? Vector2.Lerp(start, end, .25f) : at);
                            to = stage == 2 ? Pan(end) : from;
                        }
                    }
                    float depth = field ? feet.Y + planked + RenderSerf.PaintedFootDepth : anchor.Y + RoadCurve.FoundationY(post) + 12;
                    bowPoses.Add(field ? -2 : slot >= 0 ? -1 : post.BowBurnSeconds > 0 ? 100 : post.BowProgress);
                    bowPoses.Add(sx); bowPoses.Add(sy); bowPoses.Add(.05f + depth * .00001f);
                    bowPoses.Add(angle); bowPoses.Add(phase); bowPoses.Add(rgb);
                    bowPoses.Add(actor?.Rank ?? 0); bowPoses.Add(age);
                    bowPoses.Add(origin.X - offset.X); bowPoses.Add(origin.Y - offset.Y);
                    bowPoses.Add(target.X - offset.X); bowPoses.Add(target.Y - offset.Y);
                    bowPoses.Add(actor?.Ammo ?? 0);
                    bowPoses.Add(actor?.FireArrow == true ? 1 : 0);
                    bowPoses.Add(slot < 0 && post.BowBurnSeconds > 0 ? post.BowBurnSeconds - fraction : 0);
                    bowPoses.Add(post.BuildingType switch
                    {
                        Building.Type.Hut => 0, Building.Type.Tower => 1, Building.Type.Fortress => 2, _ => 3
                    });
                    bowPoses.Add(field ? 1 : RoadGame.VeilOf(post));
                }
                if (loudest > 0)
                    BrowserInterop.ArrowSound(stage, actor.FireArrow, loudest * audio.ZoomGain, from, to, fast);
            }
        }
        for (int i = fallenArchers.Count - 1; i >= 0; --i)
        {
            var (tick, pose, attacker, strike) = fallenArchers[i];
            int age = unchecked((int)(now - tick));
            if (strike != null)
            {
                var attacks = ((WebAssets)DataSource).ArcherStrikes;
                int strikeAge = strike.Age(now);
                bool interrupted = attacker.SerfState != Serf.State.KnightFreeWalking;
                bool last = attacks.GetValueOrDefault(attacker) == strike;
                if (last && (interrupted || strikeAge >= strike.End))
                    attacks.Remove(attacker);
                age = strikeAge - strike.Impact;
                // A duel, death or arrival has its own pose. Do not leave a
                // waiting archer frozen while the knight is no longer walking.
                if (interrupted && age < 0)
                {
                    fallenArchers[i] = (now, pose, null, null);
                    age = 0;
                }
                // A long return can outlast the fallen body. Keep its clock
                // until the knight has rejoined the normal marching path.
                if (last && !interrupted && strikeAge < strike.End && age >= 95) continue;
                float turn = Math.Clamp(1 + age / 12f, 0, 1);
                float delta = ((strike.Left ? 0 : 6) - pose.Facing + 18) % 12 - 6;
                pose = pose with { Facing = pose.Facing + delta * turn };
            }
            if (age >= 95)
            {
                fallenArchers.RemoveAt(i);
                continue;
            }
            var (x, y) = render.CoordinateSpace.ViewCoordinates(pose.Tile);
            for (int n = -1; n < repeats.Count; ++n)
            {
                var feet = new Vector2(x, y) + pose.Feet;
                if (n >= 0) feet += new Vector2(repeats[n].X, repeats[n].Y);
                float sx = feet.X * scale + MapScreenX, sy = feet.Y * scale + MapScreenY;
                if (sx < CropX - 40 * scale || sx > screen.Width - CropX + 40 * scale ||
                    sy < CropY - 40 * scale || sy > screen.Height - CropY + 40 * scale) continue;
                float z = .05f + (feet.Y + RenderSerf.PaintedFootDepth) * .00001f;
                bowPoses.AddRange([age < 0 ? -2 : -3, sx, sy, z, pose.Facing, -1, pose.Color, pose.Rank,
                    age < 0 ? 99 : age, 0, 0, 0, 0, pose.Ammo, 0, 0, 0, 1]);
            }
        }
        audio.GalleryFire = galleryFire;
        return bowPoses.Count != 0 && BrowserInterop.DrawArchery(scale, screen.Height, LowDetail,
            MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(bowPoses)), HouseDensity < 4,
            RoadGame.Tribocks.Count + RoadGame.SiegeShots.Count + siegePoses.Count != 0);
    }
}
