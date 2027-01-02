using System;
using System.Linq;
using Good = Wimpeltal.Resource.Type;
namespace Wimpeltal;

internal sealed partial class Tribock
{
    // Cargo already delivered by road but still waiting for the last walk.
    // This belongs to the order and is never a permanent player-built depot.
    internal StoneDepot WaitingLoad;

    internal void CancelLoading()
    {
        LoadFlag = Global.INVALID_MAPPOS;
        if (WaitingLoad == null) return;
        uint origin = game.Map.MoveUpLeft(WaitingLoad.Position);
        for (int i = 0; i < WaitingLoad.Stones; ++i) game.ReturnGoods(Owner, origin, Good.Stone);
        WaitingLoad = null;
    }

    internal void LeaveAtFlag(Flag flag)
    {
        WaitingLoad ??= new StoneDepot { Owner = Owner, Position = flag.Position, Flag = flag.Index };
        ++WaitingLoad.Stones;
    }
}

// Keep the host house live. The builder uses the same independent flag assignment
// as a bridge, never a production or garrison stock slot.
internal sealed class SiegeWork(uint owner,uint flag,int boards,int stones,int steel)
{
    public uint Owner=owner, FlagPosition=flag, House, Worker;
    public int Boards=boards, Stones=stones, Steel=steel, Work;
    public bool Working;
    // Yards only: its goods are sent and carried before all others, like on a promoted building site.
    internal bool Priority;
    internal int Missing => Boards + Stones + Steel;
    // A yard grows with every board and steel bar that arrives, like any
    // building site. Repairs, and yards of earlier rules, need everything first.
    internal int Limit(Game game) => Missing == 0 ? 100 : House == 0 && game.RulesV61
        ? 100 * (Tribock.YardGoods - Missing) / Tribock.YardGoods : 0;
    // Delivered to the yard and not built in yet.
    internal (int Boards, int Steel) YardStock()
    {
        int used = (Work * Tribock.YardGoods + 99) / 100, boards = Tribock.YardBoards - Boards, steel = Tribock.YardSteel - Steel;
        int fromBoards = Math.Min(used, boards);
        return (boards - fromBoards, Math.Max(0, steel - used + fromBoards));
    }
    internal bool Receive(Good good)
    {
        if(good==Good.Plank && Boards>0)Boards--;
        else if(good==Good.Stone && Stones>0)Stones--;
        else if(good==Good.Steel && Steel>0)Steel--;
        else return false;
        return true;
    }
    internal bool Update(Game game)
    {
        Working=false;
        var bank=game.GetFlagAtPosition(FlagPosition);
        if(bank?.Player!=Owner)return false;
        var builder=Worker>0?game.GetSerf(Worker):null;
        if(builder==null || builder.Player!=Owner || !builder.OnBridgeAssignment(bank))Worker=0;
        // Keep the builder already working on a damaged construction site.
        bool onSite = House != 0 && bank.Building is { IsDone: false } site &&
            game.GetSerfAtPosition(site.Position) is { SerfState: Serf.State.Building, SerfType: Serf.Type.Builder } local &&
            local.Player == Owner;
        if((game.GameTime+bank.Index)%3==0)
        {
            if(Worker==0 && !onSite)
                foreach(var store in game.SupplyStores(bank,out _,out _,needsPassage:true))
                    if(store.CallCivilian(Serf.Type.Builder) is { } next)
                    {
                        Worker=next.Index;
                        next.GoOutFromInventory(store.Index,bank.Index,Serf.BridgeEntry);
                        break;
                    }
            Request(game, bank);
        }
        Working=onSite || Worker>0 && builder?.BuildingBridge==true;
        int limit = Limit(game);
        if (Working && Work < limit)
        {
            // Uninterrupted repairs take 150 seconds at the keep, 100 at
            // a fortress. Fresh impacts undo work in Game.Impact.
            if (House != 0 && bank.Building?.BuildingType == Building.Type.Castle)
            {
                if ((game.GameTime + bank.Index) % 3 == 0) Work = Math.Min(100, Work + 2);
            }
            else if (House != 0 && bank.Building?.BuildingType == Building.Type.Fortress) Work++;
            else Work = Math.Min(limit, Work + (House == 0 ? 2 : 3));
        }
        return Work>=100;
    }
    // A missing plank must not block the independent stone or steel
    // shipment. Each material counts the cargo already on its way.
    internal void Request(Game game, Flag bank, bool deferSteel = false)
    {
        if (Boards > 0 && game.SendSiegeGood(bank, Good.Plank, Boards, first: Priority)) Receive(Good.Plank);
        if (Stones > 0 && game.SendSiegeGood(bank, Good.Stone, Stones)) Receive(Good.Stone);
        if (!deferSteel && Steel > 0 && game.SendSiegeGood(bank, Good.Steel, Steel, first: Priority)) Receive(Good.Steel);
    }
    internal void Close(Game game,bool refund)
    {
        if(Worker!=0 && game.GetFlagAtPosition(FlagPosition) is {} bank && game.GetSerf(Worker) is {} s &&
            s.Player==Owner && s.OnBridgeAssignment(bank))s.ResetTransport(bank);
        Worker=0;
        bool yard = House == 0 && game.RulesV61;
        if(!refund || Work>0 && !yard)return;
        var pos=game.Map.MoveUpLeft(FlagPosition);
        var b=game.GetBuildingAtPosition(pos);
        void Return(Good good,int count){for(int i=0;i<count;i++)game.ReturnGoods(Owner,pos,good);}
        if (yard)
        {
            var (planks, bars) = YardStock();
            Return(Good.Plank, planks);
            Return(Good.Steel, bars);
            return;
        }
        Return(Good.Plank,(House==0?6:b?.RepairBoards??0)-Boards);
        Return(Good.Steel,(House==0?2:0)-Steel);
        Return(Good.Stone,(House==0?0:b?.RepairStones??0)-Stones);
    }
}

