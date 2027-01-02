using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.JavaScript;
using Wimpeltal.Render;

namespace Wimpeltal.Web;

internal static partial class BrowserInterop
{
    [JSImport("prepareFracture", Module)]
    internal static partial void PrepareFracture(int slot, int kind, int landmark, int stage, int x, int y, int radius);

    [JSImport("drawSiegeArt", Module)]
    internal static partial void DrawSiegeArt(float zoom, int quality, int width, int height, float gain,
        bool fast, int tick, int elapsed, [JSMarshalAs<JSType.MemoryView>] Span<byte> poses);
}

internal sealed partial class BrowserView
{
    // Each entry has 32 floats. Visible facades contribute during the regular
    // building pass. No map scan, even when the last engine has already burned.
    readonly List<float> siegePoses = new();
    uint lastSiegeTick;
    readonly HashSet<int> visibleFractures = new();
    const int SiegeRecord = 32, CrewFeet = 24;
    const uint FallenBuilderTicks = 1500, BuilderFall = 24;
    void FillSiegeRecord()
    {
        while (siegePoses.Count % SiegeRecord != 0) siegePoses.Add(0);
    }

    // Offsets from the ground anchor. Leave occupied balconies and doors free.
    static readonly (int X,int Y,int R)[] wallCuts =
    [
        (0,0,0), (-6,-16,5), (5,-13,5), (8,-17,6), (-9,-15,5),
        (6,-13,5), (-7,-17,6), (7,-18,6), (5,-19,6), (-7,-17,5),
        (12,-29,9), (5,-13,5), (12,-24,8), (8,-22,7), (2,-31,6),
        (9,-29,7), (10,-18,6), (-13,-17,6), (-8,-26,7), (7,-16,6),
        (4,-23,7), (0,-29,6), (-22,-31,7), (9,-23,7), (-17,-31,6),
        (8,-20,6), (31,-16,6), (14,-26,8), (14,-20,7), (10,-16,6), (-9,-16,6)
    ];
    static readonly (int X,int Y,int R)[] monumentCuts =
    [
        (10,-44,8), (0,-25,7), (10,-37,8), (-13,-22,6), (0,-36,7),
        (-22,-32,9), (15,-40,8), (17,-31,8), (5,-22,7), (23,-12,7),
        (7,-37,8), (12,-37,8), (16,-23,8), (-8,-31,8), (13,-24,8),
        (0,-34,7), (15,-28,8), (15,-36,9), (14,-25,8), (14,-24,7),
        (-23,-16,7), (16,-29,8), (18,-32,9), (13,-35,8), (-19,-26,8), (17,-33,9)
    ];
    static (int X,int Y,int R) BreakAt(Building house)
    {
        var spot = house.Monument is { } project ? monumentCuts[project.Cell] : wallCuts[(int)house.BuildingType];
        if (!house.IsDone)
        {
            float stage = Math.Clamp(house.Progress / 44000f, .08f, 1f);
            return ((int)(spot.X * (.52f + stage * .48f)), (int)(spot.Y * stage), Math.Min(6, spot.R));
        }
        return spot;
    }

