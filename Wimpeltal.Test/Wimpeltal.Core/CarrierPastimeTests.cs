using System.Collections.Generic;
using System.Numerics;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Wimpeltal.Render;

namespace Wimpeltal.Test.Core;

[TestClass]
public class CarrierPastimeTests
{
    static (Game Game, uint Tile) Road()
    {
        var map = new Map(new MapGeometry(3), null);
        map.InitTiles(new FlatGrassMapGenerator(map));
        uint tile = map.Position(8, 8);
        map.AddPath(tile, Direction.Right);
        map.AddPath(tile, Direction.Left);
        return (new Game(map), tile);
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void IdleVisitsAreRareLocalAndLeaveTheSimulationAlone()
    {
        var (game, tile) = Road();
        foreach (uint id in new uint[] { 1, 2, 177 })
        {
            CarrierPastime visit = default;
            var seen = new HashSet<Pastime>();
            var last = Vector2.Zero;
            uint previous = 0;
            for (uint tick = 63500; tick < 63500 + 10 * CarrierPastime.Period; tick += 4)
            {
                bool active = visit.Active;
                visit.Update(tick, id, tile, true, CarrierRest.At(tick, id), game);
                if (!active && visit.Active)
                {
                    Assert.IsTrue(tick - 63500 >= 1200);
                    if (previous != 0)
                    {
                        Assert.AreEqual((uint)CarrierPastime.Period, tick - previous);
                        Assert.IsTrue(tick - previous < 48 * CarrierRest.SlotTicks);
                    }
                    seen.Add(visit.Kind);
                    previous = tick;
                }
                Assert.IsTrue(visit.Displacement.Length() < 5.4f);
                Assert.IsTrue(Vector2.Distance(visit.Displacement, last) < .61f);
                last = visit.Displacement;
            }
            Assert.AreEqual(6, seen.Count);
        }
        Assert.AreEqual(9u, game.Map.Paths(tile));
        Assert.IsFalse(game.Map.HasSerf(tile));
        Assert.AreEqual(0u, game.SimulationTicks);
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void OrderInterruptsEveryPoseAndDropsTheDaisyAtTheOldPost()
    {
        var (game, tile) = Road();
        CarrierPastime visit = default;
        for (uint tick = 0; tick < 5 * CarrierPastime.Period; tick += 4)
        {
            visit.Update(tick, 2, tile, true, CarrierRest.At(tick, 2), game);
            if (!visit.Active || visit.Kind != Pastime.Daisy) continue;
            var interrupted = visit;
            var next = game.Map.MoveRight(tile);
            interrupted.Update(tick, 2, next, false, default, game);
            Assert.AreEqual(tile, interrupted.Tile);
            Assert.IsFalse(interrupted.Active);
            Assert.AreEqual(visit.Displacement, interrupted.Displacement);
            if (visit.Acting) Assert.AreEqual(visit.Phase, interrupted.PropPhase);
            interrupted.Update(tick + 36, 2, next, false, default, game);
            Assert.AreEqual(Vector2.Zero, interrupted.Displacement);
            interrupted.Update(tick + 76, 2, next, false, default, game);
            Assert.IsFalse(interrupted.ShowProp);
            if (visit.Returning) return;
        }
        Assert.Fail("Daisy visit never triggered.");
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void PocketPropsReturnToTheHandAndNeverBlockAnOrder()
    {
        var (game, tile) = Road();
        CarrierPastime visit = default;
        var seen = new HashSet<Pastime>();
        for (uint tick = 0; tick < 10 * CarrierPastime.Period; tick += 2)
        {
            visit.Update(tick, 1, tile, true, CarrierRest.At(tick, 1), game);
            if (!visit.Acting) continue;
            if (visit.Kind is Pastime.Daisy or Pastime.Dandelion)
                Assert.IsTrue(visit.FrameTicks >= 13);
            if (visit.Kind is not (Pastime.Apple or Pastime.Mug)) continue;
            seen.Add(visit.Kind);
            var interrupted = visit;
            interrupted.Update(tick, 1, tile, false, default, game);
            Assert.IsFalse(interrupted.Active);
            Assert.IsFalse(interrupted.ShowProp);
        }
        Assert.AreEqual(2, seen.Count);
        foreach (int frame in new[] { 6, 14, 16, 24 })
            Assert.AreEqual(0f, CarrierPastime.TossHeight(frame));
        Assert.IsTrue(CarrierPastime.TossHeight(10) > 8);
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void NeverPicksFlowersBehindAnObstacle()
    {
        var (game, tile) = Road();
        foreach (var direction in new[] { Direction.Down, Direction.DownRight })
            game.Map.SetObject(game.Map.Move(tile, direction), Map.Object.Tree0, 0);
        CarrierPastime visit = default;
        for (uint tick = 0; tick < 2 * CarrierPastime.Period; tick += 6)
        {
            visit.Update(tick, 1, tile, true, CarrierRest.At(tick, 1), game);
            Assert.IsFalse(visit.Active);
        }
    }
}
