using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

public partial class MilitaryPatrolTests
{
    [TestMethod]
    public void SiegeFireArtArrowReachesTheStandingMachineAfterLoad()
    {
        var scene = new Scenario();
        var game = scene.Game;
        try
        {
            ArmCastle(scene, 1);
            var engine = EngineInField(scene, 1, 27, 0);
            engine.Phase = SiegePhase.Ready;
            engine.Direction = (int)Direction.Left;
            engine.Stones = Tribock.Capacity;
            game.SetSpeed(1);
            var archer = scene.Castle.Archers.Single();
            scene.Advance(5, () => archer.InEngineVolley && archer.VisualShotAge == 16);
            Assert.AreSame(engine, archer.EngineTarget);
            Assert.AreEqual(16, archer.VisualShotAge);
            using var file = new MemoryStream();
            GameSave.Write(file, game);
            if (Environment.GetEnvironmentVariable("WIMPELTAL_SIEGE_ART") is { Length: > 0 } folder)
            {
                Directory.CreateDirectory(folder);
                File.WriteAllBytes(Path.Combine(folder, "Feuerpfeil.save"), file.ToArray());
            }
            file.Position = 0;
            var copy = HeadlessGame.Load(file);
            try
            {
                copy.SetSpeed(1);
                var shooter = copy.GetBuilding(scene.Castle.Index).Archers.Single();
                for (int i = 16; i <= Bowman.ShotEnd; ++i)
                {
                    Assert.AreEqual(i, shooter.VisualShotAge);
                    Assert.IsTrue(shooter.FireArrow);
                    Assert.AreSame(copy.Tribocks.Single(), shooter.EngineTarget);
                    Assert.AreEqual(engine.Position, shooter.Target);
                    copy.Update();
                }
            }
            finally { copy.Close(); }
        }
        finally { game.Close(); }
    }
}