    internal void DamagedFacade(Building house, float left, float top, float z, float zoom, BrowserNode node,
        ref int width, ref int height, ref float style)
    {
        var (x,y,r) = BreakAt(house);
        int originX = house.BuildingType switch
        {
            Building.Type.Castle => 26, Building.Type.TrainingArena when !house.IsMonument => 23,
            Building.Type.Residence when !house.IsMonument => 20, _ => node.Width / 2
        };
        int floor = house.IsMonument ? 7 : house.BuildingType switch
        {
            Building.Type.Castle => 2, Building.Type.TrainingArena => 14, _ => 7
        };
        var u = originX + x - node.Crop.Left;
        var v = node.Height - floor + y - Math.Max(node.ReplacedRoofRows,node.Crop.Top);
        bool keep = house.BuildingType == Building.Type.Castle;
        int damage = Math.Min(house.SiegeDamage, keep ? 7 : house.BuildingType == Building.Type.Fortress ? 4 :
            house.BuildingType is Building.Type.Hut or Building.Type.Tower ? 2 : 1);
        // A different layer only where a building can survive another hit.
        // Layer coordinates are relative to the same foot as the original sprite.
        int landmark = house.Monument?.Cell ?? -1;
        int slot = landmark < 0 ? (int)house.BuildingType : 31 + landmark;
        if (damage > 1)
            slot = (landmark,house.BuildingType) switch
            {
                (_,Building.Type.Castle) when damage>=6 => 67+damage,
                (_,Building.Type.Fortress) when damage==4 => landmark switch {5=>76,7=>77,22=>78,_=>75},
                (4,_) => 65, (15,_) => 66, (5,_) => 65+damage, (7,_) => 67+damage, (22,_) => 69+damage,
                (_,Building.Type.Castle) => 55+damage, (_,Building.Type.Fortress) => 59+damage,
                (_,Building.Type.Tower) => 63, _ => 64
            };
        if (width is > 0 and < 256 && height is > 0 and < 256)
        {
            if (visibleFractures.Add(slot))
            {
                var hit = landmark >= 0 ? monumentCuts[landmark] : wallCuts[(int)house.BuildingType];
                BrowserInterop.PrepareFracture(slot,(int)house.BuildingType,landmark,damage,hit.X,hit.Y,hit.R);
            }
            // Pack origin, repair and slot into the exact integer part.
            width += (u-x+64)*256 + Math.Clamp(house.RepairProgress,0,100)*65536;
            height += (v-y+64)*256;
            style += 64*slot;
        }
        // A builder killed at the repair lies beside the wall for half a minute.
        uint age = uint.MaxValue;
        bool female = false;
        if (!house.RepairWorker)
            foreach (var fallen in RoadGame.FallenBuilders)
                if (fallen.House == house.Index && fallen.Owner == house.Player)
                    (age, female) = (unchecked(RoadGame.SimulationTicks - fallen.Tick), fallen.Female);
        bool dead = age < FallenBuilderTicks;
        if (!house.RepairWorker && house.RepairProgress<=0 && !dead) return;
        // A construction site can reuse its own builder, who is already
        // visible in RenderSerf. Only paint a separately assigned worker.
        int worker = 0;
        if (house.RepairWorker && RoadGame.Repairs.Find(r=>r.House==house.Index) is { Worker: > 0 } repair &&
            RoadGame.GetSerf(repair.Worker) is { BuildingBridge: true } builder)
            worker = builder.IsFemale ? 2 : 1;
        if (dead) worker = female ? 4 : 3;
        siegePoses.AddRange([2, house.Index, left+zoom*u, top+zoom*v, z,
            (int)house.BuildingType,r,damage,dead ? -(int)Math.Clamp(age,1,BuilderFall) : house.RepairProgress,
            worker, house.Player, -y, landmark, x,
            node.Light,dead ? node.Opacity*Math.Min(1f,(FallenBuilderTicks-age)/100f) : node.Opacity]);
        FillSiegeRecord();
    }

    readonly Dictionary<uint,Vector2> shotAims=[];
    Game shotGame;
    // Drawing only: a breach goes on smoking long after its stone has left the game.
    const int SmoulderTicks = 50 * Global.TICKS_PER_SEC;
    readonly List<(SiegeShot Shot, Vector2 Aim, uint Tick)> smoulders = [];

