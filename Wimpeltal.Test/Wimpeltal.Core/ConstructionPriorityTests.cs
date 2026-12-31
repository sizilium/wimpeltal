using System;
using System.IO;
using Wimpeltal.Network;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

public partial class WarehouseRoutingTests
{
    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(true)]
    [DataRow(false)]
    public void SiegeStoneGoesAheadOfPrioritySiteAtWarehouseAndFlag(bool depot)
    {
        var origin = AddFlag(1, 8, 14);
        var near = AddFlag(2, 12, 14);
        var far = AddFlag(3, 16, 14);
        Connect(origin, near, Direction.Right);
        Connect(near, far, Direction.Right);
        var inventory = FinishWarehouse(origin).Inventory;
        origin.SetHasInventory();
        inventory.Player = player.Index;
        var priority = game.PlaceBuilding(map.MoveUpLeft(near.Position), Building.Type.Sawmill, player);
        priority.DoneLeveling();
        origin.Update();
        near.Update();
        far.Update();
        Assert.IsTrue(priority.SetConstructionPriority(true));
        if (depot)
            game.Depots.Add(new StoneDepot { Owner = player.Index, Flag = far.Index, Position = far.Position });
        else
            game.Tribocks.Add(new Tribock(game, 1, player.Index, map.MoveUpLeft(far.Position))
                { Phase = SiegePhase.Idle, LoadFlag = far.Position });
        inventory.SetCountOf(Resource.Type.Stone, 2);
        inventory.AddToQueue(Resource.Type.Stone, near.Index);
        game.SendSiegeGood(far, Resource.Type.Stone, 1, ammunition: true);
        Assert.IsTrue(inventory.IsQueueFull());
        uint target = 0;
        var good = Resource.Type.None;
        inventory.GetResourceFromQueue(ref good, ref target, forTransport: true);
        Assert.AreEqual(far.Index, target);
        inventory.GetResourceFromQueue(ref good, ref target, forTransport: true);
        Assert.AreEqual(near.Index, target);
        Assert.IsTrue(origin.DropResource(good, near.Index));
        Assert.IsTrue(origin.DropResource(good, far.Index));
        origin.Update();
        origin.Update();
        Assert.AreEqual(1u, origin.ScheduledSlot(Direction.Right));
        Assert.IsFalse(game.IsAmmunition(player.Index, Resource.Type.Plank, far.Index));
        if (depot) game.Depots[0].Enabled = false;
        else game.Tribocks[0].CancelLoading();
        Assert.IsFalse(game.IsAmmunition(player.Index, Resource.Type.Stone, far.Index));
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(Resource.Type.Plank, 0)]
    [DataRow(Resource.Type.Stone, 1)]
    public void ConstructionPriorityReachesPastNearSiteAndChangesQueuedPickup(Resource.Type material, int slot)
    {
        var origin = AddFlag(1, 8, 14);
        var near = AddFlag(2, 12, 14);
        var far = AddFlag(3, 16, 14);
        Connect(origin, near, Direction.Right);
        Connect(near, far, Direction.Right);
        var normal = game.PlaceBuilding(map.MoveUpLeft(near.Position), Building.Type.Sawmill, player);
        var urgent = game.PlaceBuilding(map.MoveUpLeft(far.Position), Building.Type.Sawmill, player);
        normal.DoneLeveling();
        urgent.DoneLeveling();
        origin.Update();
        near.Update();
        far.Update();
        normal.SetPriorityInStock(slot, 254);
        urgent.SetPriorityInStock(slot, 8);
        Assert.IsTrue(urgent.SetConstructionPriority(true));
        Assert.AreEqual(255, urgent.GetMaxPriorityForResource(material, 16));
        Assert.IsTrue(origin.DropResource(material, near.Index));
        Assert.IsTrue(origin.DropResource(material, 0));
        origin.Update();
        Assert.AreEqual(far.Index, origin.GetResourceDestinationAtSlot(1));
        Assert.AreEqual(1u, urgent.GetRequested(material));
        Assert.IsTrue(urgent.GetMaxPriorityForResource(material, 16) < 0);
        origin.Update();
        Assert.AreEqual(1u, origin.ScheduledSlot(Direction.Right));
        Assert.IsTrue(urgent.SetConstructionPriority(false));
        Assert.AreEqual(0u, origin.ScheduledSlot(Direction.Right));
        Assert.IsTrue(urgent.SetConstructionPriority(true));
        Assert.AreEqual(1u, origin.ScheduledSlot(Direction.Right));
        Assert.AreEqual(near.Index, origin.GetResourceDestinationAtSlot(0));
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void ConstructionPriorityStrongAISelectsOneConnectedProjectAndDispatchesItFirst()
    {
        player.InitView(PlayerInfo.PlayerColors[0], PlayerFace.KingRolph);
        var warehouse = AddFlag(1, 8, 14);
        var forge = AddFlag(2, 12, 14);
        var mill = AddFlag(3, 16, 14);
        var isolated = AddFlag(4, 20, 14);
        Connect(warehouse, forge, Direction.Right);
        Connect(forge, mill, Direction.Right);
        var inventory = FinishWarehouse(warehouse).Inventory;
        warehouse.SetHasInventory();
        var weapons = game.PlaceBuilding(map.MoveUpLeft(forge.Position), Building.Type.WeaponSmith, player);
        var wood = game.PlaceBuilding(map.MoveUpLeft(mill.Position), Building.Type.Sawmill, player);
        var distant = game.PlaceBuilding(map.MoveUpLeft(isolated.Position), Building.Type.Stonecutter, player);
        warehouse.Update();
        forge.Update();
        mill.Update();
        Connect(mill, isolated, Direction.Right, serviced: false);
        weapons.DoneLeveling();
        wood.DoneLeveling();
        AI.PrioritizeConstruction(game, player, 29);
        Assert.IsFalse(wood.ConstructionPriority);
        AI.PrioritizeConstruction(game, player, 30);
        Assert.IsTrue(wood.ConstructionPriority);
        Assert.IsFalse(weapons.ConstructionPriority);
        inventory.Player = player.Index;
        inventory.SetCountOf(Resource.Type.Plank, 3);
        inventory.AddToQueue(Resource.Type.Plank, forge.Index);
        inventory.AddToQueue(Resource.Type.Plank, mill.Index);
        Resource.Type resource = Resource.Type.None;
        uint destination = 0;
        inventory.GetResourceFromQueue(ref resource, ref destination, forTransport: true);
        Assert.AreEqual(mill.Index, destination);
        inventory.AddToQueue(Resource.Type.Plank, mill.Index);
        inventory.GetResourceFromQueue(ref resource, ref destination, forTransport: true);
        Assert.AreEqual(forge.Index, destination);
        inventory.GetResourceFromQueue(ref resource, ref destination, forTransport: true);
        Assert.AreEqual(mill.Index, destination);
        Assert.IsFalse(inventory.HasResourceInQueue());
        wood.SetInitialResourcesInStock(0, wood.GetMaximumInStock(0));
        wood.SetInitialResourcesInStock(1, wood.GetMaximumInStock(1));
        AI.PrioritizeConstruction(game, player, 40);
        Assert.IsFalse(wood.ConstructionPriority);
        Assert.IsFalse(distant.ConstructionPriority);
        Assert.IsTrue(weapons.ConstructionPriority);
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void ConstructionPrioritySurvivesSaveAndProtectsCastle()
    {
        var terrain = new Map(new MapGeometry(3), null);
        terrain.InitTiles(new FlatGrassMapGenerator(terrain));
        var simulation = new Game(terrain);
        var owner = simulation.InsertPlayer(0, 0, 10);
        owner.InitView(PlayerInfo.PlayerColors[0], PlayerFace.You);
        simulation.InitKnights();
        Assert.IsTrue(simulation.BuildCastle(terrain.Position(16, 16), owner));
        Assert.IsFalse(simulation.GetBuildingAtPosition(terrain.Position(16, 16)).SetConstructionPriority(true));
        var site = simulation.PlaceBuilding(terrain.Position(16, 20), Building.Type.Sawmill, owner);
        var rival = simulation.InsertPlayer(1, 0, 10);
        rival.InitView(PlayerInfo.PlayerColors[1], PlayerFace.You);
        var order = UserActionData.CreateConstructionPriorityUserAction(1, simulation, site, true);
        Assert.AreEqual(ResponseType.BadRequest, order.ApplyToGame(simulation, rival.Index));
        Assert.IsFalse(site.ConstructionPriority);
        Assert.AreEqual(ResponseType.Ok, order.ApplyToGame(simulation, owner.Index));
        Assert.AreEqual(ResponseType.Ok, order.ApplyToGame(simulation, owner.Index));
        string path = Path.Combine(Path.GetTempPath(), $"site-{Guid.NewGuid():N}.save");
        try
        {
            Assert.IsTrue(GameStore.Instance.Save(path, simulation));
            var restored = HeadlessGame.Load(path);
            try { Assert.IsTrue(restored.GetBuilding(site.Index).ConstructionPriority); }
            finally { restored.Close(); }
        }
        finally { File.Delete(path); simulation.Close(); }
    }
}
