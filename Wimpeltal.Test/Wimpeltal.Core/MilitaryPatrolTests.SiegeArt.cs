using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

public partial class MilitaryPatrolTests
{
    [TestMethod]
    public void SiegeArtFacadeStages()
    {
        if(Environment.GetEnvironmentVariable("WIMPELTAL_SIEGE_ART") is not {Length:>0} folder)return;
        Directory.CreateDirectory(folder);
        var map=new Map(new MapGeometry(5),null);
        map.InitTiles(new FlatGrassMapGenerator(map));
        var game=new Game(map,new global::Wimpeltal.Random("8667715887436237"));
        try
        {
            game.CreateBuilding(0);
            game.CreateFlag(0);
            game.CreateSerf(0);
            var owner=game.InsertPlayer(0,0,10);
            owner.InitView(PlayerInfo.PlayerColors[0],PlayerFace.You);
            game.InitKnights();
            var middle=map.Position(64,64);
            Assert.IsTrue(game.BuildCastle(middle,owner));
            var keep=game.GetBuildingAtPosition(middle);
            while(!keep.IsDone)keep.BuildProgress();
            game.Tribocks.Add(new Tribock(game,1,owner.Index,map.Position(38,38)){Phase=SiegePhase.Idle});
            keep.SiegeDamage=4;keep.SiegeLimit=6;keep.FirstSiegeEngine=1;
            int[] types=[10,12,13,14,16,17,18,20,23,26,27,28,11,11,21,21,22,22];
            int[] columns=[-8,-5,-2,2,5,8];
            for(int i=0;i<types.Length;i++)
            {
                int y=(i/6-1)*6;
                var tile=map.PositionAdd(middle,columns[i%6]+y/2,y);
                var site=game.PlaceBuilding(tile,(Building.Type)types[i],owner);
                Assert.IsNotNull(site);
                while(!site.IsDone)site.BuildProgress();
                site.SiegeDamage=i<12?1:1+i%2;
                site.SiegeLimit=i<12?2:3;
            }
            Assert.IsTrue(GameStore.Instance.Save(Path.Combine(folder,"Fassaden.save"),game));
            using var bytes=new MemoryStream();
            GameSave.Write(bytes,game);
            bytes.Position=0;
            var loaded=HeadlessGame.Load(bytes);
            try { Assert.AreEqual(19,loaded.Buildings.Count(b=>b.SiegeDamage>0)); }
            finally { loaded.Close(); }
            int step=0;
            foreach(var building in game.Buildings.Where(b=>b.SiegeDamage>0 && b!=keep).ToArray())
            {
                Assert.IsTrue(building.BurnUp());
                building.BurningCounter=2047-370*(step++%6);
            }
            Assert.IsTrue(GameStore.Instance.Save(Path.Combine(folder,"FassadenBrand.save"),game));
        }
        finally { game.Close(); }
    }

    [TestMethod]
    public void SiegeArtBurningWallSurvivesSaveAndLoad()
    {
        var scene=new Scenario();
        try
        {
            var game=scene.Game;
            var target=scene.AddTower(34,25,3,Building.Type.Fortress,scene.Invader);
            game.Tribocks.Add(new Tribock(game,1,0,scene.Map.Position(38,38)){Phase=SiegePhase.Idle});
            target.SiegeDamage=2;
            target.SiegeLimit=4;
            game.DemolishBuilding(target.Position,scene.Invader);
            Assert.IsTrue(target.IsBurning);
            target.BurningCounter=1397;
            var loaded=ReloadGame(game);
            try
            {
                var wall=loaded.GetBuilding(target.Index);
                Assert.IsTrue(wall.IsBurning);
                Assert.AreEqual(1397,wall.BurningCounter);
                Assert.AreEqual(2,wall.SiegeDamage);
                CollectionAssert.AreEqual(game.SiegeData(),loaded.SiegeData());
                CollectionAssert.AreEqual(game.SiegeData(false),loaded.SiegeData(false));
            }
            finally { loaded.Close(); }
        }
        finally { scene.Game.Close(); }
    }