    // Follow the logger's foot placements and contact times, including the
    // backsteps along the trunk. Interpolate the sword between sound phases.
    internal void TimberKnight(Serf knight, int view, float x, float y, float z)
    {
        int action = knight.SerfState == Serf.State.Logging ? knight.Animation : 0;
        float stroke = 0, stride = 0, lift = -1;
        int contact = 0, cycle = 0;
        if (action != 0)
        {
            view = 0;
            if (OutdoorWorkPose.LiftingLog(knight))
                lift = 1 - knight.Counter / (OutdoorWorkPose.LogLiftTicks - 1f);
            else if (OutdoorWorkPose.At(knight.SerfState, action, knight.AnimationDuration, knight.Counter) is { } pose)
            {
                if (pose.WalkBody >= 0) stride = pose.WalkBody & 7;
                if (pose.FrameTicks > 0)
                {
                    cycle = pose.Cycle(knight.Index);
                    contact = OutdoorWorkPose.StrokeContact(cycle);
                    stroke = 8 - (knight.Counter - pose.SwingEnd + 1f) / pose.FrameTicks;
                }
            }
        }
        else
        {
            lift = knight.LoweringSiegeLog ? Math.Clamp(knight.Counter / (OutdoorWorkPose.LogLiftTicks - 1f), 0, 1) : 1;
            // Tilt towards the diagonal stack only when unloading at a flag.
            if (knight.LoweringSiegeLog && RoadGame.Map.HasFlag(knight.Position)) action = 1;
            if (!knight.LoweringSiegeLog && knight.Animation is >= 0 and < 81)
                stride = DataSource.GetAnimation(knight.Animation, knight.Counter).Sprite & 7;
        }
        siegePoses.AddRange([3,knight.Index,x,y,z,knight.Player,knight.SerfType-Serf.Type.Knight0+(knight.IsFemale?5:0),
            view,action,stroke,contact,cycle,stride,lift]);
        FillSiegeRecord();
    }

