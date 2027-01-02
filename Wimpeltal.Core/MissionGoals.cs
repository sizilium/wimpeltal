using System;
using System.Linq;
using Goods = Wimpeltal.Resource.Type;

namespace Wimpeltal;

public readonly record struct MissionGoal(string Key, uint Current, uint Target);

public partial class GameInfo
{
    // Each row is an alternative to conquest. Goods count on acquisition, independently of consumption.
    // Beer shares its numeric value with the MaxValueWithoutFoodGroup sentinel.
    internal static string GoalKey(Goods type) => type == Goods.Beer ? nameof(Goods.Beer) : type.ToString();
    static MissionGoal Produce(Goods type, uint count) => new(GoalKey(type), 0, count);
    static MissionGoal Hold(string key, uint count) => new(key, 0, count);

    public static MissionGoal[] MissionGoals(int level, bool original = false, bool rivers = true, bool war = true)
    {
        if (level == TribockLevel) return [Hold("TribockHit", 1)];
        if (level == VoyageLevel) return [Hold("ShipLaunched", 1), Hold("HarbourFounded", 1), Hold("StoneShipped", 12)];
        if (level == StoneRingLevel) return war ? WarGoals(level) : [];
        if (original || Project(level) is not { } project) return PreviousGoals(level, original);
        var goals = project.Goals();
        if (rivers && level == 6) goals[^1] = Hold("RiverBridge", 1);
        if (rivers && level == 14) goals = [..goals, Hold("RiverGuard", 1)];
        // The narrow channel offers comparatively poor fishing. Keep the
        // gold target, without making the last shoal the only way to win.
        if (rivers && level == 22) goals[1] = Produce(Goods.Fish, 42);
        return war ? [..goals.Where(g => g.Key != "Posts" || level < FirstWarLevel), ..WarGoals(level)] : goals;
    }

    // Missions 6-9 take single posts, 10-24 a main castle and 25 onward everything
    // the enemies hold. Taking posts replaces the former order to hold some.
    internal const int FirstWarLevel = 5;

    static MissionGoal[] WarGoals(int level) => level switch
    {
        < FirstWarLevel => [],
        < 7 => [Hold("Captured", 1)],
        < 9 => [Hold("Captured", 2)],
        < 24 => [Hold("CastleTaken", 1)],
        // The number of garrisons is only known on the map (Game.MissionGoals).
        _ => [Hold("Castles", GetMission((uint)level).PlayerCount - 1), Hold("Strongholds", 0)]
    };

    internal static string GoalRule(MissionGoal[] goals) => MissionGoalText(
        goals is [{ Key: "Castles" }, { Key: "Strongholds" }] ? "StoneRingRule" :
        goals.Any(g => g.Key == "Strongholds") ? "WarRule" :
        goals.Any(g => g.Key.StartsWith("Monument", StringComparison.Ordinal)) ? "ProjectRule" : "Rule");

    internal static MissionGoal[] PreviousGoals(int level, bool original) => level switch
    {
        0 => [Produce(Goods.Plank, original ? 10u : 26u), Produce(Goods.Stone, original ? 6u : 16u), Hold("Posts", 2)],
        1 => [Produce(Goods.Fish, original ? 4u : 12u), Hold("Posts", 2)],
        2 => [Produce(Goods.Wheat, original ? 8u : 16u), Produce(Goods.Bread, original ? 6u : 18u), Hold("Posts", 2)],
        3 => [Produce(Goods.Plank, original ? 24u : 48u), Hold("Forester", 2), Hold("Residence", 1)],
        4 => [Produce(Goods.Coal, original ? 8u : 36u), Produce(Goods.IronOre, original ? 6u : 24u), Hold("Posts", 4)],
        5 => [new("Food", 0, original ? 24u : 48u), Produce(Goods.Meat, original ? 4u : 12u), Hold("Towers", 2)],
        6 => [Produce(Goods.Beer, original ? 4u : 8u), Hold("Tavern", 1), Produce(Goods.Bread, original ? 8u : 16u)],
        7 => [Produce(Goods.Steel, original ? 8u : 24u), Produce(Goods.Sword, original ? 4u : 12u), Produce(Goods.Shield, original ? 4u : 12u)],
        8 => [Produce(Goods.GoldBar, original ? 6u : 12u), Hold("Towers", 2), Hold("Posts", 8)],
        9 => [new("Food", 0, original ? 40u : 80u), Produce(Goods.Sword, original ? 8u : 16u), Hold("Posts", 12)],
        _ => []
    };
}

