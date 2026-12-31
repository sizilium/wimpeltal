namespace Wimpeltal.Render;

// Measurements on the 384px square originals, before the compact sheet is
// prepared. Keep the stone surround out of the hinged panels. Where there
// are stairs, the dirt path stops at their foot and visitors climb to the sill.
internal readonly record struct MonumentFacade(int Width, int Height, int Centre, int Sill,
    int OpeningWidth, int OpeningHeight, int Stairs = 0, int StackX = 0, int StackY = 0, int SecondStackX = 0)
{
    public float X => (Centre - 192) * Width / 384f;
    public float Y => 7 + (Sill + Stairs - 384) * Height / 384f;
    public float Rise => Stairs * Height / 384f;
    public float LeafWidth => OpeningWidth * Width / 384f;
    public float LeafHeight => OpeningHeight * Height / 384f;
    public float Arch => LeafWidth / 2;
    // Centre of the left inn table. Its inner guest ends at the door post.
    public int TerraceLeft => System.Math.Min(11, (int)(X + (Width - LeafWidth) / 2) - 12);
    public (int X, int Y) Threshold => ((int)System.MathF.Round(X), (int)System.MathF.Round(Y));
    public (int X, int Y)? Chimney => StackX == 0 ? null
        : ((StackX * Width + 192) / 384, (StackY * Height + 192) / 384);

    // Where the staff stands, relative to the same anchor as the door. The hands
    // meet the painted anvil or crucible, the boots are on the ground in front.
    // The sawyer handles the logs beside the small door, below the raised saw.
    // The duel takes place in the middle of the sand behind the front wall.
    // Null where the ordinary station in front of the house fits as well.
    internal static (int X, int Y)? Station(int cell) => (cell % CampaignProject.Count + 5) switch
    {
        8  => (8, 2),
        11 => (5, 3),
        14 => (1, -30),
        15 => (7, 0),
        19 => (7, -1),
        23 => (8, 2),
        25 => (-1, -32),
        28 => (4, 1),
        29 => (5, 1),
        _ => null
    };

    // The two archer platforms ring the front towers. The towers of the three
    // landmark castles stand closer together than those of the ordinary one.
    internal static (int X, int Y)? Bastion(int cell, int slot) => (cell % CampaignProject.Count + 5, slot) switch
    {
        (10, 0) => (-25, -48), (10, _) => (22, -48),
        (12, 0) => (-20, -47), (12, _) => (16, -47),
        (27, 0) => (-19, -48), (27, _) => (12, -48),
        _ => null
    };

    // In mission order. Frame and masonry share their footprint. The two
    // iron portcullises are not wooden doors and have no hinged leaves.
    internal static MonumentFacade For(int cell) => (cell % CampaignProject.Count + 5) switch
    {
        5  => new(70, 72, 148, 335, 70, 94, 33),
        6  => new(68, 72, 137, 359, 60, 89),
        7  => new(64, 64, 137, 362, 63, 91),
        8  => new(64, 65, 141, 351, 72, 115, 0, 195, 25, 281),
        9  => new(82, 92, 180, 367, 36, 60),
        10 => new(84, 84, 181, 356, 0, 0),
        11 => new(76, 80, 176, 357, 46, 61),
        12 => new(80, 80, 181, 366, 60, 111),
        13 => new(66, 66,  94, 359, 50, 99),
        14 => new(78, 80, 165, 350, 62, 67, 20),
        15 => new(64, 66, 143, 355, 67, 99, 11, 284, 14),
        16 => new(68, 68, 129, 350, 67, 94, 6),
        17 => new(72, 72, 158, 349, 56, 90, 7),
        18 => new(72, 74, 136, 361, 58, 77, 8),
        19 => new(68, 68, 138, 341, 58, 80, 7, 276, 35, 217),
        20 => new(84, 94, 186, 364, 39, 61, 6),
        21 => new(72, 72, 180, 364, 54, 76),
        22 => new(72, 76, 173, 354, 48, 94),
        23 => new(68, 68, 147, 348, 67, 101, 10, 305, 30),
        24 => new(68, 68, 143, 346, 59, 90, 9),
        25 => new(80, 80, 170, 357, 58, 73, 9),
        26 => new(70, 70, 166, 357, 64, 96, 6),
        27 => new(84, 84, 173, 353, 0, 0, 6),
        28 => new(70, 72, 140, 356, 70, 92, 7, 311, 40),
        29 => new(72, 74, 163, 354, 69, 105, 9),
        30 => new(80, 82, 143, 342, 80, 105, 20),
        _ => throw new System.ArgumentOutOfRangeException(nameof(cell))
    };
}
