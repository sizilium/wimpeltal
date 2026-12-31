using System;
using System.Numerics;

namespace Wimpeltal.Render;

// A job can reserve the next tile immediately, stop short of its centre
// and start the return partway through a stride. Interpolate between the
// actual foot positions instead of adding a tool offset only while working.
internal readonly record struct WorkApproach(Vector2 Feet, Vector2 Heading)
{
    // Face the near side when a hut blocks the normal south-east access.
    internal static Vector2 RockFoot(Direction exit) =>
        new(exit is Direction.Left or Direction.Down or Direction.UpLeft ? -11 : 11, 5);

    internal static WorkApproach Between(Vector2 start, Vector2 end, int counter, int first, int last)
    {
        float t = Math.Clamp((first - counter) / (float)Math.Max(1, first - last), 0, 1);
        return new(Vector2.Lerp(start, end, t), end - start);
    }

    internal static Vector2 DigSpot(Vector2 towardsCentre, Vector2? post)
    {
        var inward = Vector2.Normalize(towardsCentre);
        var spot = inward * 1.5f;
        if (post is not { } other || Vector2.DistanceSquared(spot, other) >= 64) return spot;
        // Stop on the building side of the resting carrier, not in a passing
        // lane that would disappear on the first stationary frame.
        return other + inward * 8;
    }

    // Per visible worker, never persisted in simulation state. The outer
    // tile is freed on departure and can be claimed again immediately.
    internal struct Station
    {
        uint? tile;
        Vector2 anchor;
        internal Vector2 Departure { get; private set; }
        bool leaving;

        internal void PrepareCrossing(uint from, uint to, Vector2 start)
        {
            if (tile != from && tile != to) Hold(from, false, start);
        }

        internal Vector2 Hold(uint target, bool returning, Vector2 point)
        {
            if (tile != target || leaving && !returning)
            {
                Departure = anchor;
                tile = target;
                anchor = point;
            }
            leaving = returning;
            return anchor;
        }
    }

    internal static WorkApproach At(Game game, Serf worker, ref Station station)
    {
        var map = game.Map;
        uint tile = worker.Position;
        bool digging = worker.SerfState == Serf.State.Digging;
        bool walking = worker.Animation is >= 0 and < 81;
        bool returning = walking && (digging ? worker.ReturningFromDig : worker.ReturningFromRock);
        var direction = walking ? (Direction)(worker.Animation / 9 % 6) : Direction.None;
        uint source = walking ? map.Move(tile, direction.Reverse()) : tile;
        uint outer = returning ? source : tile;
        uint centre = returning ? tile : source;
        Vector2 Anchor(uint at) => new Vector2(RoadCurve.AtTile(game, at), 0) + RoadCurve.Corner(game, at);

        Vector2 home, job;
        if (digging)
        {
            Vector2 Foot(uint at, Direction towardsCentre)
            {
                Vector2? post = map.GetIdleSerf(at) ? Anchor(at) + RenderSerf.IdleFootOffset(map, at) : null;
                return DigSpot(default(RoadCurve).WalkTangent(towardsCentre, 0, 0), post);
            }

            var inward = worker.DiggingInward;
            var origin = worker.DigOrigin;
            if (walking && origin != Direction.None)
            {
                centre = map.Move(tile, inward);
                source = map.Move(centre, origin);
                station.PrepareCrossing(source, tile, Foot(source, origin.Reverse()));
                var end = station.Hold(tile, false, Foot(tile, inward));
                int riseToSource = (int)map.GetHeight(source) - (int)map.GetHeight(tile);
                var start = station.Departure + default(RoadCurve).WalkTangent(inward, 0, 0)
                    + default(RoadCurve).WalkTangent(origin, 0, riseToSource);
                if (map.Distance(source, tile) > 1)
                {
                    var middle = (start + end) * .5f;
                    if (worker.FirstDigStrideActive) end = middle;
                    else start = middle;
                }
                return Between(start, end, worker.Counter, worker.AnimationDuration - 1, 0);
            }

            var site = game.GetBuildingAtPosition(centre);
            home = site == null ? default : new(RoadCurve.FoundationX(site.BuildingType), RoadCurve.FoundationY(site));
            // The simulation changes the ground height in a single tick. Let
            // the last shovel stroke settle onto the new surface, even if
            // the next stroke starts right here or departs in a new direction.
            float settle = worker.Animation is 87 or 88 ? Math.Clamp(1 - worker.Counter / 32f, 0, 1) : 0;
            int rise = worker.DugHeightDelta;
            if (!walking && worker.DiggingAtCentre)
            {
                station = default;
                if (settle > 0 && site != null)
                {
                    int next = RoadCurve.FoundationY(site, rise);
                    home.Y += (next - home.Y - 4 * rise) * settle;
                }
                return new(home, default);
            }
            if (inward == Direction.None) return new(home, default);
            // Use the plan direction even when the surface rises by one unit.
            job = station.Hold(outer, returning, Foot(outer, inward));
            job.Y -= 4 * rise * settle;
        }
        else
        {
            job = RockFoot(worker.QuarryExit);
            if (!walking) return new(job, default);
            home = Anchor(centre);
        }

        if (!walking) return new(job, default);
        var delta = default(RoadCurve).WalkTangent(direction, 0, worker.Animation % 9 - 4);
        int first = worker.AnimationDuration - 1, last = 0;
        if (!digging)
        {
            // The original south-east quarry access uses only 3/4 of a stride.
            if (returning && direction == Direction.DownRight) first = first * 24 >> 5;
            if (!returning && direction == Direction.UpLeft) last = first >> 2;
        }
        var step = Between((returning ? job : home) - delta, returning ? home : job,
            worker.Counter, first, last);
        if (digging) return step;
        var tree = TreeBypass.Anchor(game, centre);
        if (tree == default) return step;
        float remaining = Math.Clamp((worker.Counter - last) / (float)(first - last), 0, 1);
        var arc = TreeBypass.Quarry(tree, returning, remaining, step.Heading);
        return new(step.Feet + arc.Offset, step.Heading + arc.Tangent);
    }
}
