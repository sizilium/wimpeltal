using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.JavaScript;
using Wimpeltal.Render;

namespace Wimpeltal.Web;

internal static partial class BrowserInterop
{
    [JSImport("shipRecords", Module)]
    internal static partial void ShipRecords([JSMarshalAs<JSType.MemoryView>] Span<byte> records);
}

// Ships, yards and harbours for sea-records.js. Every record begins with its kind and its length.
internal sealed partial class BrowserView
{
    // Among islands the search for a castle site begins on land, where this realm belongs.
    static void ShowHomeIsland(Wimpeltal.UI.Interface ui)
    {
        if (ui is not { Ingame: true, Player: { HasCastle: false } player, Game: { } game, Viewport: { } view } ||
            game.Online != null || game.HomeSites.Length == 0 || game.HomeSite(player) is var home && home == Global.INVALID_MAPPOS) return;
        view.MoveToMapPosition(home, true);
        ui.UpdateMapCursorPosition(home);
    }

    readonly List<float> shipRecords = [];

    // The game gives up a place at the sea as soon as its house burns. The picture
    // keeps it until the fire is out, so that jetty, slip and house burn down with it.
    readonly Dictionary<uint, (Game Game, uint Position, SeaPlace Place)> seaFires = [];
    IEnumerable<SeaPlace> PaintedPlaces(Game game)
    {
        foreach (var place in game.SeaPlaces)
        {
            if (game.GetBuilding(place.House) is not { } house) continue;
            seaFires[place.House] = (game, house.Position, place);
            yield return place;
        }
        foreach (var (index, last) in seaFires.ToArray())
            if (last.Game != game || game.GetBuilding(index) is not { } house || house.Position != last.Position || !Game.IsSeaHouse(house.BuildingType)) seaFires.Remove(index);
            else if (house.IsBurning && !game.SeaPlaces.Contains(last.Place)) yield return last.Place;
    }

    // In the whole picture, which begins at 0, 0, at the height of the sea.
    static Vector2 SeaPoint(Map map, uint tile)
    {
        int column = (int)map.PositionColumn(tile), row = (int)map.PositionRow(tile), wide = (int)map.Columns * 32;
        int x = (column * 32 - row * 16) % wide;
        return new(x < 0 ? x + wide : x, row * 20 - 4 * (int)map.GetHeight(0));
    }

