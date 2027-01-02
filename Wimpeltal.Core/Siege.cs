using System;
using System.Collections.Generic;
using System.Linq;
using Good = Wimpeltal.Resource.Type;

namespace Wimpeltal;

internal partial class Building
{
    internal int SiegeDamage;
    internal int SiegeLimit;
    internal uint FirstSiegeEngine, SecondSiegeEngine;
    internal int RepairProgress = -1;
    internal bool RepairWorker;
    internal int RepairBoards => BuildingType == Type.Castle ? 2 : (int)(Plan.Planks+2)/3;
    internal int RepairStones => BuildingType == Type.Castle ? 2 : (int)(Plan.Stones+2)/3;
    internal void FinishSiegeRepair()
    {
        SiegeDamage = SiegeLimit = 0;
        FirstSiegeEngine = SecondSiegeEngine = 0;
    }

    internal bool Strike(uint engine = 0)
    {
        if (SiegeDamage == 0)
        {
            FirstSiegeEngine = SecondSiegeEngine = 0;
            SiegeLimit = Game.IsSeaHouse(BuildingType) ? Ship.Wrecked : BuildingType == Type.Castle ? 7 + (Game.RandomInt() & 1) :
                BuildingType == Type.Fortress ? 4 + (Game.RandomInt() & 1) :
                IsMilitary() ? 2+(Game.RandomInt()&1) :
                Plan.MapObject == Map.Object.LargeBuilding ? 1+(Game.RandomInt()&1) : 1;
        }
        if (BuildingType == Type.Castle)
        {
            // The launcher, not the projectile, identifies a second engine.
            // Moving, reloading or dismantling cannot change an airborne shot.
            if (FirstSiegeEngine == 0) FirstSiegeEngine = engine;
            else if (SecondSiegeEngine == 0 && engine != FirstSiegeEngine) SecondSiegeEngine = engine;
            if (SecondSiegeEngine == 0 && SiegeDamage >= SiegeLimit - 1) return false;
        }
        return ++SiegeDamage >= SiegeLimit;
    }
}

internal sealed class StoneDepot
{
    internal uint Owner, Position, Flag;
    internal int Stones;
    internal bool Enabled=true;
}

public partial class Game
{
    // A yard can also be built midway along a road. Most AI road ends
    // already belong to a house. Walk each land road once, never the map.
    IEnumerable<uint> SiegeYards(Player player)
    {
        foreach (var flag in GetPlayerFlags(player))
        {
            if (!flag.HasBuilding) yield return Map.MoveUpLeft(flag.Position);
            foreach (var d in DirectionCycleCW.CreateDefault())
            {
                if (!flag.HasPath(d) || flag.IsWaterPath(d) || flag.GetOtherEndFlag(d) is not { } other ||
                    other.Index <= flag.Index || flag.GetRoad(d) is not { Length: >= 4 } road) continue;
                // Directions is a stack, so walk back from the end.
                uint tile = road.EndPosition;
                foreach (var step in road.Directions)
                {
                    tile = Map.Move(tile, step.Reverse());
                    if (tile != road.StartPosition && CanBuildFlag(tile, player))
                        yield return Map.MoveUpLeft(tile);
                }
            }
        }
    }

    internal bool RulesV58 { get; set; } = true;
    internal bool CoopDepotRules { get; set; } = true;
    internal bool RulesV60 { get; set; } = true;
    internal bool RulesV61 { get; set; } = true;
    internal bool RulesV62 { get; set; } = true;
    internal bool RulesV63 { get; set; } = true;
    internal bool RulesV64 { get; set; } = true;
    internal bool RulesV65 { get; set; } = true;
    internal bool RulesV66 { get; set; } = true;
    // A player may place the yard at any flag, like every other building site.
    // The AI keeps asking for a working supply line first.
    bool FreeYards(Player p) => RulesV61 && !p.IsAI;
    // The yard's flag becomes a stone depot, for the AI as well.
    bool DepotYards(Player p) => FreeYards(p) || RulesV61 && RulesV62;
    // Reserve a slot when ordering. Losing a fortress leaves existing yards and wagons intact.
    internal bool CanAddTribock(Player player)
    {
        uint slots = player.GetCompletedBuildingCount(SiegeBuilding);
        if (!RulesV64 && StandingCastle(player) != null) ++slots;
        return Tribocks.Count(t => t.Owner == player.Index && !t.Burning) < slots;
    }
    internal readonly List<Tribock> Tribocks = [];
    internal readonly List<SiegeShot> SiegeShots = [];
    internal readonly List<StoneDepot> Depots = [];
    internal readonly List<SiegeWork> Repairs = [];
    internal readonly uint[] FirstTribockShots = new uint[MAX_PLAYER_COUNT];
    uint siegeSerial;
    internal bool HasSiege => Tribocks.Count + SiegeShots.Count + Depots.Count + Repairs.Count > 0 || HasStoneRuns;
    // Damage, detached knights and the next serial survive the last engine.
    internal bool HasSiegeHistory => siegeSerial != 0 || HasSiege ||
        SeaPlaces.Exists(p => GetBuilding(p.House) is { SiegeDamage: > 0, IsBurning: false }); // rammed by a ship

