using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.JavaScript;
using Wimpeltal.Render;

namespace Wimpeltal.Web;

internal static partial class BrowserInterop
{
    [JSImport("playFoley", Module)]
    internal static partial void PlayFoley(int slot, float gain, float rate);

    [JSImport("tavernMusic", Module)]
    internal static partial void TavernMusic(float gain);

    [JSImport("drawBowyers", Module)]
    internal static partial void DrawBowyers(float scale, int height, bool reduced,
        [JSMarshalAs<JSType.MemoryView>] Span<byte> poses);
}

internal sealed partial class BrowserView
{
    readonly record struct BowFigure(Vector2 Feet, uint Lane, int Facing, int Cargo, int Team, float Phase, float Finish);
    readonly List<BowFigure> bowFigures = new();
    readonly List<float> bowWorkers = new();

    float innGain;
    // The band fades with distance and zoom like every sound on the map. It takes
    // over from the background music where it is well heard and keeps on longer,
    // so that a camera resting on the boundary does not switch back and forth.
    void PlayInn(float gain)
    {
        if (gain < (innGain > 0 ? .02f : .06f)) gain = 0;
        if (gain == innGain || gain > 0 && innGain > 0 && Math.Abs(gain - innGain) < .01f) return;
        BrowserInterop.TavernMusic(innGain = gain);
    }

    void PrepareBowyers(float scale, TurnFrame frame, bool menu)
    {
        bowFigures.Clear();
        naps.Clear();
        if (menu || RoadGame?.Map.RenderMap is not { } render)
        {
            PlayInn(0);
            return;
        }
        float inn = 0;
        var map = RoadGame.Map;
        var repeats = render.RepeatOffsets;
        var screen = VirtualScreen.Size;
        foreach (var shop in RoadGame.Buildings)
        {
            if (shop.Index == 0 || !shop.IsDone || shop.IsBurning) continue;
            if (shop.BuildingType == Building.Type.Tavern && shop.TavernGuestCount > 0)
                inn = Math.Max(inn, render.GetBuildingSoundGain(shop.Position));
            if (shop.MinePaused) AddNap(shop, render, scale);
            if (shop.BuildingType != Building.Type.Bowyer) continue;
            var color = RoadGame.GetPlayer(shop.Player).Color;
            int rgb = color.Red << 16 | color.Green << 8 | color.Blue;
            // Workshop and courier may be several screens apart.
            for (int k = 0; k < 2; k++)
            {
                var trip = k == 0 ? null : shop.BowCourier;
                if (k == 0 ? !shop.CanWorkBowyer : trip == null) continue;
                var (x,y) = render.CoordinateSpace.ViewCoordinates(trip?.Previous ?? shop.Position);
                for (int n = -1; n < repeats.Count; n++)
                {
                    var anchor = new Vector2(x, y);
                    if (n >= 0) anchor += new Vector2(repeats[n].X, repeats[n].Y);
                    float sx = anchor.X * scale + MapScreenX, sy = anchor.Y * scale + MapScreenY;
                    if (sx < CropX - 56 * scale || sx > screen.Width - CropX + 56 * scale ||
                        sy < CropY - 56 * scale || sy > screen.Height - CropY + 56 * scale) continue;
                    if (trip == null)
                    {
                        var seat = anchor + new Vector2(RoadCurve.FoundationX(shop.BuildingType) - 13,
                            RoadCurve.FoundationY(shop) + 2);
                        // The same assigned smith walks to the flag. Use the last
                        // two production seconds to lift the finished piece.
                        int period = shop.BowProduct == 0 ? 288 : 144;
                        float phase = (RoadGame.SimulationTicks + shop.Index * 47) % period / (float)period;
                        int finish = shop.BowWorkPercent;
                        float lift = RenderBuilding.BowLiftPhase(shop);
                        if (lift >= 0)
                        {
                            phase = lift;
                            finish = 100;
                        }
                        int facing = shop.AssignedWorker.IsFemale ? -2 : -1;
                        bowFigures.Add(new(seat, 0, facing, shop.BowProduct, rgb, phase, finish));
                        continue;
                    }
                    var from = trip.Previous;
                    var to = trip.Position;
                    var dir = Direction.None;
                    foreach (var candidate in DirectionCycleCW.CreateDefault())
                        if (map.Move(from, candidate) == to) { dir = candidate; break; }
                    var feet = anchor;
                    var heading = Vector2.UnitY;
                    bool moving = dir != Direction.None && trip.Progress < 1;
                    if (dir != Direction.None)
                    {
                        var path = RoadCurve.Between(RoadGame, from, dir);
                        int rise = (int)map.GetHeight(to) - (int)map.GetHeight(from);
                        feet += default(RoadCurve).WalkTangent(dir, 0, rise) * trip.Progress + path.Offset(trip.Progress);
                        heading = path.WalkTangent(dir, 1 - trip.Progress, rise);
                    }
                    else feet += RoadCurve.Anchor(RoadGame, from);
                    // Separate visual IDs from both serfs and pack trains.
                    uint key = 0x80000000u + shop.Index;
                    Lanes.Add(key, feet.X + GroundOrigin.X, feet.Y + GroundOrigin.Y,
                        moving ? (int)dir * 9 + 4 : PassingLanes.Stationary, heading,
                        destination: moving ? to : null);
                    recentTurns.TryGetValue(key, out var turn);
                    var view = turn.Facing(unchecked((int)RoadGame.SimulationTicks), heading, frame);
                    caravanTurns[key] = turn;
                    bowFigures.Add(new(feet, key, view, trip.Cargo, rgb, moving ? trip.Progress * 3 : -1, 0));
                }
            }
        }
        PlayInn(inn * audio.ZoomGain);
    }

    void DrawBowyers(float scale)
    {
        if (bowFigures.Count == 0) return;
        bowWorkers.Clear();
        foreach (var actor in bowFigures)
        {
            var feet = actor.Lane == 0 ? actor.Feet : actor.Feet + Lanes.Offset(actor.Lane);
            bowWorkers.Add(feet.X * scale + MapScreenX);
            bowWorkers.Add(feet.Y * scale + MapScreenY);
            bowWorkers.Add(.05f + (feet.Y + (actor.Lane == 0 ? 9 : RenderSerf.PaintedFootDepth)) * .00001f);
            bowWorkers.Add(actor.Facing);
            bowWorkers.Add(actor.Cargo);
            bowWorkers.Add(actor.Team);
            bowWorkers.Add(actor.Phase);
            bowWorkers.Add(actor.Finish);
        }
        BrowserInterop.DrawBowyers(scale, VirtualScreen.Size.Height, LowDetail, MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(bowWorkers)));
    }
}
