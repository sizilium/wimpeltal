namespace Wimpeltal;

internal partial class Serf
{
    // Both military posts and wagon crews intercept only an exposed fighter.
    // In particular, a knight on the bridge deck, in a duel or aboard a wagon
    // cannot be pulled out of that state by a second guard.
    internal bool CanIntercept(Serf enemy) =>
        enemy is { IsKnight: true, Deck: null,
            SerfState: State.Walking or State.KnightFreeWalking or
                State.KnightEngagingBuilding or State.KnightOccupyEnemyBuilding } &&
        !Game.AreAllies(Player, enemy.Player);

    internal void Intercept(Serf enemy, Direction direction)
    {
        // A moving knight already occupies the destination on the map.
        // Finish the visible stride before turning to face the challenger.
        if (enemy.Animation is not (>= 0 and < 81))
        {
            enemy.Counter = 0;
            enemy.state.Tick = Game.Tick;
        }
        if (enemy.SerfState == State.Walking)
            EngageRoadKnight(enemy, direction);
        else
            EngageFreeKnight(enemy, direction);
    }

    // Intercepting a reinforcement releases the reservation at its post.
    // An arena trainee instead keeps the reserved place for the return trip.
    void EngageRoadKnight(Serf enemy, Direction direction)
    {
        int distanceColumn = stateData.FreeWalking.DistanceX;
        int distanceRow = stateData.FreeWalking.DistanceY;
        SetState(State.KnightEngageDefendingFree);
        stateData.DefendingFree.DistanceColumn = distanceColumn;
        stateData.DefendingFree.DistanceRow = distanceRow;
        stateData.DefendingFree.FieldD = 0;
        Animation = 99;
        Counter = 255;

        if (enemy.state.ArenaStage != ArenaStage.None)
            enemy.state.ArenaStage = ArenaStage.Returning;
        else if (Game.GetFlag(enemy.stateData.Walking.Destination)?.Building is { } building && !building.HasInventory())
            building.RequestedKnightAttackingOnWalk();

        StartDuelApproach(enemy, direction);
    }
}
