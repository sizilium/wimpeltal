namespace Wimpeltal;

public partial class GameInfo
{
    // 12b is a side mission. The ordinary numbers in saves, bookmarks
    // and profile records remain stable.
    internal const int TribockMission = 1202, TribockLevel = TribockMission - 1;
    internal static bool IsMission(int number) => number == TribockMission || number > 0 && number <= GetMissionCount();
    internal static int OpensAt(int number) => number == TribockMission ? 13 : number;
    internal static int StepMission(int number, int step)
    {
        int index = number == TribockMission ? 13 : number > 12 ? number + 1 : number;
        index = System.Math.Clamp(index + step, 1, (int)GetMissionCount() + 1);
        return index == 13 ? TribockMission : index > 13 ? index - 1 : index;
    }

    static Mission TribockPreset() => new(
        () => GetMissionText(TribockLevel, MissionText.Subtitle),
        new Random("5866117338475528"),
        new PlayerInfo.Preset((uint)PlayerFace.You, 40, 34, new(22, 29)),
        new PlayerInfo.Preset((uint)PlayerFace.Frollin, 24, 10, new(36, 37), RivalRules.PeacefulWithin(3)));
}

public partial class Game
{
    internal bool IsTribockLesson => gameType == (int)GameType.Mission && MissionLevel == GameInfo.TribockLevel;
    // Only a new free game can opt out. Saves from before the setting
    // keep their original rules, including machines already in play.
    internal bool TrebuchetUnlocked => RulesV58 && CustomTribock != false &&
        gameType != (int)GameType.Tutorial && Unlocked(13);

    internal void RecordTribockHit(uint player)
    {
        if (player == 0 && IsTribockLesson && goals is [{ Key: "TribockHit" }])
            goals[0] = goals[0] with { Current = 1 };
    }

    // The player can build at the end of the road immediately. All materials,
    // workers, guards and ammunition still have to come from the castle.
    internal void StartTribockLesson()
    {
        var player = GetPlayer(0);
        var road = new Road();
        road.Start(Map.Position(23, 30));
        for (int i = 0; i < 4; ++i) road.Extend(Map, Direction.Right);
        if (!player.HasCastle || !GetPlayer(1).HasCastle || !BuildFlag(road.EndPosition, player) || !BuildRoad(road, player))
            throw new System.InvalidOperationException("Invalid starting positions for mission 12b.");

        // Leave the river road free for the first shot. The second road
        // supplies a real fortress, which can be lost like any other post.
        uint site = Map.Position(23, 26);
        var link = Pathfinder.FindShortestPath(Map, Map.MoveDownRight(player.CastlePosition),
            Map.MoveDownRight(site), maxLength: 5, endThere: true, blockedPosition: site, landOnly: true);
        if (!link.Valid || !BuildBuilding(site, Building.Type.Fortress, player) || !BuildRoad(link, player))
            throw new System.InvalidOperationException("Invalid fortress for mission 12b.");
        var fortress = GetBuildingAtPosition(site);
        Map.SetHeight(site, fortress.Level);
        foreach (var direction in DirectionCycleCW.CreateDefault())
            Map.SetHeight(Map.Move(site, direction), fortress.Level);
        while (!fortress.BuildProgress()) { }
    }
}

