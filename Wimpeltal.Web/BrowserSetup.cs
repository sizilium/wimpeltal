using Wimpeltal.UI;
using Wimpeltal.Localization;
using Microsoft.JSInterop;

namespace Wimpeltal.Web;

public static partial class BrowserGame
{
    // The HTML picker can open before the renderer exists. Keep the actual
    // seed and players, including edits, until the first frame takes over.
    static GameInfo draft;
    static int mission;

    [JSInvokable]
    public static int PrepareSetup(string action, int limit)
    {
        int step = action == "increase" ? 1 : -1;
        switch (action)
        {
            case "new":
                draft = GameInitBox.NewCustomGame();
                mission = 0;
                break;
            case "missions":
                mission = 1;
                draft = GameInfo.GetMission(0);
                break;
            case "close":
                draft = null;
                mission = 0;
                return 0;
            case "increase" or "decrease" when draft != null:
                if (mission > 0) SelectMission(GameInfo.StepMission(mission, step));
                else draft.MapSize = (uint)Math.Clamp((int)draft.MapSize + step, 3, limit);
                break;
            default: return 0;
        }
        return mission > 0 ? mission : -(int)draft.MapSize;
    }

    [JSInvokable]
    public static bool AdoptSetup()
    {
        if (draft == null || !view.ChooseMenu(mission > 0 ? "missions" : "new")) return false;
        if (mission > 0)
        {
            if (!view.SelectMission(mission)) return false;
        }
        else view.SetupMenu.UsePreparedGame(draft);
        PrepareSetup("close", 0);
        return true;
    }

    [JSInvokable]
    public static object[] SetupPlayers() => BrowserView.SetupPlayers(draft ?? view?.SetupMenu?.ServerGameInfo);

    [JSInvokable]
    public static object[] SetupCharacters() => PlayerInfo.Characters
        .Skip(1).Take((int)PlayerFace.Sollok)
        .Select(c => new { value = (int)c.Face, name = c.Trait, description = c.TraitHint, portraitName = c.Name })
        .Append(new { value = (int)PlayerFace.TribockFan,
            name = Strings.ResourceManager.GetString("Trait_TribockFan", Strings.Culture),
            description = TribockFanHint, portraitName = "" }).ToArray();

    internal static string TribockFanHint => Strings.ResourceManager.GetString("Trait_TribockFan_Hint", Strings.Culture);

    [JSInvokable]
    public static bool EditSetup(int slot, string action, int value)
    {
        var game = draft ?? (view?.SetupMenu is { SetupSelection: < 0 } menu ? menu.ServerGameInfo : null);
        if (game == null || mission > 0 || slot < 0 || slot >= Game.MAX_PLAYER_COUNT) return false;
        if (action == "tribock")
        {
            if (slot != 0 || value is < 0 or > 1) return false;
            game.CustomTribock = value == 1;
            if (value == 0)
                for (uint i=1; i<game.PlayerCount; i++)
                    if (game.GetPlayer(i)?.Strategy == PlayerFace.TribockFan)
                        game.GetPlayer(i).SelectedCharacter = PlayerFace.None;
            return true;
        }
        if (action == "ships")
        {
            if (slot != 0 || value is < 0 or > 1) return false;
            game.CustomShips = value == 1;
            return true;
        }
        if (action == "victory")
        {
            if (slot != 0 || value is < 0 or > 1) return false;
            game.CustomVictory = (VictoryCondition)value;
            return true;
        }
        if (action == "rivers")
        {
            if (slot != 0 || value is < 0 or > 2) return false;
            game.Rivers = (RiverAmount)value;
            return true;
        }
        if (action == "island")
        {
            if (slot != 0 || value is < 0 or > 2) return false;
            game.Island = value != 0;
            game.Archipelago = value == 2;
            return true;
        }
        if (action == "character")
            return value >= 0 && value <= byte.MaxValue && game.SelectOpponent((uint)slot, (PlayerFace)value);
        if (draft == null) return view?.EditSetup(slot, action, value) == true;
        uint index = (uint)slot;
        if (index == draft.PlayerCount && action == "add")
        {
            var opponent = GameInitBox.NewOpponent(draft, index);
            opponent.SelectedCharacter = PlayerFace.None;
            draft.AddPlayer(opponent);
            return true;
        }
        if (index >= draft.PlayerCount) return false;
        var player = draft.GetPlayer(index);
        switch (action)
        {
            case "remove" when slot > 0: draft.RemovePlayer(index, false); break;
            case "next" when slot > 0:
                PlayerFace next = player.Face;
                do next = GameInitBox.NextOpponent(next);
                while (draft.Players.Any(p => p != player && p.Face == next));
                player.SetCharacter(next);
                break;
            case "0" when value is >= 0 and <= 40: player.Supplies = (uint)value; break;
            case "1" when slot > 0 && value is >= 0 and <= 40: player.Intelligence = (uint)value; break;
            default: return false;
        }
        return true;
    }

