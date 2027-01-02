namespace Wimpeltal;

internal partial class Map
{
    // Firm ground at a place between the fields: dx and dy from a field, 32 for a step. For the picture only.
    internal bool IsDryAt(uint field, int dx, int dy)
    {
        // To the field that lies nearest.
        while (dy > 16) { field = MoveDownRight(field); dy -= 32; dx -= 16; }
        while (dy < -16) { field = MoveUpLeft(field); dy += 32; dx += 16; }
        while (dx > 16) { field = MoveRight(field); dx -= 32; }
        while (dx < -16) { field = MoveLeft(field); dx += 32; }
        // Six triangles meet there.
        var ground = dy >= 0
            ? 2 * dx > dy ? TypeDown(field) : 2 * dx < -dy ? TypeDown(MoveLeft(field)) : TypeUp(field)
            : 2 * dx < dy ? TypeUp(MoveUpLeft(field)) : 2 * dx > -dy ? TypeUp(MoveUp(field)) : TypeDown(MoveUpLeft(field));
        return ground > Terrain.Water3;
    }
}
