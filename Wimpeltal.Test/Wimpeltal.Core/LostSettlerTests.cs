using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

public partial class MilitaryPatrolTests
{
    static Serf Stray(Scenario scene, Player owner, Serf.Type type)
    {
        var game = scene.Game;
        var serf = game.CreateSerf();
        serf.Player = owner.Index;
        serf.SerfType = type;
        serf.Position = game.Map.Position(44, 40);
        if (serf.IsKnight) game.AddKnight(serf);
        game.Map.SetSerfIndex(serf.Position, (int)serf.Index);
        serf.SetLostState();
        return serf;
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow((int)Serf.Type.Transporter)]
    [DataRow((int)Serf.Type.Knight2)]
    public void SettlerWithoutAWayHomeDiesAfterTenMinutes(int kind)
    {
        var scene = new Scenario();
        var game = scene.Game;
        var type = (Serf.Type)kind;
        // This realm has no castle and no flag: nowhere to go.
        var owner = scene.Invader;
        uint score = owner.TotalMilitaryScore;
        uint index = Stray(scene, owner, type).Index;
        Assert.AreEqual(1u, owner.GetSerfCount(type));
        scene.Advance(Serf.LostLimit - 60);
        Assert.IsNotNull(game.GetSerf(index));
        // The time already spent searching survives saving and loading.
        var loaded = ReloadGame(game);
        Assert.AreEqual(game.GetSerf(index).LostSince, loaded.GetSerf(index).LostSince);
        loaded.SetSpeed(10);
        foreach (var world in new[] { game, loaded })
        {
            uint end = world.GameTime + 180;
            // A later recruit in the other realm may reuse the vacant index.
            while (world.GameTime < end && world.GetSerf(index) != null) world.Update();
            Assert.IsNull(world.GetSerf(index));
            Assert.AreEqual(0u, world.GetPlayer(owner.Index).GetSerfCount(type));
            Assert.AreEqual(score, world.GetPlayer(owner.Index).TotalMilitaryScore);
            Assert.IsFalse(world.Map.Geometry.Any(p => world.Map.GetSerfIndex(p) == index));
        }
        loaded.Close();
        game.Close();
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void SettlerWhoReachesHomeStartsAfresh()
    {
        var scene = new Scenario();
        var serf = Stray(scene, scene.Defender, Serf.Type.Lumberjack);
        scene.Game.RulesV39 = false;
        scene.Advance(20);
        Assert.AreEqual(0u, serf.LostSince);
        scene.Game.RulesV39 = true;
        scene.Advance(590, () => serf.SerfState == Serf.State.IdleInStock);
        Assert.AreEqual(Serf.State.IdleInStock, serf.SerfState);
        Assert.AreEqual(0u, serf.LostSince);
        scene.Game.Close();
    }
}