    // Mission list of the selection (numbers count from 1). Static data: it does not depend on
    // the open dialog, so the in-game views may use it too.
    [JSInvokable]
    public static object[] MissionCatalog() => Enumerable.Range(0, GameInfo.CampaignLength)
        .Select(index => MissionSummary((uint)GameInfo.StepMission(1, index) - 1, false)).ToArray();

    // One mission with briefing, epilogue and opponent profiles; null when out of range.
    [JSInvokable]
    public static object MissionInfo(int number) =>
        GameInfo.IsMission(number) ? MissionSummary((uint)number - 1, true) : null;

    // Shows a mission in the open mission selection, as the list in the setup does.
    [JSInvokable]
    public static bool SelectMission(int number)
    {
        if (draft == null) return view?.SelectMission(number) == true;
        if (mission == 0 || !GameInfo.IsMission(number)) return false;
        mission = number;
        draft = GameInfo.GetMission((uint)number - 1);
        return true;
    }

    internal static object GoalSummary(MissionGoal[] goals) => goals.Length == 0 ? null : new
    {
        rule = GameInfo.GoalRule(goals),
        items = goals.Select(g => new { key = g.Key, label = GameInfo.MissionGoalText(g.Key), current = g.Current, target = g.Target }).ToArray()
    };

    internal static object MissionSummary(uint index, bool details)
    {
        var info = GameInfo.GetMission(index);
        var rivals = Enumerable.Range(1, (int)info.PlayerCount - 1).Select(slot => info.GetPlayer((uint)slot)).ToArray();
        return new
        {
            number = (int)index + 1,
            missions = (int)GameInfo.GetMissionCount(),
            name = info.Name,
            monuments = details ? GameInfo.Project((int)index)?.Monuments().Select(m =>
                new { key = m.Key, name = m.Name, type = m.Type.ToString() }).ToArray() : null,
            subtitle = GameInfo.GetMissionText(index, MissionText.Subtitle),
            briefing = details ? GameInfo.GetMissionText(index, MissionText.Briefing) : "",
            goals = details ? GoalSummary(GameInfo.MissionGoals((int)index)) : null,
            epilogue = details ? GameInfo.GetMissionText(index, MissionText.Epilogue) : "",
            // Game seconds for three, two and one pennants.
            pennantSeconds = GameInfo.GetMissionPennantSeconds(index).Select(seconds => (int)seconds).ToArray(),
            opponents = rivals.Select(player => new
            {
                name = PlayerInfo.Characters[(int)player.Face].Name,
                portrait = (int)player.Face - 1,
                color = $"rgb({player.Color.Red},{player.Color.Green},{player.Color.Blue})",
                description = !details ? "" : player.Strategy == PlayerFace.TribockFan
                    ? TribockFanHint
                    : PlayerInfo.Characters[(int)player.Face].Characterization,
                supplies = (int)player.Supplies,
                intelligence = (int)player.Intelligence
            }).ToArray()
        };
    }
}

internal sealed partial class BrowserView
{
    internal GameInitBox SetupMenu => gui.ActiveViewer.MainInterface?.GameInitBox is
        { Displayed: true, SetupSelection: not 0 } menu ? menu : null;

    internal static object[] SetupPlayers(GameInfo game) => game?.Players.Select(player => new
    {
        name = PlayerInfo.Characters[(int)player.Face].Name,
        portrait = (int)player.Face - 1,
        color = $"rgb({player.Color.Red},{player.Color.Green},{player.Color.Blue})",
        character = (int)player.Strategy,
        island = game.Archipelago ? 2 : game.Island ? 1 : 0,
        rivers = (int)game.Rivers,
        victory = (int)game.CustomVictory.GetValueOrDefault(),
        tribock = game.CustomTribock.GetValueOrDefault(),
        ships = game.CustomShips.GetValueOrDefault(),
        values = new[] { player.Supplies, player.Intelligence }
    }).ToArray() ?? [];

    internal bool SelectMission(int number) => SetupMenu is { SetupSelection: > 0 } menu && menu.SelectMission(number - 1);

    internal bool EditSetup(int slot, string action, int value)
    {
        if (SetupMenu is not { SetupSelection: < 0 } menu ||
            slot < 0 || slot >= Game.MAX_PLAYER_COUNT)
            return false;
        var index = (uint)slot;
        var count = menu.ServerGameInfo.PlayerCount;
        if (action == "add" && index == count)
        {
            menu.ClickPlayerActivationButton(index);
            if (menu.ServerGameInfo.PlayerCount <= index) return false;
            menu.ServerGameInfo.GetPlayer(index).SelectedCharacter = PlayerFace.None;
        }
        else if (index >= count)
            return false;
        else if (action == "remove" && index > 0)
            menu.ClickPlayerActivationButton(index);
        else if (action == "next" && index > 0)
        {
            menu.ClickPlayerFace(index);
        }
        else if (value is >= 0 and <= 40 && int.TryParse(action, out int bar) && (bar == 0 || (bar == 1 && index > 0)))
            menu.ClickPlayerValue(index, bar, (uint)value);
        else return false;
        return true;
    }
}
