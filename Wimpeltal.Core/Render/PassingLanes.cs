using System;
using System.Collections.Generic;
using System.Numerics;

namespace Wimpeltal.Render;

// Render-only offsets in map units. Simulation occupancy, path requests and
// delivery timing stay authoritative. All parts use the same per-serf offset.
internal sealed class PassingLanes
{
    // Hold the post during a pass, but keep tracking short local motions.
    internal const int Stationary = -2;
    // A tool stroke has its own trajectory relative to the workpiece.
    internal const int Anchored = -3;
    Dictionary<uint, Walker> walkers = new(), lastWalkers = new();
    readonly SkiffLanes boats = new();
    internal void AddBoat(uint id, Vector2 feet, Direction heading, float mobility, Vector2 tangent) =>
        boats.Add(id, feet, heading, mobility, tangent);
    uint lastTick;
    readonly Dictionary<(int, int), uint> cells = new();
    readonly List<uint> indices = new();
    // Keep the chosen side while two walkers remain in passing range.
    // Vertical bob and integer rounding must never flip a crossing.
    Dictionary<(uint, uint), (Vector2 Normal, bool Walking)> previous = new(), current = new();
    // Measure the footprint at the boots, not the height of a standing
    // figure. Heads may project over a more distant lane in this perspective.
    static readonly Vector2 extent = new(6.8f, 7.35f);
    // A resting carrier has no active tool or working area to clear.
    static readonly Vector2 carrierExtent = extent * .78f;
    static readonly Vector2 walkingExtent = new(4.35f, 4.8f);
    const float lookAhead = 1.55f;
    const float postRange = 2.45f;
    const float soloRadius = 4.65f;
    Vector2 groundOrigin;
    readonly Dictionary<uint, PassingGround> ground = new();

    struct Walker
    {
        public Vector2 Feet, Heading, Shift, Lane, LastStep;
        public uint? PostTile, WorkTile, Destination;
        public Direction Direction;
        public uint Next, Obstacle;
        public float Bend;
        public bool Track, Solo, Outer, FullWidth, Anchored;
    }

    public void Clear()
    {
        (previous, current) = (current, previous);
        current.Clear();
        (lastWalkers, walkers) = (walkers, lastWalkers);
        walkers.Clear();
        cells.Clear();
        ground.Clear();
        indices.Clear();
        boats.Clear();
    }

    public void Add(uint id, float x, float y, int animation, Vector2 tangent = default, float bend = 0,
        uint? postTile = null, uint? workTile = null, uint? destination = null)
    {
        if (id == 0 || walkers.ContainsKey(id)) return;
        Vector2 heading = default;
        // Special delivery approach frames use the same nine gradients as
        // an up-left step. The reverse leg already uses down-right frames.
        if (animation is >= 89 and <= 97) animation = (int)Direction.UpLeft * 9 + animation - 89;
        if (animation is >= 0 and < 81)
        {
            ReadOnlySpan<int> dx = [32, 16, -16, -32, -16, 16];
            ReadOnlySpan<int> dy = [0, 20, 20, 0, -20, -20];
            int direction = animation / 9 % 6;
            if (tangent.LengthSquared() < .001f)
                tangent = new Vector2(dx[direction], dy[direction] - 4 * (animation % 9 - 4));
            heading = Vector2.Normalize(tangent / extent);
        }
        var cell = ((int)x >> 5, (int)y >> 5);
        cells.TryGetValue(cell, out uint next);
        walkers.Add(id, new Walker { Feet = new Vector2(x,y), Heading = heading, Bend = bend, Next = next, PostTile = postTile, WorkTile = workTile,
            Destination = destination, Direction = heading == default ? Direction.None : (Direction)(animation / 9 % 6),
            Anchored = animation == Anchored, Track = animation == Stationary || heading != default });
        cells[cell] = id;
        indices.Add(id);
    }

    public Vector2 Offset(uint id) => walkers.TryGetValue(id, out var value) ? value.Shift : boats.Offset(id);

