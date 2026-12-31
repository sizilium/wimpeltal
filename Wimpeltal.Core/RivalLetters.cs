using System.Linq;
using Wimpeltal.Localization;

namespace Wimpeltal;

// Delivery is local. Which letters have already been sent is shared simulation
// state, independent of the inbox, filters, language and online replay window.
internal static class RivalLetters
{
    internal const uint Interval = 12 * 60;
    internal const uint Limit = 4;
    internal enum Occasion { Conflict, Greeting, Outpost }

    // Both sides have settled. Allow one introduction and one letter from
    // a completed outpost across all neighbours. Never reveal their map tile.
    internal static void Settlements(Game game)
    {
        if (!game.RulesV55 || game.GameTime < 15 * 60) return;
        foreach (var human in game.Players)
        {
            if (human.IsAI || !human.Face.IsHuman() || !human.IsInGame || !human.HasCastle ||
                game.StandingCastle(human) == null) continue;
            var history = human.Persona;
            if (history.Outpost != 0 || !Ready(history, game.GameTime)) continue;
            bool introduce = history.Greeting == 0;
            if (!introduce && game.GameTime < 40 * 60) continue;

            Player author = null;
            foreach (var rival in game.Players)
            {
                if (!CanWrite(rival, human) || !rival.IsInGame || !rival.HasCastle ||
                    game.StandingCastle(rival) == null) continue;
                if (!introduce && !game.GetPlayerBuildings(rival).Any(b =>
                    b.IsMilitary(false) && b.IsDone && !b.IsBurning && b.KnightCount > 0)) continue;
                // Prefer a different voice for the second letter when available.
                author = rival;
                if (introduce || (history.Greeting - 1) / 2 != (uint)LetterSlot(rival.StrategyFace)) break;
            }
            if (author != null)
                Send(author, human, Global.INVALID_MAPPOS, introduce ? Occasion.Greeting : Occasion.Outpost);
        }
    }

    internal static void Border(Player loser, Player neighbour, uint position)
    {
        if (loser.StrategyFace is PlayerFace.LadyAmalie or PlayerFace.Balduin)
            Send(loser, neighbour, position);
    }

    internal static void Capture(Player winner, Player loser, uint position)
    {
        if (loser.StrategyFace is PlayerFace.KumpyOnefinger or PlayerFace.Kallina or PlayerFace.Rasparuk)
            Send(loser, winner, position);
        if (CelebratesVictory(winner.StrategyFace))
            Send(winner, loser, position);
    }

    static bool CelebratesVictory(PlayerFace face) =>
        face is PlayerFace.TribockFan or PlayerFace.Frollin or PlayerFace.CountAldaba or PlayerFace.KingRolph or PlayerFace.HomenDoublehorn;

    internal static bool AccompaniesAlarm(PlayerFace face) => CelebratesVictory(face) || face == PlayerFace.Sollok;

    // Called only once knights have actually left to reclaim this post.
    internal static void Revenge(Player sender, Player human, uint position)
    {
        if (sender.StrategyFace == PlayerFace.Sollok)
            Send(sender, human, position);
    }

    // The fan is a strategy, not an extra portrait. Its two bits follow Sollok.
    static int LetterSlot(PlayerFace face) => face == PlayerFace.TribockFan ? 10 : (int)face - 1;

    static bool CanWrite(Player sender, Player human) =>
        sender.IsAI && (sender.StrategyFace is >= PlayerFace.LadyAmalie and <= PlayerFace.Sollok or PlayerFace.TribockFan) &&
        !human.IsAI && human.Face.IsHuman() && !sender.Game.AreAllies(sender.Index, human.Index);

    static bool Ready(PersonaState history, uint now) =>
        history.LetterCount < Limit && (history.LetterCount == 0 || unchecked(now - history.LastLetter) >= Interval);

    static void Send(Player sender, Player human, uint position, Occasion occasion = Occasion.Conflict)
    {
        var game = sender.Game;
        if (!game.RulesV55 || !CanWrite(sender, human)) return;
        // Neither a fallen realm nor a spectator takes part in the correspondence.
        if (game.IsRealmEliminated(sender) || game.IsRealmEliminated(human)) return;

        var history = human.Persona;
        uint now = game.GameTime;
        if (!Ready(history, now)) return;

        // Two bits per face. Start with a local variation, then use the other
        // wording once. Even two opponents with the same face cannot repeat it.
        int offset = 2 * LetterSlot(sender.StrategyFace);
        uint used = occasion == Occasion.Conflict ? history.LetterVariants >> offset & 3 : 0;
        if (used == 3) return;
        uint variation = occasion == Occasion.Conflict ? now ^ position ^ sender.Index :
            (human.CastlePosition ^ sender.CastlePosition) >> (int)occasion;
        bool alternate = used == 1 || used == 0 && (variation & 1) != 0;
        uint code = (uint)offset + (alternate ? 2u : 1u);
        if (occasion == Occasion.Greeting) history.Greeting = code;
        else if (occasion == Occasion.Outpost) history.Outpost = code;
        else history.LetterVariants |= (alternate ? 2u : 1u) << offset;
        history.LastLetter = now;
        history.LetterCount++;
        human.AddNotification(Notification.Type.RivalLetter, position, sender.Index, null, alternate, occasion);
    }

    internal static string Text(PlayerFace face, bool alternate, Occasion occasion = Occasion.Conflict) =>
        Strings.ResourceManager.GetString($"RivalLetter_{face}_{(char)('A' + 2 * (int)occasion + (alternate ? 1 : 0))}", Strings.Culture);
}