    internal void EndSiegeAt(Building building)
    {
        // The same tile and index can be reused immediately after demolition.
        foreach (var shot in SiegeShots)
            if (!shot.Machine && shot.Target == building.Position && shot.Age < shot.Duration)
                shot.Victim = 0;
        foreach (var t in Tribocks)
            if (!t.Machine && t.Target == building.Position && t.Victim == building.Index)
                t.LoseTarget();
        if (building.RepairProgress < 0) return;
        if (Repairs.Find(r => r.House == building.Index) is { } repair)
        {
            repair.Close(this, false);
            Repairs.Remove(repair);
        }
        building.RepairProgress = -1;
        building.RepairWorker = false;
    }
    // Rule 71: a wagon rolls over an empty flag as it does over a road. Goods
    // lying there stop it, also the stones of a depot.
    internal bool EmptyFlag(uint tile) => GetFlagAtPosition(tile) is not { } f ||
        f.ResourceCount == 0 && !Depots.Exists(d => d.Position == tile && d.Stones > 0);

    // People on the road wait until the wagon has gone by. Whoever already
    // stands in its way may walk on.
    internal bool WaitsForWagon(uint from, uint to, bool loaded)
    {
        if (!RulesV71) return false;
        foreach (var t in Tribocks)
            if (from != t.Position && from != t.To && (t.RollsOver(to) || loaded && Map.HasFlag(to) && t.Nears(to))) return true;
        return false;
    }

    internal bool OccupiedByTribock(uint tile, Tribock except = null)
    {
        foreach (var t in Tribocks)
            if (t != except && (tile == t.Position || tile == t.To)) return true;
        return false;
    }

    // A loaded cart is wider than a walking serf. Keep one ring clear at
    // workshops and a second at the broad curtain walls and arena.
    static bool WideFootprint(Building.Type type) => type is
        Building.Type.Castle or Building.Type.Fortress or Building.Type.TrainingArena;

    internal uint WagonWall(uint tile, uint from)
    {
        for (uint i = 1; i <= 18; ++i)
        {
            uint at = Map.PositionAddSpirally(tile, i);
            var obj = Map.GetObject(at);
            if (obj is < Map.Object.SmallBuilding or > Map.Object.Castle) continue;
            // Older saves may have parked a wagon against a wall. Let it
            // leave the inner ring, never enter it or circle within it.
            if (i > 6 && from < Map.TileCount && Map.Distance(at, from) == 1) continue;
            if (i <= 6 || obj == Map.Object.Castle ||
                obj == Map.Object.LargeBuilding && GetBuildingAtPosition(at) is { } b &&
                WideFootprint(b.BuildingType)) return at;
        }
        return Global.INVALID_MAPPOS;
    }

    bool BlocksWagon(uint site, Building.Type type)
    {
        int radius = WideFootprint(type) ? 2 : 1;
        foreach (var t in Tribocks)
            if (!t.Burning && (Map.Distance(site, t.Position) <= radius ||
                t.To < Map.TileCount && Map.Distance(site, t.To) <= radius)) return true;
        return false;
    }

    internal bool WagonGround(uint tile, Tribock except, uint from = Global.INVALID_MAPPOS, bool ignoreWagons = false) =>
        tile < Map.TileCount && !Map.BridgeDecks.ContainsKey(tile) && !Map.IsQuay(tile) &&
        Map.TypesWithin(tile, Map.Terrain.Grass0, Map.Terrain.Desert2) &&
        Map.GetObject(tile) is not (Map.Object.Stone or Map.Object.Sandstone3) &&
        // Felling frames 0–3 are still occupied. The last frame already shows a stump.
        (RulesV63 || Map.GetObject(tile) is not (Map.Object.Stub or Map.Object.FelledPine4 or Map.Object.FelledTree4)) &&
        (Map.MapSpaceFromObject[(int)Map.GetObject(tile)] == Map.Space.Open ||
            RulesV71 && Map.GetObject(tile) == Map.Object.Flag && (ignoreWagons || except?.To == tile || EmptyFlag(tile))) &&
        (ignoreWagons || !OccupiedByTribock(tile,except)) && WagonWall(tile, from) == Global.INVALID_MAPPOS;