public partial class Game
{
    MissionGoal[] goals = [];
    // Slot zero uses the original save keys. Old campaigns have no competing seats.
    readonly MissionGoal[][] objectives = new MissionGoal[MAX_PLAYER_COUNT][];
    public bool HasMissionGoals => goals.Length > 0;
    // Local campaign reminder only. Either the report or Jost can satisfy it.
    internal bool MissionReminderHandled { get; set; }

    internal uint[] MissionRiver { get; private set; } = [];
    uint goalRevision;
    bool originalGoals => goalRevision == 1;
    internal CampaignProject Project => goalRevision >= 3 && HasMissionGoals ? GameInfo.Project(MissionLevel) : null;
    // Production counters are cumulative. Reading one must not scan the map or
    // allocate the complete list of live objectives on each transport request.
    internal uint RemainingProduction(uint player, string key)
    {
        if (Project == null || player >= objectives.Length) return 0;
        foreach (var goal in objectives[player])
            if (goal.Key == key) return goal.Target > goal.Current ? goal.Target - goal.Current : 0;
        return 0;
    }

    internal void StartMissionGoals(bool original = false) => LoadObjectives(original ? 1u : Map.Geometry.Square ? 8u :
        MissionLevel == 6 && MissionRiver.Length > 0 ? 7u :
        (MissionRiver.Length == 0 ? 3u : 4u) + (MissionLevel >= GameInfo.FirstWarLevel ? 2u : 0u));

    // 1 and 2: before the landmarks. 3 and 4: landmarks, without and with a river.
    // 5 and 6: the same two with the orders to conquer. 7: full-length river in mission 7.
    // 8: the square worlds and islands of MissionWorld with their own rivers.
    bool HasRiverObjectives => goalRevision is 4 or 6 or 7 or 8;

    internal void LoadObjectives(uint revision)
    {
        goalRevision = revision;
        bool campaign = GameTypeValue == (int)GameType.Mission;
        MissionRiver = campaign && revision >= 8 ? MissionWorld.For(MissionLevel)?.River(Map) ?? [] : campaign && HasRiverObjectives
            ? CampaignRiver.For(MissionLevel, legacy: revision < 7)?.Trace(Map).ToArray() ?? [] : [];
        goals = !campaign ? [] : revision >= 3
            ? GameInfo.MissionGoals(MissionLevel, rivers: HasRiverObjectives, war: revision >= 5) : GameInfo.PreviousGoals(MissionLevel, originalGoals);
        objectives[0] = goals;
        for (int seat = 1; seat < objectives.Length; ++seat)
            objectives[seat] = Project == null ? [] : (MissionGoal[])goals.Clone();
    }

    /// <summary>
    /// The start site planned for a player in the world of this mission. The human may
    /// found elsewhere, a rival then keeps its distance and searches for itself.
    /// </summary>
    internal uint MissionSite(Player player)
    {
        if (goalRevision < 8 || MissionWorld.For(MissionLevel) is not { } world || player.Index >= world.Starts.Length)
            return Global.INVALID_MAPPOS;
        uint centre = world.Tile(Map, world.Starts[player.Index]);
        if (!world.Founded && Players.Any(p => p != player && p.HasCastle && Map.Distance(centre, p.CastlePosition) < 16))
            return Global.INVALID_MAPPOS;
        for (uint i = 0; i < 91; ++i)
            if (Map.PositionAddSpirally(centre, i) is var site && CanBuildCastle(site, player)) return site;
        return Global.INVALID_MAPPOS;
    }

    internal string CampaignText(MissionText part) =>
        GameInfo.GetMissionText((uint)MissionLevel, part, !HasMissionGoals, goalRevision is 1 or 2, HasRiverObjectives);

    internal bool CanFoundMonument(uint player, Building.Type type) =>
        Project?.Find(type) != null && !Buildings.Any(b => b.IsMonument && b.BuildingType == type && !b.IsBurning && b.Player == player);

    // Missions with a project mark only the one founded landmark (IsMonument).
    internal bool IsMissionLandmark(uint player, Building.Type type) =>
        Project == null && player == 0 && HasMissionGoals && (MissionLevel, type) is (2, Building.Type.Baker) or (7, Building.Type.SteelSmelter);

