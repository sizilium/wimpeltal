using System;
using System.IO;
using System.Linq;

namespace Wimpeltal;

public partial class Game
{
    internal byte[] SiegeData(bool includeMotion = true)
    {
        using var stream=new MemoryStream();
        using var w=new BinaryWriter(stream);
        w.Write(siegeSerial);
        foreach(var time in FirstTribockShots)w.Write(time);
        void Work(SiegeWork a)
        {
            w.Write(a.Owner);w.Write(a.FlagPosition);w.Write(a.Boards);w.Write(a.Stones);w.Write(a.Steel);
            w.Write(a.House);w.Write(a.Worker);w.Write(a.Work);
            // 1 working, 2 promoted. Without a promotion the byte stays a plain bool.
            w.Write((byte)((a.Working?1:0)|(a.Priority?2:0)));
        }
        bool waitingLoads = Tribocks.Any(t => t.WaitingLoad != null);
        w.Write(waitingLoads ? ~Tribocks.Count : Tribocks.Count);
        foreach(var t in Tribocks)
        {
            w.Write(t.Index);w.Write(t.Owner);w.Write(t.Position);w.Write(t.To);w.Write(t.Target);w.Write(t.FinishedAt);
            w.Write(t.Direction);w.Write(t.Stones);w.Write(t.GuardTarget|(t.AutoWatch?8:0));w.Write((byte)t.Phase);
            w.Write(t.Destination);w.Write(t.LoadFlag);w.Write(t.Victim);w.Write(t.Enemy);w.Write((byte)(t.Prey!=0?2:t.Machine?1:0));if(t.Prey!=0)w.Write(t.Prey);
            w.Write(t.StopRequested);w.Write(t.Elapsed);w.Write(t.TravelTicks);
            if(t.AutoWatch) t.WriteAutoWatch(w);
            int steps=t.Route.Count-t.RouteStep;
            w.Write(t.TreeQueue.Count==0 ? steps : ~steps);
            if(t.TreeQueue.Count!=0)
            {
                w.Write(t.TreeQueue.Count);
                foreach(var tree in t.TreeQueue) w.Write(tree);
            }
            for(int i=t.RouteStep;i<t.Route.Count;i++)w.Write(t.Route[i]);
            if(!t.Built)Work(t.Works);
            t.WriteWatch(w);
            if (waitingLoads)
            {
                w.Write(t.WaitingLoad?.Flag ?? 0);
                if (t.WaitingLoad != null) w.Write(t.WaitingLoad.Stones);
            }
        }
        WriteSiegeReturns(w);
        WriteStoneRuns(w);
        // Negative counts distinguish the extended records from the original
        // format 11. Keep the optional motion tail independent of the rules.
        w.Write(~SiegeShots.Count);
        foreach(var s in SiegeShots)
        {
            w.Write(s.Index);w.Write(s.Owner);w.Write(s.Origin);w.Write(s.Target);w.Write(s.Victim);
            w.Write(s.Enemy);w.Write(s.Age);w.Write(s.Duration);w.Write(s.Hit);
            w.Write((byte)(s.Prey!=0?2:s.Machine?1:0));
            if(s.Prey!=0){w.Write(s.Prey);w.Write(s.AimX);w.Write(s.AimY);}
            w.Write((byte)s.Kind);
            w.Write(s.Engine);
        }
        w.Write(Depots.Count);
        foreach(var d in Depots){w.Write(d.Owner);w.Write(d.Position);w.Write(d.Flag);w.Write(d.Stones);w.Write(d.Enabled);}
        foreach(var b in Buildings)
            if (b.SiegeDamage > 0 && !b.IsBurning)
            {
                w.Write(b.Index);w.Write(b.SiegeDamage);w.Write(b.SiegeLimit);
                if (b.BuildingType == Building.Type.Castle)
                {
                    w.Write(b.FirstSiegeEngine);
                    w.Write(b.SecondSiegeEngine);
                }
            }
        w.Write(0u);
        w.Write(Repairs.Count);
        foreach(var r in Repairs)Work(r);
        // Optional drawing data. Old saves end at Repairs. Never include
        // wheel phases or interpolation state in the online checksum.
        if (includeMotion && Tribocks.Any(t => t.Phase == SiegePhase.Moving))
            foreach (var t in Tribocks)
                if (t.Phase == SiegePhase.Moving)
                {
                    // Codes 6..11 carry the brake timestamp. Legacy turns
                    // use -3..2 even if a stop was already requested.
                    w.Write((sbyte)(t.TurnSteps+(t.StopRequested?9:0)));
                    w.Write(t.WheelSteps);
                    w.Write(t.WheelTurns);
                    if(t.StopRequested) w.Write((short)t.BrakeStart);
                }
        if(includeMotion)
        {
            // Ruins cannot be targeted or repaired. Only their appearance
            // survives, separately from the active damage and online hash.
            var burning=Buildings.Where(b=>b.IsBurning && b.SiegeDamage>0).ToArray();
            if(burning.Length>0 || Tribocks.Any(t=>t.LastAim!=Global.INVALID_MAPPOS))
                foreach(var t in Tribocks) w.Write(t.LastAim);
            if(burning.Length>0)
            {
                w.Write(burning.Length);
                foreach(var b in burning){w.Write(b.Index);w.Write((byte)b.SiegeDamage);}
            }
        }
        return stream.ToArray();
    }