    internal bool WagonStep(uint from,uint to, Direction d,Tribock t, bool ignoreWagons = false) =>
        !Map.BridgeEdges.ContainsKey((from,d)) && !Map.RoadSegmentInWater(from,d) &&
        Math.Abs((int)Map.GetHeight(to)-(int)Map.GetHeight(from)) <= 3 &&
        WagonGround(to, t, t == null ? Global.INVALID_MAPPOS : from, ignoreWagons);

    internal Tribock TribockTarget(uint tile,uint owner) =>
        Tribocks.Find(t=>t.Position == tile && !t.Burning && !AreAllies(t.Owner,owner) &&
            t.Phase is not (SiegePhase.Idle or SiegePhase.Moving));

    internal bool LandSupply(Player p,Flag f)
    {
        if (f == null || f.Player != p.Index) return false;
        for (int n=0;n<6;n++)
            if (f.HasPath((Direction)n) && !f.IsWaterPath((Direction)n)) return Bridge.CanSupply(this,f);
        return false;
    }
    internal bool CanDepot(Player p,uint pos) => TrebuchetUnlocked && RulesV58 && pos < Map.TileCount &&
        TakesOrders(p) && !Depots.Exists(d=>d.Position == pos) &&
        GetFlagAtPosition(pos) is { } f && (RulesV64 || !f.HasBuilding) && (FreeYards(p) ? f.Player == p.Index : LandSupply(p,f));

    internal bool CanSetStoneFlag(Player p, uint pos) => TrebuchetUnlocked && RulesV58 &&
        pos < Map.TileCount && CanBuildFlag(pos,p) && !Depots.Exists(d=>d.Position==pos);

    internal bool CanConvertSupplyFlag(Player p, uint pos) =>
        pos < Map.TileCount && Tribocks.Exists(t=>t.Owner==p.Index && t.Built && !t.Burning &&
            Map.Distance(t.Position,pos)<=6 && SafeSupplyLine(t,pos)) && CanDepot(p,pos) && LandSupply(p,GetFlagAtPosition(pos));

    internal bool CanBuildTribock(Player p, uint pos)
    {
        if (!RulesV58 || !TrebuchetUnlocked || !TakesOrders(p) || pos >= Map.TileCount ||
            !CanAddTribock(p) || !CanBuildAtSite(pos,p) ||
            !CanBuildSmall(pos) || !WagonGround(pos,null)) return false;
        uint foot=Map.MoveDownRight(pos);
        bool exit = false;
        foreach (var d in DirectionCycleCW.CreateDefault())
            if (d != Direction.DownRight && WagonStep(pos, Map.Move(pos, d), d, null))
            {
                exit = true;
                break;
            }
        if (!exit) return false;
        if (GetFlagAtPosition(foot) is { } f) return FreeYards(p) ? f.Player == p.Index : LandSupply(p,f);
        if (!CanBuildFlag(foot,p)) return false;
        if (FreeYards(p)) return true;
        if (Map.Paths(foot)==0) return false;
        // Trace the existing road before splitting it. A rejected order leaves no flag.
        for (int d=0;d<6;d++)
        {
            var dir=(Direction)d;
            if (!Map.HasPath(foot,dir) || Map.RoadSegmentInWater(foot,dir)) continue;
            uint at=foot;
            for (int k=0;k<256;k++)
            {
                at=Map.Move(at,dir);
                if (GetFlagAtPosition(at) is { } end) return LandSupply(p,end);
                int j=0;
                while(j<6 && ((Direction)j==dir.Reverse() || !Map.HasPath(at,(Direction)j))) j++;
                if(j==6) break;
                dir=(Direction)j;
            }
        }
        return false;
    }