    [TestMethod]
    public void TribockCanLeaveButCannotReenterOldCastleParkingSpot()
    {
        var s = new Scenario();
        try
        {
            var t = EngineInField(s, 0, 30, 0);
            var wall = s.Castle.Position;
            uint inner = s.Map.MoveRight(wall), outer = s.Map.MoveRight(inner);
            t.Position = inner;
            Assert.IsFalse(t.CanStand(outer));
            Assert.IsTrue(s.Game.WagonStep(inner, outer, Direction.Right, t));
            Assert.IsFalse(s.Game.WagonStep(outer, inner, Direction.Left, t));
            Assert.IsTrue(t.StartRoute(s.Map.Position(28, 24)));
            for (int i = 0; i < 8 && t.Phase == SiegePhase.Moving; ++i)
                t.Update(t.TravelTicks - t.Elapsed, false);
            Assert.AreEqual(s.Map.Position(28, 24), t.Position);
            var detour = t.Path(s.Map.Position(20, 24));
            Assert.IsNotNull(detour);
            Assert.IsTrue(detour.All(tile => s.Map.Distance(tile, wall) > 2));
        }
        finally { s.Game.Close(); }
    }

    [TestMethod]
    public void TribockRedirectsDuringMotionWithoutRestartingTheStep()
    {
        var s = new Scenario();
        try
        {
            var t = EngineInField(s, 0, 30, 0);
            Assert.IsTrue(t.StartRoute(s.Map.Position(37, 25)));
            t.Update(260, false);
            var pose = t.DrivePose();
            uint next = t.To, goal = s.Map.Position(31, 28);
            Assert.IsFalse(t.StartRoute(s.Castle.Position));
            Assert.AreEqual(s.Map.Position(37, 25), t.Destination);
            Assert.IsFalse(s.Game.SiegeOrder(s.Defender, 1, t.Index, goal), "Nobody leads the donkeys.");
            s.Game.RulesV61 = false;
            Assert.IsTrue(s.Game.SiegeOrder(s.Defender, 1, t.Index, goal));
            Assert.AreEqual(next, t.To);
            Assert.AreEqual(pose, t.DrivePose());
            var loaded = ReloadGame(s.Game);
            try
            {
                var copy = loaded.Tribocks.Single();
                Assert.AreEqual(pose, copy.DrivePose());
                for (int i = 0; i < 8 && copy.Phase == SiegePhase.Moving; ++i)
                    copy.Update(copy.TravelTicks - copy.Elapsed, false);
                Assert.AreEqual(goal, copy.Position);
                Assert.AreEqual(SiegePhase.Idle, copy.Phase);
            }
            finally { loaded.Close(); }
        }
        finally { s.Game.Close(); }
    }

    [TestMethod]
    public void TribockMinimapFollowsMotionWithoutHeightOffset()
    {
        var scene = new Scenario();
        try
        {
            var t = EngineInField(scene, 0, 30, 0);
            var next = scene.Map.MoveRight(t.Position);
            scene.Map.SetHeight(next, scene.Map.GetHeight(t.Position) + 1);
            Assert.IsTrue(t.StartRoute(next));
            t.Update(t.TravelTicks / 2, false);
            Assert.IsTrue(t.Progress > 0 && t.Progress < 1);
            var flat = t.DrivePose(flat: true).Offset;
            Assert.AreEqual(32 * t.Progress, flat.X, .001f);
            Assert.AreEqual(0f, flat.Y);
            Assert.AreEqual(-4 * t.Progress, t.DrivePose().Offset.Y, .001f);
            if (Environment.GetEnvironmentVariable("WIMPELTAL_SIEGE_MAP") is { Length: > 0 } path)
            {
                scene.AddCastleGarrison(1);
                var enemy = EngineInField(scene, scene.Invader.Index, 42, 0);
                enemy.Index = 2;
                Assert.IsTrue(enemy.StartRoute(scene.Map.Position(35, 25)));
                scene.Game.SetSpeed(1);
                using var file = new MemoryStream();
                GameSave.Write(file, scene.Game);
                file.Position = 0;
                HeadlessGame.Load(file).Close();
                File.WriteAllBytes(path, file.ToArray());
            }
        }
        finally { scene.Game.Close(); }
    }