    static Vector2 Limit(Vector2 offset, float maximum) => offset.LengthSquared() <= maximum * maximum
        ? offset : Vector2.Normalize(offset) * maximum;

    public void Resolve(uint simulationTicks, Game game = null, int originX = 0, int originY = 0)
    {
        groundOrigin = new(originX, originY);
        boats.Resolve();
        ResolvePairs(game);
        // Pick a valid target before limiting the stride. Projecting a blended
        // step onto the worker's full clearance circle can jump backwards.
        if (ground.Count != 0) ConstrainTargets();
        Smooth(simulationTicks, game);
    }

    void ConstrainTargets()
    {
        foreach (uint id in indices)
        {
            var a = walkers[id];
            if (a.Obstacle == 0 || !ground.TryGetValue(a.Obstacle, out var area) ||
                !area.Restricted || area.Allows(a.Feet + a.Shift)) continue;
            var post = walkers[a.Obstacle];
            float radius = a.Outer ? 2 * soloRadius : post.PostTile.HasValue ? soloRadius : extent.Y;
            a.Shift = area.Constrain(a.Feet, a.Shift, post.Feet, radius);
            walkers[id] = a;
        }
    }

    void Smooth(uint simulationTicks, Game game)
    {
        uint elapsed = unchecked(simulationTicks - lastTick);
        lastTick = simulationTicks;
        if (elapsed > 64) return;

        // At a turn, a change of right-of-way or the end of a delivery, the
        // new normal can be perpendicular to the old lane or disappear. Join
        // the two actual foot positions, including when a walker stops.
        // Use map coordinates so scrolling never drags the people along.
        float stride = elapsed * .75f;
        foreach (uint id in indices)
        {
            if (!lastWalkers.TryGetValue(id, out var last)) continue;
            Walker walker = walkers[id];
            if (walker.Anchored || (!walker.Track && !last.Track && last.Shift == default)) continue;
            Vector2 from = last.Feet - walker.Feet + last.Shift;
            if (from.LengthSquared() > 64 * 64) continue; // Wrapped map or a different scene.
            // Limit steering separately from forward motion. Losing contact
            // for a frame used to spend the whole stride snapping to the road.
            if (walker.Obstacle == 0 && walker.Heading != default && (last.Heading != default || last.PostTile.HasValue))
            {
                float advance = Vector2.Distance(last.Feet, walker.Feet);
                float steering = Math.Min(stride, .48f * advance + .025f * elapsed);
                if (walker.FullWidth) steering = Math.Min(stride, steering * 2);
                // A carrier stands beside the road. On departure the base pose
                // moves to its centre, but the boots must start on the verge.
                if (last.PostTile.HasValue)
                    walker.Shift = from + Limit(walker.Shift - from, .17f * elapsed);
                else
                    walker.Shift = last.Shift + Limit(walker.Shift - last.Shift, steering);
            }
            Vector2 next = from + Limit(walker.Shift - from, stride);
            // A straight chord between lanes can cut through a builder.
            // Follow the outside of the same clearance ellipse instead.
            if (elapsed > 0 && walker.Obstacle != 0)
            {
                var obstacle = walkers[walker.Obstacle];
                Vector2 centre = obstacle.Feet - walker.Feet;
                Vector2 clearance = walker.Solo ? new(soloRadius) : obstacle.PostTile.HasValue ? carrierExtent : extent;
                Vector2 gap = (next - centre) / clearance;
                if (gap.LengthSquared() is > 0 and < 1)
                    next = centre + Vector2.Normalize(gap) * clearance;
            }
            walker.Shift = from + Limit(next - from, stride);
            if (walker.Obstacle != 0 && ground.TryGetValue(walker.Obstacle, out var area) &&
                area.Restricted && !area.Allows(walker.Feet + walker.Shift))
                walker.Shift = area.Slide(walker.Feet, from, walker.Shift, stride);
            // The return to the road can outlast the encounter.
            if (walker.Shift != default && walker.Destination.HasValue)
            {
                area = RouteGround(game, id, walker);
                if (area.Restricted && !area.Allows(walker.Feet + walker.Shift))
                    walker.Shift = area.Slide(walker.Feet, from, walker.Shift, stride);
            }
            // At a narrow gate the nearest valid point on the clearance
            // ellipse can alternate between its two sides. A forward stride
            // must not reverse to chase a point just passed.
            if (elapsed > 0 && ground.Count != 0 && (walker.Shift != default || last.Shift != default) &&
                Vector2.Dot(last.Heading, walker.Heading) > 0 &&
                ((ground.TryGetValue(walker.Obstacle, out var boundary) && boundary.Restricted) ||
                 (ground.TryGetValue(id, out boundary) && boundary.Restricted)))
            {
                var forward = Vector2.Normalize(walker.Heading * extent);
                var step = walker.Shift - from;
                if (Vector2.Dot(step, forward) < 0 || Vector2.Dot(step, last.LastStep) < 0)
                {
                    var start = walker.Feet + from;
                    var advance = Math.Min(stride, Vector2.Distance(walker.Feet, last.Feet));
                    var slide = from + forward * advance;
                    if (!boundary.Allows(walker.Feet + slide))
                        slide = boundary.Slide(walker.Feet, from, slide, stride);
                    bool clear = boundary.Allows(walker.Feet + slide);
                    if (walker.Obstacle != 0)
                    {
                        var obstacle = walkers[walker.Obstacle];
                        float gap = Vector2.DistanceSquared(start, obstacle.Feet);
                        float radius = obstacle.PostTile.HasValue ? soloRadius : extent.X;
                        clear &= Vector2.DistanceSquared(walker.Feet + slide, obstacle.Feet) >= Math.Min(gap, radius*radius);
                    }
                    walker.Shift = clear ? slide : from;
                }
            }
            walker.LastStep = elapsed == 0 ? last.LastStep : walker.Shift - from;
            walkers[id] = walker;
        }
    }

