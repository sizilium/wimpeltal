using Wimpeltal.AIStates;
using B = Wimpeltal.Building.Type;

namespace Wimpeltal;

internal static class RivalStrategy
{
    const uint RevengeWindow = 12 * 60, BorderWindow = 8 * 60;

    internal static void LostPost(Player loser, Building post)
    {
        if (!loser.Game.RulesV55 || !loser.IsAI || loser.AI?.CanAttack == false ||
            loser.Game.AreAllies(loser.Index, post.Player)) return;
        if (loser.StrategyFace == PlayerFace.Balduin) LostLand(loser, post);
        if (loser.StrategyFace != PlayerFace.Sollok) return;
        AIMatchStats.Count(loser.Game, loser.Index, c => c.Disputes++);
        var m = loser.Persona;
        if (m.LostAt != 0 && m.LostPost != post.Position)
            (m.PreviousPost, m.PreviousAt) = (m.LostPost, m.LostAt);
        (m.LostPost, m.LostAt) = (post.Position, loser.Game.GameTime);
    }

    internal static void LostLand(Player loser, Building post)
    {
        if (!loser.Game.RulesV55 || loser.StrategyFace != PlayerFace.Balduin || !loser.IsAI || loser.AI?.CanAttack == false ||
            loser.Game.AreAllies(loser.Index, post.Player)) return;
        AIMatchStats.Count(loser.Game, loser.Index, c => c.Disputes++);
        (loser.Persona.BorderPost, loser.Persona.BorderAt) = (post.Position, loser.Game.GameTime);
    }

    // A new owner or a new building on this tile ends the old dispute.
    internal static void Forget(Game game, uint position)
    {
        foreach (var player in game.Players)
        {
            var m = player.Persona;
            if (m.LostPost == position) m.LostAt = m.LostPost = 0;
            if (m.PreviousPost == position) m.PreviousAt = m.PreviousPost = 0;
            if (m.BorderPost == position) m.BorderAt = m.BorderPost = 0;
        }
    }

    internal static int AttackChance(Player p, int normal) => !p.Game.RulesV55 ? normal : p.StrategyFace switch
    {
        PlayerFace.LadyAmalie => normal / 2,
        PlayerFace.HomenDoublehorn => normal + 10,
        _ => normal
    };

    // A campaign project may consume the last spare planks while the castle
    // still has plenty of trained knights. Do not relax any economic checks.
    internal static bool CanManFront(AI ai, Player player)
    {
        var game = player.Game;
        if (!game.RulesV55 || !game.HasMissionGoals || player.Index == 0 || !ai.CanAttack ||
            player.EmergencyProgramActive || ai.GameTime < AIStateIdle.AttackGateMinute(ai) * Global.TICKS_PER_MIN)
            return false;
        var m = player.Persona;
        bool wanted = player.StrategyFace == PlayerFace.HomenDoublehorn ||
            player.StrategyFace == PlayerFace.Sollok && (m.LostAt != 0 || m.PreviousAt != 0) ||
            player.StrategyFace == PlayerFace.Balduin && m.BorderAt != 0;
        return wanted && game.GetFreeKnightCount(player) >= 18 && game.StandingCastle(player) != null &&
            !player.FightingAtGate(player.CastlePosition);
    }

    // Keep the mission truce. A short, targeted response uses only knights
    // already available on this front, never a general attack on a bystander.
    internal static void Respond(AI ai, Player player)
    {
        var game = player.Game;
        if (!game.RulesV55 || !ai.CanAttack || !player.HasCastle ||
            player.StrategyFace is not (PlayerFace.Sollok or PlayerFace.Balduin)) return;
        var m = player.Persona;
        if ((m.LostAt | m.PreviousAt | m.BorderAt) == 0) return;
        bool ready = (game.GameTypeValue != (int)Game.GameType.Mission || ai.GameTime >= AIStateIdle.AttackGateMinute(ai) * Global.TICKS_PER_MIN)
            && !player.EmergencyProgramActive && !player.FightingAtGate(player.CastlePosition);
        if (Try(ref m.LostPost, ref m.LostAt, RevengeWindow)) return;
        if (Try(ref m.PreviousPost, ref m.PreviousAt, RevengeWindow)) return;
        Try(ref m.BorderPost, ref m.BorderAt, BorderWindow);

        bool Try(ref uint position, ref uint since, uint duration)
        {
            if (since == 0) return false;
            var post = game.GetBuildingAtPosition(position);
            if (game.GameTime - since >= duration || post == null || post.IsBurning ||
                !post.IsMilitary() || game.AreAllies(player.Index, post.Player))
            {
                position = since = 0;
                return false;
            }
            if (!ready || !player.CanAttackBuilding(post)) return false;
            int guards = post.AvailablePatrolKnights;
            int force = AIStrategy.SortieLimit(10, guards, post.BuildingType == B.Castle);
            int available = System.Math.Min(force, player.KnightsAvailableForAttack(position));
            if (available < System.Math.Max(3, guards + 2) ||
                !AIStrategy.WorthRisk(AIStrategy.Effort(game, (uint)player.AISkill),
                    player.KnightMorale, available, guards, game.CaptureValue(player, post))) return false;
            return AIStateAttack.Attack(ai, player, position, force);
        }
    }

    internal static void Sent(Player player, Building target)
    {
        var m = player.Persona;
        uint pos = target.Position;
        bool Recent(uint time) => time != 0 && player.Game.GameTime - time < RevengeWindow;
        // Tile zero is a real position: an empty entry is told by its time.
        uint lost = m.LostAt != 0 && m.LostPost == pos ? m.LostAt : m.PreviousPost == pos ? m.PreviousAt : 0;
        if (Recent(lost))
            RivalLetters.Revenge(player, player.Game.GetPlayer(target.Player), pos);
        uint border = m.BorderPost == pos ? m.BorderAt : 0;
        if (Recent(lost) || (border != 0 && player.Game.GameTime - border < BorderWindow))
        {
            AIMatchStats.Count(player.Game, player.Index, c => c.Counterattacks++);
            if (player.Game.GameTime - System.Math.Max(lost, border) <= 120)
                AIMatchStats.Count(player.Game, player.Index, c => c.QuickCounters++);
        }
        if (m.LostPost == pos) m.LostAt = m.LostPost = 0;
        if (m.PreviousPost == pos) m.PreviousAt = m.PreviousPost = 0;
        if (m.BorderPost == pos) m.BorderAt = m.BorderPost = 0;
    }

    // Only a nearby enemy trade, never an ally's building or a burnt site.
    internal static bool Favoured(Player player, Building target)
    {
        var game = player.Game;
        if (!game.RulesV55 || player.StrategyFace is not (PlayerFace.Kallina or PlayerFace.CountAldaba or PlayerFace.KingRolph))
            return false;
        return game.Map.FindAny(target.Position, 4, (_, pos) =>
        {
            if (!game.Map.HasBuilding(pos) || game.GetBuildingAtPosition(pos) is not { IsBurning: false } b ||
                b.Player != target.Player) return false;
            return player.StrategyFace switch
            {
                PlayerFace.Kallina => b.BuildingType is B.Farm or B.Mill or B.Baker or B.Butcher or B.Fisher or B.PigFarm,
                PlayerFace.CountAldaba => b.BuildingType is B.Stock or B.Residence,
                _ => b.BuildingType is B.Sawmill or B.Lumberjack or B.Stonecutter or B.StoneMine
            };
        }, 1);
    }
}