    internal bool SiegeOrder(Player p,uint action,uint id,uint value,uint[] escorts=null)
    {
        // A harbour that was rammed can be repaired even where nobody builds Tribocks.
        if (!RulesV58 || !TrebuchetUnlocked && !(SeafaringUnlocked && action is 10 or 13) || !TakesOrders(p)) return false;
        if (action == 0)
        {
            if (!CanBuildTribock(p,id)) return false;
            uint foot=Map.MoveDownRight(id);
            if (!Map.HasFlag(foot) && !BuildFlag(foot,p)) return false;
            Tribocks.Add(new Tribock(this,++siegeSerial,p.Index,id)
                {Works = new SiegeWork(p.Index,foot,Tribock.YardBoards,0,Tribock.YardSteel), AutoWatch = RulesV73 && !p.IsAI});
            // The flag at the yard becomes its stone depot. Stones follow as soon as the building material is on its way.
            if (DepotYards(p) && CanDepot(p,foot))
                Depots.Add(new StoneDepot {Owner=p.Index,Position=foot,Flag=GetFlagAtPosition(foot).Index});
            return true;
        }
        if (action is 10 or 13)
        {
            if (value >= Map.TileCount || GetBuildingAtPosition(value) is not { IsBurning:false, SiegeDamage:>0 } b ||
                b.Index != id || b.Player != p.Index) return false;
            if(action==13)
            {
                if(Repairs.Find(r=>r.House==id) is not { } repair) return false;
                repair.Close(this,true);
                Repairs.Remove(repair);
                b.RepairProgress=-1; b.RepairWorker=false;
                return true;
            }
            if (b.RepairProgress>=0) return false;
            Repairs.Add(new SiegeWork(p.Index,Map.MoveDownRight(value),b.RepairBoards,b.RepairStones,0){House=id});
            b.RepairProgress=0;
            return true;
        }
        if (action==11)
        {
            // The build menu creates the flag and its depot atomically.
            // It can be connected later. A road shortcut reuses a supplied flag.
            if (value == 1)
            {
                if (!CanSetStoneFlag(p,id) || !BuildFlag(id,p)) return false;
            }
            else if (value != 0 || !CanDepot(p,id)) return false;
            Depots.Add(new StoneDepot {Owner=p.Index,Position=id,Flag=GetFlagAtPosition(id).Index});
            return true;
        }
        if (action==12)
        {
            var depot=Depots.Find(d=>d.Position==id && d.Owner==p.Index);
            if(depot==null) return false;
            depot.Enabled=false;
            return true;
        }
        var t=Tribocks.Find(t=>t.Index==id);
        if (t==null || t.Burning) return false;
        if (action==9) return value is >0 and <= 100 && t.Attackable(p.Index) && t.Attack(p.Index,(int)value,escorts);
        if (t.Owner!=p.Index) return false;
        switch (action)
        {
            // At least one knight leads the donkeys.
            case 1: return (t.Guards>0 && (t.GuardTarget>0 || !RulesV62) || !RulesV61) && t.StartRoute(value);
            case 2: return t.Deploy();
            case 17: return t.QueueTree(value);
            case 18: return value == 0 && t.StopCutting();
            case 3: return t.Aim(value);
            case 19: return t.AimAt(Ships.Find(ship => ship.Index == value));
            case 4: return t.Stop();
            case 5 when value<=6 && (value>0 || t.Phase!=SiegePhase.Moving || !RulesV61) && (value>=2 || !t.WaitingToFire && t.Phase is not (SiegePhase.Deploying or SiegePhase.Winding or SiegePhase.Releasing)):
                t.GuardTarget=(int)value; t.AutoWatch=false; return true;
            case 20 when RulesV73 && value<=1:
                t.SetAutoWatch(value==1); return true;
            case 6 when t.Phase is SiegePhase.Idle or SiegePhase.Ready:
                if (t.Stones>=Tribock.Capacity || FindLoadingFlag(t) is not { } bank) return false;
                if (bank.Position != t.LoadFlag) t.CancelLoading();
                // Everybody loads at a depot. The AI sets one up where its wagon stops.
                if (RulesV61 && RulesV62 && CanDepot(p,bank.Position))
                    Depots.Add(new StoneDepot {Owner=p.Index,Position=bank.Position,Flag=bank.Index});
                t.LoadFlag=bank.Position;return true;
            case 7 when t.Phase==SiegePhase.Ready && !t.WaitingToFire && !t.CuttingTrees && !t.Fighting:
                t.Phase=SiegePhase.Packing;t.Elapsed=0;return true;
            // Value 1 comes from the site dialog and never touches a finished engine.
            case 8 when !t.Fighting && t.Phase is SiegePhase.Building or SiegePhase.Idle && (value==0 || !RulesV61 || !t.Built):
                if (DepotYards(p) && RulesV61 && RulesV62 && t.Works is { } begun)
                    CloseYardDepot(t, begun);
                else if (DepotYards(p) && t.Works is { } yard)
                    Depots.RemoveAll(d=>d.Position==yard.FlagPosition && d.Owner==p.Index && d.Stones==0);
                t.Works?.Close(this,true);
                t.CancelLoading();
                if(t.Built) t.ReleaseWatch();
                if(FindLoadingFlag(t, ownOnly: true) is { } origin)
                    for(int i=0;i<t.Stones;i++) ReturnGoods(t.Owner,Map.MoveUpLeft(origin.Position),Good.Stone);
                Tribocks.Remove(t);return true;
            case 14 when RulesV61 && value<=1 && t.Works is { } site:
                site.Priority=value==1;
                if (GetFlagAtPosition(site.FlagPosition) is { } gate)
                    foreach (var flag in Flags)
                        if (flag.Player==t.Owner) flag.RefreshConstructionPickup(gate.Index);
                return true;
            default:return false;
        }
    }