    public void Resolve() => ResolvePairs(null);

    // Reserve the two sides of a resting carrier before resolving moving
    // pairs. Preserve an existing reservation when another walker arrives.
    readonly List<(int Priority, float Distance, uint Id)> arrivals = new();
    readonly List<Vector2> neighbours = new();

    // A straight tangent, a short arc around the boots and the opposite
    // tangent. A line already outside the circle needs no detour at all.
    static Vector2 ShortPass(Vector2 delta, Vector2 normal, float radius)
    {
        const float reach = 12;
        float side = Vector2.Dot(delta, normal);
        if (side >= radius) return default;
        float along = Math.Abs(delta.X * normal.Y - delta.Y * normal.X);
        if (along >= reach) return default;
        // Tangent from (reach, side) to the clearance circle. A carrier
        // already standing partly off the path needs a shallower approach.
        float span = reach * reach - radius * radius;
        float slope = (radius * MathF.Sqrt(span + side * side) - reach * side) / span;
        float contact = radius * slope / MathF.Sqrt(1 + slope * slope);
        float shift = along <= contact
            ? MathF.Sqrt(Math.Max(0, radius * radius - along * along)) - side
            : slope * (reach - along);
        // A diagonal projected exactly through the post can produce tiny
        // dot products of either sign. Both limits must describe the same arc.
        if (side < 0)
            shift *= 1 - Math.Min(1, -side) * Math.Clamp((delta.Length() - radius) / (reach - radius), 0, 1);
        return normal * shift;
    }

    PassingGround GroundAt(Game game, uint id, Walker post, uint tile)
    {
        if (game == null) return default;
        if (ground.TryGetValue(id, out var area)) return area;
        var centre = post.Feet;
        if (game.Map.RenderMap is { } render)
        {
            var (x, y) = render.CoordinateSpace.ViewCoordinates(tile);
            centre = groundOrigin + new Vector2(x,y);
        }
        else if (post.PostTile.HasValue)
            centre -= new Vector2(RoadCurve.AtTile(game, tile), 0) + RoadCurve.Corner(game, tile);
        return ground[id] = new PassingGround(game, tile, centre);
    }

