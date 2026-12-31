using System.Linq;

namespace Wimpeltal
{
    // Both entry points confirm the same building, flag and road snapshot.
    internal sealed class FlagDemolition
    {
        internal enum Effect { Keep = 0, Remove = 1, LegacyRemoveAccess = 2, Merge = 3 }

        internal Flag Flag { get; }
        internal Building Target { get; }
        internal Effect Action { get; }
        readonly Direction access;
        readonly Road first, second;

        internal static Building TargetAt(Flag flag, Player player)
        {
            if (player == null || flag is not { HasBuilding: true, Building: { IsBurning: false } building } ||
                flag.Player != player.Index || building.Player != player.Index ||
                building.BuildingType == Building.Type.Castle || building.FlagIndex != flag.Index ||
                !ReferenceEquals(player.Game, flag.Game) || !player.Game.TakesOrders(player))
                return null;

            var game = player.Game;
            var map = game.Map;
            return map.GetOwner(flag.Position) == player.Index && map.GetOwner(building.Position) == player.Index &&
                map.MoveDownRight(building.Position) == flag.Position &&
                ReferenceEquals(game.GetFlagAtPosition(flag.Position), flag) &&
                ReferenceEquals(game.GetBuildingAtPosition(building.Position), building) ? building : null;
        }

        internal static FlagDemolition Prepare(Flag flag, Player player, bool legacyCommand = false) =>
            TargetAt(flag, player) is { } building ? new FlagDemolition(flag, building, player, legacyCommand) : null;

        internal static FlagDemolition ForBuilding(Building building, Player player)
        {
            if (building == null || player == null) return null;
            var flag = player.Game.GetFlag(building.FlagIndex);
            return ReferenceEquals(TargetAt(flag, player), building) ? new FlagDemolition(flag, building, player) : null;
        }

        FlagDemolition(Flag flag, Building building, Player player, bool legacyCommand = false)
        {
            Flag = flag;
            Target = building;
            var game = player.Game;
            var map = game.Map;
            uint entrance = flag.HasBuilding ? (uint)Direction.UpLeft.ToPathConnectionFlag() : 0;
            if (game.HasBridgeBank(flag.Position) || flag.ResourceCount != 0 || map.Paths(flag.Position) != ((uint)flag.Paths() | entrance))
                return;

            // FlagPaths stores the carrier count in its low four bits. A larger
            // sum would overwrite the length category or the request bit.
            const int maxCarriers = 15;
            uint recordedCarriers = 0;
            foreach (var direction in DirectionCycleCW.CreateDefault())
            {
                if (!flag.HasPath(direction)) continue;
                if (second != null || flag.IsWaterPath(direction) ||
                    flag.GetOtherEndFlag(direction) is not { } other || other.Player != player.Index ||
                    flag.GetRoad(direction) is not { Valid: true, Length: > 1 } road ||
                    !ReferenceEquals(game.TracePathAndGetFlagAtEnd(flag.Position, direction, out var reverse), other) ||
                    !ReferenceEquals(other.GetOtherEndFlag(reverse), flag) || !OwnRoad(map, road, player.Index))
                    return;
                recordedCarriers += System.Math.Max(flag.FreeTransporterCount(direction), other.FreeTransporterCount(reverse));
                if (recordedCarriers > maxCarriers) return;
                if (first == null)
                {
                    first = road;
                    access = direction;
                }
                else second = road;
            }

            if (first == null)
            {
                Action = Effect.Remove;
                return;
            }

            // A single road needs its terminal flag. Only old explicit access-road
            // orders may remove it when replaying a recorded match.
            if (second == null && !legacyCommand) return;

            // The road counters may still await reconciliation. Check actual
            // assignments as well, and never discard a load in transit.
            int assignedCarriers = 0;
            foreach (var serf in game.GetPlayerSerfs(player))
            {
                bool loaded = serf.SerfState is Serf.State.Transporting or Serf.State.Delivering &&
                    serf.TransportedResource != Resource.Type.None;
                if (loaded && serf.Position == flag.Position) return;
                if (!loaded && second == null) continue;
                if (!serf.TryGetTransportAssignment(out var end, out var dir, out bool pending) ||
                    (end != flag && end.GetOtherEndFlag(dir) != flag)) continue;
                if (loaded || (!pending && ++assignedCarriers > maxCarriers)) return;
            }
            if (second == null && game.CanDemolishRoad(map.Move(flag.Position, access), player))
                Action = Effect.LegacyRemoveAccess;
            else if (second != null && flag.CanDemolish())
                Action = Effect.Merge;
        }

        static bool OwnRoad(Map map, Road road, uint owner)
        {
            var position = road.StartPosition;
            if (map.GetOwner(position) != owner) return false;
            foreach (var direction in road.Directions.Reverse())
            {
                if (!map.HasPath(position, direction)) return false;
                position = map.Move(position, direction);
                if (!map.HasPath(position, direction.Reverse()) || map.GetOwner(position) != owner)
                    return false;
            }
            return position == road.EndPosition;
        }

        internal bool Execute(Player player)
        {
            if (player.Game.Online is not { } online) return Confirm(player);
            // Command 6 removes only the building, even if the roads change in transit.
            return Action == Effect.Keep
                ? online.Queue(6, Target.Position, Target.Index)
                : online.Queue(8, Flag.Position, Flag.Index, Target.Index, (uint)Action);
        }

        internal bool Confirm(Player player)
        {
            if (!ReferenceEquals(TargetAt(Flag, player), Target)) return false;
            var game = player.Game;
            if (!game.DemolishBuilding(Target.Position, player)) return false;

            // Goods or roads may have changed while the question was open. A military
            // building burning down can itself change ownership or remove its flag.
            if (Action == Effect.Keep ||
                !ReferenceEquals(game.GetFlagAtPosition(Flag.Position), Flag) || Flag.HasBuilding ||
                Flag.Player != player.Index || game.Map.GetOwner(Flag.Position) != player.Index)
                return true;

            var current = new FlagDemolition(Flag, Target, player, legacyCommand: Action == Effect.LegacyRemoveAccess);
            if (current.Action != Action || access != current.access ||
                !ReferenceEquals(first, current.first) || !ReferenceEquals(second, current.second))
                return true;
            if (Action == Effect.LegacyRemoveAccess && !game.DemolishRoad(game.Map.Move(Flag.Position, access), player))
                return true;
            game.DemolishFlag(Flag.Position, player);
            return true;
        }
    }
}
