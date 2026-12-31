using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Wimpeltal.Network;

namespace Wimpeltal.Test.Core;

public partial class MilitaryPatrolTests
{
    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(false)]
    [DataRow(true)]
    public void AttackerClearsLoadedCarrierFromGuardedGate(bool modern)
    {
        var scene = new Scenario();
        var game = scene.Game;
        try
        {
            game.RulesV56 = modern;
            scene.Defender.SetLowKnightOccupation();
            var hut = scene.AddTower(29, 24, 1, Building.Type.Hut);
            game.GetSerf(hut.FirstKnight).SerfType = Serf.Type.Knight4;
            game.RandomInt(); // This draw leaves the gate standing for the next porter.
            scene.LinkToCastle(hut);
            var gate = game.GetFlag(hut.FlagIndex);
            var castle = game.GetFlag(scene.Castle.FlagIndex);
            castle.CompleteSerfRequest(Direction.Right);
            gate.CompleteSerfRequest(Direction.Left);
            hut.StockInit(1, Resource.Type.GoldBar, 1);
            Assert.IsTrue(hut.AddRequestedResource(Resource.Type.GoldBar, false));
            game.AddGoldTotal(1);
            uint gold = game.GoldTotal;

            // The carrier approaches from the left. He is still on his last
            // step to the flag when the attacker on the right needs that tile.
            var carrier = AddLoadedCarrier(scene, scene.Map.MoveLeft(gate.Position), Direction.Right, gate);
            var right = scene.Map.MoveRight(gate.Position);
            var knight = scene.AddAttacker(hut, scene.Map.MoveRight(right));
            int drops = 0;
            game.GoodsDropped += (tile, _, first, second) =>
            {
                ++drops;
                Assert.AreEqual(gate.Position, tile);
                Assert.AreEqual(Resource.Type.GoldBar, first);
                Assert.AreEqual(Resource.Type.None, second);
            };
            if (modern && Environment.GetEnvironmentVariable("WIMPELTAL_FLIGHT_SAVE") is { } file)
                Assert.IsTrue(GameStore.Instance.Save(file, game));

            scene.Advance(5, () => carrier.Position == gate.Position);
            Assert.AreEqual(gate.Position, carrier.Position);
            Assert.AreEqual(right, knight.Position);
            Assert.AreEqual(Resource.Type.GoldBar, carrier.GetHeldResource(out _));
            scene.Advance(5, () => knight.Position != right || carrier.Position != gate.Position);
            if (!modern)
            {
                Assert.AreEqual(right, knight.Position);
                Assert.AreEqual(gate.Position, carrier.Position);
                Assert.AreEqual(0, drops);
                scene.Advance(10, () => hut.GetResourceCountInStock(1) != 0);
                Assert.AreEqual(1u, hut.GetResourceCountInStock(1));
                return;
            }
            Assert.AreEqual(gate.Position, knight.Position);
            Assert.AreEqual(knight.Index, scene.Map.GetSerfIndex(gate.Position));
            Assert.AreNotEqual(gate.Position, carrier.Position);
            Assert.AreNotEqual(right, carrier.Position);
            Assert.AreEqual(carrier.Index, scene.Map.GetSerfIndex(carrier.Position));
            Assert.AreEqual(Resource.Type.None, carrier.GetHeldResource(out _));
            Assert.AreEqual(1, drops);
            Assert.AreEqual(1u, hut.GetRequestedInStock(1));
            Assert.AreEqual(0u, hut.GetResourceCountInStock(1));
            Assert.AreEqual(gold, game.GoldTotal);
            Assert.AreEqual(1, gate.ResourceCount);
            Assert.AreEqual(Resource.Type.GoldBar, gate.GetResourceAtSlot(0));
            Assert.AreEqual(gate.Index, gate.GetResourceDestinationAtSlot(0));
            Assert.AreEqual(0u, castle.FreeTransporterCount(Direction.Right));
            Assert.AreEqual(0u, gate.FreeTransporterCount(Direction.Left));
            var loaded = ReloadGame(game);
            try
            {
                Assert.AreEqual(carrier.Position, loaded.GetSerf(carrier.Index).Position);
                Assert.AreEqual(gate.Index, loaded.GetFlag(gate.Index).GetResourceDestinationAtSlot(0));
                Assert.AreEqual(Resource.Type.GoldBar, loaded.GetFlag(gate.Index).GetResourceAtSlot(0));
                Assert.AreEqual(gold, loaded.GoldTotal);
                var attacker = loaded.GetSerf(knight.Index);
                loaded.SetSpeed(10);
                for (int i = 0; i < 500 && attacker.SerfState != Serf.State.KnightAttacking; ++i)
                    loaded.Update();
                Assert.AreEqual(Serf.State.KnightAttacking, attacker.SerfState);
            }
            finally { loaded.Close(); }
            scene.Advance(40, () => knight.SerfState == Serf.State.KnightAttacking);
            Assert.AreEqual(Serf.State.KnightAttacking, knight.SerfState);
            Assert.AreEqual(1, drops);
            scene.Advance(120, () => hut.GetResourceCountInStock(1) != 0);
            Assert.AreEqual(scene.Defender.Index, hut.Player);
            Assert.AreEqual(1u, hut.GetResourceCountInStock(1));
            Assert.AreEqual(0u, hut.GetRequestedInStock(1));
            Assert.AreEqual(gold, game.GoldTotal);
        }
        finally { game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void AttackerAlsoClearsTheApproachBeforeTheGate()
    {
        var scene = new Scenario();
        var game = scene.Game;
        try
        {
            scene.Defender.SetLowKnightOccupation();
            var hut = scene.AddTower(29, 24, 1, Building.Type.Hut);
            scene.LinkToCastle(hut);
            var gate = game.GetFlag(hut.FlagIndex);
            var castle = game.GetFlag(scene.Castle.FlagIndex);
            castle.CompleteSerfRequest(Direction.Right);
            gate.CompleteSerfRequest(Direction.Left);
            game.AddGoldTotal(1);
            var carrier = AddLoadedCarrier(scene, scene.Map.MoveLeft(gate.Position), Direction.Left, castle);
            var crossing = scene.Map.Position(28, 25);
            var knight = scene.AddAttacker(hut, scene.Map.Position(26, 25));
            scene.Advance(5, () => carrier.Position == crossing);
            Assert.AreEqual(crossing, carrier.Position);
            Assert.AreEqual(scene.Map.MoveLeft(crossing), knight.Position);
            scene.Advance(5, () => knight.Position != scene.Map.MoveLeft(crossing));
            Assert.AreEqual(crossing, knight.Position);
            Assert.AreNotEqual(25u, scene.Map.PositionRow(carrier.Position));
            Assert.AreEqual(Resource.Type.None, carrier.GetHeldResource(out _));
            Assert.AreEqual(Resource.Type.GoldBar, gate.GetResourceAtSlot(0));
            Assert.AreEqual(castle.Index, gate.GetResourceDestinationAtSlot(0));
        }
        finally { game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(0)]
    [DataRow(1)]
    public void FleeingCarrierKeepsBothOrdersWhenNearFlagIsBusy(int free)
    {
        var scene = new Scenario();
        var game = scene.Game;
        try
        {
            var hut = scene.AddTower(29, 24, 1, Building.Type.Hut);
            scene.LinkToCastle(hut);
            var gate = game.GetFlag(hut.FlagIndex);
            var castle = game.GetFlag(scene.Castle.FlagIndex);
            castle.CompleteSerfRequest(Direction.Right);
            gate.CompleteSerfRequest(Direction.Left);
            while (gate.FreeSlots > free)
                Assert.IsTrue(gate.DropResource(Resource.Type.Stone, gate.Index));
            var crossing = scene.Map.Position(28, 25);
            var carrier = AddLoadedCarrier(scene, crossing, Direction.Left, castle, gate);
            var knight = scene.AddAttacker(hut, scene.Map.MoveLeft(crossing));
            game.Update();
            Assert.AreEqual(crossing, knight.Position);
            Assert.AreEqual(Resource.Type.None, carrier.GetHeldResource(out _));
            Assert.AreEqual(Resource.Type.None, carrier.SecondGood);
            Assert.AreEqual(0, gate.FreeSlots);
            Assert.AreEqual(2 - free, castle.ResourceCount);
            var first = free == 0 ? castle : gate;
            Assert.AreEqual(Resource.Type.Beer, first.GetResourceAtSlot(free == 0 ? 0 : first.ResourceCount - 1));
            Assert.AreEqual(castle.Index, first.GetResourceDestinationAtSlot(free == 0 ? 0 : first.ResourceCount - 1));
            Assert.AreEqual(Resource.Type.Beer, castle.GetResourceAtSlot(1 - free));
            Assert.AreEqual(gate.Index, castle.GetResourceDestinationAtSlot(1 - free));
        }
        finally { game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(true)]
    [DataRow(false)]
    public void CarrierKeepsGoldForAnAllyOrAKnightWithoutAnAssault(bool ally)
    {
        var scene = new Scenario(coop: true);
        var game = scene.Game;
        try
        {
            var target = scene.AddTower(32, 24, 1, Building.Type.Hut, scene.Invader);
            var crossing = scene.Map.Position(28, 25);
            var carrier = AddLoadedCarrier(scene, crossing, Direction.Left, game.GetFlag(scene.Castle.FlagIndex));
            var owner = ally ? game.GetPlayer(1) : scene.Invader;
            var knight = scene.AddAttacker(target, scene.Map.MoveLeft(crossing), owner: owner);
            Assert.AreEqual(ally, game.AreAllies(knight.Player, carrier.Player));
            Assert.AreEqual(ally, knight.ActiveAssault != null);
            game.Update();
            Assert.AreNotEqual(crossing, knight.Position);
            Assert.AreEqual(crossing, carrier.Position);
            Assert.AreEqual(Resource.Type.GoldBar, carrier.GetHeldResource(out _));
        }
        finally { game.Close(); }
    }

    static Serf AddLoadedCarrier(Scenario scene, uint tile, Direction heading, Flag destination, Flag second = null)
    {
        var carrier = scene.Game.CreateSerf();
        var section = $"serf {carrier.Index}";
        var data = new ConfigFile();
        void Set(string key, long value) => data.SetValue(section, key, FormattableString.Invariant($"{value}"));
        Set("type", (int)Serf.Type.Transporter);
        Set("owner", scene.Defender.Index);
        Set("animation", 4 + 9 * (int)heading);
        Set("counter", Serf.FlatStepTicks / 4);
        data.SetValue(section, "pos", $"{scene.Map.PositionColumn(tile)},{scene.Map.PositionRow(tile)}");
        Set("state.tick", scene.Game.Tick);
        Set("state", (int)Serf.State.Transporting);
        Set("state.res", (int)(second == null ? Resource.Type.GoldBar : Resource.Type.Beer));
        if (second != null) Set("state.second_beer", second.Index + 1);
        Set("state.dest", destination.Index);
        Set("state.dir", (int)heading.Reverse());
        Set("state.dir1", 0);
        Set("state.wait_counter", 0);
        carrier.ReadFrom(new SaveReaderTextSection(data, section));
        scene.Map.SetSerfIndex(tile, (int)carrier.Index);
        return carrier;
    }
}