    // The engine moves Position to the end of the edge on departure. Test
    // against the closer end, projecting the other end along the same edge
    // so scrolling past the map seam cannot change the chosen bank.
    PassingGround RouteGround(Game game, uint id, Walker walker)
    {
        if (game == null || walker.Destination is not uint tile) return default;
        if (ground.TryGetValue(id, out var area)) return area;
        var map = game.Map;
        var centre = groundOrigin;
        if (map.RenderMap is { } render)
        {
            var (x, y) = render.CoordinateSpace.ViewCoordinates(tile);
            centre += new Vector2(x,y);
            uint start = map.Move(tile, walker.Direction.Reverse());
            int rise = (int)map.GetHeight(tile) - (int)map.GetHeight(start);
            var origin = centre - default(RoadCurve).WalkTangent(walker.Direction, 0, rise);
            if (Vector2.DistanceSquared(walker.Feet, origin) < Vector2.DistanceSquared(walker.Feet, centre))
                (tile, centre) = (start, origin);
        }
        return ground[id] = new PassingGround(game, tile, centre);
    }

    int Blocked(PassingGround area, Vector2 centre, Vector2 normal)
    {
        if (!area.Restricted && neighbours.Count == 0) return 0;
        var middle = centre + normal * soloRadius;
        var flank = new Vector2(-normal.Y, normal.X) * 6;
        var approach = centre + normal * 2.6f;
        int cost = 0;
        foreach (var other in neighbours)
        {
            const float gap = soloRadius * soloRadius;
            if (Vector2.DistanceSquared(middle, other) < gap ||
                Vector2.DistanceSquared(approach + flank, other) < gap ||
                Vector2.DistanceSquared(approach - flank, other) < gap) cost += 3;
        }
        return cost + (area.Allows(middle) ? 0 : 8) + (area.Allows(approach + flank) ? 0 : 1)
            + (area.Allows(approach - flank) ? 0 : 1);
    }