    internal void Launch(Tribock t)
    {
        FirstTribockShots[t.Owner]=Math.Max(1u,FirstTribockShots[t.Owner]==0 ? GameTime : FirstTribockShots[t.Owner]);
        SiegeShots.Add(new SiegeShot {Index=++siegeSerial,Engine=t.Index,Owner=t.Owner,Origin=t.Position, Target=t.Target,
            Victim=t.Victim,Enemy=t.Enemy,Machine=t.Machine,Duration=50+Map.Distance(t.Position,t.Target)*12,
            Kind=t.Prey != 0 ? Building.Type.None : GetBuildingAtPosition(t.Target)?.BuildingType ?? Building.Type.None});
        if (t.PreyShip is { } ship) AimAhead(SiegeShots[^1], ship);
    }

    void Impact(SiegeShot s)
    {
        if(s.Prey != 0) { ImpactAtSea(s); return; }
        if(AreAllies(s.Owner,s.Enemy))return;
        if(s.Machine)
        {
            var other=TribockTarget(s.Target,s.Owner);
            if(other?.Index==s.Victim && other.Owner==s.Enemy){other.Ignite(s.Owner);s.Hit=true;}
            return;
        }
        var b=GetBuildingAtPosition(s.Target);
        if(b==null || b.Index!=s.Victim || b.Player!=s.Enemy || b.IsBurning || b.BuildingType!=s.Kind)return;
        s.Hit=true;
        // Keep combat reactions at the impact site without sending a second alarm.
        GetPlayer(b.Player).WarnOfAttack(b.Position, s.Owner, Notification.Type.None);
        int before = b.SiegeDamage;
        if (RulesV61) StrikeRepair(b);
        if(b.Strike(s.Engine)) DemolishBuilding(b.Position);
        else
        {
            // New breaches undo some masonry. A lone engine hitting the keep
            // at its cap cannot stall a repair by hitting the same hole again.
            if (b.SiegeDamage > before && b.RepairProgress > 0 &&
                b.BuildingType is Building.Type.Castle or Building.Type.Fortress &&
                Repairs.Find(r => r.House == b.Index) is { } repair)
                b.RepairProgress = repair.Work = Math.Max(0, repair.Work -
                    (b.BuildingType == Building.Type.Castle ? 18 : 50));
            if(GetPlayer(b.Player).IsAI && !WaitsWithRepairs(b)) SiegeOrder(GetPlayer(b.Player),10,b.Index,b.Position);
        }
        RecordTribockHit(s.Owner);
    }

    // Builders killed at work, for drawing only. Neither saved nor part of the checksum.
    internal readonly List<(uint House, uint Owner, bool Female, uint Tick)> FallenBuilders = new();

    // A hit on a building under repair kills the builder at work, and the
    // material brought so far is lost. The repair has to be ordered again.
    // A site keeps its own builder: he holds the material of the building itself.
    void StrikeRepair(Building b)
    {
        if (Repairs.Find(r => r.House == b.Index) is not { Working: true } repair) return;
        if (repair.Worker != 0 && GetSerf(repair.Worker) is { } builder)
        {
            FallenBuilders.RemoveAll(f => f.House == b.Index);
            FallenBuilders.Add((b.Index, b.Player, builder.IsFemale, SimulationTicks));
            repair.Worker = 0;
            builder.SerfType = Serf.Type.Dead;
            DeleteSerf(builder);
        }
        repair.Close(this, false);
        Repairs.Remove(repair);
        b.RepairProgress = -1;
        b.RepairWorker = false;
    }

