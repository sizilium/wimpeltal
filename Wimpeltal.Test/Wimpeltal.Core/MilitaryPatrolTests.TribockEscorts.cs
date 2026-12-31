using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

public partial class MilitaryPatrolTests
{
    [TestMethod, TestCategory("HeadlessSmoke")]
    public void TribockSortieKeepsExplicitEscortAcrossSave()
    {
        var scene = new Scenario();
        try
        {
            scene.AddCastleGarrison(1);
            ArmCastle(scene, 3);
            AddSiegeReserve(scene, 5);
            var wagon = EngineInField(scene, 1, 31, 0);
            var game = scene.Game;
            game.SetSpeed(1);
            var choices = wagon.EscortCandidates(0, 3).ToArray();
            Assert.AreEqual(3, choices.Length);
            CollectionAssert.AreEqual(new[] { choices[0].Id }, wagon.DefaultEscorts(0, 3));
            if (Environment.GetEnvironmentVariable("WIMPELTAL_TRIBOCK_SORTIE") is { Length: > 0 } path)
            {
                using var save = new MemoryStream();
                GameSave.Write(save, game);
                File.WriteAllBytes(path, save.ToArray());
            }
            Assert.IsTrue(wagon.Attack(0, 3, [choices[2].Id]));
            Assert.AreSame(choices[2].Archer, scene.Castle.AllArchers.Single(a => a.Away));
            using var file = new MemoryStream();
            GameSave.Write(file, game);
            file.Position = 0;
            var restored = HeadlessGame.Load(file);
            try
            {
                var loaded = restored.GetBuildingAtPosition(scene.Castle.Position);
                var escort = loaded.AllArchers.Single(a => a.Away);
                Assert.AreEqual(scene.Castle.ArcherSlot(choices[2].Archer), loaded.ArcherSlot(escort));
                var target = restored.Tribocks.Single();
                Assert.IsTrue(target.UnderAttack(0));
                Assert.IsTrue(target.Attack(0, 1, []));
                Assert.IsTrue(escort.Away);
                Assert.AreEqual(4, restored.Serfs.Count(k => k.SiegeTask != null && k.Player == 0));
            }
            finally { restored.Close(); }
        }
        finally { scene.Game.Close(); }
    }
}