    void PassCarrier(uint post, Walker carrier, Game game)
    {
        arrivals.Clear();
        neighbours.Clear();
        int nearby = 0;
        int cx = (int)carrier.Feet.X >> 5, cy = (int)carrier.Feet.Y >> 5;
        for (int x = cx - 1; x <= cx + 1; ++x)
        for (int y = cy - 1; y <= cy + 1; ++y)
        {
            if (!cells.TryGetValue((x,y), out uint next)) continue;
            while (next != 0)
            {
                uint id = next;
                var a = walkers[id];
                next = a.Next;
                if (a.Heading == default)
                {
                    if (id != post && Vector2.DistanceSquared(a.Feet, carrier.Feet) <= 144)
                        neighbours.Add(a.Feet);
                    continue;
                }
                var gap = (a.Feet - carrier.Feet) / carrierExtent;
                float distance = gap.LengthSquared();
                if (distance >= postRange * postRange) continue;
                if (a.Lane != default && !a.Solo)
                {
                    float other = ((a.Feet - walkers[a.Obstacle].Feet) / carrierExtent).LengthSquared();
                    if (other < distance || (other == distance && a.Obstacle < post)) continue;
                }
                bool inLane = Math.Abs(gap.X * a.Heading.Y - gap.Y * a.Heading.X) <= 1.15f;
                if (inLane) ++nearby;
                bool active = lastWalkers.TryGetValue(id, out var old) && old.Lane != default &&
                    (old.Obstacle == post || inLane && walkers.TryGetValue(old.Obstacle, out var neighbour) &&
                    Vector2.DistanceSquared(neighbour.Feet,carrier.Feet) < 12 * 12);
                if (!active && distance >= 1 && Vector2.Dot(gap, a.Heading) >= 0) continue;
                // A nearby parallel path or a carrier picking flowers well
                // off the road should not reserve either passing lane.
                if (!active && !inLane) continue;
                arrivals.Add((active ? 0 : 1, distance, id));
            }
        }
        if (arrivals.Count == 0) return;
        if (arrivals.Count > 1) arrivals.Sort();
        Vector2 inside = game != null ? RoadCurve.PassingInside(game, carrier.PostTile.Value) : default;
        var area = GroundAt(game, post, carrier, carrier.PostTile.Value);
        Vector2 occupied = default, leader = default;
        bool both = false, outerTaken = false;
        foreach (var (priority, _, id) in arrivals)
        {
            var a = walkers[id];
            var gap = (a.Feet - carrier.Feet) / carrierExtent;
            var normal = inside;
            // A free walker can cross the road from a different direction.
            // Steering along the stride itself would pin him to the post.
            if (normal != default && !game.Map.HasPath(carrier.PostTile.Value, a.Direction)
                && !game.Map.HasPath(carrier.PostTile.Value, a.Direction.Reverse())) normal = default;
            if (normal == default)
            {
                // Heading is normalised in ellipse space. A circular pass
                // needs the perpendicular to the actual projected stride.
                var heading = Vector2.Normalize(a.Heading * extent);
                normal = new(-heading.Y, heading.X);
                float lateral = Vector2.Dot(a.Feet - carrier.Feet, normal);
                if (priority != 0 && a.Bend == 0 && Math.Abs(lateral) >= soloRadius) continue;
                bool straight = a.Bend == 0 || Math.Abs(lateral) >= soloRadius;
                if (straight ? lateral < 0 : a.Bend < 0) normal = -normal;
            }
            if (priority == 0)
            {
                var old = lastWalkers[id];
                normal = old.Lane;
                a.Outer = old.Outer;
            }
            bool oneSide = area.Restricted &&
                (area.Allows(carrier.Feet + normal * soloRadius) != area.Allows(carrier.Feet - normal * soloRadius));
            if (priority != 0 && Blocked(area, carrier.Feet, normal) > Blocked(area, carrier.Feet, -normal))
                normal = -normal;
            if (occupied == default)
            {
                occupied = normal;
                leader = a.Heading;
            }
            else
            {
                // When both sides are in use, follow the matching flow.
                if (priority != 0 && oneSide)
                {
                    // On a bank the second walker must clear both sets of boots
                    // on land. Keep that reservation until the walker is past.
                    a.Outer = !outerTaken;
                }
                else if (priority != 0)
                {
                    bool follow = both && Vector2.Dot(leader, a.Heading) >= 0;
                    if ((Vector2.Dot(occupied, normal) > 0) != follow) normal = -normal;
                }
                both |= Vector2.Dot(occupied, normal) < 0;
            }
            // Keep the established two-lane flow for simultaneous encounters.
            outerTaken |= a.Outer;
            a.Solo = oneSide || a.Outer || (nearby <= 1 && (priority != 0 || lastWalkers[id].Solo));
            if (a.Solo)
            {
                // Several passengers can wait along the same short approach.
                // Follow the envelope of their clearances instead of switching
                // abruptly from one detour to the next at the midpoint.
                var shift = ShortPass(a.Feet - carrier.Feet, normal, a.Outer ? 2 * soloRadius : soloRadius);
                if (a.Lane != default && a.Shift.LengthSquared() >= shift.LengthSquared()) continue;
                a.Shift = shift;
                a.Obstacle = post;
                a.Lane = normal;
                walkers[id] = a;
                continue;
            }
            float side = Vector2.Dot(gap, normal);
            float along = Math.Abs(gap.X * normal.Y - gap.Y * normal.X);
            float u = Math.Clamp((2 - along) / 1.65f, 0, 1);
            float radius = gap.Length();
            float merge = Math.Clamp((postRange - radius) / (postRange - 1), 0, 1);
            float required = 1.02f * u * u * (3 - 2 * u);
            a.Shift = normal * carrierExtent * (Math.Max(0, required - side) * merge);
            // In a hairpin the two road arms project almost on top of
            // one another. Round the outer lane around the post instead
            // of cutting across the incoming traveller on the other arm.
            if (side < 0 && inside != default)
            {
                float arc = radius * (postRange - radius) * .8f;
                float reach = Math.Max(0, arc - along);
                var tangent = new Vector2(-normal.Y, normal.X);
                a.Shift += carrierExtent * tangent * Math.Clamp(Vector2.Dot(tangent, gap) * 4, -1, 1) * reach;
            }
            a.Obstacle = post;
            a.Lane = normal;
            walkers[id] = a;
        }
    }

