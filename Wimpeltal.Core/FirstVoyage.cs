using System;
using System.Linq;

namespace Wimpeltal;

public partial class GameInfo
{
    // Missions have an identity and a place. The identity never changes: it is the number in
    // saves, records, bookmarks and links. The place is only what the player reads.
    // 1202 and 1301 are side missions: nobody has to win them to go on.
    internal const int VoyageMission = 1301, VoyageLevel = VoyageMission - 1;
    static readonly int[] campaignOrder =
        [.. Enumerable.Range(1, 12), TribockMission, 13, VoyageMission, .. Enumerable.Range(14, 19)];

    internal static int CampaignLength => campaignOrder.Length;
    internal static bool IsMission(int number) => Array.IndexOf(campaignOrder, number) >= 0;
    // A side mission is open as soon as the mission after it is.
    internal static int OpensAt(int number) => number switch { TribockMission => 13, VoyageMission => 14, _ => number };
    internal static int StepMission(int number, int step) =>
        campaignOrder[Math.Clamp(Array.IndexOf(campaignOrder, number) + step, 0, campaignOrder.Length - 1)];
    internal static int MissionPlace(int number) => Array.IndexOf(campaignOrder, number) + 1;

    // A small world of islands: the own green one, a rocky one in sight and that of a peaceful neighbour.
    static Mission VoyagePreset() => new(
        () => GetMissionText(VoyageLevel, MissionText.Subtitle),
        new Random(FirstVoyageSeed),
        new PlayerInfo.Preset((uint)PlayerFace.You, 40, 20, PlayerInfo.Position.None),
        new PlayerInfo.Preset((uint)PlayerFace.Balduin, 24, 20, PlayerInfo.Position.None, RivalRules.PeacefulWithin(5)));

    internal static string FirstVoyageSeed = "5413236713783156";
}

public partial class Game
{
    internal bool IsFirstVoyage => gameType == (int)GameType.Mission && MissionLevel == GameInfo.VoyageLevel;

    // Stones that were loaded on a foreign shore and have not been counted at home yet.
    uint stonesAfloat;

    internal bool InitFirstVoyage()
    {
        Map = new Map(new MapGeometry(3, true, true, true), renderView, useDeterministicPathfinding: RunAiSearchInline);
        var generator = new ClassicMissionMapGenerator(Map, new Random(GameInfo.FirstVoyageSeed));
        generator.Init(LandscapeParameters.Classic with { TerrainV41 = true, RichStone = true, Homes = 2 });
        generator.Generate();
        generator.MoveStonesAbroad();
        Map.AddChangeHandler(this);
        Map.InitTiles(generator);
        HomeSites = generator.HomeSites;
        Map.SetFishHabitat(generator.RiverChannel, stock: true);
        state.GoldTotal = Map.GetGoldDeposit();
        return true;
    }

    // Both castles stand already, so that nobody begins on the island with the stones.
    // The own one holds what harbour, yard and one ship take, and stones for little more.
    internal void StartFirstVoyage()
    {
        foreach (var player in Players.ToList())
            if (!BuildCastle(player.Index == 0 ? SeasideSite(player) : HomeSite(player), player))
                throw new InvalidOperationException("Invalid starting positions for the first voyage.");
        var castle = GetBuildingAtPosition(GetPlayer(0).CastlePosition).Inventory;
        foreach (var (good, count) in new[] { (Resource.Type.Plank, 56u), (Resource.Type.Stone, 24u), (Resource.Type.Steel, 5u) })
            castle.SetCountOf(good, count);
    }

    // Near the start, with room for a harbour on the land of the castle and, wherever it is
    // built, for a yard beside it: the lesson is the sea, not the way to the coast.
    uint SeasideSite(Player player)
    {
        uint home = HomeSite(player);
        var coast = Map.Geometry.Where(p => Map.Distance(p, home) < 24).ToList();
        var quays = coast.Where(p => CanBuildSeaHouse(p, Building.Type.Harbour, player)).ToList();
        var yards = coast.Where(p => CanBuildSeaHouse(p, Building.Type.Shipyard, player)).ToList();
        return Map.Geometry.Where(p => Map.Distance(p, home) < 16).OrderBy(p => Map.Distance(p, home)).ThenBy(p => p)
            .Where(p => CanBuildCastle(p, player) && Enough(quays.FindAll(q => OnItsLand(p, q)), yards.FindAll(q => OnItsLand(p, q))))
            .DefaultIfEmpty(home).First();

        bool OnItsLand(uint castle, uint house) => Map.Distance(castle, house) is > 3 and < 8;
        bool Enough(System.Collections.Generic.List<uint> harbours, System.Collections.Generic.List<uint> slips) =>
            harbours.Count >= 8 && harbours.TrueForAll(h => slips.Exists(s => Map.Distance(h, s) > 6));
    }

    bool AtHome(uint house) => GetPlayer(0) is { HasCastle: true } player && GetBuilding(house) is { } harbour &&
        Map.IsleAt(harbour.Position) == Map.IsleAt(player.CastlePosition);

    void AdvanceVoyage(string key)
    {
        for (int i = 0; i < goals.Length; i++)
            if (goals[i].Key == key) goals[i] = goals[i] with { Current = Math.Min(goals[i].Target, goals[i].Current + 1) };
    }

    internal void RecordLaunch(Ship ship)
    {
        if (IsFirstVoyage && ship.Owner == 0) AdvanceVoyage("ShipLaunched");
    }

    // Only stones from over there count: a round trip makes no more of those loaded at home.
    internal void RecordShipped(Ship ship, int good, bool aboard)
    {
        if (!IsFirstVoyage || ship.Owner != 0 || good != (int)Resource.Type.Stone) return;
        bool home = AtHome(ship.House);
        if (aboard && !home) ++stonesAfloat;
        else if (!aboard && home && stonesAfloat > 0)
        {
            --stonesAfloat;
            AdvanceVoyage("StoneShipped");
        }
    }

    internal bool IsVoyageHarbour(Building house) => house.BuildingType == Building.Type.Harbour && !AtHome(house.Index);
}
