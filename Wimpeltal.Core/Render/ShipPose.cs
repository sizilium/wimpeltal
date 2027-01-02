using System;
using System.Numerics;

namespace Wimpeltal;

// Where a ship is drawn. Only the picture asks; nothing here takes part in a match.
internal sealed partial class Ship
{
    // On the ground, 32 by 32 for a field: the way from Position, the heading and the speed in units per second.
    internal (Vector2 Offset, float Heading, float Speed) Pose()
    {
        var (x, y) = PlaceOf(Position);
        float part = Afloat ? game.SeaPart : 0;
        var (dx, dy) = Phase == ShipPhase.Sailing ? Ahead() : (0, 0);
        return (new((X - x + part * (dx + PushX)) / Unit, (Y - y + part * (dy + PushY)) / Unit), (Heading + part * Rudder) * (MathF.Tau / Circle), Speed * 25f / Unit);
    }
}
