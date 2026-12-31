namespace Wimpeltal;

// Rule 39: no steps that serve nothing.
internal partial class Serf
{
    // An empty carrier on his way home, and a good is put down behind him while
    // nothing waits ahead. He turns round at once instead of walking to the end first.
    bool TurnRoundForGood(Direction ahead)
    {
        if (SerfType != Type.Transporter || stateData.Walking.Resource != Resource.Type.None || stateData.Walking.WaitCounter < 0 ||
            stateData.Walking.FerryPeer != 0 || stateData.Walking.Direction < 0 ||
            state.TrainingStage is CarrierStage.Queued or CarrierStage.ResidentWorking) return false;
        var back = (Direction)stateData.Walking.Direction;
        bool atEnd = Game.Map.HasFlag(Game.Map.Move(Position, ahead));
        if (atEnd && Game.Tribocks.Count == 0) return false;
        var behind = WaitingPriority(back, true);
        if (behind == 0 || atEnd && behind == 1 || WaitingPriority(ahead, false) >= behind) return false;
        ChangeDirection(back, true);
        return true;
    }

    // Follows the road to its flag. A free colleague who is nearer takes the good.
    // Keep walking on a tie. A stone waiting for a wagon outranks an
    // ordinary pickup, but never interrupts a load already in hand.
    int WaitingPriority(Direction direction, bool unlessTaken)
    {
        var map = Game.Map;
        uint tile = Position;
        for (int i = 0; i < Road.MaxLength; ++i)
        {
            tile = map.Move(tile, direction);
            if (map.HasFlag(tile))
            {
                if (Game.GetFlagAtPosition(tile) is not { } flag || !flag.HasPath(direction.Reverse())) return 0;
                if (Game.StonePickup(flag) != null) return 2;
                return flag.IsScheduled(direction.Reverse()) ? 1 : 0;
            }
            if (unlessTaken && (map.GetIdleSerf(tile) || Game.GetSerfAtPosition(tile) is { SerfState: State.Transporting } other &&
                other.stateData.Walking.Resource == Resource.Type.None)) return 0;
            uint paths = map.Paths(tile) & ~Misc.BitU((int)direction.Reverse());
            if (paths == 0 || (paths & (paths - 1)) != 0) return 0;
            direction = (Direction)System.Numerics.BitOperations.TrailingZeroCount(paths);
        }
        return 0;
    }
}
