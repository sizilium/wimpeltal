using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.JavaScript;
using Wimpeltal.Render;

namespace Wimpeltal.Web;

internal static partial class BrowserInterop
{
    [JSImport("drawCaravans", Module)]
    internal static partial void DrawCaravans(float zoom, int height, bool reduced,
        [JSMarshalAs<JSType.MemoryView>] Span<byte> poses);
}

internal sealed partial class BrowserView
{
    readonly record struct Travellers(Caravan Trip, Vector2 Leader, Vector2 Donkey,
        int TraderView, int DonkeyView, float Stride, uint Lane, Vector2 Feet, int Fallen);
    readonly List<Travellers> travellers = new();
    Dictionary<uint, WorkerTurn> recentTurns = new(), caravanTurns = new();
    const int PoseWords = 12 + Caravan.Capacity;
    float[] caravanPoses = [];

    // He stands until the arrow arrives and falls. The animal fades at once, he stays
    // on the ground for 30 seconds (LYING in caravans.js). Pictures only.
    const int ArrowFlight = 45 - Bowman.ReleaseTick, DonkeyTicks = 95, FallTicks = DonkeyTicks + 30 * Global.TICKS_PER_SEC;
    readonly List<(uint Tick, Caravan Trip)> fallenCaravans = new();
    void OnCaravanFall(Caravan trip) => fallenCaravans.Add((RoadGame.SimulationTicks, trip));

    void PrepareCaravans(float scale, bool reset, TurnFrame frame)
    {
        travellers.Clear();
        (recentTurns, caravanTurns) = (caravanTurns, recentTurns);
        caravanTurns.Clear();
        if (reset) recentTurns.Clear();
        if (RoadGame?.Map.RenderMap is not { } render || RoadGame.Caravans.Count + fallenCaravans.Count == 0) return;
        fallenCaravans.RemoveAll(f => unchecked(RoadGame.SimulationTicks - f.Tick) >= ArrowFlight + FallTicks);
        var screen = VirtualScreen.Size;
        var repeats = render.RepeatOffsets;
        for (int i = 0; i < RoadGame.Caravans.Count + fallenCaravans.Count; i++)
        {
            int late = i - RoadGame.Caravans.Count;
            var trip = late < 0 ? RoadGame.Caravans[i] : fallenCaravans[late].Trip;
            int fallen = late < 0 ? 0 : Math.Max(0, (int)unchecked(RoadGame.SimulationTicks - fallenCaravans[late].Tick) - ArrowFlight);
            var (x,y) = render.CoordinateSpace.ViewCoordinates(trip.From);
            for (int n = -1; n < repeats.Count; n++)
            {
                var anchor = new Vector2(x,y);
                if (n >= 0) anchor += new Vector2(repeats[n].X,repeats[n].Y);
                float sx = anchor.X * scale + MapScreenX, sy = anchor.Y * scale + MapScreenY;
                if (sx < CropX - 58 * scale || sx > screen.Width - CropX + 58 * scale ||
                    sy < CropY - 58 * scale || sy > screen.Height - CropY + 70 * scale) continue;
                var pair = CaravanTrail.Project(RoadGame, trip.Previous, trip.From, trip.To,
                    trip.Next, trip.Progress, trip.Completed);
                var leader = pair.Leader;
                if (trip.Returning && trip.From == trip.To && trip.Retries == 0 && trip.Stop < Caravan.UnloadTicks / 2)
                    leader = leader with { Heading = -leader.Heading };
                // Serf IDs grow up from 1. Pairs use the opposite end of the
                // render-only namespace, never the simulation's occupancy map.
                uint id = uint.MaxValue - 2 * trip.Id;
                int View(uint key, CaravanTrail.Walker actor)
                {
                    var feet = anchor + actor.Feet + new Vector2(GroundOrigin.X,GroundOrigin.Y);
                    bool still = trip.Waiting || late >= 0 || actor.Direction == Direction.None;
                    Lanes.Add(key, feet.X, feet.Y, still ? PassingLanes.Stationary : (int)actor.Direction * 9 + 4,
                        actor.Heading, destination: still ? null : actor.Tile);
                    recentTurns.TryGetValue(key, out var turn);
                    var view = turn.Facing(unchecked((int)RoadGame.SimulationTicks), actor.Heading, frame);
                    caravanTurns[key] = turn;
                    return view;
                }
                travellers.Add(new(trip, anchor + leader.Feet, anchor + pair.Donkey.Feet,
                    View(id, leader), fallen < DonkeyTicks ? View(id-1, pair.Donkey) : 0, pair.Stride, id, leader.Feet, fallen));
            }
        }
    }

    void DrawCaravans(float scale)
    {
        if (travellers.Count == 0) return;
        int words = travellers.Count * PoseWords;
        if (words > caravanPoses.Length) caravanPoses = new float[words * 2];
        int index = 0;
        void Place(Vector2 feet, int view)
        {
            caravanPoses[index++] = feet.X * scale + MapScreenX;
            caravanPoses[index++] = feet.Y * scale + MapScreenY;
            caravanPoses[index++] = .05f + (feet.Y + RenderSerf.PaintedFootDepth) * .00001f;
            caravanPoses[index++] = view;
        }
        foreach (var group in travellers)
        {
            var trip = group.Trip;
            Place(group.Leader + Lanes.Offset(group.Lane), group.TraderView);
            Place(group.Donkey + Lanes.Offset(group.Lane-1), group.DonkeyView);
            var color = RoadGame.GetPlayer(trip.Owner).Color;
            caravanPoses[index++] = color.Red << 16 | color.Green << 8 | color.Blue;
            caravanPoses[index++] = group.Stride;
            caravanPoses[index++] = group.Fallen > 0 ? -group.Fallen : trip.Waiting ? 1 + ((RoadGame.SimulationTicks / 13 + trip.Id) % 4) : 0;
            caravanPoses[index++] = trip.Count;
            for (int k = 0; k < Caravan.Capacity; k++)
                caravanPoses[index++] = k < trip.Count ? (int)trip.Load[k] : -1;
        }
        BrowserInterop.DrawCaravans(scale, VirtualScreen.Size.Height, LowDetail,
            MemoryMarshal.AsBytes(caravanPoses.AsSpan(0, index)));
    }
}