public partial class Game
{
    internal bool SiegeWorker(Serf s)
    {
        if(Tribocks.Count==0 && Repairs.Count==0)return false;
        foreach(var t in Tribocks)if(t.Works?.Worker==s.Index && t.Works.FlagPosition==s.Position)return true;
        foreach(var r in Repairs)if(r.Worker==s.Index && r.FlagPosition==s.Position)return true;
        return false;
    }
    internal bool ReceiveSiege(Flag flag,Good good)
    {
        if(!HasSiege || good is not (Good.Stone or Good.Plank or Good.Steel) ||
            flag.HasInventory() || flag.Building?.GetRequested(good)>0)return false;
        foreach(var repair in Repairs)
            if(repair.FlagPosition==flag.Position && repair.Owner==flag.Player && repair.Receive(good))return true;
        foreach(var t in Tribocks)
            if(t.Owner==flag.Player && t.Works?.FlagPosition==flag.Position && t.Works.Receive(good))return true;
        if(good!=Good.Stone)return false;
        foreach(var d in Depots)
            if(d.Flag==flag.Index && d.Position==flag.Position && d.Owner==flag.Player && d.Enabled && d.Stones<Tribock.Capacity)
            { d.Stones++; return true; }
        foreach(var t in Tribocks)
            if(t.LoadFlag==flag.Position && t.Owner==flag.Player && MissingStones(t)>0 &&
                (t.WaitingLoad == null || t.WaitingLoad.Flag == flag.Index) &&
                Map.Distance(t.Position,flag.Position)==1 && !Depots.Exists(d=>d.Enabled && d.Flag==flag.Index))
            {t.LeaveAtFlag(flag);return true;}
        return false;
    }

    internal bool IsAmmunition(uint owner, Good good, uint destination)
    {
        if (!RulesV58 || good != Good.Stone || destination == 0 ||
            Depots.Count + Tribocks.Count == 0 || GetFlag(destination) is not { } flag || flag.Player != owner)
            return false;
        foreach (var d in Depots)
            if (d.Enabled && d.Flag == destination && d.Position == flag.Position && d.Owner == owner &&
                (RulesV64 || !flag.HasBuilding) && d.Stones < Tribock.Capacity)
                // On the road they never overtake the boards of a yard that still needs them.
                return !RulesV62 || OpenYard(owner, d.Position) == null;
        foreach (var t in Tribocks)
            if (t.Owner == owner && t.Built && !t.Burning && t.LoadFlag == flag.Position &&
                t.Stones < Tribock.Capacity) return true;
        return false;
    }