    // Open and historic statistics roll over. Save only the mission's receipts,
    // keyed by goods so changing the order in the briefing cannot swap values.
    internal void RecordMissionGoods(Goods goods, uint player, uint amount = 1)
    {
        var goals = objectives[player];
        if (goals.Length == 0) return;
        string key = GameInfo.GoalKey(goods);
        for (int i = 0; i < goals.Length; i++)
        {
            var goal = goals[i];
            if (goal.Current < goal.Target && (goal.Key == key ||
                (goal.Key == "Food" && goods is Goods.Fish or Goods.Bread or Goods.Meat)))
                goals[i] = goal with { Current = Math.Min(goal.Target, goal.Current + amount) };
        }
    }

    // Called while the building still belongs to its defender.
    void RecordMissionCapture(Building building, uint player)
    {
        if (!HasMissionGoals || building.Player == player) return;
        bool castle = building.BuildingType == Building.Type.Castle;
        // A conquered post keeps its supplies. The main castle is destroyed.
        if (!castle)
        {
            RecordMissionGoods(Goods.GoldBar, player, building.MilitaryGoldCount());
            RecordMissionGoods(Goods.Beer, player, (uint)building.MilitaryBeerCount);
        }
        var goals = objectives[player];
        for (int i = 0; i < goals.Length; i++)
        {
            var goal = goals[i];
            if (goal.Key switch
            {
                "CastleTaken" => castle && goal.Current < goal.Target,
                "Captured" => !castle && goal.Current < goal.Target,
                "Strongholds" => !castle,
                _ => false
            }) goals[i] = goal with { Current = goal.Current + 1 };
        }
    }

    internal const uint LessonSeconds = 5 * 60;

    /// <summary>
    /// The campaign introduces one principle after the other: the screen number of
    /// the mission in which it first appears. Everywhere else all of them are there.
    /// </summary>
    internal static class Lessons
    {
        internal const int Bridges = 7, SitePriority = 8, MinePause = 9, SwapKnights = 10, Recruiting = 11, BlockGoods = 12;
    }

    // New principles are explained by letter after the opening, not in the briefing.
    internal bool HasMissionLesson => gameType == (int)GameType.Mission &&
        (MissionLevel + 1 is 3 or 5 or 6 or >= Lessons.SitePriority and <= Lessons.BlockGoods || BridgeLesson);

    // Bridges are needed from the start. Their letter comes with the main castle.
    bool BridgeLesson => gameType == (int)GameType.Mission && MissionLevel + 1 == Lessons.Bridges && MissionRiver.Length > 0;

    void SendMissionLesson(bool atStart)
    {
        if (HasMissionLesson && BridgeLesson == atStart && winningPlayer < 0 &&
            GetPlayer(0) is { IsAI: false, IsInGame: true } pupil && !IsRealmEliminated(pupil))
            pupil.AddNotification(Notification.Type.MissionLesson, Global.INVALID_MAPPOS, 0);
    }

    void WriteMissionGoals(SaveWriterText writer)
    {
        if (!HasMissionGoals) return;
        writer.Value("mission_goals").Write(true);
        if (MissionReminderHandled) writer.Value("mission_reminder_handled").Write(true);
        if (!originalGoals) writer.Value("mission_goals_revision").Write(goalRevision);
        if (stonesAfloat > 0) writer.Value("stones_afloat").Write(stonesAfloat);
        for (int seat = 0; seat < objectives.Length; ++seat)
            foreach (var goal in objectives[seat])
                if (goal.Current > 0) writer.Value(ProductionKey(seat, goal)).Write(goal.Current);
    }

    static string ProductionKey(int seat, MissionGoal goal) =>
        (seat == 0 ? "produced_" : $"rival_{seat}_produced_") + goal.Key.ToLowerInvariant();

    void ReadMissionGoals(SaveReaderText reader)
    {
        if (!reader.HasValue("mission_goals") || !reader.Value("mission_goals").ReadBool()) return;
        LoadObjectives(reader.HasValue("mission_goals_revision") ? reader.Value("mission_goals_revision").ReadUInt() : 1u);
        MissionReminderHandled = reader.HasValue("mission_reminder_handled") && reader.Value("mission_reminder_handled").ReadBool();
        stonesAfloat = reader.HasValue("stones_afloat") ? reader.Value("stones_afloat").ReadUInt() : 0;
        for (int seat = 0; seat < objectives.Length; ++seat)
        for (int i = 0; i < objectives[seat].Length; i++)
        {
            var goals = objectives[seat];
            var goal = goals[i];
            string key = ProductionKey(seat, goal);
            if (reader.HasValue(key))
                goals[i] = goal with { Current = goal.Key == "Strongholds" ? reader.Value(key).ReadUInt()
                    : Math.Min(goal.Target, reader.Value(key).ReadUInt()) };
        }
    }

