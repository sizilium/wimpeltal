using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

public partial class WarehouseRoutingTests
{
    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(true, true)]
    [DataRow(false, true)]
    [DataRow(false, false)]
    public void ClosedTrafficRingMovesOneRealStepWithoutLosingGoods(bool survey, bool closed)
    {
        // Same five directions as at the red castle in a recorded match. A sixth person
        // feeding into the ring must wait, even if they run first.
        var start = AddFlag(1, 16, 14);
        uint a = start.Position, b = map.MoveLeft(a), c = map.MoveLeft(b);
        uint d = map.MoveDownRight(c), e = map.MoveRight(d);
        var feeder = RoadWorker(1, map.MoveRight(a), -3);
        var lumber = AddCarrier(2, a, Serf.State.Transporting,
            ("state.res", (int)Resource.Type.Lumber), ("state.dest", 4), ("state.dir", -3),
            ("state.dir1", -2), ("state.wait_counter", 0), ("animation", 84));
        var crossing = survey ? AddCarrier(3, b, Serf.State.FreeWalking, ("type", (int)Serf.Type.Geologist),
            ("animation", 82), ("counter", 200), ("state.dist1", -1), ("state.dist2", 0),
            ("state.neg_dist", 0), ("state.neg_dist2", 0), ("state.flags", 8),
            ("survey.target", (int)c), ("survey.step", 0)) : RoadWorker(3, b, -3, 200);
        var third = RoadWorker(4, c, -5, 200);
        var fourth = RoadWorker(5, d, -6, 200);
        var coal = RoadWorker(6, e, closed ? -1 : 0, 200, Resource.Type.Coal);

        game.SetSpeed(8);
        game.Update();
        Serf[] workers = [feeder, lumber, crossing, third, fourth, coal];
        uint[] positions = closed ? [map.MoveRight(a), b, c, d, e, a] : [map.MoveRight(a), a, b, c, d, e];
        for (int i = 0; i < workers.Length; ++i)
        {
            Assert.AreEqual(positions[i], workers[i].Position);
            Assert.AreEqual(workers[i].Index, map.GetSerfIndex(positions[i]));
            Assert.IsGreaterThan(0, workers[i].Counter);
        }
        Assert.IsTrue(lumber.GetTransportedResource(out var cargo, out uint destination));
        Assert.AreEqual(Resource.Type.Lumber, cargo);
        Assert.AreEqual(4u, destination);
        Assert.AreEqual(Resource.Type.Coal, coal.TransportedResource);
        Assert.AreEqual(0, start.ResourceCount);
        Assert.AreEqual(closed ? (int)Direction.Right : -3, lumber.WalkingDirection);
    }
}
