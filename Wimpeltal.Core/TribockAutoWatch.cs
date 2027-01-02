using System;
using System.IO;
using System.Linq;

namespace Wimpeltal;

// Rule 73: the wagon looks after its own watch. Two operators are enough as long as
// nobody can attack it. Near enemies it calls for more at once and sends them home
// again only after a long calm. A number chosen by the player switches this off.
internal sealed partial class Tribock
{
    internal const int Crew = 2, LargestWatch = 6, HomeReserve = 2;
    const int Calm = 90, FirstLook = 20, LookAhead = 6, PostRadius = 12;

    internal bool AutoWatch;
    // Until calmUntil nobody is sent home. Then the watch shrinks to the
    // greatest need seen in that time.
    uint calmUntil;
    int calmNeed = Crew;

    internal void SetAutoWatch(bool on)
    {
        AutoWatch = on;
        calmNeed = Crew;
        calmUntil = game.GameTime + FirstLook;
        if (on) GuardTarget = Math.Max(Crew, GuardTarget);
    }

    // Saved only while it is on. Worlds without it keep their format.
    internal void WriteAutoWatch(BinaryWriter data)
    {
        data.Write(calmUntil);
        data.Write((byte)calmNeed);
    }

    internal void ReadAutoWatch(BinaryReader data)
    {
        AutoWatch = true;
        GuardTarget -= 8;
        calmUntil = data.ReadUInt32();
        calmNeed = data.ReadByte();
        if (calmNeed is < Crew or > LargestWatch) throw new InvalidDataException("Invalid siege state");
    }

    // Once a second, a single place: where the wagon stands or one on its way.
    void PlanWatch()
    {
        uint place = Footprint;
        if (Destination != None && RouteStep < Route.Count)
        {
            // Every sixth tile up to the destination, so that the guards are on
            // their way in time. One round is shorter than FirstLook and Calm.
            int stops = Math.Min(FirstLook - 2, (Route.Count - RouteStep - 1) / LookAhead + 1);
            int look = (int)(game.GameTime % (uint)(stops + 1));
            if (look > 0) place = look == stops ? Route[^1] : Route[RouteStep + look * LookAhead - 1];
        }
        int need = Math.Max(WatchAt(place), WatchAgainstSortie());
        if (need >= GuardTarget)
        {
            GuardTarget = need;
            calmNeed = Crew;
            calmUntil = game.GameTime + Calm;
            return;
        }
        calmNeed = Math.Max(calmNeed, need);
        if (game.GameTime < calmUntil) return;
        GuardTarget = calmNeed;
        calmNeed = Crew;
        calmUntil = game.GameTime + Calm;
    }

    // Two where no enemy can send knights to. Otherwise three and more for the posts close by.
    internal int WatchAt(uint place)
    {
        var map = game.Map;
        bool open = false;
        for (uint i = 0; i <= 264 && !open; ++i)
        {
            uint at = map.PositionAddSpirally(place, i);
            if (!map.HasOwner(at)) continue;
            uint lord = map.GetOwner(at);
            open = lord != Owner && EnemyTarget(lord) && !map.AcrossTheSea(place, at);
        }
        if (!open) return Crew;
        int watch = Crew + 1;
        for (int y = -PostRadius; y <= PostRadius; y++)
        for (int x = Math.Max(-PostRadius, y - PostRadius); x <= Math.Min(PostRadius, y + PostRadius); x++)
        {
            uint at = map.PositionAdd(place, x, y);
            if (!map.HasBuilding(at) || game.GetBuildingAtPosition(at) is not { IsDone: true, IsBurning: false } post ||
                !post.IsMilitary() || !post.HasKnight() || !EnemyTarget(post.Player)) continue;
            watch += post.BuildingType == Building.Type.Hut ? 1 : post.BuildingType == Building.Type.Tower ? 2 : 3;
            if (watch >= LargestWatch) return LargestWatch;
        }
        return watch;
    }

    // Knights are on their way to this wagon. The owner has been warned of them, so
    // the watch may count their ranks and morale: a quarter stronger than they are.
    int WatchAgainstSortie()
    {
        ulong foes = 0, own = 0;
        int guards = 0, enemies = 0;
        var lord = game.GetPlayer(Owner);
        foreach (var order in party)
        {
            if (!order.Knight.IsKnight) continue;
            if (order.Guard)
            {
                own += GuardStrategy.Strength(lord, order.Knight, false);
                guards++;
            }
            else
            {
                foes += GuardStrategy.Strength(game.GetPlayer(order.Knight.Player), order.Knight, false);
                enemies++;
            }
        }
        // Nobody leaves while there is fighting.
        if (enemies == 0) return Fighting ? GuardTarget : Crew;
        ulong wanted = foes * 5 / 4;
        if (own >= wanted) return GuardTarget;
        ulong each = Math.Max(1, guards > 0 ? own / (ulong)guards : foes / (ulong)enemies);
        return Math.Clamp(guards + (int)((wanted - own + each - 1) / each), GuardTarget, LargestWatch);
    }

    int GuardsCalled
    {
        get
        {
            int count = 0;
            foreach (var order in party)
                if (order.Guard) count++;
            return count;
        }
    }
    int Missing => Math.Clamp(GuardTarget, 0, LargestWatch) - GuardsCalled;

    // How many of the missing guards may leave home now. The castle keeps the watch set
    // by the player and two more. The two operators may take those as well, but never
    // the last man of the castle. Nobody leaves while the castle itself is attacked.
    int WatchShare(int missing)
    {
        var lord = game.GetPlayer(Owner);
        if (lord.CastleUnderSiege) return 0;
        int free = game.GetFreeKnightCount(lord), spare = Math.Max(0, free - HomeReserve);
        int crew = Math.Min(Crew - GuardsCalled, lord.CastleKnights == 0 ? free - 1 : free);
        int share = Math.Min(missing, Math.Max(spare, crew));
        if (share <= 0) return 0;
        int wishes = missing;
        foreach (var other in game.Tribocks)
            if (other != this && other.Owner == Owner && other.ShortOfGuards) wishes += other.Missing;
        if (spare >= wishes) return share;
        // Not enough for everybody: one at a time, to the wagon in greater need.
        foreach (var other in game.Tribocks)
            if (other != this && other.Owner == Owner && other.ShortOfGuards && other.Needier(this) &&
                other.Muster(Owner, 1).Any()) return 0;
        return 1;
    }

    bool ShortOfGuards => AutoWatch && Built && !Burning && Missing > 0;

    bool Needier(Tribock other)
    {
        bool attacked = party.Exists(o => !o.Guard);
        if (attacked != other.party.Exists(o => !o.Guard)) return attacked;
        bool crew = GuardsCalled >= Crew;
        if (crew != other.GuardsCalled >= Crew) return !crew;
        if (GuardTarget != other.GuardTarget) return GuardTarget > other.GuardTarget;
        return Missing != other.Missing ? Missing > other.Missing : Index < other.Index;
    }

    // The weakest go home first. A knight with a log finishes his work.
    void DismissWatch(int surplus)
    {
        while (surplus-- > 0)
        {
            SiegeOrder weakest = null;
            foreach (var order in party)
                if (order.Guard && !order.Duelling && order.Timber == null && (!order.Aboard || Guards > Crew) &&
                    (weakest == null || order.Knight.SerfType <= weakest.Knight.SerfType)) weakest = order;
            if (weakest == null) return;
            weakest.Return();
        }
    }
}