    // true only when consumed at the very same gate. Remote loads arrive through Flag / Serf.
    internal bool SendSiegeGood(Flag bank,Good good,int want,bool ammunition=false,bool first=false)
    {
        if(want<=0)return false;
        var stores=SupplyStores(bank,out var boards,out var stones,reserveBridges:true);
        long reserve=first?0:good==Good.Plank?boards:good==Good.Stone && !ammunition?stones:0;
        uint castle=GetPlayer(bank.Player).CastleInventoryIndex;
        long Available(Inventory inv)=>Math.Max(0L,(long)inv.GetCountOf(good)-
            (good==Good.Plank && inv.Index==castle?Player.SawmillPlankReserve:0));
        if(stores.Sum(Available)<=reserve)return false;
        if(bank.HasInventory())
        {
            var stock=bank.Building.Inventory;
            if(stock==null)return false;
            if(Available(stock)>0)
            {
                stock.PopResource(good);
                return true;
            }
            // An empty warehouse can still receive the repair materials
            // from another connected warehouse through its regular gate.
            if(!bank.Accepts(good))return false;
        }
        if(Bridge.Incoming(this,bank,good)>=want)return false;
        foreach(var stock in stores)
            if(Available(stock)>0 && !stock.IsQueueFull())
            {
                stock.AddToQueue(good,bank.Index);
                return false;
            }
        // Coal and corn can keep both places at a busy gate taken for minutes.
        // Ammunition and a promoted yard send the last of them back inside.
        if(RulesV62 && (ammunition || first))
            foreach(var stock in stores)
                if(Available(stock)>0 && stock.MakeRoomInQueue())
                {
                    stock.AddToQueue(good,bank.Index);
                    break;
                }
        return false;
    }
    // Allies lend the contents of an actual stone depot. Road deliveries
    // to a plain flag and stones kept for one wagon remain private.
    internal bool DepotAlly(uint wagon, uint bank) =>
        wagon == bank || CoopDepotRules && IsCoop && AreAllies(wagon, bank);

    // A wagon standing near a filled stone depot takes stones by itself.
    internal void LoadAtDepot(Tribock t)
    {
        if (SupplyDepotAt(t, t.Position) is { } bank) t.LoadFlag = bank.Position;
    }

    // Use the actual carrier route for both a movement preview and the parked wagon.
    internal Flag SupplyDepotAt(Tribock t, uint destination) =>
        DepotYards(GetPlayer(t.Owner)) ? NearestStoneDepot(t, destination, false) : null;

    Flag NearestStoneDepot(Tribock t, uint destination, bool ownOnly)
    {
        Flag nearest=null;
        int distance=7;
        foreach(var d in Depots)
        {
            if(!DepotAlly(t.Owner, d.Owner) || ownOnly && d.Owner != t.Owner ||
                !d.Enabled || d.Stones==0 || Map.Distance(destination,d.Position)>=distance ||
                GetFlagAtPosition(d.Position) is not {} bank || bank.Index!=d.Flag || bank.Player!=d.Owner || !RulesV64 && bank.HasBuilding)continue;
            var path=StonePath(t.Owner,d.Position,destination,distance-1);
            if(path.distance==0 || !LandSupply(GetPlayer(d.Owner),bank))continue;
            nearest=bank;
            distance=path.distance;
        }
        return nearest;
    }

    internal Flag FindLoadingFlag(Tribock t, bool ownOnly = false, bool depotOnly = false)
    {
        var nearest=NearestStoneDepot(t,t.Position,ownOnly);
        if(nearest!=null || depotOnly)return nearest;
        var p=GetPlayer(t.Owner);
        for(int n=0;n<6;n++)
        {
            var f=GetFlagAtPosition(Map.Move(t.Position,(Direction)n));
            if (LandSupply(p,f) && SafeSupplyLine(t,f.Position))return f;
        }
        return null;
    }
    internal bool SafeSupplyLine(Tribock t,uint foot) => StonePath(t.Owner,foot,t.Position,6).distance>0;

    // An empty porter travelling to the flag already has a reserved stone
    // there. Count only cargo physically lifted from the waiting pile.
    int MissingStones(Tribock t) => Tribock.Capacity - t.Stones -
        (t.WaitingLoad?.Stones ?? 0) - StonesEnRoute(t, loadedOnly: true);