    void DrawSiegeArt(float zoom, int quality, bool paused, bool fast)
    {
        if (RoadGame?.Map.RenderMap is not { } render) return;
        var map = RoadGame.Map;
        var screen = VirtualScreen.Size;
        var now = RoadGame.SimulationTicks;
        var elapsed = unchecked(now-lastSiegeTick);
        lastSiegeTick = now;
        if (RoadGame.Tribocks.Count + RoadGame.SiegeShots.Count + RoadGame.FadingLogs.Count + siegePoses.Count + smoulders.Count == 0) return;
        Vector2 Travel(uint a, uint b)
        {
            int dx=map.DistanceX(a,b), dy=map.DistanceY(a,b);
            return new(32*dx-16*dy,20*dy+4*((int)map.GetHeight(a)-(int)map.GetHeight(b)));
        }
        float Angle(uint a, uint b) => MathF.Atan2(27.713f*map.DistanceY(a,b),Travel(a,b).X);
        var repeats = render.RepeatOffsets;
        bool Project(Vector2 anchor, int n, float margin, out Vector2 p, out float z)
        {
            if (n>=0) anchor+=new Vector2(repeats[n].X,repeats[n].Y);
            p=anchor*zoom+new Vector2(MapScreenX,MapScreenY);
            z=.05f+(anchor.Y+6)*.00001f;
            margin *= zoom;
            return p.X>=CropX-margin && p.Y>=CropY-margin &&
                p.X<=screen.Width-CropX+margin && p.Y<=screen.Height-CropY+margin;
        }
        foreach (var log in RoadGame.FadingLogs)
        {
            var (x,y)=render.CoordinateSpace.ViewCoordinates(log.Position);
            for(int n=-1;n<repeats.Count;n++)
            {
                if (!Project(new(x,y),n,14,out var p,out float z)) continue;
                siegePoses.AddRange([4,log.Position,p.X,p.Y,z,log.Opacity]);
                FillSiegeRecord();
            }
        }
        var escorts=((WebAssets)DataSource).Escorts;
        foreach (var wagon in RoadGame.Tribocks)
        {
            var (x,y)=render.CoordinateSpace.ViewCoordinates(wagon.Position);
            var anchor=new Vector2(x,y);
            var (offset,facing,steering,wheel)=wagon.DrivePose();
            anchor+=offset;
            uint goal=wagon.Fallen?.Target ?? wagon.Target;
            float aim=goal==Global.INVALID_MAPPOS ? facing : Angle(wagon.Position,goal);
            // A ship sails on between two fields: the engine turns with it without a jerk.
            if (wagon.Fallen==null && wagon.PreyShip is { Afloat: true } prey)
            {
                var way=Travel(wagon.Position,prey.Position)+prey.Pose().Offset*new Vector2(1,.625f);
                aim=MathF.Atan2(way.Y/.722f,way.X);
            }
            // A burning machine carries the pose in which it caught fire.
            int state=(int)wagon.Phase;
            if(wagon.Burning && wagon.Fallen is {} fallen)
                state+=16*((int)fallen.Phase+1)+256*(int)MathF.Round(fallen.Progress*1000);
            // A stationary carriage uses the steering slot for its stored
            // turntable heading. Never feed this value to the front wheels.
            if(wagon.Phase!=SiegePhase.Moving)
                steering=wagon.LastAim==Global.INVALID_MAPPOS?facing:Angle(wagon.Position,wagon.LastAim);
            for(int n=-1;n<repeats.Count;n++)
            {
                if (!Project(anchor,n,85,out var p,out float z)) continue;
                int guards=wagon.Guards;
                var pile=wagon.Works?.YardStock() ?? default;
                siegePoses.AddRange([0,wagon.Index,p.X,p.Y,z,state,wagon.PhaseProgress,facing,aim,wagon.Owner,
                    wagon.Phase==SiegePhase.Building?pile.Boards+8*pile.Steel:wagon.Stones,guards]);
                // The painting only holds the crew at the handles. All other
                // knights are walkers on the map, see SiegeEscorts.
                for(int i=0;i<6;i++)
                    siegePoses.Add(i<2 && escorts.Crew(wagon,i) is { } man ?
                        1+(man.Knight.SerfType-Serf.Type.Knight0)+(man.Knight.IsFemale?5:0) : 0);
                siegePoses.AddRange([wagon.HasWorker?(wagon.WorkerFemale?2:1)+(wagon.AwaitingGoods?2:0):0,32*(wagon.WheelSteps+(wagon.Fallen?.Rolled ?? wagon.Progress)),steering,
                    wagon.Elapsed,selectedSiege==wagon.Index?1:0,wheel]);
                for(int i=0;i<2;i++)
                {
                    var feet=escorts.Crew(wagon,i) is { } man ? SiegeEscorts.FromWagon(RoadGame,wagon,man.Pose) : default;
                    siegePoses.Add(feet.X);
                    siegePoses.Add(feet.Y);
                }
                for(int i=0;i<2;i++) siegePoses.Add(escorts.Crew(wagon,i)?.Pose.Engage ?? 0);
                // The builder walks in from the delivery flag.
                var gate=wagon.Works is { } works ? Travel(wagon.Position,works.FlagPosition) : default;
                siegePoses.Add(gate.X);
                siegePoses.Add(gate.Y);
                FillSiegeRecord();
            }
        }
        if (RoadGame.SiegeShots.Count==0 || shotGame!=RoadGame) shotAims.Clear();
        if (shotGame!=RoadGame) smoulders.Clear();
        shotGame=RoadGame;
        if (shotAims.Count>64)
            foreach (var old in shotAims.Keys.Where(k=>!RoadGame.SiegeShots.Any(s=>s.Index==k)).ToArray()) shotAims.Remove(old);
        smoulders.RemoveAll(s => unchecked(now-s.Tick) >= SmoulderTicks || RoadGame.SiegeShots.Contains(s.Shot) ||
            RoadGame.GetBuildingAtPosition(s.Shot.Target) is not { IsBurning:false, SiegeDamage:>0 } hurt || hurt.Index != s.Shot.Victim);
        // While its stone is still in the game a breach is drawn once, from the stone.
        int stones=RoadGame.SiegeShots.Count, past=smoulders.Count;
        for (int k=0;k<stones+past;k++)
        {
            int after=k-stones;
            var shot=after<0 ? RoadGame.SiegeShots[k] : smoulders[after].Shot;
            int age=after<0 ? shot.Age : shot.Duration+(int)unchecked(now-smoulders[after].Tick);
            var (x,y)=render.CoordinateSpace.ViewCoordinates(shot.Origin);
            var delta=Travel(shot.Origin,shot.Target);
            float angle=Angle(shot.Origin,shot.Target);
            // Into the sea: the stone keeps to its own place, whatever the ship does.
            bool sea=shot.Prey!=0;
            if (sea)
            {
                uint fall=Ship.TileAt(map,shot.AimX,shot.AimY);
                var (fx,fy)=Ship.PlaceOf(map,fall);
                delta=Travel(shot.Origin,fall)+new Vector2(shot.AimX-fx,(shot.AimY-fy)*.625f)/Ship.Unit;
                angle=MathF.Atan2(delta.Y/.722f,delta.X);
            }
            var b=sea ? null : RoadGame.GetBuildingAtPosition(shot.Target);
            bool live=shot.Age<shot.Duration;
            bool hits=!sea && (live ? shot.Machine ? RoadGame.TribockTarget(shot.Target,shot.Owner)?.Index==shot.Victim :
                b?.Index==shot.Victim && b.Player==shot.Enemy && !b.IsBurning : shot.Hit);
            Vector2 aim=shot.Machine ? new(0,-11) : default;
            if (hits&&!shot.Machine&&b!=null&&b.Index==shot.Victim)
            {
                var wall=BreakAt(b);
                aim=new(wall.X+RoadCurve.FoundationX(b.BuildingType),wall.Y+RoadCurve.FoundationY(b));
                shotAims[shot.Index]=aim;
            }
            else if (!shot.Machine && shotAims.TryGetValue(shot.Index,out var thrown)) aim=thrown;
            if (after>=0) aim=smoulders[after].Aim;
            else if (!live && shot.Hit && !shot.Machine && !sea && smoulders.Count<past+12)
                smoulders.Add((shot,aim,unchecked(now-(uint)(shot.Age-shot.Duration))));
            for(int n=-1;n<repeats.Count;n++)
            {
                var middle=new Vector2(x,y)+delta*.5f;
                if (!Project(middle,n,delta.Length()*.5f+220,out var p,out float z)) continue;
                p-=zoom*delta*.5f;
                siegePoses.AddRange([1,shot.Index,p.X,p.Y,z+delta.Y*.000005f,age,shot.Duration,delta.X,delta.Y,angle,
                    (int)shot.Kind,aim.X,aim.Y,hits?1:0,sea?2:shot.Machine?1:0]);
                FillSiegeRecord();
            }
        }
        if(siegePoses.Count==0) return;
        var poses=CollectionsMarshal.AsSpan(siegePoses);
        BrowserInterop.DrawSiegeArt(zoom,quality,screen.Width,screen.Height,audio.ZoomGain,fast,
            (int)(now%450000),paused||elapsed>50 ? 0 : (int)elapsed,MemoryMarshal.AsBytes(poses));
        // The painting returns where the crew actually stood. If they are
        // called away from the handles, they walk off from there.
        foreach (var wagon in RoadGame.Tribocks)
            for(int i=0;i<2;i++)
            {
                if (escorts.Crew(wagon,i) is not { } man) continue;
                for(int k=0;k<poses.Length;k+=SiegeRecord)
                    if (poses[k]==0 && poses[k+1]==wagon.Index)
                    {
                        SiegeEscorts.Place(RoadGame,wagon,man.Pose,new(poses[k+CrewFeet+2*i],poses[k+CrewFeet+1+2*i]));
                        break;
                    }
            }
    }
}