    void ResolvePairs(Game game)
    {
        foreach (uint id in indices)
        {
            var post = walkers[id];
            if (post.PostTile.HasValue && post.Heading == default) PassCarrier(id, post, game);
        }

        // A brief stop is still part of the pass. Carry the chosen side into
        // the moving-pair solver when the person on the verge starts walking.
        foreach (uint id in indices)
        {
            var a = walkers[id];
            if (a.Heading == default && a.Track && lastWalkers.TryGetValue(id, out var old) &&
                old.Lane != default && walkers.TryGetValue(old.Obstacle, out var post) &&
                post.PostTile.HasValue && Vector2.DistanceSquared(a.Feet, post.Feet) < 144)
            {
                a.Obstacle = old.Obstacle;
                a.Lane = old.Lane;
                a.Solo = old.Solo;
                a.Outer = old.Outer;
                a.Shift = old.Feet + old.Shift - a.Feet;
                walkers[id] = a;
            }
            if (a.Lane != default)
            {
                uint other = a.Obstacle;
                var pair = id < other ? (id, other) : (other, id);
                current[pair] = (id < other ? a.Lane : -a.Lane, true);
            }
        }

        // Look only one road segment ahead. Resolve neighbours again when
        // three people meet at a flag. Pairs are processed once per pass.
        for (int pass = 0; pass < 3; pass++)
        {
            bool moved = false;
            foreach (uint id in indices)
            {
                Walker a = walkers[id];
                if (a.Heading == default) continue;
                int cx = (int)a.Feet.X >> 5, cy = (int)a.Feet.Y >> 5;
                for (int x = cx - 1; x <= cx + 1; ++x)
                for (int y = cy - 1; y <= cy + 1; ++y)
                {
                    if (!cells.TryGetValue((x,y), out uint next)) continue;
                    while (next != 0)
                    {
                        uint other = next;
                        Walker b = walkers[other];
                        next = b.Next;
                        // Opposite reservations separate the pass at the carrier,
                        // but the two paths converge again on either approach.
                        if (b.PostTile.HasValue) continue;
                        bool fixedPost = b.Heading == default;
                        if (!fixedPost && id >= other) continue;
                        Vector2 delta = a.Feet + a.Shift - b.Feet - b.Shift;
                        // Both footprints and their look-ahead fit in 12 units.
                        if (delta.LengthSquared() > 144) continue;
                        // The moving participant is always processed first at a
                        // post. Store the normal relative to the lower ID so a
                        // short halt cannot swap sides or widen an existing pass.
                        var pair = id < other ? (id, other) : (other, id);
                        bool known = current.TryGetValue(pair, out var lane) || previous.TryGetValue(pair, out lane);
                        var saved = id < other ? lane.Normal : -lane.Normal;
                        bool post = fixedPost && !lane.Walking;
                        Vector2 clearance = post ? extent : walkingExtent;
                        Vector2 gap = delta / clearance;
                        float distance2 = gap.LengthSquared();
                        float horizon = post ? lookAhead : 2.25f;
                        if (distance2 >= horizon * horizon) continue;
                        // Even while merging, check the smoothed feet against the post.
                        var terrain = post && b.WorkTile is uint tile ? GroundAt(game, other, b, tile) : default;
                        if (post && a.Lane == default) a.Obstacle = other;
                        Vector2 relative = a.Heading - b.Heading;
                        // Neighbours keeping their distance or already walking
                        // away need no new lane. Finish an existing pass smoothly.
                        bool following = !fixedPost && Vector2.Dot(a.Heading, b.Heading) > .65f;
                        if (distance2 >= 1 && !known)
                        {
                            if (following)
                            {
                                // Begin only when a faster walker is catching up.
                                if (pass != 0 || !lastWalkers.TryGetValue(id, out var oldA) ||
                                    !lastWalkers.TryGetValue(other, out var oldB) ||
                                    Vector2.DistanceSquared(oldA.Feet, oldB.Feet) <= delta.LengthSquared() + .01f) continue;
                            }
                            else if (Vector2.Dot(gap, relative) >= 0) continue;
                        }
                        // Two nearby tangents on the same bend differ mostly
                        // sideways. Their difference points across the road.
                        var axis = following ? a.Heading + b.Heading : relative;
                        Vector2 normal = Vector2.Normalize(new Vector2(-axis.Y, axis.X));
                        if (known && Vector2.Dot(saved, normal) < 0) normal = -normal;
                        if (known) current[pair] = (id < other ? normal : -normal, !post);
                        float side = Vector2.Dot(gap, normal);
                        float along = Math.Abs(gap.X * normal.Y - gap.Y * normal.X);
                        if (along >= horizon) continue;
                        // Start the detour before silhouettes touch, hold the
                        // lane through the crossing, then merge gradually.
                        float u = Math.Clamp((horizon - along) / (horizon - .5f), 0, 1);
                        if (following) u = Math.Clamp(1.5f - along, 0, 1);
                        float required = (post ? 1.02f : 1.01f) * u * u * (3 - 2 * u);
                        if (pass > 0)
                        {
                            // A third traveller can push a pair apart. Only
                            // fix residual intersections, never restart the turn.
                            if (gap.LengthSquared() >= 1) continue;
                            required = MathF.Sqrt(Math.Max(0, 1 - along * along));
                        }
                        if (Math.Abs(side) >= required) continue;
                        float inside = following && Vector2.Dot(gap, axis) > 0 ? -b.Bend : a.Bend;
                        if (!known && (Math.Abs(side) > .25f ? side < 0 : inside < 0))
                        {
                            normal = -normal;
                            side = -side;
                        }
                        if (!known && terrain.Restricted &&
                            !terrain.Allows(b.Feet + normal * clearance) && terrain.Allows(b.Feet - normal * clearance))
                        {
                            normal = -normal;
                            side = -side;
                        }
                        current[pair] = (id < other ? normal : -normal, !post);
                        Vector2 shift = normal * clearance * ((required - side) * (fixedPost ? 1 : .5f));
                        Vector2 otherShift = -shift;
                        if (!fixedPost)
                        {
                            var left = RouteGround(game, id, a);
                            var right = RouteGround(game, other, b);
                            // At a bank or wall one walker may have to yield
                            // the full width while the other holds the path.
                            if (!left.Allows(a.Feet + a.Shift + shift) && right.Allows(b.Feet + b.Shift - 2 * shift))
                            {
                                otherShift = -2 * shift;
                                shift = default;
                                b.FullWidth = true;
                            }
                            else if (!right.Allows(b.Feet + b.Shift - shift) && left.Allows(a.Feet + a.Shift + 2 * shift))
                            {
                                shift *= 2;
                                otherShift = default;
                                a.FullWidth = true;
                            }
                        }
                        a.Shift = a.Lane != default ? a.Shift + shift : Limit(a.Shift + shift, post ? 7.55f : a.FullWidth ? 5 : 3);
                        if (!fixedPost)
                        {
                            b.Shift = b.Lane != default ? b.Shift + otherShift : Limit(b.Shift + otherShift, b.FullWidth ? 5 : 3);
                            walkers[other] = b;
                        }
                        moved = true;
                    }
                }
                walkers[id] = a;
            }
            if (!moved) break;
        }
    }
}