    void SendShips(Map map)
    {
        var game = RoadGame;
        var list = shipRecords;
        list.Clear();
        int level = (int)map.GetHeight(0), first = 0;
        void Begin(int kind) { first = list.Count; list.Add(kind); list.Add(0); }
        void End() => list[first + 1] = list.Count - first;
        foreach (var place in PaintedPlaces(game))
        {
            if (game.GetBuilding(place.House) is not { } house) continue;
            var water = SeaPoint(map, place.Water);
            var (hx, hy) = map.GroundStep(place.Water, house.Position);
            var (dx, dy) = map.GroundStep(place.Water, map.Move(place.Water, (Direction)place.Course));
            float raise = house.IsDone ? 1 : house.Progress / 65536f;
            // A site burns down from where it stood.
            if (house.IsBurning) raise = Math.Min(raise, Math.Clamp(house.BurningCounter / 2047f * 1.4f - .2f, 0, 1));
            bool yard = place.Kind == Building.Type.Shipyard;
            Begin(yard ? 2 : 3);
            // On a short drop to the flag the house moves up, as every other does (RoadCurve.FoundationY).
            float front = (RoadCurve.FoundationY(house) - RoadCurve.FoundationY(place.Kind)) / .625f;
            list.AddRange([house.Index, house.Player, water.X, water.Y, hx, hy + front, 4 * ((int)map.GetHeight(house.Position) - level),
                raise, house.IsDone && !house.IsBurning ? (house.HasSerf ? 1 : 0) + (!yard && house.RepairWorker ? 2 : 0) : house.IsBurning ? 4 : 0, dx, dy]);
            if (yard)
            {
                uint inland = place.Water;
                for (int i = 0; i < 5; i++) inland = map.Move(inland, (Direction)place.Course);
                var ship = game.Ships.Find(s => s.House == place.House && s.Phase is ShipPhase.Building or ShipPhase.Launching && s.House == place.House);
                var (boards, steel) = ship?.Works?.Stock() ?? default;
                list.AddRange([4 * ((int)map.GetHeight(inland) - level), ship?.Index ?? 0, ship?.Works?.Work ?? 0, boards, steel,
                    ship?.Phase == ShipPhase.Launching ? ship.Elapsed / (float)Ship.LaunchTicks : -1,
                    // Something is being built in right now, as in UpdateSea.
                    house.HasSerf && ship?.Works is { } works && works.Work < works.Limit ? 1 : 0]);
                // Firm ground round the slip, in squares of twelve: kettle, trestles and people stand on nothing else.
                double l = Math.Sqrt(dx * dx + dy * dy), c = dx / l, d = dy / l;
                int side = -d * (hx - 2 * dx) + c * (hy - 2 * dy) < 0 ? -1 : 1;
                for (int row = 0; row < 8; row++)
                {
                    int dry = 0;
                    for (int column = 0; column < 11; column++)
                    {
                        double u = 12 * column - 12, v = 12 * row - 42;
                        if (map.IsDryAt(place.Water, (int)(2 * dx + c * u - d * v * side), (int)(2 * dy + d * u + c * v * side))) dry |= 1 << column;
                    }
                    list.Add(dry);
                }
            }
            else
            {
                var ship = game.Ships.Find(s => s.House == place.House && s.Ready);
                uint shore = game.ShoreOf(house);
                var (sx, sy) = map.GroundStep(place.Water, shore);
                list.AddRange([sx, sy, 4 * ((int)map.GetHeight(shore) - level)]);
                list.AddRange([ship?.Index ?? 0, ship?.Lift ?? -1, ship == null ? 0 : ship.LiftTicks / (float)ship.CraneTime, ship?.LiftAboard == true ? 1 : 0,
                    house.SiegeDamage, house.RepairProgress < 0 ? 0 : house.RepairProgress / 100f,
                    // Whoever keeps guard inside shows himself on the tower: the best of them.
                    game.StoredDefender(house) is { } guard ? guard.SerfType - Serf.Type.Knight0 + 1 : 0]);
                if (house.IsDone && house.HasInventory() && house.Inventory is { } store)
                    foreach (int good in Ship.Urgency)
                        if (store.GetCountOf((Resource.Type)good) is var count and > 0) { list.Add(good); list.Add(count); }
            }
            End();
        }
        foreach (var ship in game.Ships)
        {
            if (!ship.Built) continue;
            var (offset, heading, speed) = ship.Pose();
            var at = SeaPoint(map, ship.Position) + offset * new Vector2(1, .625f);
            Begin(1);
            list.AddRange([ship.Index, ship.Owner, at.X, at.Y, heading, speed, (int)ship.Phase, ship.Cargo.Sum(), ship.Settlers,
                // How many knights are aboard, and the rank of the last one.
                ship.Troops.Count, ship.Troops.Count != 0 && game.GetSerf(ship.Troops[^1]) is { IsKnight: true } knight ? knight.SerfType - Serf.Type.Knight0 : 0,
                // On a new coast: how far the knight or the builder (-1) has come over the plank.
                ship.OnPlank(out int who), who,
                Wound(0), Wound(1), Wound(2), ship.Phase != ShipPhase.Docked ? 0 : ship.Mend / (float)Ship.MendTime,
                ship.Phase == ShipPhase.Sinking ? Math.Min(1, ship.Elapsed / (float)Ship.SinkTicks) : 0,
                ship.Phase != ShipPhase.Sailing || ship.Stopping || ship.SlideTo != Ship.None ? 0 : ship.Helm ? Math.Min(1, ship.Sails * .25f + .25f) * Math.Sign(ship.Sails) : 1]);
            // Who stands on deck, friend or foe: the knights by rank and then the archers.
            for (int rank = 0; rank < 5; ++rank) list.Add(ship.Troops.Count(k => game.GetSerf(k) is { IsKnight: true } man && man.SerfType - Serf.Type.Knight0 == rank));
            list.Add(ship.Archers > 0 ? ship.Crew.Count(a => a.Aboard) : 0);
            // Where the plank comes down: the field in the surf, and the beach behind it.
            if (ship.Beaching == 2 && ship.Shore < map.TileCount)
            {
                var (sx, sy) = map.GroundStep(ship.Position, ship.Shore);
                list.AddRange([ship.Assaults || ship.Party.Count > 0 ? 2 : 1, sx - offset.X, sy - offset.Y, 4 * ((int)map.GetHeight(ship.Shore) - level)]);
            }
            float Wound(int i) => i < ship.Damage ? ship.Wounds[i] + 1 : 0;
            End();
        }
        // Blows of the last seconds: splinters, spray and sound.
        foreach (var (number, tick, blow) in game.Blows)
        {
            float age = (game.SimulationTicks - tick) / 100f;
            if (age is < 0 or > 4) continue;
            uint tile = Ship.TileAt(map, blow.X, blow.Y);
            var (tx, ty) = Ship.PlaceOf(map, tile);
            var at = SeaPoint(map, tile) + new Vector2(blow.X - tx, (blow.Y - ty) * .625f) / Ship.Unit;
            Begin(4);
            list.AddRange([number, age, at.X, at.Y, blow.Level, blow.Ship,
                blow.Other == ShipBlow.Stone ? -1 : blow.Other == ShipBlow.Salvage ? -2 : blow.Other]);
            End();
        }
        foreach (var crate in game.Drift)
        {
            var at = SeaPoint(map, crate.Position);
            Begin(5);
            list.AddRange([crate.Position, at.X, at.Y, (int)crate.Good, crate.Count, crate.Until > game.GameTime ? crate.Until - game.GameTime : 0]);
            End();
        }
        BrowserInterop.ShipRecords(MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(list)));
    }
}
