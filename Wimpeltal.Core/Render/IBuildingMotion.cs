namespace Wimpeltal.Render;

// Visual-only frame selection. All variants retain their source sprite's dimensions.
internal interface IBuildingMotion
{
    (uint Frame, int X, int Y, int Width, int Height) Workshop(Building site);
    (uint Frame, int X, int Y, int Width, int Height) ArenaGate { get; }
    uint ObjectFrame(uint source, int tick, uint site);
    uint PigFrame(int pose);
    (uint Frame, int X, int Y, int Width, int Height) Guest(Serf guest, bool left, bool hands,
        TavernScene.Action gesture, int frame);
    bool BuildingPixel(uint image, int x, int y, int rowsMissing);
    uint CastleFrame(uint player);
    uint PennantFrame(uint player, int tick, uint site, int mast);
    uint RoadFlagFrame(uint player, uint tick, uint site, bool depot);
    uint DepotStack(int stones);
    (uint Frame, int X, int Y, bool CanDrink) WatchPost(Building.Type type, int slot, Serf knight, int tick, bool lookout);
    uint MillFrame(int tick, uint site);
    uint FlameFrame(int index, int counter, uint site);
    // Source-art coordinates relative to the rendered top-left corner.
    (int X, int Y) Attachment(Building.Type type, int width, int height, bool second = false);
}
