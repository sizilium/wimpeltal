using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Scenario = Wimpeltal.Test.Core.CarrierPromotionTests.Scenario;

namespace Wimpeltal.Test.Core;

// Rule 70: carriers without work on their road go straight to a nearby one.
[TestClass]
public class NeighbourHelpTests
{
    static void Staff(Flag flag, Direction direction)
    {
        var other = flag.GetOtherEndFlag(direction);
        var reverse = flag.GetOtherEndDirection(direction);
        flag.CompleteSerfRequest(direction);
        other.CompleteSerfRequest(reverse);
    }

    static int MenOn(Game game, Flag end, Direction direction) => game.Serfs.Count(s =>
        s.TryGetTransportAssignment(out var flag, out var road, out bool pending) && !pending &&
        (flag == end && road == direction || flag == end.GetOtherEndFlag(direction) && road == end.GetOtherEndDirection(direction)));

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(true)]
    [DataRow(false)]
    public void NewFlagLeavesNoHalfOfTheRoadWithoutACarrier(bool current)
    {
        var s = new Scenario();
        s.Game.RulesV70 = current;
        // Both men are on the left half and no store could send another one.
        s.AddCarrier(1);
        s.AddCarrier(2);
        Staff(s.RoadStart, Direction.Right);
        var place = s.Game.Map.Move(s.Game.Map.Move(s.RoadStart.Position, Direction.Right), Direction.Right);
        Assert.IsTrue(s.Game.PlaceFlag(place, s.Player));
        var middle = s.Game.GetFlagAtPosition(place);
        Assert.AreEqual(1u, middle.FreeTransporterCount(Direction.Left));
        Assert.AreEqual(0u, middle.FreeTransporterCount(Direction.Right));

        for (int i = 0; i < 1000; i++) s.Game.Update();
        Assert.AreEqual(1, MenOn(s.Game, middle, Direction.Left));
        Assert.AreEqual(current ? 1 : 0, MenOn(s.Game, middle, Direction.Right));
        Assert.AreEqual(current ? 1u : 0u, middle.FreeTransporterCount(Direction.Right));
        s.Game.Close();
    }

    // A regular carrier who stands on the road beside this flag and waits for goods.
    static void AddIdle(Scenario s, int index, Flag flag, Direction direction)
    {
        var map = s.Game.Map;
        uint tile = map.Move(flag.Position, direction);
        var key = $"serf {index}";
        var data = new ConfigFile();
        data.SetValue(key, "type", ((int)Serf.Type.Transporter).ToString());
        data.SetValue(key, "owner", "0");
        data.SetValue(key, "animation", "4");
        data.SetValue(key, "counter", "0");
        data.SetValue(key, "pos", $"{map.PositionColumn(tile)},{map.PositionRow(tile)}");
        data.SetValue(key, "state.tick", "250");
        data.SetValue(key, "state", ((int)Serf.State.IdleOnPath).ToString());
        data.SetValue(key, "state.rev_dir", ((int)direction).ToString());
        data.SetValue(key, "state.flag", flag.Index.ToString());
        data.SetValue(key, "state.field_e", "0");
        map.SetIdleSerf(tile);
        s.Game.CreateSerf(index).ReadFrom(new SaveReaderTextSection(data, key));
    }

    // A carrier without a road who is on his way to a store.
    static Serf AddWalker(Scenario s, int index, Flag flag)
    {
        var map = s.Game.Map;
        var data = new ConfigFile();
        var key = $"serf {index}";
        foreach (var (name, value) in new[]
        {
            ("type", ((int)Serf.Type.Transporter).ToString()), ("owner", "0"), ("animation", "4"), ("counter", "0"),
            ("pos", $"{map.PositionColumn(flag.Position)},{map.PositionRow(flag.Position)}"), ("state.tick", (s.Game.Tick & 0xffff).ToString()),
            ("state", ((int)Serf.State.Walking).ToString()), ("state.res", "-1"), ("state.dest", "0"), ("state.dir", "0"),
            ("state.dir1", "-2"), ("state.wait_counter", "0")
        }) data.SetValue(key, name, value);
        var walker = s.Game.CreateSerf(index);
        walker.ReadFrom(new SaveReaderTextSection(data, key));
        map.SetSerfIndex(flag.Position, index);
        return walker;
    }

    static (Scenario, Serf, Flag) HelperBesideASecondBusyRoad(bool current)
    {
        var s = new Scenario();
        s.Game.RulesV70 = current;
        s.FinishResidence();
        s.AddCarrier(1, idle: true);
        var helper = s.RecruitResident();
        s.RunUntil(() => helper.IsResidentCarrierReady);
        var far = s.AddFlag(4, 22);
        s.Connect(s.HouseFlag, far);
        Staff(s.HouseFlag, Direction.Right);
        var junction = s.RoadStart.GetOtherEndFlag(Direction.Right);
        AddIdle(s, 20, junction, Direction.Right);
        AddIdle(s, 21, far, Direction.Left);
        s.LoadBacklog(8);
        s.RunUntil(() => helper.SerfState == Serf.State.Transporting);
        // The store has nobody left to send.
        junction.ClearFlags();
        while (s.RoadStart.GetRoadBacklog(Direction.Right) != 0)
        {
            Assert.IsTrue(helper.SerfState is Serf.State.Transporting or Serf.State.Delivering);
            s.Game.Update();
        }
        for (int i = 0; i < 8; i++) Assert.IsTrue(far.DropResource(Resource.Type.Plank, s.HouseFlag.Index));
        return (s, helper, far);
    }

    static bool Serves(Serf helper, Flag end) => helper.SerfState == Serf.State.Transporting &&
        helper.TryGetTransportAssignment(out var flag, out var direction, out _) &&
        (flag == end || flag.GetOtherEndFlag(direction) == end);

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void HelperGoesStraightToTheNeighbouringRoad()
    {
        var (s, helper, far) = HelperBesideASecondBusyRoad(true);
        bool home = false;
        for (int i = 0; i < 4000 && !home && !Serves(helper, far); i++)
        {
            s.Game.Update();
            home |= helper.IsTrainingInside || helper.SerfState == Serf.State.EnteringBuilding;
        }
        Assert.IsFalse(home);
        Assert.IsTrue(Serves(helper, far));
        // He is still the helper of his house, and his first road keeps its own man.
        Assert.IsTrue(helper.BelongsToResidence(s.Residence));
        Assert.AreEqual(2u, far.FreeTransporterCount(Direction.Left));
        Assert.AreEqual(1u, s.RoadStart.FreeTransporterCount(Direction.Right));
        // Without work he goes home and does not wander between the two roads.
        s.RunUntil(() => helper.IsResidentCarrierReady, maxUpdates: 20000);
        Assert.AreEqual(1u, far.FreeTransporterCount(Direction.Left));
        Assert.IsFalse(far.SerfRequested(Direction.Left));
        s.Game.Close();
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(true)]
    [DataRow(false)]
    public void AManWhoPassesByReplacesTheOneFromTheDistantStore(bool current)
    {
        var s = new Scenario();
        s.Game.RulesV70 = current;
        s.AddCarrier(1, idle: true);
        s.RecruitResident();
        var far = s.AddFlag(4, 22);
        s.Connect(s.HouseFlag, far);
        Serf called = null;
        s.RunUntil(() => (called = s.Game.Serfs.FirstOrDefault(x => x.TryGetTransportAssignment(out var end, out _, out bool pending) &&
            pending && (end == far || end == s.HouseFlag))) != null);
        Assert.IsTrue(far.SerfRequested(Direction.Left));

        var passer = AddWalker(s, 20, far);

        for (int i = 0; i < 10; i++) s.Game.Update();
        Assert.AreEqual(current, Serves(passer, far));
        Assert.AreEqual(!current, far.SerfRequested(Direction.Left));
        if (current)
        {
            s.RunUntil(() => called.SerfState == Serf.State.IdleInStock, maxUpdates: 1500);
            Assert.AreEqual(1, MenOn(s.Game, far, Direction.Left));
            Assert.AreEqual(1u, far.FreeTransporterCount(Direction.Left));
        }
        s.Game.Close();
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void HelperOnHisWayToTheNextRoadSurvivesSavingAndALostHouse()
    {
        var (s, helper, far) = HelperBesideASecondBusyRoad(true);
        s.RunUntil(() => helper.TryGetTransportAssignment(out var end, out _, out bool pending) && pending && end == s.HouseFlag);
        using var buffer = new MemoryStream();
        GameSave.Write(buffer, s.Game);
        foreach (bool burn in new[] { false, true })
        {
            buffer.Position = 0;
            var copy = HeadlessGame.Load(buffer);
            try
            {
                Assert.IsTrue(copy.RulesV70);
                copy.SetSpeed(2);
                var man = copy.GetSerf(helper.Index);
                var end = copy.GetFlag(far.Index);
                if (burn) man.CancelCarrierPromotion();
                for (int i = 0; i < 4000 && !Serves(man, end); i++) copy.Update();
                // With his house gone he is an ordinary man without a road and is taken on.
                Assert.IsTrue(Serves(man, end), burn ? "burnt" : "saved");
                Assert.AreEqual(!burn, man.IsResidenceCarrier);
                Assert.IsFalse(end.SerfRequested(Direction.Left));
            }
            finally { copy.Close(); }
        }
        s.Game.Close();
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(true)]
    [DataRow(false)]
    public void OneOfTwoCarriersTakesTheUnservedRoadWhereGoodsWait(bool current)
    {
        var s = new Scenario();
        s.Game.RulesV70 = current;
        s.AddCarrier(1);
        s.AddCarrier(2);
        Staff(s.RoadStart, Direction.Right);
        var junction = s.RoadStart.GetOtherEndFlag(Direction.Right);
        Staff(junction, Direction.Right);
        junction.Update();
        s.HouseFlag.Update();
        // Full, so that a carrier can only exchange his load here.
        for (int i = 0; i < 8; i++) Assert.IsTrue(junction.DropResource(Resource.Type.Plank, s.HouseFlag.Index));
        junction.Update();
        Assert.IsTrue(junction.IsScheduled(Direction.Right));
        var place = s.Game.Map.Move(s.Game.Map.Move(junction.Position, Direction.Right), Direction.Right);
        Assert.IsTrue(s.Game.PlaceFlag(place, s.Player));
        Assert.AreEqual(0u, junction.FreeTransporterCount(Direction.Right));
        s.RoadStart.Update();
        s.LoadBacklog(6);

        for (int i = 0; i < 1500; i++) s.Game.Update();
        Assert.AreEqual(current ? 1 : 0, MenOn(s.Game, junction, Direction.Right));
        Assert.AreEqual(current ? 1 : 2, MenOn(s.Game, s.RoadStart, Direction.Right));
        Assert.AreEqual(current, junction.GetOtherEndFlag(Direction.Right).ResourceCount != 0);
        s.Game.Close();
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void TheOnlyCarrierKeepsHisRoad()
    {
        var s = new Scenario();
        s.AddCarrier(1);
        var junction = s.RoadStart.GetOtherEndFlag(Direction.Right);
        Staff(junction, Direction.Right);
        junction.Update();
        s.HouseFlag.Update();
        for (int i = 0; i < 5; i++) Assert.IsTrue(junction.DropResource(Resource.Type.Plank, s.HouseFlag.Index));
        junction.Update();
        var place = s.Game.Map.Move(s.Game.Map.Move(junction.Position, Direction.Right), Direction.Right);
        Assert.IsTrue(s.Game.PlaceFlag(place, s.Player));
        for (int i = 0; i < 1500; i++) s.Game.Update();
        Assert.AreEqual(1, MenOn(s.Game, s.RoadStart, Direction.Right));
        Assert.AreEqual(0, MenOn(s.Game, junction, Direction.Right));
        s.Game.Close();
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void HelperGoesHomeWhenTheNextRoadIsDemolished()
    {
        var (s, helper, far) = HelperBesideASecondBusyRoad(true);
        s.RunUntil(() => helper.TryGetTransportAssignment(out var end, out _, out bool pending) && pending && end == s.HouseFlag);
        Assert.IsTrue(s.Game.DemolishRoad(s.Game.Map.MoveRight(s.HouseFlag.Position), s.Player));
        s.RunUntil(() => helper.IsResidentCarrierReady, maxUpdates: 10000);
        Assert.IsTrue(helper.BelongsToResidence(s.Residence));
        s.Game.Close();
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(2, true)]  // 9 steps
    [DataRow(3, false)] // 11 steps
    public void OnlyRoadsWithinReachAreTaken(int detour, bool taken)
    {
        // He stands at the house flag, the junction is the end of a road without a carrier.
        var s = new Scenario(residenceDetour: detour);
        var junction = s.RoadStart.GetOtherEndFlag(Direction.Right);
        s.RoadStart.TransporterToServe(Direction.Right);
        junction.TransporterToServe(Direction.Left);
        AddIdle(s, 20, junction, Direction.Down);
        Staff(junction, Direction.Down);
        AddWalker(s, 21, s.HouseFlag);
        for (int i = 0; i < 10; i++) s.Game.Update();
        Assert.AreEqual(taken, junction.SerfRequested(Direction.Left));
        if (taken) s.RunUntil(() => MenOn(s.Game, junction, Direction.Left) == 1);
        s.Game.Close();
    }
}