    internal void RestoreSiege(byte[] bytes)
    {
        using var r=new BinaryReader(new MemoryStream(bytes,false));
        static void Check(bool ok){if(!ok)throw new InvalidDataException("Invalid siege state");}
        int Number(int limit){int n=r.ReadInt32();Check(n>=0 && n<=limit);return n;}
        uint PlayerId(){uint p=r.ReadUInt32();Check(p<MAX_PLAYER_COUNT && GetPlayer(p)!=null);return p;}
        uint Tile(bool optional=false){uint pos=r.ReadUInt32();Check(pos<Map.TileCount || optional && pos==Global.INVALID_MAPPOS);return pos;}
        SiegeWork Work()
        {
            var work=new SiegeWork(PlayerId(),Tile(),Number(128),Number(128),Number(2))
                {House=r.ReadUInt32(),Worker=r.ReadUInt32(),Work=Number(100)};
            int flags=r.ReadByte();
            Check(flags<=3);
            work.Working=(flags&1)!=0;
            work.Priority=(flags&2)!=0;
            return work;
        }
        // 0 a building, 1 a machine, 2 a ship with its number.
        uint prey=0;
        int aimX=0,aimY=0;
        bool Kind(bool shot)
        {
            int kind=r.ReadByte();
            Check(kind<=(RulesV73?2:1));
            prey=kind==2?r.ReadUInt32():0;
            Check(kind!=2 || prey!=0);
            aimX=shot && kind==2?r.ReadInt32():0;
            aimY=shot && kind==2?r.ReadInt32():0;
            return kind==1;
        }
        siegeSerial=r.ReadUInt32();
        Tribocks.Clear(); SiegeShots.Clear(); Depots.Clear(); Repairs.Clear();
        for(int i=0;i<FirstTribockShots.Length;i++)FirstTribockShots[i]=r.ReadUInt32();
        int max=(int)Map.TileCount;
        int wagonCount = r.ReadInt32();
        bool waitingLoads = wagonCount < 0;
        if (waitingLoads) wagonCount = ~wagonCount;
        // A lost stock or an older save can leave more wagons than new orders allow.
        Check(wagonCount <= max);
        var wagonIds = new System.Collections.Generic.HashSet<uint>();
        for(int n=wagonCount;n>0;n--)
        {
            var t=new Tribock(this,r.ReadUInt32(),PlayerId(),Tile()){
                To=Tile(true),Target=Tile(true),FinishedAt=r.ReadUInt32(),Direction=Number(5),Stones=Number(Tribock.Capacity),
                GuardTarget=Number(RulesV73?14:6),Phase=(SiegePhase)r.ReadByte(),Destination=Tile(true),LoadFlag=Tile(true),
                Victim=r.ReadUInt32(),Enemy=r.ReadUInt32(),Machine=Kind(false),Prey=prey,StopRequested=r.ReadBoolean(),
                Elapsed=Number(Tribock.MaxTravelTicks), TravelTicks=Number(Tribock.MaxTravelTicks)};
            if(t.GuardTarget>=8) t.ReadAutoWatch(r);
            Check(t.GuardTarget<=6);
            Check(Enum.IsDefined(t.Phase) && t.Index > 0 && wagonIds.Add(t.Index));
            Check(t.Phase!=SiegePhase.Moving || t.To<Map.TileCount &&
                Map.Move(t.Position,(Direction)t.Direction)==t.To && t.TravelTicks>0);
            int steps=r.ReadInt32();
            if (steps<0)
            {
                steps=~steps;
                Check(t.Phase is SiegePhase.Idle or SiegePhase.Ready or SiegePhase.Winding or SiegePhase.Releasing);
                for(int k=Number(Tribock.TreeQueueLimit);k>0;k--) t.TreeQueue.Add(Tile());
            }
            Check(steps<=max);
            for(int k=steps;k>0;k--)t.Route.Add(Tile());
            if(!t.Built)t.Works=Work();
            Tribocks.Add(t);
            t.ReadWatch(r);
            if (waitingLoads && r.ReadUInt32() is > 0 and var flag)
            {
                Check(t.LoadFlag < Map.TileCount && t.Built && !t.Burning &&
                    Map.Distance(t.Position, t.LoadFlag) == 1);
                t.WaitingLoad = new StoneDepot
                {
                    Owner = t.Owner, Position = t.LoadFlag, Flag = flag,
                    Stones = Number(Tribock.Capacity - t.Stones)
                };
            }
        }
        ReadSiegeReturns(r);
        ReadStoneRuns(r);
        int shotCount = r.ReadInt32();
        bool hasLaunchers = shotCount < 0;
        if (hasLaunchers) shotCount = ~shotCount;
        Check(shotCount <= max);
        for(int n=shotCount;n>0;n--)
        {
            var shot=new SiegeShot {Index=r.ReadUInt32(),Owner=PlayerId(),Origin=Tile(),Target=Tile(),
                Victim=r.ReadUInt32(),Enemy=PlayerId(),Age=Number(500),Duration=Number(300),
                Hit=r.ReadBoolean(),Machine=Kind(true),Prey=prey,AimX=aimX,AimY=aimY,Kind=(Building.Type)r.ReadByte()};
            Check(shot.Duration>0 && Enum.IsDefined(shot.Kind));
            if (hasLaunchers) shot.Engine = r.ReadUInt32();
            SiegeShots.Add(shot);
        }
        for(int n=Number(max);n>0;n--)Depots.Add(new StoneDepot {Owner=PlayerId(),Position=Tile(),
            Flag=r.ReadUInt32(),Stones=Number(Tribock.Capacity),Enabled=r.ReadBoolean()});
        for(uint id=r.ReadUInt32();id!=0;id=r.ReadUInt32())
        {
            var b=GetBuilding(id);
            Check(b!=null && b.SiegeDamage==0);
            bool castle = b.BuildingType == Building.Type.Castle;
            bool fortress = b.BuildingType == Building.Type.Fortress;
            int maxLimit = !hasLaunchers ? 3 : castle ? 8 : fortress ? 5 : 3;
            b.SiegeDamage=Number(maxLimit - 1);
            b.SiegeLimit=Number(maxLimit);
            if (castle)
            {
                if (hasLaunchers)
                {
                    b.FirstSiegeEngine = r.ReadUInt32();
                    b.SecondSiegeEngine = r.ReadUInt32();
                    Check(b.SecondSiegeEngine == 0 ||
                        b.FirstSiegeEngine != 0 && b.FirstSiegeEngine != b.SecondSiegeEngine);
                }
                // Old hits keep their damage and their original random bit.
                // No launcher identity can be inferred from the owner's seat.
                else b.SiegeLimit += 3;
                Check(b.SiegeLimit is >=5 and <=8);
            }
            else if (fortress)
            {
                if (!hasLaunchers) b.SiegeLimit++;
                Check(b.SiegeLimit is >=3 and <=5);
            }
            Check(b.SiegeDamage>0 && b.SiegeDamage<b.SiegeLimit);
        }
        for(int n=Number(max);n>0;n--)
        {
            var repair=Work();
            if(GetBuilding(repair.House) is not {SiegeDamage:>0} b || b.IsBurning || b.Player!=repair.Owner)continue;
            b.RepairProgress=repair.Work;b.RepairWorker=repair.Working;
            Repairs.Add(repair);
        }
        if (r.BaseStream.Position < bytes.Length)
            foreach (var t in Tribocks)
                if (t.Phase == SiegePhase.Moving)
                {
                    t.TurnSteps = r.ReadSByte();
                    t.WheelSteps = Number(int.MaxValue);
                    t.WheelTurns = r.ReadInt32();
                    if(t.TurnSteps>=6)
                    {
                        Check(t.StopRequested);
                        t.TurnSteps-=9;
                        t.BrakeStart=r.ReadInt16();
                        Check(t.BrakeStart>=-1 && t.BrakeStart<=t.Elapsed);
                    }
                    Check(t.TurnSteps is >= -3 and <= 2 && Math.Abs((long)t.WheelTurns) <= 3L*t.WheelSteps);
                }
        if(r.BaseStream.Position < bytes.Length)
            foreach(var t in Tribocks) t.LastAim=Tile(true);
        if(r.BaseStream.Position < bytes.Length)
            for(int n=Number(max);n>0;n--)
            {
                var b=GetBuilding(r.ReadUInt32());
                int damage=r.ReadByte();
                Check(b is { IsBurning:true, SiegeDamage:0 } && damage >= 1 && damage <= (b.BuildingType == Building.Type.Castle ? 8 : b.BuildingType == Building.Type.Fortress ? 5 : 3));
                b.SiegeDamage=damage;
            }
        Check(r.BaseStream.Position==bytes.Length);
    }
}