    [TestMethod]
    public void TribockRoundsCornerContinuouslyAcrossSave()
    {
        var scene = new Scenario();
        try
        {
            var t = EngineInField(scene,0,30,0);
            var first = scene.Map.MoveRight(t.Position);
            var last = scene.Map.MoveDownRight(first);
            Assert.IsTrue(t.StartRoute(first));
            t.Route.Add(last);
            t.Destination=last;
            t.Update(t.TravelTicks-1,false);
            var before=t.DrivePose();
            var braking=ReloadGame(scene.Game);
            try
            {
                var stopping=braking.Tribocks.Single();
                Assert.IsTrue(stopping.Stop());
                Assert.AreEqual(before,stopping.DrivePose());
                var saved=ReloadGame(braking);
                try { Assert.AreEqual(before,saved.Tribocks.Single().DrivePose()); }
                finally { saved.Close(); }
                stopping.Update(1,false);
                Assert.AreEqual(first,stopping.Position);
                Assert.AreEqual(SiegePhase.Idle,stopping.Phase);
            }
            finally { braking.Close(); }
            t.Update(1,false);
            var after=t.DrivePose();
            Assert.AreEqual(first,t.Position);
            Assert.AreEqual(MathF.Atan2(20,30),after.Bearing,.0001f);
            Assert.AreEqual(before.Bearing,after.Bearing,.01f);
            Assert.AreEqual(before.Steering,after.Steering,.01f);
            Assert.AreEqual(before.WheelAngle,after.WheelAngle,.01f);
            Assert.AreEqual(before.Offset.X,32+after.Offset.X,.06f);
            Assert.AreEqual(before.Offset.Y,after.Offset.Y,.06f);
            var restored=ReloadGame(scene.Game);
            try { Assert.AreEqual(after,restored.Tribocks.Single().DrivePose()); }
            finally { restored.Close(); }
            t.Update(t.TravelTicks,false);
            Assert.AreEqual(last,t.Position);
        }
        finally { scene.Game.Close(); }
    }

    [TestMethod]
    public void TribockTurnsBeforeDrivingAndResumesOnTheSameFrame()
    {
        var scene = new Scenario();
        var t = EngineInField(scene, 0, 30, 0);
        try
        {
            var start = t.Position;
            var next = scene.Map.MoveLeft(start);
            Assert.IsTrue(t.StartRoute(scene.Map.MoveLeft(next)));
            Assert.AreEqual(1008, t.TravelTicks);
            Assert.AreEqual(0f,t.Progress);
            Assert.AreEqual(0f, MathF.Sin(t.DrivePose().Bearing), .0001f);
            t.Update(320,false);
            Assert.AreEqual(0f,t.Progress);
            Assert.AreEqual(-1f, MathF.Sin(t.DrivePose().Bearing), .0001f);
            Assert.AreEqual(start,t.Position);
            var restored = ReloadGame(scene.Game);
            try
            {
                var other = restored.Tribocks.Single();
                Assert.AreEqual(t.DrivePose().Bearing,other.DrivePose().Bearing);
                Assert.AreEqual(t.DrivePose().WheelAngle,other.DrivePose().WheelAngle);
                CollectionAssert.AreEqual(scene.Game.SiegeData(),restored.SiegeData());
                restored.RestoreSiege(scene.Game.SiegeData(includeMotion:false));
                CollectionAssert.AreEqual(scene.Game.SiegeData(false),restored.SiegeData(false));
            }
            finally { restored.Close(); }
            t.Update(320,false);
            Assert.AreEqual(0f,t.Progress);
            Assert.AreEqual(-1f,MathF.Cos(t.DrivePose().Bearing),.0001f);
            t.Update(20,false);
            Assert.IsTrue(t.Progress>0 && t.Progress<.1f);
            Assert.IsTrue(t.Stop());
            t.Update(t.TravelTicks - t.Elapsed,false);
            Assert.AreEqual(next,t.Position);
            Assert.AreEqual(SiegePhase.Idle,t.Phase);
            Assert.IsTrue(t.StartRoute(scene.Map.MoveUpLeft(next)));
            Assert.AreEqual(-1f,MathF.Cos(t.DrivePose().Bearing),.0001f);
            t.Update(160,false);
            Assert.AreEqual(0f,t.Progress);
            Assert.AreEqual(-MathF.Sin(MathF.Atan2(20,10)/2), MathF.Sin(t.DrivePose().Bearing),.0001f);
        }
        finally { scene.Game.Close(); }
    }