    internal void LoadTribock(Tribock t)
    {
        LoadFromFlag(t);
        // The first depot is gone or cut off: carry on with the next one.
        if (RulesV61 && t.LoadFlag >= Map.TileCount && t.Stones < Tribock.Capacity && FindLoadingFlag(t) is { } next)
            t.LoadFlag = next.Position;
    }

    void LoadFromFlag(Tribock t)
    {
        var f=GetFlagAtPosition(t.LoadFlag);
        if(f==null || !DepotAlly(t.Owner, f.Player) || t.Stones>=Tribock.Capacity ||
            t.WaitingLoad != null && (t.WaitingLoad.Flag != f.Index || f.Player != t.Owner) || !SafeSupplyLine(t,f.Position) ||
            GameTime%3==0 && !LandSupply(GetPlayer(f.Player),f))
        {t.CancelLoading();return;}
        int dist=Map.Distance(t.Position,t.LoadFlag);
        var depot=Depots.Find(d=>d.Enabled && d.Flag==f.Index && d.Owner==f.Player);
        if (depot != null && (depot.Position != f.Position || !RulesV64 && f.HasBuilding || dist > 6) ||
            depot == null && (dist != 1 || f.Player != t.Owner))
        {t.CancelLoading();return;}
        if (depot == null && GameTime % 3 == 0 &&
            SendSiegeGood(f, Good.Stone, MissingStones(t), ammunition: true)) t.LeaveAtFlag(f);
        if (depot != null && t.WaitingLoad is { Stones: 0 }) t.WaitingLoad = null;
    }
    // The yard at this depot that still lacks boards or steel.
    SiegeWork OpenYard(uint owner, uint foot)
    {
        foreach (var t in Tribocks)
            if (t.Works is { Missing: > 0 } works && works.FlagPosition == foot && works.Owner == owner) return works;
        return null;
    }

    // Use the same count as the yard's own requests. It includes the store
    // exit, goods on flags and bars that a carrier already picked up.
    // Search runs in route order. Only a manually promoted yard can
    // displace a nearer one. Older games only considered promoted yards.
    internal bool PreferSteelYard(Flag bank, Flag best)
    {
        if (Ships.Count != 0 && ShipWantsSteel(bank)) return best == null;
        if (!RulesV66 || Tribocks.Count == 0 || bank.HasBuilding || best != null && !RulesV68)
            return false;
        if (OpenYard(bank.Player, bank.Position) is not { Steel: > 0 } yard ||
            !yard.Priority && (!RulesV68 || best != null) ||
            best != null && PriorityYard(best.Player, best.Index) != null)
            return false;
        return Bridge.Incoming(this, bank, Good.Steel) < yard.Steel;
    }

    // Boards and steel for the yard leave first. Its ammunition follows them on the
    // road, or goes ahead while the realm has nothing left that could be sent.
    bool YardNeedsRoad(StoneDepot d)
    {
        if (!RulesV61 || OpenYard(d.Owner, d.Position) is not { } works) return false;
        if (!RulesV62 || GetFlagAtPosition(d.Position) is not { } bank) return true;
        bool Waits(Good good, int missing) => missing > 0 && Bridge.Incoming(this, bank, good) < missing &&
            Inventories.Any(store => store.Player == d.Owner && store.GetCountOf(good) > (good == Good.Plank ? Player.SawmillPlankReserve : 0));
        return Waits(Good.Plank, works.Boards) || Waits(Good.Steel, works.Steel);
    }

    // A cancelled yard takes the stones it has already collected back, unless
    // another wagon of the same realm loads from the same pile.
    void CloseYardDepot(Tribock yard, SiegeWork works)
    {
        if (Depots.Find(d => d.Position == works.FlagPosition && d.Owner == yard.Owner) is not { } depot ||
            Tribocks.Exists(t => t != yard && t.Owner == yard.Owner && !t.Burning && Map.Distance(t.Position, depot.Position) <= 6)) return;
        for (int i = 0; i < depot.Stones; i++) ReturnGoods(depot.Owner, Map.MoveUpLeft(depot.Position), Good.Stone);
        Depots.Remove(depot);
    }

