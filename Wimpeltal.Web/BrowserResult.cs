using Microsoft.JSInterop;
using Wimpeltal.UI;

namespace Wimpeltal.Web;

// End of a game (review 2.3.76, features 1-4): the result page, its choices and the
// rival profiles. JavaScript pulls these through DotNet.invokeMethod (callEngine).
public static partial class BrowserGame
{
    [JSInvokable]
    public static object ResultInfo() => view?.ResultInfo();

    [JSInvokable]
    public static bool ResultChoice(string choice) => view?.ResultChoice(choice) == true;

    [JSInvokable]
    public static object RealmReportValues() => view?.RealmReportValues();

    [JSInvokable]
    public static object RivalProfiles() => view?.RivalProfiles();

    [JSInvokable]
    public static string MissionReminder(bool handled) => view?.MissionReminder(handled);
}

internal sealed partial class BrowserView
{
    // A free game started from the setup in this page. The map seed is not part of a
    // save (the saved "random" is the running generator), so "Again" for a free game
    // is offered only for this game, not after loading it.
    GameInfo customStart;
    Game customGame;

    void CaptureCustomStart(GameInitBox menu)
    {
        customStart = null;
        customGame = null;
        if (menu.SetupSelection >= 0 || menu.ServerGameInfo is not { } info)
            return;
        // Read before the start: generating the map advances the generator.
        customStart = info.CopyCustomSetup();
    }

    // Right after the start: only a game that really started keeps the setup.
    void TieCustomStart(Interface ui)
    {
        if (customStart == null) return;
        customGame = ui?.GameInitBox?.Displayed == true ? null : ui?.Game;
        if (customGame == null) customStart = null;
    }

    static string Name(Player player, Player you) => PlayerInfo.Characters[(int)Face(player, you)].Name;

    static PlayerFace Face(Player player, Player you) => player == you ? PlayerFace.You :
        player.Face.IsHuman() ? PlayerFace.Friend : player.Face;

    // The browser profile list is in absolute seat order, regardless of the local viewer.
    static int Portrait(Player player, Player you) => player.Game.Online != null && player.Face.IsHuman()
        ? (int)PlayerFace.You - 1 + (int)player.Index : (int)Face(player, you) - 1;

    static string Rgb(Player player) => $"rgb({player.Color.Red},{player.Color.Green},{player.Color.Blue})";

    static int Mission(Game game) => game.GameTypeValue == (int)Game.GameType.Mission && game.MissionLevel >= 0 &&
        GameInfo.IsMission(game.MissionLevel + 1) ? game.MissionLevel + 1 : 0;

    internal string MissionReminder(bool handled)
    {
        if (gui.ActiveViewer.MainInterface is not { Ingame: true, AccessRights: Viewer.Access.Player,
                Game: { HasMissionGoals: true, MissionReminderHandled: false, WinningPlayer: < 0, GameTime: < 90 * 60 } game } ||
            Mission(game) is < 1 or > 5) return null;
        if (!handled) return Localization.Strings.ResourceManager.GetString("Advisor_missionGoals", Localization.Strings.Culture);
        game.MissionReminderHandled = true;
        return null;
    }

    internal object ResultInfo()
    {
        var ui = gui.ActiveViewer.MainInterface;
        if (ui?.PopupBox is not { Displayed: true, Box: PopupBox.Type.GameEnd } box || ui.Game is not { } game ||
            ui.Player is not { } you)
            return null;
        bool tutorial = game.GameTypeValue == (int)Game.GameType.Tutorial;
        int mission = Mission(game);
        int winner = game.WinningPlayer;
        string kind = tutorial ? "tutorial" : game.HasWon(you) ? "victory" : winner >= 0 ? "defeat" :
            box.ShowsDefeat ? "watch" : "defeat";
        var players = game.Players.Select(player => new
        {
            name = Name(player, you),
            portrait = Portrait(player, you),
            color = Rgb(player),
            slot = (int)player.Index,
            you = player == you,
            winner = game.HasWon(player),
            eliminated = game.IsRealmEliminated(player),
            land = (int)player.LandArea,
            buildings = game.Buildings.Count(b => b.Player == player.Index && b.IsDone && !b.IsBurning &&
                b.BuildingType != Building.Type.None),
            knights = (int)player.TotalKnightCount
        }).ToArray();
        return new
        {
            kind,
            victory = (int)game.CustomVictory.GetValueOrDefault(),
            coop = game.IsCoop,
            session = chronicleSession,
            hasReplay = !tutorial && game == chronicleGame && territory.Count > 0,
            mission,
            missions = (int)GameInfo.GetMissionCount(),
            seconds = (int)(ui.VictorySeconds ?? game.GameTime),
            winnerName = winner >= 0 && game.GetPlayer((uint)winner) is { } w ? Name(w, you) : "",
            // Pennant limits and closing words of the mission (M1's mission data).
            pennantSeconds = mission > 0 ? GameInfo.GetMissionPennantSeconds((uint)(mission - 1)).Select(s => (int)s).ToArray() : [],
            epilogue = mission > 0 && kind == "victory" ? game.CampaignText(MissionText.Epilogue) : "",
            again = !tutorial && !ui.IsMultiplayer && (mission > 0 || customStart != null && customGame == game),
            keepPlaying = kind == "victory" && !tutorial && game.Online == null,
            players
        };
    }