    // Save actual simulation states for siege_live.py. The same machine,
    // garrison, load and impact point must survive each transition.
    [TestMethod]
    public void SiegeArtReleaseAndImpact()
    {
        var scene = new Scenario();
        var game = scene.Game;
        void Snapshot(string name)
        {
            if (Environment.GetEnvironmentVariable("WIMPELTAL_SIEGE_ART") is not { Length: > 0 } folder) return;
            Directory.CreateDirectory(folder);
            using var file = new MemoryStream();
            GameSave.Write(file, game);
            File.WriteAllBytes(Path.Combine(folder, name + ".save"),file.ToArray());
            file.Position=0;
            HeadlessGame.Load(file).Close();
        }
        try
        {
            scene.AddCastleGarrison(1);
            AddSiegeReserve(scene, 6);
            var engine = EngineInField(scene, 0, 28, 2);
            engine.Direction=5;
            engine.Stones = Tribock.Capacity;
            scene.Advance(90, () => engine.Guards == 2);
            var target = scene.AddTower(34, 25, 3, Building.Type.Fortress, scene.Invader);
            scene.Map.SetOwner(target.Position, 1);
            Assert.IsTrue(engine.Aim(target.Position));
            game.SetSpeed(1);
            void Till(Func<bool> ready)
            {
                for (int i=0; i<10000 && !ready(); ++i) game.Update();
                Assert.IsTrue(ready());
            }
            Snapshot("Aufrichten");
            Till(() => engine.Phase==SiegePhase.Deploying && engine.PhaseProgress>.4f);
            Snapshot("Kurbeln");
            Till(() => engine.Phase==SiegePhase.Winding);
            Snapshot("Geruest");
            engine.GuardTarget=4;
            Till(() => game.Serfs.Any(k => k.SiegeTask != null && k.SerfState != Serf.State.TribockGuard &&
                k.Player==0 && scene.Map.Distance(k.Position, engine.Position)<2));
            Snapshot("Vergleich");
            Till(() => engine.Phase==SiegePhase.Winding && engine.PhaseProgress>.84f);
            Snapshot("Laden");
            Till(() => engine.Phase==SiegePhase.Winding && engine.PhaseProgress>.97f);
            Snapshot("Wurf");
            Till(() => engine.Phase==SiegePhase.Releasing);
            Till(() => engine.Elapsed>=23);
            Assert.AreEqual(23, engine.Elapsed);
            Assert.AreEqual(0, game.SiegeShots.Count);
            Assert.AreEqual(Tribock.Capacity,engine.Stones);
            game.Update();
            var shot=game.SiegeShots.Single();
            Assert.AreEqual(24, engine.Elapsed);
            Assert.AreEqual(0, shot.Age);
            Assert.AreEqual(Tribock.Capacity-1,engine.Stones);
            Till(() => shot.Age==shot.Duration-1);
            Assert.AreEqual(0, target.SiegeDamage);
            game.Update();
            Assert.IsTrue(shot.Hit);
            Assert.AreEqual(1, target.SiegeDamage);
            Snapshot("Treffer");
            Till(() => game.SiegeShots.Count==0);
            Assert.AreEqual(target.Position,engine.LastAim);
            Assert.AreEqual(target.Position,engine.Target);
            Assert.AreEqual(SiegePhase.Winding,engine.Phase);
            Assert.IsTrue(engine.Stop());
            Assert.AreEqual(Global.INVALID_MAPPOS,engine.Target);
            var held=ReloadGame(game);
            try { Assert.AreEqual(engine.LastAim,held.Tribocks.Single().LastAim); }
            finally { held.Close(); }
            Snapshot("Schaden");
            engine.Ignite(1);
            Till(() => engine.Elapsed>100);
            Snapshot("Brand");
            if (Environment.GetEnvironmentVariable("WIMPELTAL_SIEGE_ART") != null)
            {
                scene.Castle.SiegeLimit=8;
                scene.Castle.FirstSiegeEngine=engine.Index;
                target.SiegeLimit=5;
                for(int i=1;i<=7;i++)
                {
                    scene.Castle.SiegeDamage=i;
                    target.SiegeDamage=Math.Min(i,4);
                    Snapshot("Mauer"+i);
                }
                Assert.IsTrue(scene.Castle.BurnUp());
                scene.Castle.BurningCounter=6970;
                Snapshot("MauerBrand");
            }
        }
        finally { game.Close(); }
    }
}