    // The two-slot exit of a busy store fills up again in the same pass in
    // which a slot comes free. Every second pass siege goods ask first.
    SiegeWork PriorityYard(uint owner, uint flag)
    {
        foreach (var t in Tribocks)
            if (t.Owner == owner && t.Works is { Priority: true } works &&
                GetFlagAtPosition(works.FlagPosition)?.Index == flag) return works;
        return null;
    }

    void ServeSiege()
    {
        if (!RulesV60 || !HasSiege) return;
        bool turn = SimulationTicks / 64 % 2 == 0;
        if (!turn && !Tribocks.Exists(t => t.Works?.Priority == true)) return;
        uint open = 0;
        foreach (var store in Inventories)
            if (store.Index != 0 && (RulesV62 || !store.IsQueueFull())) open |= 1u << (int)store.Player;
        bool Open(uint owner) => (open & 1u << (int)owner) != 0;
        // A regular yard listed first must not take the last bar before a
        // promoted yard asks. The normal steel search still serves ordinary
        // yards on disconnected networks or once priority orders are covered.
        uint prioritySteel = 0;
        if (RulesV68 && turn)
            foreach (var t in Tribocks)
                if (!t.Burning && t.Works is { Priority: true, Steel: > 0 })
                    prioritySteel |= 1u << (int)t.Owner;
        foreach (var t in Tribocks)
        {
            if (t.Burning || !Open(t.Owner)) continue;
            if (!turn && t.Works?.Priority != true) continue;
            if (t.Works is { } works)
            {
                if (GetFlagAtPosition(works.FlagPosition) is { } yard && yard.Player == t.Owner)
                    works.Request(this, yard, deferSteel: !works.Priority && (prioritySteel & 1u << (int)t.Owner) != 0);
            }
            else if (t.LoadFlag < Map.TileCount && MissingStones(t) > 0 && GetFlagAtPosition(t.LoadFlag) is { } bank &&
                bank.Player == t.Owner && Map.Distance(t.Position, t.LoadFlag) == 1 &&
                (t.WaitingLoad == null || t.WaitingLoad.Flag == bank.Index) &&
                !Depots.Exists(d => d.Enabled && d.Flag == bank.Index) &&
                SendSiegeGood(bank, Good.Stone, MissingStones(t), ammunition: true)) t.LeaveAtFlag(bank);
        }
        if (!turn) return;
        foreach (var repair in Repairs)
            if (Open(repair.Owner) && GetFlagAtPosition(repair.FlagPosition) is { } gate && gate.Player == repair.Owner)
                repair.Request(this, gate);
        foreach (var d in Depots)
            if (d.Enabled && d.Stones < Tribock.Capacity && Open(d.Owner) && !YardNeedsRoad(d) && GetFlagAtPosition(d.Position) is { } f && (RulesV64 || !f.HasBuilding) &&
                f.Index == d.Flag && f.Player == d.Owner)
                RestockDepot(d, f);
    }
    void RestockDepot(StoneDepot depot, Flag flag)
    {
        // A store at this very flag hands over its stone locally. Remote stones
        // arrive through ReceiveSiege, after the building's own orders.
        if (SendSiegeGood(flag, Good.Stone, Tribock.Capacity - depot.Stones, ammunition: true))
            depot.Stones++;
    }
    void UpdateDepots()
    {
        for(int i=Depots.Count-1;i>=0;i--)
        {
            var d=Depots[i];
            var f=GetFlagAtPosition(d.Position);
            if(f?.Index!=d.Flag || f.Player!=d.Owner || !RulesV64 && f.HasBuilding || !d.Enabled)
            {
                // The pile belongs to the realm, even if its flag was pulled down.
                if(f?.Player==d.Owner || RulesV60 && f==null && Map.HasOwner(d.Position) && Map.GetOwner(d.Position)==d.Owner)
                    for(int j=0;j<d.Stones;j++)ReturnGoods(d.Owner,Map.MoveUpLeft(d.Position),Good.Stone);
                Depots.RemoveAt(i);
                continue;
            }
            if(d.Stones<Tribock.Capacity && (GameTime+d.Flag)%3==0 && !YardNeedsRoad(d))
                RestockDepot(d, f);
        }
    }
}