    internal bool ResultChoice(string choice)
    {
        var ui = gui.ActiveViewer.MainInterface;
        if (ui?.PopupBox is not { Displayed: true, Box: PopupBox.Type.GameEnd } || ui.Game is not { } game ||
            ui.Player is not { } you || ui.IsMultiplayer || game.Online != null)
            return false;
        bool tutorial = game.GameTypeValue == (int)Game.GameType.Tutorial;
        int mission = Mission(game);
        switch (choice)
        {
            case "continue":
                // The winner stays fixed (Game.UpdateWinner runs once), so the
                // result does not come back. The box paused the game.
                if (tutorial || game.WinningPlayer != (int)you.Index) return false;
                ui.ClosePopup();
                if (game.IsPaused) game.Resume();
                return true;
            case "again" when mission > 0:
                return StartMission(ui, mission - 1);
            case "next" when mission > 0 && mission != GameInfo.GetMissionCount() &&
                GameInfo.OpensAt(GameInfo.StepMission(mission, 1)) <= UnlockedMissions:
                return StartMission(ui, GameInfo.StepMission(mission, 1) - 1);
            case "again" when !tutorial && customStart is { } setup && customGame == game:
                {
                    var main = Leave(ui);
                    var info = setup.CopyCustomSetup();
                    if (!GameManager.Instance.StartGame(info, main.RenderView, main.AudioInterface))
                        return false;
                    main.CloseGameInit();
                    customGame = gui.ActiveViewer.MainInterface?.Game;
                    return true;
                }
            default:
                return false;
        }
    }

    // Quit to the setup exactly like "Main menu" (PopupBox QuitConfirm): no save is
    // written, the background game starts and the setup box opens.
    static Interface Leave(Interface ui)
    {
        ui.ClosePopup();
        GameManager.Instance.CloseGame();
        var main = ui.Viewer.ActiveViewer.MainInterface;
        main.OpenGameInit();
        return main;
    }

    bool StartMission(Interface ui, int level)
    {
        var main = Leave(ui);
        var menu = main.GameInitBox;
        menu.SelectGameType(GameInitBox.GameType.Mission);
        // A locked mission stays in the setup, which shows why.
        if (!menu.SelectMission(level) || menu.MissionLocked)
            return false;
        menu.HandleAction(GameInitBox.Action.StartGame);
        customStart = null;
        customGame = null;
        return main.GameInitBox?.Displayed != true;
    }

    internal object RealmReportValues()
    {
        var ui = gui.ActiveViewer.MainInterface;
        if (ui?.Game == null || ui.Player == null || ui.GameInitBox?.Displayed == true)
            return null;
        var (names, values) = RealmReportData(ui);
        return new { names, values, self = (int)ui.Player.Index, slots = ui.Game.Players.Select(p => (int)p.Index).ToArray() };
    }

    // What a player may fairly know about the rivals: who they are (the same names,
    // portraits and descriptions as the mission selection), the setup values shown in
    // the selection, whether their castle stands and the shares from the realm report.
    internal object RivalProfiles()
    {
        var ui = gui.ActiveViewer.MainInterface;
        if (ui?.Game is not { } game || ui.Player is not { } you || ui.GameInitBox?.Displayed == true)
            return null;
        var players = game.Players.ToArray();
        long land = Math.Max(1, players.Sum(p => (long)p.LandArea));
        long building = Math.Max(1, players.Sum(p => (long)p.BuildingScore));
        long military = Math.Max(1, players.Sum(p => (long)p.MilitaryScore));
        int mission = Mission(game);
        return new
        {
            mission,
            sea = game.SeafaringUnlocked,
            victory = (int)game.CustomVictory.GetValueOrDefault(),
            title = mission > 0 ? GameInfo.GetMission((uint)(mission - 1))?.Name ?? "" : "",
            self = new { name = Name(you, you), portrait = Portrait(you, you), color = Rgb(you), slot = (int)you.Index },
            subtitle = mission > 0 ? game.CampaignText(MissionText.Subtitle) : "",
            briefing = mission > 0 ? game.CampaignText(MissionText.Briefing) : "",
            goals = BrowserGame.GoalSummary(game.MissionGoals()),
            landmark = game.IsMissionLandmark(you.Index, Building.Type.Baker) ? "Baker" :
                game.IsMissionLandmark(you.Index, Building.Type.SteelSmelter) ? "SteelSmelter" : "",
            rivals = players.Where(p => p != you).Select(player =>
            {
                var face = Face(player, you);
                var info = player.GetPlayerInfo();
                return new
                {
                    name = Name(player, you),
                    portrait = Portrait(player, you),
                    color = Rgb(player),
                    slot = (int)player.Index,
                    description = !player.IsAI || player.StrategyFace == PlayerFace.None ? "" :
                        player.StrategyFace == PlayerFace.TribockFan ? BrowserGame.TribockFanHint :
                        mission > 0 ? PlayerInfo.Characters[(int)face].Characterization :
                        PlayerInfo.Characters[(int)player.StrategyFace].TraitHint,
                    human = player.Face.IsHuman(),
                    ally = game.AreAllies(you.Index, player.Index),
                    skill = (int)info.Intelligence,
                    supplies = (int)info.Supplies,
                    eliminated = game.IsRealmEliminated(player),
                    winner = game.HasWon(player),
                    goals = game.Project == null ? null : BrowserGame.GoalSummary(game.MissionGoals(player.Index)),
                    land = (int)(100 * player.LandArea / land),
                    buildings = (int)(100 * player.BuildingScore / building),
                    military = (int)(100 * player.MilitaryScore / military)
                };
            }).ToArray()
        };
    }
}
