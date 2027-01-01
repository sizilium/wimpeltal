using System.IO;
using System.Linq;
using Wimpeltal.AIStates;
using Wimpeltal.Network;
using Wimpeltal.Render;
using Wimpeltal.UI;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core
{
    [TestClass]
    public class CarrierPromotionTests
    {
        [TestMethod, TestCategory("HeadlessSmoke")]
        [DataRow(Resource.Type.Beer, false)]
        [DataRow(Resource.Type.Wheat, false)]
        [DataRow(Resource.Type.Beer, true)]
        [DataRow(Resource.Type.Wheat, true)]
        public void PairedCargoCanHandOverASecondOrderAtAJunction(Resource.Type good, bool jam)
        {
            var s = new Scenario();
            var carrier = s.AddCarrier(1, false);
            s.FinishResidence();
            Assert.IsTrue(carrier.TryQueueCarrierPromotion(s.Player, s.Residence));
            s.RunUntil(() => carrier.IsAdvancedCarrier && carrier.SerfState == Serf.State.Transporting);
            var from = s.RoadStart;
            var middle = from.GetOtherEndFlag(Direction.Right);
            if (jam)
            {
                middle.CompleteSerfRequest(Direction.Right);
                s.HouseFlag.CompleteSerfRequest(Direction.Left);
            }
            else s.RecruitResident();
            var inventory = middle.Building?.Inventory;
            uint before = inventory?.GetCountOf(good) ?? 0;
            Assert.IsTrue(from.DropResource(good, s.HouseFlag.Index));
            Assert.IsTrue(from.DropResource(good, jam ? s.HouseFlag.Index : middle.Index));
            s.RunUntil(() => carrier.CarriesPair);
            if (jam)
            {
                for (int i = 0; i < 8; i++) Assert.IsTrue(middle.DropResource(Resource.Type.Stone, from.Index));
                s.RunUntil(() => carrier.TransportedResource == Resource.Type.Stone);
                Assert.AreEqual(good, carrier.SecondGood);
                Assert.AreEqual(s.HouseFlag.Index, carrier.SecondDestination);
                using var buffer = new MemoryStream();
                GameSave.Write(buffer, s.Game);
                buffer.Position = 0;
                var copy = HeadlessGame.Load(buffer);
                try
                {
                    var returning = copy.GetSerf(carrier.Index);
                    Assert.AreEqual(Resource.Type.Stone, returning.TransportedResource);
                    Assert.AreEqual(good, returning.SecondGood);
                    Assert.AreEqual(s.HouseFlag.Index, returning.SecondDestination);
                }
                finally { copy.Close(); }
                Assert.AreEqual(1, Enumerable.Range(0, 8).Count(i => middle.GetResourceAtSlot(i) == good));
                s.RunUntil(() => carrier.SecondLoad == 0);
                Assert.IsTrue(Enumerable.Range(0, 8).Any(i => from.GetResourceAtSlot(i) == good &&
                    from.GetResourceDestinationAtSlot(i) == s.HouseFlag.Index));
            }
            else
            {
                s.RunUntil(() => middle.ResourceCount > 0);
                Assert.AreEqual(before + 1, inventory.GetCountOf(good));
                Assert.AreEqual(good, middle.GetResourceAtSlot(0));
                Assert.AreEqual(s.HouseFlag.Index, middle.GetResourceDestinationAtSlot(0));
            }
            s.Game.Close();
        }

        [TestMethod, TestCategory("HeadlessSmoke")]
        [DataRow(Resource.Type.Beer, true, true, 2)]
        [DataRow(Resource.Type.Wheat, true, true, 2)]
        [DataRow(Resource.Type.Beer, true, true, 1)]
        [DataRow(Resource.Type.Wheat, true, true, 1)]
        [DataRow(Resource.Type.Beer, true, false, 2)]
        [DataRow(Resource.Type.Wheat, true, false, 2)]
        [DataRow(Resource.Type.Beer, false, true, 2)]
        [DataRow(Resource.Type.Wheat, false, true, 2)]
        public void PairedCargoDeliversActualLoadAfterReload(Resource.Type good, bool current, bool trained, int items)
        {
            var s = new Scenario();
            s.Game.RulesV47 = current;
            var carrier = s.AddCarrier(1, false);
            s.FinishResidence();
            if (trained)
            {
                Assert.IsTrue(carrier.TryQueueCarrierPromotion(s.Player, s.Residence));
                s.RunUntil(() => carrier.IsAdvancedCarrier && carrier.SerfState == Serf.State.Transporting);
            }
            s.RecruitResident();
            var from = s.RoadStart;
            var end = from.GetOtherEndFlag(Direction.Right);
            var inventory = end.Building.Inventory;
            uint before = inventory.GetCountOf(good);
            for (int i = 0; i < items; i++) Assert.IsTrue(from.DropResource(good, end.Index));
            s.RunUntil(() => carrier.TransportedResource == good);
            int taken = current && trained ? items : 1;
            Assert.AreEqual(taken == 2, carrier.CarriesPair);
            Assert.AreEqual(items - taken, from.ResourceCount);
            if (taken == 2)
            {
                using var buffer = new MemoryStream();
                GameSave.Write(buffer, s.Game);
                buffer.Position = 0;
                var copy = HeadlessGame.Load(buffer);
                try
                {
                    Assert.IsTrue(copy.GetSerf(carrier.Index).CarriesPair);
                    var store = copy.GetInventory(inventory.Index);
                    copy.SetSpeed(2);
                    for (int n = 0; n < 1800 && store.GetCountOf(good) == before; n++) copy.Update();
                    Assert.AreEqual(before + 2, store.GetCountOf(good));
                    Assert.IsFalse(copy.GetSerf(carrier.Index).CarriesPair);
                }
                finally { copy.Close(); }
            }
            s.RunUntil(() => inventory.GetCountOf(good) > before);
            Assert.AreEqual(before + (uint)taken, inventory.GetCountOf(good));
            s.Game.Close();
        }

        [TestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public void QueuedCarrierWalksIntoResidenceAndReturnsToTheSameRoad(bool idle)
        {
            var scenario = new Scenario();
            var carrier = scenario.AddCarrier(1, idle);
            var house = scenario.Residence;

            Assert.IsNull(carrier.FindTrainingResidence(), "Unfinished houses cannot train.");
            scenario.FinishResidence();
            Assert.AreSame(house, carrier.FindTrainingResidence());
            Assert.IsTrue(carrier.TryQueueCarrierPromotion(scenario.Player, house));
            Assert.IsTrue(house.HasTrainingCarrier);
            Assert.IsFalse(carrier.IsAdvancedCarrier);

            bool entered = false;
            bool trainedInside = false;
            bool left = false;
            bool ignored = false;
            Assert.IsTrue(carrier.TakesCarrierClicks, "On its road section.");
            for (int i = 0; i < 5000; i++)
            {
                scenario.Game.Update();
                // Under way between road and house nothing can be ordered.
                Assert.AreEqual(carrier.SerfState is Serf.State.Transporting or Serf.State.Delivering
                    or Serf.State.IdleOnPath or Serf.State.WaitIdleOnPath, carrier.TakesCarrierClicks);
                ignored |= carrier.SerfState == Serf.State.Walking && !carrier.TakesCarrierClicks;
                entered |= carrier.Position == house.Position;
                trainedInside |= carrier.IsTrainingInside;
                left |= entered && carrier.Position == scenario.HouseFlag.Position && carrier.IsAdvancedCarrier;
                if (left && carrier.SerfState == Serf.State.Transporting && carrier.Position != scenario.HouseFlag.Position)
                    break;
            }

            Assert.IsTrue(ignored, "A carrier on the way must not take clicks.");
            Assert.IsTrue(entered && trainedInside && left, "The carrier must visibly enter and exit the house.");
            Assert.IsTrue(carrier.IsAdvancedCarrier);
            Assert.AreEqual(Serf.State.Transporting, carrier.SerfState);
            Assert.AreEqual(1u, scenario.RoadStart.FreeTransporterCount(Direction.Right));
            Assert.IsTrue(house.HasTrainingCarrier);

            int counter = carrier.Counter;
            int tick = scenario.Game.Tick;
            uint position = carrier.Position;
            for (int i = 0; i < 5; i++)
                scenario.Game.Update();
            Assert.AreEqual(position, carrier.Position, "Measure speed within a single walking animation.");
            Assert.AreEqual((scenario.Game.Tick - tick) * 8 / 5, counter - carrier.Counter);
        }

        [TestMethod]
        public void ResidenceSendsTemporaryCarrierAndKeepsThePermanentCarrierOnItsRoad()
        {
            var scenario = new Scenario();
            scenario.FinishResidence();
            Assert.AreEqual(CustomSprites.ResidenceIndex, RenderBuilding.GetResidenceSpriteIndex(scenario.Residence));
            var first = scenario.AddCarrier(1, idle: true);
            Assert.IsTrue(first.TryQueueCarrierPromotion(scenario.Player, scenario.Residence));
            Assert.AreSame(first, scenario.Residence.ResidenceOccupant);
            Assert.AreEqual(CustomSprites.ResidenceOccupiedIndex, RenderBuilding.GetResidenceSpriteIndex(scenario.Residence));
            scenario.RunUntil(() => first.IsAdvancedCarrier);

            var reserve = scenario.RecruitResident();
            scenario.RunUntil(() => scenario.Residence.ResidentCarrier == reserve.Index);
            Assert.IsTrue(reserve.IsTrainingInside);
            Assert.IsFalse(reserve.IsAdvancedCarrier);
            Assert.AreEqual(CustomSprites.ResidenceOccupiedIndex, RenderBuilding.GetResidenceSpriteIndex(scenario.Residence));

            scenario.LoadBacklog(8);
            scenario.RunUntil(() => reserve.SerfState == Serf.State.Transporting);
            Assert.AreEqual(2u, scenario.RoadStart.FreeTransporterCount(Direction.Right));
            Assert.AreEqual(reserve.Index, scenario.Residence.ResidentCarrier);
            Assert.IsFalse(reserve.IsResidentCarrierReady);
            Assert.AreEqual(CustomSprites.ResidenceOccupiedIndex, RenderBuilding.GetResidenceSpriteIndex(scenario.Residence));

            scenario.RunUntil(() => reserve.IsTrainingInside, maxUpdates: 10000);
            Assert.AreEqual(scenario.Residence.Position, reserve.Position);
            Assert.AreEqual(1u, scenario.RoadStart.FreeTransporterCount(Direction.Right));
            Assert.IsTrue(first.IsAdvancedCarrier);
            Assert.IsTrue(scenario.Residence.HasTrainingCarrier);
            Assert.IsTrue(reserve.IsResidentCarrierReady);
            Assert.AreEqual(CustomSprites.ResidenceOccupiedIndex, RenderBuilding.GetResidenceSpriteIndex(scenario.Residence));

            scenario.LoadBacklog(8);
            scenario.RunUntil(() => reserve.SerfState == Serf.State.Transporting);
            Assert.AreEqual(2u, scenario.RoadStart.FreeTransporterCount(Direction.Right));
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        [DataRow(true)]
        [DataRow(false)]
        public void RegularCarrierDoesNotRetireBecauseOfAHelper(bool current)
        {
            var s = new Scenario();
            s.Game.RulesV67 = current;
            s.FinishResidence();
            var regular = s.AddCarrier(1, idle: true);
            var helper = s.RecruitResident();
            s.RunUntil(() => helper.IsResidentCarrierReady);
            s.LoadBacklog(8);
            s.RunUntil(() => helper.SerfState == Serf.State.Transporting);
            s.Game.ReconcileRoadAssignments();
            Assert.IsTrue(helper.IsResidenceCarrier);
            Assert.AreEqual(!current, regular.CanLeaveCarrierRoad(s.RoadStart, Direction.Right));
            Assert.AreEqual(!current, regular.CanLeaveCarrierRoad(s.RoadStart.GetOtherEndFlag(Direction.Right), Direction.Left));
            if (!current) return;
            s.RunUntil(() => helper.IsResidentCarrierReady, maxUpdates: 10000);
            Assert.IsTrue(regular.TakesCarrierClicks);
            Assert.AreSame(s.Residence, regular.FindTrainingResidence());
            Assert.AreEqual(1u, s.RoadStart.FreeTransporterCount(Direction.Right));
        }

        [TestMethod, TestCategory("HeadlessSmoke")]
        [DataRow(true)]
        [DataRow(false)]
        public void TwoSavedHelpersKeepOnePermanentCarrierAndKeepTheLoad(bool current)
        {
            var s = new Scenario();
            s.Game.RulesV67 = current;
            s.FinishResidence();
            var secondHouse = s.Game.PlaceBuilding(s.Game.Map.MoveUpLeft(s.RoadStart.Position), Building.Type.Residence, s.Player);
            Assert.IsNotNull(secondHouse);
            for (int i = 0; i < 1500 && !secondHouse.IsDone; i++) secondHouse.BuildProgress();
            Assert.IsTrue(secondHouse.IsDone);
            var first = s.AddCarrier(1, helperHouse: s.Residence);
            var second = s.AddCarrier(2, helperHouse: secondHouse);
            s.Game.ReconcileRoadAssignments();
            s.Game.ReconcileRoadAssignments();
            Assert.AreEqual(2u, s.RoadStart.FreeTransporterCount(Direction.Right));
            Assert.AreEqual(!current, first.IsResidenceCarrier);
            Assert.IsTrue(second.IsResidenceCarrier);
            Assert.AreEqual(second.Index, secondHouse.ResidentCarrier);
            Assert.IsTrue(first.GetTransportedResource(out var good, out uint destination));
            Assert.AreEqual(Resource.Type.Plank, good);
            Assert.AreEqual(s.RoadStart.GetOtherEndFlag(Direction.Right).Index, destination);
            if (!current) return;
            Assert.AreEqual(0u, s.Residence.ResidentCarrier);
            Assert.IsFalse(first.IsAdvancedCarrier);
            Assert.IsTrue(first.TryQueueCarrierPromotion(s.Player, first.FindTrainingResidence()));
            Assert.IsFalse(second.TryQueueCarrierPromotion(s.Player, s.Residence));
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        public void WorkingReserveYieldsTheOnlyPlaceToTheAssignedRoadCarrier()
        {
            var scenario = new Scenario();
            scenario.FinishResidence();
            var roadCarrier = scenario.AddCarrier(1, idle: true);
            var house = scenario.Residence;
            var reserve = scenario.RecruitResident();
            scenario.RunUntil(() => reserve.IsResidentCarrierReady);
            Assert.AreSame(reserve, house.ResidenceOccupant);
            Assert.AreEqual(CustomSprites.ResidenceIndex, RenderBuilding.GetResidenceSpriteIndex(house));
            Assert.IsTrue(reserve.IsAdvancedCarrier);

            scenario.LoadBacklog(8);
            scenario.RunUntil(() => reserve.SerfState == Serf.State.Transporting);
            Assert.AreEqual(PopupBox.CarrierStatus.FastHelper, PopupBox.GetCarrierStatus(reserve, true));
            Assert.AreEqual(PopupBox.CarrierStatus.Available, PopupBox.GetCarrierStatus(roadCarrier, true));
            Assert.AreEqual(PopupBox.CarrierStatus.Unavailable, PopupBox.GetCarrierStatus(roadCarrier, false));
            Assert.IsTrue(roadCarrier.TryQueueCarrierPromotion(scenario.Player, house));
            Assert.AreSame(roadCarrier, house.ResidenceOccupant);
            Assert.IsFalse(reserve.IsAdvancedCarrier);
            Assert.AreEqual(PopupBox.CarrierStatus.Helper, PopupBox.GetCarrierStatus(reserve, true));
            Assert.AreEqual(PopupBox.CarrierStatus.Training, PopupBox.GetCarrierStatus(roadCarrier, true));
            scenario.RunUntil(() => roadCarrier.IsTrainingInside);
            scenario.Game.ReconcileRoadAssignments();
            Assert.IsTrue(reserve.IsResidenceCarrier, "Training does not make the road vacant.");
            scenario.RunUntil(() => roadCarrier.IsAdvancedCarrier);
            Assert.AreEqual(PopupBox.CarrierStatus.Advanced, PopupBox.GetCarrierStatus(roadCarrier, true));
            Assert.AreEqual(1, scenario.Game.GetPlayerSerfs(scenario.Player).Count(carrier => carrier.IsAdvancedCarrier));

            roadCarrier.CancelCarrierPromotion();
            Assert.AreSame(reserve, house.ResidenceOccupant);
            Assert.AreEqual(CustomSprites.ResidenceIndex, RenderBuilding.GetResidenceSpriteIndex(house));
            Assert.IsTrue(reserve.IsAdvancedCarrier);
            Assert.AreEqual(1, scenario.Game.GetPlayerSerfs(scenario.Player).Count(carrier => carrier.IsAdvancedCarrier));
        }

        // The resident waits on the house flag, the trained carrier needs that flag to leave.
        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        [DataRow(true)]
        [DataRow(false)]
        public void TrainedCarrierAndArrivingResidentNeverBlockTheDoor(bool rules)
        {
            var scenario = new Scenario();
            var game = scenario.Game;
            game.TransportRulesV9 = rules;
            scenario.FinishResidence();
            var carrier = scenario.AddCarrier(1, idle: true);
            var resident = scenario.RecruitResident();
            scenario.RunUntil(() => resident.IsResidentCarrierReady);
            scenario.LoadBacklog(8);
            scenario.RunUntil(() => resident.SerfState == Serf.State.Transporting);
            Assert.IsTrue(carrier.TryQueueCarrierPromotion(scenario.Player, scenario.Residence));
            scenario.RunUntil(() => carrier.IsTrainingInside);
            // Keep the lesson going until the resident is back at the door.
            var data = (SerfState)typeof(Serf).GetField("state", System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic).GetValue(carrier);
            data.Counter = 1_000_000;
            scenario.RunUntil(() => resident.Position == scenario.HouseFlag.Position, maxUpdates: 20000);
            data.Counter = 0;
            for (int i = 0; i < 3000; ++i) game.Update();
            Assert.AreEqual(!rules, carrier.IsTrainingInside);
            Assert.AreEqual(rules, resident.IsTrainingInside);
            if (!rules) return;
            Assert.IsTrue(carrier.IsAdvancedCarrier);
            Assert.AreEqual(1u, scenario.RoadStart.FreeTransporterCount(Direction.Right));
            Assert.IsFalse(game.Map.HasSerf(scenario.Residence.Position));
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        public void ResidentStillJoinsReservedRoadAfterTransportReset()
        {
            var scenario = new Scenario();
            scenario.FinishResidence();
            scenario.AddCarrier(1, idle: true);
            var reserve = scenario.RecruitResident();
            scenario.RunUntil(() => reserve.IsResidentCarrierReady);
            Assert.IsTrue(reserve.TryDispatchResidentCarrier(scenario.RoadStart, Direction.Right));
            scenario.RoadStart.SetRoadRequest(Direction.Right, true);
            scenario.RoadStart.GetOtherEndFlag(Direction.Right).SetRoadRequest(Direction.Left, true);
            scenario.LoadBacklog(8);
            scenario.RunUntil(() => reserve.SerfState == Serf.State.Walking &&
                reserve.WalkingDestination == scenario.RoadStart.Index &&
                reserve.Position == scenario.Game.GetFlag(reserve.WalkingDestination).Position);
            reserve.ResetTransport(scenario.Game.GetFlag(reserve.WalkingDestination));
            Assert.AreEqual(0u, reserve.WalkingDestination);
            scenario.RunUntil(() => reserve.SerfState == Serf.State.Transporting);
            Assert.AreEqual(2u, scenario.RoadStart.FreeTransporterCount(Direction.Right));
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        [DataRow(true)]
        [DataRow(false)]
        public void ReturningResidentTakesNewWorkWithoutGoingInside(bool rules)
        {
            var scenario = new Scenario();
            scenario.Game.RulesV39 = rules;
            scenario.Game.RulesV70 = rules;
            scenario.FinishResidence();
            scenario.AddCarrier(1, idle: true);
            var reserve = scenario.RecruitResident();
            scenario.RunUntil(() => reserve.IsResidentCarrierReady);
            scenario.LoadBacklog(8);
            scenario.RunUntil(() => reserve.SerfState == Serf.State.Transporting);
            scenario.RunUntil(() => reserve.SerfState == Serf.State.Walking, maxUpdates: 10000);
            Assert.AreEqual(1u, scenario.RoadStart.FreeTransporterCount(Direction.Right));

            scenario.LoadBacklog(8);
            bool inside = false;
            scenario.RunUntil(() =>
            {
                inside |= reserve.IsTrainingInside;
                return inside || reserve.SerfState == Serf.State.Transporting;
            }, maxUpdates: 10000);
            Assert.AreEqual(!rules, inside);
            if (rules) Assert.AreEqual(2u, scenario.RoadStart.FreeTransporterCount(Direction.Right));
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        public void ReturningResidentWalksOnWhenTheNewRoadIsFarFromHim()
        {
            var scenario = new Scenario();
            scenario.Game.RulesV39 = true;
            scenario.FinishResidence();
            scenario.AddCarrier(1, idle: true);
            var reserve = scenario.RecruitResident();
            scenario.RunUntil(() => reserve.IsResidentCarrierReady);
            var near = scenario.AddFlag(4, 22);
            var far = scenario.AddFlag(5, 27);
            scenario.Connect(scenario.HouseFlag, near);
            scenario.Connect(near, far);
            scenario.HouseFlag.CompleteSerfRequest(Direction.Right);
            near.CompleteSerfRequest(Direction.Left);
            near.CompleteSerfRequest(Direction.Right);
            far.CompleteSerfRequest(Direction.Left);
            scenario.LoadBacklog(8);
            scenario.RunUntil(() => reserve.SerfState == Serf.State.Transporting);
            scenario.RunUntil(() => reserve.SerfState == Serf.State.Walking, maxUpdates: 10000);
            for (int i = 0; i < 8; i++) Assert.IsTrue(near.DropResource(Resource.Type.Plank, far.Index));

            uint place = uint.MaxValue;
            int stands = 0;
            for (int i = 0; i < 3000 && reserve.SerfState == Serf.State.Walking && !reserve.IsTrainingInside; i++)
            {
                scenario.Game.Update();
                stands = reserve.Position == place ? stands + 1 : 0;
                place = reserve.Position;
                Assert.IsTrue(stands < 500, "He stands still on a flag.");
            }
        }

        [TestMethod]
        public void ResidenceSupportsOneAdvancedCarrierAndDemolitionReleasesIt()
        {
            var scenario = new Scenario();
            scenario.FinishResidence();
            var first = scenario.AddCarrier(1, idle: true);
            Assert.IsTrue(first.TryQueueCarrierPromotion(scenario.Player, scenario.Residence));
            scenario.RunUntil(() => first.IsAdvancedCarrier && !first.IsWaitingForTraining &&
                first.SerfState == Serf.State.Transporting);

            var second = scenario.AddCarrier(2);
            Assert.IsFalse(second.TryQueueCarrierPromotion(scenario.Player, scenario.Residence));
            var resident = scenario.RecruitResident();
            scenario.RunUntil(() => resident.IsResidentCarrierReady);
            Assert.IsFalse(resident.IsAdvancedCarrier);
            Assert.AreEqual(1, scenario.Game.GetPlayerSerfs(scenario.Player).Count(serf => serf.IsAdvancedCarrier));

            uint assignedCarriers = scenario.RoadStart.FreeTransporterCount(Direction.Right);
            Assert.IsTrue(scenario.Game.DemolishBuilding(scenario.Residence.Position, scenario.Player));
            Assert.AreEqual(0, scenario.Game.GetPlayerSerfs(scenario.Player).Count(serf => serf.IsAdvancedCarrier));
            Assert.AreEqual(assignedCarriers, scenario.RoadStart.FreeTransporterCount(Direction.Right));
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        public void RoadWithoutItsRecordedTransporterGetsANewOneAfterLoading()
        {
            var scenario = new Scenario();
            scenario.FinishResidence();
            scenario.RecruitResident();
            var road = scenario.RoadStart;
            var end = road.GetOtherEndFlag(Direction.Right);
            Assert.AreEqual(1u, road.FreeTransporterCount(Direction.Right));

            string path = Path.Combine(Path.GetTempPath(), $"wimpeltal-road-assignments-{System.Guid.NewGuid():N}.save");
            try
            {
                Assert.IsTrue(GameStore.Instance.Save(path, scenario.Game));
                var loaded = HeadlessGame.Load(path);
                var from = loaded.GetFlag(road.Index);
                var to = loaded.GetFlag(end.Index);
                Assert.AreEqual(0u, from.FreeTransporterCount(Direction.Right));
                Assert.AreEqual(0u, to.FreeTransporterCount(Direction.Left));

                for (int i = 0; i < 1500 && from.FreeTransporterCount(Direction.Right) == 0; ++i)
                    loaded.Update();

                Assert.AreEqual(1u, from.FreeTransporterCount(Direction.Right));
                Assert.AreEqual(1u, to.FreeTransporterCount(Direction.Left));
            }
            finally
            {
                File.Delete(path);
            }
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        public void RoadAssignmentRestoresBothEndsFromTheIdleCarrier()
        {
            var scenario = new Scenario();
            var carrier = scenario.AddCarrier(1, idle: true);
            var from = scenario.RoadStart;
            var to = from.GetOtherEndFlag(Direction.Right);
            from.SetRoadTransporters(Direction.Right, 0);
            to.SetRoadTransporters(Direction.Left, 2);
            from.SetRoadRequest(Direction.Right, true);
            to.SetRoadRequest(Direction.Left, true);

            Assert.IsTrue(carrier.TryGetTransportAssignment(out _, out _, out _));
            scenario.Game.ReconcileRoadAssignments();

            Assert.AreEqual(1u, from.FreeTransporterCount(Direction.Right));
            Assert.AreEqual(1u, to.FreeTransporterCount(Direction.Left));
            Assert.IsTrue(from.HasTransporter(Direction.Right));
            Assert.IsTrue(to.HasTransporter(Direction.Left));
            Assert.IsFalse(from.SerfRequested(Direction.Right));
            Assert.IsFalse(to.SerfRequested(Direction.Left));
        }

        [TestMethod]
        [DataRow(Resource.Type.Bow)]
        [DataRow(Resource.Type.ArrowBundle)]
        public void ArcheryCargoUsesItsOwnTransportPriority(Resource.Type first)
        {
            var scenario = new Scenario();
            var flag = scenario.RoadStart;
            var player = scenario.Player;
            player.MoveTransportItemPriority(true, true, player.GetFlagPriorities(), first);
            Assert.AreEqual(first, player.TransportOrder().First());
            flag.Update();
            foreach (var type in new[] { Resource.Type.Plank, Resource.Type.Sword, Resource.Type.Bow, Resource.Type.ArrowBundle })
                Assert.IsTrue(flag.DropResource(type, flag.GetOtherEndFlag(Direction.Right).Index));
            flag.Update();
            Assert.IsTrue(flag.IsScheduled(Direction.Right));
            Resource.Type pickedUp = Resource.Type.None;
            uint destination = 0;
            Assert.IsTrue(flag.PickUpResource(flag.ScheduledSlot(Direction.Right), ref pickedUp, ref destination));
            Assert.AreEqual(first, pickedUp);
            scenario.Game.Close();
        }

        [TestMethod]
        public void WaitingCargoGetsAPickupDespiteContinuousHigherPriorityCargo()
        {
            var scenario = new Scenario();
            var flag = scenario.RoadStart;
            var end = flag.GetOtherEndFlag(Direction.Right);
            var waiting = Resource.Type.GoldBar;
            var higher = System.Enum.GetValues<Resource.Type>()
                .Where(type => type > Resource.Type.None && type < Resource.Type.GroupFood)
                .MaxBy(scenario.Player.GetFlagPriority);
            Assert.IsTrue(scenario.Player.GetFlagPriority(higher) > scenario.Player.GetFlagPriority(waiting));
            Assert.IsTrue(flag.DropResource(waiting, end.Index));
            Assert.IsTrue(flag.DropResource(higher, end.Index));
            flag.Update();

            for (int i = 0; i < 10; ++i)
            {
                Resource.Type pickedUp = Resource.Type.None;
                uint destination = 0;
                Assert.IsTrue(flag.PickUpResource(flag.ScheduledSlot(Direction.Right), ref pickedUp, ref destination));
                if (pickedUp == waiting)
                    return;

                flag.PrioritizePickup(Direction.Right, scenario.Player, pickedUp: true);
                Assert.IsTrue(flag.DropResource(higher, end.Index));
                flag.Update();
            }

            Assert.Fail("Continuous higher-priority cargo starved the waiting gold bar.");
        }

        [TestMethod]
        public void AiOnlyConsidersOverloadedRoads()
        {
            var scenario = new Scenario();
            var carrier = scenario.AddCarrier(1);

            Assert.IsFalse(AIStateCheckNeededBuilding.GetOverloadedCarriers(scenario.Game, scenario.Player).Any());
            scenario.LoadBacklog();
            Assert.AreSame(carrier, AIStateCheckNeededBuilding.GetOverloadedCarriers(scenario.Game, scenario.Player).Single().Carrier);
        }

        [TestMethod]
        public void ReservationIsExclusiveAndSurvivesSaving()
        {
            var scenario = new Scenario();
            scenario.FinishResidence();
            var first = scenario.AddCarrier(1);
            var second = scenario.AddCarrier(2);
            var house = scenario.Residence;
            var action = UserActionData.CreatePromoteCarrierUserAction(1, scenario.Game, first.Index, house.Index);

            Assert.AreEqual(ResponseType.Ok, action.ApplyToGame(scenario.Game, scenario.Player.Index));
            Assert.IsNull(second.FindTrainingResidence());
            Assert.AreEqual(PopupBox.CarrierStatus.NoHouse, PopupBox.GetCarrierStatus(second, true));
            Assert.IsFalse(second.TryQueueCarrierPromotion(scenario.Player, house));

            using var stream = new MemoryStream();
            using (var writer = new StreamWriter(stream, leaveOpen: true))
            {
                var sections = new SaveWriterTextSection("game", 0);
                first.WriteTo(sections.AddSection("serf", first.Index));
                house.WriteTo(sections.AddSection("building", house.Index));
                Assert.IsTrue(sections.Write(writer));
            }

            first.CancelCarrierPromotion();
            Assert.IsFalse(house.HasTrainingCarrier);
            stream.Position = 0;
            using var reader = new StreamReader(stream);
            var save = new SaveReaderTextFile(reader);
            foreach (var section in save.GetSections("building"))
                house.ReadFrom(section);
            foreach (var section in save.GetSections("serf"))
                first.ReadFrom(section);

            Assert.IsTrue(first.IsWaitingForTraining);
            Assert.IsTrue(house.HasTrainingCarrier);
            Assert.IsFalse(second.TryQueueCarrierPromotion(scenario.Player, house));
            scenario.Game.DeleteSerf(first);
            Assert.IsFalse(house.HasTrainingCarrier);
            Assert.IsTrue(second.TryQueueCarrierPromotion(scenario.Player, house));
        }

        [TestMethod]
        public void DisconnectedAndForeignResidencesDoNotOfferAPlace()
        {
            var scenario = new Scenario(connectResidence: false);
            scenario.FinishResidence();
            var carrier = scenario.AddCarrier(1);
            scenario.LoadBacklog();
            Assert.IsNull(carrier.FindTrainingResidence());
            Assert.IsFalse(carrier.TryQueueCarrierPromotion(scenario.Player, scenario.Residence));

            scenario.ConnectResidence();
            scenario.Residence.Player = 1;
            Assert.IsFalse(carrier.TryQueueCarrierPromotion(scenario.Player, scenario.Residence));
        }

        [TestMethod]
        [DataRow(2, true)]
        [DataRow(3, false)]
        public void ResidentDispatchCountsRoadTilesIncludingDetours(int detour, bool dispatched)
        {
            var scenario = new Scenario(residenceDetour: detour);
            scenario.FinishResidence();
            var resident = scenario.RecruitResident();
            scenario.RunUntil(() => resident.IsResidentCarrierReady);

            var entrance = scenario.RoadStart.GetOtherEndFlag(Direction.Right);
            Assert.AreEqual(5, scenario.Game.Map.Distance(scenario.HouseFlag.Position, entrance.Position));
            Assert.AreEqual(dispatched, resident.TryDispatchResidentCarrier(entrance, Direction.Left));
            Assert.AreEqual(!dispatched, resident.IsResidentCarrierReady);
        }

        internal sealed class Scenario
        {
            internal Game Game { get; }
            internal Player Player { get; }
            internal Building Residence { get; }
            internal Flag RoadStart { get; }
            internal Flag HouseFlag { get; }

            readonly Flag junction;
            readonly int residenceDetour;
            Map Map => Game.Map;

            internal Scenario(bool connectResidence = true, int residenceDetour = 0)
            {
                this.residenceDetour = residenceDetour;
                var map = new Map(new MapGeometry(3), null);
                map.InitTiles(new FlatGrassMapGenerator(map));
                for (uint x = 4; x < 26; x++)
                    for (uint y = 4; y < 22; y++)
                        map.SetOwner(map.Position(x, y), 0);

                Game = new Game(map);
                Player = Game.Players.GetOrInsert(0);
                Game.CreateBuilding(0);
                Game.CreateFlag(0);
                Game.CreateSerf(0);
                RoadStart = AddFlag(1, 8);
                junction = AddFlag(2, 12);
                HouseFlag = AddFlag(3, 17);
                Connect(RoadStart, junction);
                if (connectResidence)
                    ConnectResidence();

                Residence = Game.PlaceBuilding(Map.MoveUpLeft(HouseFlag.Position), Building.Type.Residence, Player);
                Assert.IsNotNull(Residence);
                RoadStart.CompleteSerfRequest(Direction.Right);
                junction.CompleteSerfRequest(Direction.Left);
            }

            internal void LoadBacklog()
            {
                RoadStart.Update();
                junction.Update();
                LoadBacklog(Serf.OverloadedRoadBacklog);
            }

            internal void LoadBacklog(int count)
            {
                for (int n = 0; n < count; n++)
                    Assert.IsTrue(RoadStart.DropResource(Resource.Type.Plank, junction.Index));
                RoadStart.Update();
                Assert.AreEqual(count, RoadStart.GetRoadBacklog(Direction.Right));
            }

            internal void RunUntil(System.Func<bool> done, int maxUpdates = 5000)
            {
                for (int i = 0; i < maxUpdates && !done(); ++i)
                    Game.Update();
                Assert.IsTrue(done());
            }

            internal Serf RecruitResident()
            {
                junction.CompleteSerfRequest(residenceDetour == 0 ? Direction.Right : Direction.Down);
                HouseFlag.CompleteSerfRequest(residenceDetour == 0 ? Direction.Left : Direction.Down);
                var stock = Game.PlaceBuilding(Map.MoveUpLeft(junction.Position), Building.Type.Stock, Player);
                Assert.IsNotNull(stock);
                for (int i = 0; i < 1500 && !stock.IsDone; ++i)
                    stock.BuildProgress();
                Assert.IsTrue(stock.IsDone);
                RunUntil(() => stock.HasInventory());
                junction.SetHasInventory();
                junction.SetAcceptsResources(true);
                junction.SetAcceptsSerfs(true);
                return stock.Inventory.SpawnSerfGeneric();
            }

            internal void ConnectResidence() => Connect(junction, HouseFlag, residenceDetour);

            internal void FinishResidence()
            {
                var cost = Building.ConstructionInfos[(int)Building.Type.Residence];
                Assert.AreEqual(2u, cost.Planks);
                Assert.AreEqual(1u, cost.Stones);
                for (int n = 0; n < 8 * cost.Materials.Length; n++)
                    Residence.BuildProgress();
                Assert.IsTrue(Residence.IsDone);
            }

            internal Flag AddFlag(int index, uint x)
            {
                var flag = Game.CreateFlag(index);
                flag.Player = Player.Index;
                flag.Position = Map.Position(x, 10);
                Map.SetObject(flag.Position, Map.Object.Flag, index);
                return flag;
            }

            internal void Connect(Flag source, Flag destination, int detour = 0)
            {
                var road = new Road();
                road.Start(source.Position);
                int width = Map.DistanceX(source.Position, destination.Position);
                var directions = Enumerable.Repeat(Direction.Down, detour)
                    .Concat(Enumerable.Repeat(Direction.Right, width)).Concat(Enumerable.Repeat(Direction.Up, detour));
                uint tile = source.Position;
                foreach (var direction in directions)
                {
                    road.Extend(Map, direction);
                    Map.AddPath(tile, direction);
                    tile = Map.Move(tile, direction);
                    Map.AddPath(tile, direction.Reverse());
                }
                Assert.AreEqual(destination.Position, tile);
                source.LinkWithFlag(destination, false, road.Last.Reverse(), detour == 0 ? Direction.Right : Direction.Down, road);
            }

            internal Serf AddCarrier(int index, bool idle = false, Building helperHouse = null)
            {
                var carrier = Game.CreateSerf(index);
                var start = idle ? Map.MoveLeft(junction.Position)
                    : index == 1 ? RoadStart.Position : Map.MoveRight(RoadStart.Position);
                var key = $"serf {index}";
                var data = new ConfigFile();
                data.SetValue(key, "type", ((int)Serf.Type.Transporter).ToString());
                data.SetValue(key, "owner", "0");
                data.SetValue(key, "animation", "4");
                data.SetValue(key, "counter", "0");
                data.SetValue(key, "pos", $"{Map.PositionColumn(start)},{Map.PositionRow(start)}");
                if (idle)
                {
                    data.SetValue(key, "state.tick", "250"); // Right minus six, stored as a byte.
                    data.SetValue(key, "state", ((int)Serf.State.IdleOnPath).ToString());
                    data.SetValue(key, "state.rev_dir", ((int)Direction.Left).ToString());
                    data.SetValue(key, "state.flag", junction.Index.ToString());
                    data.SetValue(key, "state.field_e", "0");
                    Map.SetIdleSerf(start);
                }
                else
                {
                    data.SetValue(key, "state.tick", "0");
                    data.SetValue(key, "state", ((int)Serf.State.Transporting).ToString());
                    data.SetValue(key, "state.res", "-1");
                    data.SetValue(key, "state.dest", "0");
                    data.SetValue(key, "state.dir", ((int)Direction.Right).ToString());
                    data.SetValue(key, "state.dir1", "0");
                    data.SetValue(key, "state.wait_counter", "0");
                    Map.SetSerfIndex(start, index);
                }
                if (helperHouse != null)
                {
                    data.SetValue(key, "carrier.training_stage", (int)CarrierStage.ResidentWorking);
                    data.SetValue(key, "carrier.house", helperHouse.Index);
                    data.SetValue(key, "carrier.road_flag", RoadStart.Index);
                    data.SetValue(key, "carrier.road_end", junction.Index);
                    data.SetValue(key, "carrier.road_direction", (int)Direction.Right);
                    data.SetValue(key, "carrier.walk_remainder", 0);
                    data.SetValue(key, "state.res", (int)Resource.Type.Plank);
                    data.SetValue(key, "state.dest", junction.Index);
                    helperHouse.SetResidentCarrier(carrier.Index);
                }
                carrier.ReadFrom(new SaveReaderTextSection(data, key));
                return carrier;
            }
        }
    }
}