    // A good commander does not carry boards and stones into the next hit.
    internal bool WaitsWithRepairs(Building b) => RulesV70 && GetPlayer(b.Player) is { IsAI: true } p &&
        (p.AISkill >= 30 || p.AI?.SiegePlanner == true) && (Tribocks.Exists(t => t.Built && !t.Burning &&
            t.Guards > 0 && (t.Stones > 0 || t.LoadFlag < Map.TileCount || t.Phase == SiegePhase.Moving) && !AreAllies(t.Owner, b.Player) && (t.CanFireAt(b.Position) ||
                t.Destination < Map.TileCount && t.CanFireFrom(t.Destination, b.Position))) ||
            SiegeShots.Exists(s => s.Target == b.Position && s.Age < s.Duration));

    // Once the wagons are gone the damage is repaired. Material already
    // ordered when a wagon arrives goes back to the stores.
    internal void PlanRepairs()
    {
        foreach (var b in Buildings.ToArray())
        {
            if (b.SiegeDamage == 0 || b.IsBurning || GetPlayer(b.Player) is not { IsAI: true } p) continue;
            bool wait = WaitsWithRepairs(b);
            if (b.RepairProgress < 0 && !wait) SiegeOrder(p, 10, b.Index, b.Position);
            else if (wait && Repairs.Find(r => r.House == b.Index) is { Working: false, Work: 0 })
                SiegeOrder(p, 13, b.Index, b.Position);
        }
    }

    void UpdateSiege(bool second)
    {
        if (second && FadingLogs.Count != 0) FadingLogs.RemoveAll(log => log.Opacity <= 0);
        if(second && GameTime%30==0 && TrebuchetUnlocked) SiegeStrategy();
        if(RulesV70 && second && GameTime%30==0 && TrebuchetUnlocked) PlanRepairs();
        if(!HasSiege)return;
        if(HasStoneRuns) UpdateStoneRuns(tickDifference);
        for(int i=0;i<SiegeShots.Count;)
        {
            var shot=SiegeShots[i];
            int past=shot.Age;
            shot.Age+=tickDifference;
            if(past<shot.Duration && shot.Age>=shot.Duration) Impact(shot);
            if(shot.Age>shot.Duration+150)SiegeShots.RemoveAt(i);else i++;
        }
        for(int i=Tribocks.Count-1;i>=0;--i)
        {
            var t=Tribocks[i];
            if(second && !t.Burning && (IsRealmEliminated(GetPlayer(t.Owner)) ||
                !t.Built && Map.GetOwner(t.Position)!=t.Owner)) t.Ignite(t.Owner);
            t.Update(tickDifference,second);
        }
        if(!second)return;
        for(int i=Repairs.Count-1;i>=0;--i)
        {
            var repair=Repairs[i];
            var b=GetBuildingAtPosition(Map.MoveUpLeft(repair.FlagPosition));
            bool valid=b is {IsBurning:false} && b.Index==repair.House && b.Player==repair.Owner;
            if(valid)
            {
                bool complete=repair.Update(this);
                b.RepairProgress=repair.Work;b.RepairWorker=repair.Working;
                if(!complete)continue;
                b.FinishSiegeRepair();
            }
            if(b?.Index==repair.House){b.RepairProgress=-1;b.RepairWorker=false;}
            repair.Close(this,false);Repairs.RemoveAt(i);
        }
        UpdateDepots();
    }
}

