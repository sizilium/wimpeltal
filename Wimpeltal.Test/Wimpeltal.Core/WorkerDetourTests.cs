using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

public partial class WarehouseRoutingTests
{
    // Deep water on every listed corner, dry land elsewhere.
    void Flood(params (int X, int Y)[] corners)
    {
        var generator = new FlatGrassMapGenerator(map);
        var tiles = generator.GetLandscape();
        foreach (var (x, y) in corners)
        {
            uint p = map.PositionAdd(map.Position(12, 15), x, y);
            tiles[p].TypeUp = tiles[p].TypeDown = Map.Terrain.Water2;
            tiles[map.MoveUp(p)].TypeUp = tiles[map.MoveLeft(p)].TypeDown = Map.Terrain.Water2;
            tiles[map.MoveUpLeft(p)].TypeUp = tiles[map.MoveUpLeft(p)].TypeDown = Map.Terrain.Water2;
        }
        map.InitTiles(generator);
    }

    // As in the real match: the way home leads into a bay between two arms of a river.
    static (int, int)[] Bay() => Enumerable.Range(-4, 9).Select(x => (x, -2))
        .Concat(Enumerable.Range(-1, 5).Select(y => (-4, y))).Concat(Enumerable.Range(-1, 4).Select(y => (4, y))).ToArray();

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(true)]
    [DataRow(false)]
    public void WorkerFindsHisWayOutOfABayAndHome(bool current)
    {
        Flood(Bay());
        game.RulesV51 = current;
        uint from = map.Position(12, 15), home = map.PositionAdd(from, -2, -4);
        var worker = AddCarrier(1, from, Serf.State.FreeWalking, ("type", (int)Serf.Type.Forester),
            ("animation", 82), ("counter", 0), ("state.dist1", -2), ("state.dist2", -4),
            ("state.neg_dist", -128), ("state.neg_dist2", 0), ("state.flags", 0));
        game.SetSpeed(10);
        int steps = 0;
        uint end = game.GameTime + 1800;
        while (game.GameTime < end && worker.Position != home)
        {
            uint old = worker.Position;
            game.Update();
            if (worker.Position != old) steps++;
        }
        Console.WriteLine($"{current}: {steps} steps, home {worker.Position == home}");
        Assert.AreEqual(current, worker.Position == home);
        if (current) Assert.IsTrue(steps <= 22, $"{steps} steps");
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(true)]
    [DataRow(false)]
    public void WorkerTurnsBackWhenTheOtherBankCannotBeReached(bool current)
    {
        // The tree stands on an island.
        Flood(Enumerable.Range(0, 37).Select(i => (map.DistanceX(0, map.PositionAddSpirally(0, (uint)i)),
            map.DistanceY(0, map.PositionAddSpirally(0, (uint)i)))).Skip(7).ToArray());
        game.RulesV51 = current;
        uint tree = map.Position(12, 15), home = map.PositionAdd(tree, 5, 0);
        map.SetObject(tree, Map.Object.Tree0, -1);
        var worker = Walker(1, home, tree);
        game.SetSpeed(10);
        uint end = game.GameTime + 900;
        uint far = 0;
        while (game.GameTime < end && worker.SerfState == Serf.State.FreeWalking)
        {
            game.Update();
            far = Math.Max(far, (uint)map.Distance(home, worker.Position));
        }
        Console.WriteLine($"{current}: {worker.SerfState} at {game.GameTime}, {far} away");
        Assert.AreEqual(current, worker.SerfState != Serf.State.FreeWalking);
        if (current) Assert.IsTrue(far <= 4, $"{far} away");
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(true, false)]
    [DataRow(false, false)]
    [DataRow(true, true)]
    [DataRow(false, true)]
    public void AttackingKnightFindsHisWayOrGivesUp(bool current, bool island)
    {
        uint center = map.Position(12, 15), goal = island ? center : map.PositionAdd(center, -2, -4);
        if (island)
            Flood(Enumerable.Range(7, 30).Select(i => map.PositionAddSpirally(0, (uint)i))
                .Select(p => (map.DistanceX(0, p), map.DistanceY(0, p))).ToArray());
        else Flood(Bay());
        game.RulesV51 = current;
        uint from = island ? map.PositionAdd(center, 5, 0) : center;
        var knight = AddCarrier(1, from, Serf.State.KnightFreeWalking, ("type", (int)Serf.Type.Knight2),
            ("animation", 82), ("counter", 0), ("state.dist1", map.DistanceX(from, goal)),
            ("state.dist2", map.DistanceY(from, goal)), ("state.neg_dist", 0), ("state.neg_dist2", 0), ("state.flags", 0));
        game.SetSpeed(10);
        uint end = game.GameTime + 1800;
        while (game.GameTime < end && knight.Position != goal && knight.SerfState == Serf.State.KnightFreeWalking)
            game.Update();
        Console.WriteLine($"{current} {island}: {knight.SerfState}, there {knight.Position == goal}, {game.GameTime}");
        Assert.AreEqual(current && !island, knight.Position == goal);
        if (island) Assert.AreEqual(current, knight.SerfState != Serf.State.KnightFreeWalking);
    }
}