    internal bool GuardsRiver(uint position) => MissionRiver.Any(p => Map.Distance(position, p) <= 3);

    internal bool CrossesRiver(uint from, Direction dir, int length)
    {
        for (int i = 1; i < length; ++i)
        {
            from = Map.Move(from, dir);
            if (Array.IndexOf(MissionRiver, from) >= 0) return true;
        }
        return false;
    }

    // Never latch a captured, evacuated, unfinished or burning building as progress.
    public MissionGoal[] MissionGoals(uint player = 0)
    {
        if (!HasMissionGoals || player >= objectives.Length) return [];
        var goals = objectives[player];
        var result = (MissionGoal[])goals.Clone();
        foreach (var b in Buildings)
        {
            if (b.Player != player || !b.IsDone || b.IsBurning) continue;
            bool staffed = b.IsMilitary(false) && b.KnightCount > 0;
            for (int i = 0; i < result.Length; i++)
            {
                var goal = result[i];
                bool matches = goal.Key switch
                {
                    "RiverGuard" => staffed && GuardsRiver(b.Position),
                    "HarbourFounded" => IsVoyageHarbour(b),
                    "Posts" => staffed,
                    "Towers" => staffed && b.BuildingType is Building.Type.Tower or Building.Type.Fortress,
                    _ when b.IsMonument && goal.Key == b.Monument.Key => goal.Current == 0 && (!b.IsMilitary(false) || staffed),
                    _ => RequiredBuilding(goal.Key) is { } type && b.BuildingType == type
                };
                if (matches) result[i] = goal with { Current = goal.Current + 1 };
            }
        }
        for (int i = 0; i < result.Length; ++i)
            if (result[i].Key == "RiverBridge" && Bridges.Any(b => b.Owner == player && b.Finished &&
                CrossesRiver(b.Start, b.Direction, b.Length) && Bridge.CanSupply(this, GetFlagAtPosition(b.Start))))
                result[i] = result[i] with { Current = 1 };
        int war = Array.FindIndex(result, g => g.Key == "Castles");
        if (war >= 0) CountEnemies(result, war, player);
        return result;
    }

    // Fallen castles count whoever took them. A garrison disappears from the
    // total by capture, fire or retreat, so nobody has to hunt a ruin. The last
    // knight still holds a post while he fights at its door.
    void CountEnemies(MissionGoal[] result, int castles, uint player)
    {
        uint fallen = (uint)Players.Count(p => p.Index != player && p.HasCastle && !OwnCastleStands(p));
        uint left = (uint)Buildings.Count(b => b.Player != player && b.IsMilitary(false) && b.IsDone &&
            !b.IsBurning && (b.KnightCount > 0 || GetPlayer(b.Player).FightingAtGate(b.Position)));
        bool open = fallen < result[castles].Target;
        result[castles] = result[castles] with { Current = fallen };
        int posts = castles + 1;
        uint taken = result[posts].Current;
        // As long as a castle stands, new posts can still appear.
        result[posts] = left > 0 || open
            ? result[posts] with { Target = taken + Math.Max(left, 1) }
            : result[posts] with { Current = Math.Max(taken, 1), Target = Math.Max(taken, 1) };
    }

    internal static Building.Type? RequiredBuilding(string key) => key switch
    {
        "Forester" => Building.Type.Forester, "Residence" => Building.Type.Residence,
        "Tavern" => Building.Type.Tavern, "Farm" => Building.Type.Farm,
        "Mill" => Building.Type.Mill, "Brewery" => Building.Type.Brewery,
        "TrainingArena" => Building.Type.TrainingArena, "GoldSmelter" => Building.Type.GoldSmelter,
        "Sawmill" => Building.Type.Sawmill, "WeaponSmith" => Building.Type.WeaponSmith,
        _ => null
    };

    bool MissionGoalsMet(uint player)
    {
        var goals = objectives[player];
        if (goals.Length == 0) return false;
        foreach (var goal in goals)
            if (goal.Current < goal.Target && goal.Key is not ("Posts" or "Towers" or "HarbourFounded" or "RiverGuard" or "RiverBridge" or "Castles" or "Strongholds") &&
                Project?.Find(goal.Key) == null && RequiredBuilding(goal.Key) == null)
                return false;
        return MissionGoals(player).All(goal => goal.Current >= goal.Target);
    }
}