public partial class Game
{
    // Sparse planning. No probes, pathfinding or asset requests in pre-siege campaigns.
    void SiegeStrategy()
    {
        if(IsTribockLesson || GameTime<1080 || WinningPlayer>=0)return;
        // Until 2.4.3 the first yard was laid out after 30 minutes, by a fan after 18.
        foreach(var p in Players)
        {
            if(!p.IsAI || p.AI?.CanAttack!=true || !p.HasCastle || !TakesOrders(p))continue;
            bool fan = p.AI.SiegePlanner;
            if (GameTime < FirstYard(p, fan)) continue;
            bool peace = GameTypeValue == (int)GameType.Mission &&
                p.AI.GameTime < AIStates.AIStateIdle.AttackGateMinute(p.AI) * Global.TICKS_PER_MIN;
            if (peace && !fan) continue;
            var group = Tribocks.Where(a => a.Owner == p.Index && !a.Burning).ToArray();
            bool advanced = p.AISkill >= 30 || fan;
            GiveUpUselessEngines(p, group);
            if (RulesV60) group = Array.FindAll(group, Tribocks.Contains);
            if (fan && group.Length > 0) PlanStoneDepot(p, group);
            if (advanced && group.Length != 0)
            {
                int spare = GetFreeKnightCount(p);
                foreach (var t in group)
                    if (t.Built && spare >= 8 && t.GuardTarget < 5 && !(t.AutoWatch && SeaStrategy.OnWatch(t)))
                    {
                        int wanted = p.AISkill >= 36 && spare >= 12 ? 6 : 5;
                        spare -= wanted - t.GuardTarget;
                        SiegeOrder(p, 5, t.Index, (uint)wanted);
                    }
            }
            if (!peace)
            {
                if (fan) DirectBattery(p, group);
                else if (!advanced || !CoordinateSiege(p, group))
                    foreach (var wagon in group) DirectTribock(p, wagon, group);
            }
            if (GameTime % 120 != 0 || group.Length >= (fan ? 1 + p.AI.SiegeStocks : 2) ||
                !CanAddTribock(p) || p.EmergencyProgramActive) continue;
            if (fan && (!FanEconomyReady(p) || p.CastleUnderSiege ||
                GetFreeKnightCount(p) < 5 + group.Count(t => !t.Built) * 3 ||
                group.Length > 1 && (group.Count(t => !t.Built) >= 2 ||
                    GetResourceAmountInInventories(p, Good.Plank) < 18 ||
                    GetResourceAmountInInventories(p, Good.Stone) < 15))) continue;
            // Experienced commanders can prepare both engines concurrently,
            // but only if supplies cover the two crews as well as the castle.
            bool parallel = advanced && group.Length == 1 && GetFreeKnightCount(p) >= 12 &&
                GetResourceAmountInInventories(p,Good.Steel)>=6 && GetResourceAmountInInventories(p,Good.Plank)>=18 &&
                GetResourceAmountInInventories(p,Good.Stone)>=15;
            if (group.Length == 1 && !parallel && (group[0].Guards < 2 || GetFreeKnightCount(p) < 4) ||
                GetResourceAmountInInventories(p,Good.Steel)<4 || GetResourceAmountInInventories(p,Good.Plank)<12 ||
                GetResourceAmountInInventories(p,Good.Stone)<9) continue;
            var fronts=Buildings.Where(b=>b.IsDone && !b.IsBurning && b.IsMilitary() && !AreAllies(p.Index,b.Player)).ToArray();
            if(fronts.Length==0)continue;
            // Eight building materials and the first load travel on the
            // road. Prefer a short supply line over a long march by porters.
            var stores = GetPlayerInventories(p).Select(inv => GetFlag(inv.Flag))
                .Where(f => f != null).ToArray();
            if (stores.Length == 0) continue;
            var yards = SiegeYards(p).Where(at => CanBuildTribock(p, at))
                .OrderBy(at => 2 * stores.Min(f => Map.Distance(Map.MoveDownRight(at), f.Position)) +
                    fronts.Min(b => Map.Distance(at, b.Position)))
                .ThenBy(at => at);
            var pos = advanced || RulesV60 ? ChooseSiegeYard(p, yards.Take(8).ToArray(), stores, fronts)
                : yards.FirstOrDefault(Global.INVALID_MAPPOS);
            if (pos < Map.TileCount && SiegeOrder(p, 0, pos, 0) && advanced && GetFreeKnightCount(p) >= 5)
                Tribocks[^1].GuardTarget = 3;
        }
    }

    uint FirstYard(Player p, bool fan) =>
        !RulesV62 ? fan ? 1080u : 1800u : p.AI.EarlySiegeMission ? 1080u : fan ? 1800u : p.AISkill >= 30 ? 2700u : 3300u;

