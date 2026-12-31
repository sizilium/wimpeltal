using System;
using System.Numerics;
using Wimpeltal.Network;
using Wimpeltal.Render;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

public partial class MilitaryPatrolTests
{
    [TestMethod, TestCategory("HeadlessSmoke")]
    public void CivilianFlightAtGuardedGateLeavesCarrierAtHisPost()
    {
        var scene = new Scenario((map, terrain) =>
        {
            uint gate = map.Position(30, 25);
            terrain[gate].TypeDown = terrain[gate].TypeUp = Map.Terrain.Water2;
        });
        var game = scene.Game;
        try
        {
            var tower = scene.AddTower(29, 24, 1, Building.Type.Hut);
            scene.LinkToCastle(tower);
            var tile = scene.Map.MoveDownRight(tower.Position);
            var carrier = AddWaitingCarrier(game, tower, tile);
            var knight = scene.AddAttacker(tower, scene.Move(tile, Direction.Right, 2));
            if (Environment.GetEnvironmentVariable("WIMPELTAL_FLIGHT_SAVE") is { } file)
                Assert.IsTrue(GameStore.Instance.Save(file, game));
            scene.Advance(20, () => knight.Position == tile);
            Assert.AreEqual(tile, knight.Position);
            var flight = new CivilianFlight();
            var ground = new PassingGround(game, tile, default, avoidRocks:true);
            var fights = new System.Collections.Generic.List<uint> { tile };
            for (uint t = 0; t < 140; t += 4)
            {
                flight.Update(game, tile, carrier.Index, default, default, fights, t);
                Assert.IsTrue(ground.Allows(flight.Offset));
                Assert.IsTrue(flight.Offset.X <= .01f, "The approaching knight comes from the right.");
            }
            Assert.IsTrue(flight.Offset.Length() > 15);
            Assert.IsTrue(Vector2.Dot(flight.Offset, flight.Facing) < 0);
            scene.Advance(40, () => knight.SerfState == Serf.State.KnightAttacking);
            Assert.AreEqual(Serf.State.KnightAttacking, knight.SerfState);
            Assert.AreEqual(tile, carrier.Position);
            Assert.IsTrue(scene.Map.GetIdleSerf(tile));
        }
        finally { game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void KnightPassesIdleCarrierWithoutMovingHisPost()
    {
        var scene = new Scenario();
        var game = scene.Game;
        try
        {
            // A second knight arriving from the castle would intercept
            // the attacker before he reaches the idle carrier.
            scene.Defender.SetLowKnightOccupation();
            var tower = scene.AddTower(32,24,1);
            scene.LinkToCastle(tower);
            var map = game.Map;
            var tile = map.Position(28,25);
            var carrier = AddWaitingCarrier(game, tower, tile);
            var knight = scene.AddAttacker(tower,map.Position(26,25));
            scene.Advance(30, () => knight.Position == tile);
            Assert.AreEqual(tile, knight.Position);
            if (Environment.GetEnvironmentVariable("WIMPELTAL_LANE_SAVE") is { } file)
                Assert.IsTrue(GameStore.Instance.Save(file,game));
            scene.Advance(60,()=> knight.Position == map.Position(30,25));
            Assert.AreEqual(map.Position(30,25), knight.Position);
            Assert.AreEqual(tile,carrier.Position);
            Assert.IsTrue(map.GetIdleSerf(tile));
        }
        finally { game.Close(); }
    }

    static Serf AddWaitingCarrier(Game game, Building tower, uint tile)
    {
        var map = game.Map;
        var carrier = game.CreateSerf();
        var key = $"serf {carrier.Index}";
        var data = new ConfigFile();
        void Set(string k, long value) => data.SetValue(key, k, FormattableString.Invariant($"{value}"));
        Set("type", (int)Serf.Type.Transporter);
        Set("owner",0);
        Set("animation",4);
        Set("counter",0);
        data.SetValue(key,"pos",$"{map.PositionColumn(tile)},{map.PositionRow(tile)}");
        Set("state.tick",game.Tick);
        Set("state",(int)Serf.State.IdleOnPath);
        Set("state.rev_dir",(int)Direction.Left);
        Set("state.flag",tower.FlagIndex);
        Set("state.field_e",0);
        map.SetIdleSerf(tile);
        carrier.ReadFrom(new SaveReaderTextSection(data,key));
        return carrier;
    }
}
