using System;
using System.Linq;

namespace Wimpeltal;

// How a clever computer player keeps enough knights at hand and answers a
// siege wagon. Everything follows from the saved game state, so it needs no
// memory of its own in saves and snapshots.
internal static class GuardStrategy
{
    internal const int FullSkill = 30, MildSkill = 20;
    // A crew can reach a post from twelve tiles. Man the walls before that.
    const int CallRadius = 18, FiringRadius = 12;

    static bool Uses(Player player, int skill) =>
        player.Game.RulesV61 && player.IsAI && player.AISkill >= skill && !player.Game.IsTribockLesson;

    internal static bool Plans(Player player) => Uses(player, FullSkill);
    internal static bool Watches(Player player) => Uses(player, MildSkill);

    // Knights beyond a single guard for every post and the castle watch. Those
    // on the road count too, or the garrisons would swell and shrink in turn.
    static int Mobile(Player player, int posts) =>
        (int)player.TotalKnightCount + (int)player.KnightEquipmentSets() - posts - (int)player.CastleKnightsWanted;

    static Building[] Posts(Player player) =>
        player.Game.GetPlayerBuildings(player).Where(b => b.IsMilitary(false) && !b.IsBurning).ToArray();

    // Another post must leave a second guard at the front and a few knights
    // at home. Keen settlers accept a smaller reserve.
    internal static bool CanSparePost(Player player, int expandFocus)
    {
        if (!Plans(player)) return true;
        var posts = Posts(player);
        if (posts.Length < 6) return true;
        int front = posts.Count(b => b.ThreatLevel == Building.Front);
        return Mobile(player, posts.Length) > 3 + posts.Length / 4 + front - 2 * expandFocus;
    }

    static readonly byte[][] Levels =
        [[0x00, 0x00, 0x00], [0x00, 0x00, 0x20], [0x00, 0x00, 0x42], [0x00, 0x20, 0x42], [0x20, 0x20, 0x42], [0x20, 0x40, 0x40]];

    // The strongest garrisons which the whole army can hold for good.
    // A struggling economy still needs its people at the front.
    internal static void ManPosts(Player player, bool keen, bool hardTimes)
    {
        var posts = Posts(player);
        int spare = Mobile(player, posts.Length) - (3 + posts.Length / 10) * (keen ? 2 : 3) / 2;
        int level = hardTimes ? 3 : Levels.Length;
        while (--level > 0)
        {
            int extra = 0;
            foreach (var post in posts)
            {
                int zone = post.ThreatLevel == Building.Front ? 2 : post.ThreatLevel == Building.NearBorder ? 1 : 0;
                var sizes = Building.NormalGarrisonSizes(Levels[level][zone] >> 4);
                extra += sizes[post.BuildingType == Building.Type.Hut ? 0 : post.BuildingType == Building.Type.Tower ? 1 : 2] - 1;
            }
            if (extra <= spare) break;
        }
        player.SetKnightOccupations(Levels[level][0], Levels[level][1], Levels[level][2]);
    }

    // The posts an enemy crew is about to reach call for a full garrison.
    // Once the wagon is gone, the ordinary occupation sends them home again.
    internal static bool CallsToArms(Player player, Building post)
    {
        var game = player.Game;
        if (game.Tribocks.Count == 0 || !Watches(player)) return false;
        foreach (var wagon in game.Tribocks)
            if (wagon.EnemyTarget(player.Index) && wagon.Manned &&
                game.Map.Distance(post.Position, wagon.Footprint) <= CallRadius) return true;
        return false;
    }

    // Is this crew coming for the realm, or merely parked in its own?
    internal static bool Threatens(Tribock wagon, Player player)
    {
        var map = player.Game.Map;
        bool away = !map.HasOwner(wagon.Footprint) || !player.Game.AreAllies(map.GetOwner(wagon.Footprint), wagon.Owner);
        if (!away && wagon.Phase is SiegePhase.Idle or SiegePhase.Packing) return false;
        uint goal = wagon.Phase == SiegePhase.Moving && wagon.Destination < map.TileCount ? wagon.Destination : wagon.Footprint;
        foreach (var post in player.Game.GetPlayerBuildings(player))
            if (post.IsDone && !post.IsBurning && (map.Distance(goal, post.Position) <= FiringRadius ||
                map.Distance(wagon.Footprint, post.Position) <= FiringRadius)) return true;
        return false;
    }

    // Duels are fought one after another. On average a guard costs the
    // attackers as much strength as he has himself.
    internal static ulong Strength(Player player, Serf knight, bool home) =>
        Serf.CombatWeight(knight.SerfType, player.KnightMorale, home, 0) / 1024;

    // Our own crew answers at once, not only at its next half-minute review.
    internal static void ReturnFire(Player player, Tribock enemy)
    {
        if (!Plans(player) || !enemy.Standing) return;
        foreach (var own in player.Game.Tribocks)
            if (own.Owner == player.Index && own.Built && !own.Burning && !own.Fighting && own.Guards >= 2 && own.Stones > 0 &&
                own.Phase is SiegePhase.Idle or SiegePhase.Ready &&
                own.CanStand(own.Position) && own.CanFireAt(enemy.Position)) own.Aim(enemy.Position);
    }
}

internal sealed partial class Tribock
{
    internal bool Manned => party.Exists(o => o.Guard && o.Aboard);

    // Compare the actual ranks and morale. Send enough knights together, or
    // wait for the garrisons which are filling up. No trickle of single men.
    void Defend(Player player)
    {
        uint id = player.Index;
        if (!GuardStrategy.Threatens(this, player))
        {
            respondAfter[id] = 0;
            return;
        }
        GuardStrategy.ReturnFire(player, this);
        if (!Attackable(id)) return;
        if (respondAfter[id] == 0) respondAfter[id] = game.GameTime + (uint)((43 - (int)player.AISkill) / 2);
        if (game.GameTime < respondAfter[id]) return;

        bool land = game.Map.HasOwner(Footprint) && game.AreAllies(game.Map.GetOwner(Footprint), id);
        var enemy = game.GetPlayer(Owner);
        ulong crew = 0, sent = 0;
        foreach (var order in party)
            if (order.Guard) crew += GuardStrategy.Strength(enemy, order.Knight, false);
            else if (order.Knight.Player == id) sent += GuardStrategy.Strength(player, order.Knight, land);
        ulong wanted = crew * 3 / 2;
        if (sent > 0 && sent >= wanted) return;
        respondAfter[id] = game.GameTime + 12;

        ulong strength = sent;
        int count = 0, called = party.Count(o => !o.Guard && o.Knight.Player == id && o.Knight.IsKnight);
        bool full = false;
        foreach (var troop in Muster(player.Index, 24))
        {
            strength += GuardStrategy.Strength(player, troop.Knight, land);
            count++;
            full = game.RulesV62 && called + count >= SortieLimit(game.Map.Distance(troop.Post.Position, Footprint));
            if (strength >= wanted && (sent > 0 || count >= 2)) break;
        }
        if (count == 0) return;
        // Before the first stone flies there is time to gather. After that an
        // even fight is still better than watching the post fall.
        // No use in waiting for more men than may be sent this far, either.
        bool urgent = full || Phase is SiegePhase.Winding or SiegePhase.Releasing;
        if (strength < wanted && !(urgent && strength * 10 >= crew * 6)) return;
        Attack(id, count);
    }
}