    void DirectTribock(Player p, Tribock t, Tribock[] group)
    {
        if(t.Guards<2 || t.Phase is not (SiegePhase.Ready or SiegePhase.Idle) ||
            t.Fighting && t.Phase!=SiegePhase.Ready)return;
        if(t.Stones==0)
        {
            if(t.LoadFlag<Map.TileCount || SiegeOrder(p,6,t.Index,0))return;
            if (p.AISkill >= 30 || p.AI.SiegePlanner)
            {
                if (GameTime % 90 == 0) ReturnForStones(p, t, group);
                return;
            }
            foreach(var f in GetPlayerFlags(p).OrderBy(f=>Map.Distance(f.Position,t.Position))
                .Where(f=>LandSupply(p,f)).Take(8))
            {
                for(int i=0;i<6 && t.Destination==Global.INVALID_MAPPOS;i++)
                {
                    uint spot=Map.Move(f.Position,(Direction)i);
                    if(!Map.HasOwner(spot) || Map.GetOwner(spot)==p.Index) t.StartRoute(spot);
                }
                if(t.Destination!=Global.INVALID_MAPPOS)break;
            }
            return;
        }
        bool AlreadyTargeted(uint pos) => group.Any(other => other != t && other.Target == pos) ||
            SiegeShots.Any(s => s.Owner == p.Index && s.Target == pos && s.Age < s.Duration);
        // A loaded stone is already usable while the rest are coming.
        // A threat across disconnected shores also deserves a response.
        var battery=Tribocks.Where(other=>!AreAllies(p.Index,other.Owner) &&
                TribockTarget(other.Position,p.Index)==other && t.CanFireAt(other.Position) && !AlreadyTargeted(other.Position))
            .OrderByDescending(other=>other.Target!=Global.INVALID_MAPPOS && other.Enemy==p.Index)
            .ThenByDescending(other => other.Built)
            .FirstOrDefault();
        if(battery!=null && t.Aim(battery.Position))return;
        if (p.AISkill >= 30 && t.Stones < 3 && t.LoadFlag >= Map.TileCount && SiegeOrder(p, 6, t.Index, 0)) return;
        bool PartnerInRange(Building castle) => group.Any(other => other != t && other.Guards >= 2 &&
            other.Stones > 0 && other.CanFireAt(castle.Position));
        bool JointTarget(Building b) => b.BuildingType == Building.Type.Castle &&
            (PartnerInRange(b) || b.FirstSiegeEngine != 0 && b.FirstSiegeEngine != t.Index);
        var targets=Buildings.Where(b=>!b.IsBurning && !AreAllies(p.Index,b.Player))
            .OrderByDescending(JointTarget).ThenByDescending(b=>b.SiegeDamage>0)
            .ThenByDescending(b=>b.IsMilitary())
            .ThenByDescending(b => p.AISkill >= 30 && b.BuildingType is Building.Type.Stock
                or Building.Type.WeaponSmith or Building.Type.SteelSmelter)
            .ThenByDescending(b=>b.IsDone)
            .ThenBy(b=>Map.Distance(t.Position,b.Position)).ToList();
        var target=targets.FirstOrDefault(b=>t.CanFireAt(b.Position) &&
            (b.BuildingType == Building.Type.Castle ? JointTarget(b) || b.SecondSiegeEngine != 0
                : b.IsMilitary() || !AlreadyTargeted(b.Position)));
        if(target!=null){t.Aim(target.Position);return;}
        if(GameTime%90!=0 || t.Stones<3 && t.LoadFlag<Map.TileCount &&
            GetResourceAmountInInventories(p,Good.Stone)>0)return;
        var nearest=targets.FirstOrDefault(JointTarget) ??
            targets.Where(b=>b.IsMilitary() && (p.AISkill < 30 || b.BuildingType != Building.Type.Castle))
                .MinBy(b=>Map.Distance(t.Position,b.Position));
        if(nearest==null || t.CanFireAt(nearest.Position))return;
        if (p.AISkill >= 30)
        {
            uint reserved = group.FirstOrDefault(other => other != t)?.Destination ?? Global.INVALID_MAPPOS;
            uint at = FiringPosition(t, nearest, reserved);
            if (at < Map.TileCount) t.StartRoute(at);
            return;
        }
        int dx=Map.DistanceX(nearest.Position,t.Position),dy=Map.DistanceY(nearest.Position,t.Position);
        int distance=Math.Max(1,Map.Distance(nearest.Position,t.Position));
        uint goal=Map.PositionAdd(nearest.Position,dx*9/distance,dy*9/distance);
        int tries=0;
        for(uint i=0;i<61 && tries<3;i++)
        {
            uint at=Map.PositionAddSpirally(goal,i);
            if(!t.CanStand(at) || Map.Distance(at,nearest.Position) is <5 or >12 || !t.CanFireFrom(at, nearest.Position) ||
                group.Any(other => other != t && other.Destination == at))continue;
            tries++;
            if(t.StartRoute(at))break;
        }
    }
}
