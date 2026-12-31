using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Works = Wimpeltal.Building.Type;

namespace Wimpeltal.Test.Core;

public partial class MilitaryPatrolTests
{
    [TestMethod]
    [DataRow((int)Works.Residence, "cancelHouse")]
    [DataRow((int)Works.TrainingArena, "cancelExtra")]
    [DataRow((int)Works.Mill, "cancelExtra")]
    public void AdvisorWarnsBeforeOrderingRoadsToDuplicateSites(int type, string key)
    {
        var s = new Scenario();
        var a = s.Game.PlaceBuilding(s.Map.Position(28, 24), (Works)type, s.Defender);
        var b = s.Game.PlaceBuilding(s.Map.Position(24, 20), (Works)type, s.Defender);
        var c = s.Game.PlaceBuilding(s.Map.Position(20, 24), (Works)type, s.Defender);
        Assert.IsNotNull(a);
        Assert.IsNotNull(b);
        Assert.IsNotNull(c);
        var result = Advice(s);
        Assert.AreEqual(key, result.First().Key, string.Join(",",result.Select(h=>h.Key)));
        Assert.AreEqual(c.Position, result.First().Position);
        Assert.IsFalse(result.Any(h=>h.Key=="road"));
        if (key == "cancelHouse" && Environment.GetEnvironmentVariable("WIMPELTAL_THREE_HOUSES") is { } path)
        {
            using var stream = File.Create(path);
            GameSave.Write(stream,s.Game);
        }
        Assert.IsTrue(s.Game.DemolishBuilding(c.Position,s.Defender));
        Assert.IsTrue(s.Game.DemolishBuilding(b.Position,s.Defender));
        Assert.IsFalse(Advice(s).Any(h=>h.Key==key));
    }

    [TestMethod]
    public void AdvisorNeverDemolishesCompletedHomesOrSoleRequiredSite()
    {
        var s = new Scenario();
        s.Game.SetGameType((int)Game.GameType.Mission, 3);
        s.Game.StartMissionGoals();
        s.PlaceReady(28,24,Works.Residence);
        Assert.IsFalse(Advice(s).Any(h=>h.Key is "earlyResidence" or "earlyHouses" or "cancelHouse"));
        s.Game.SetGameType((int)Game.GameType.Mission, 2);
        s.Game.StartMissionGoals();
        s.PlaceReady(24,20,Works.Residence);
        Assert.AreEqual("earlyHouses", Advice(s).First().Key);
        Assert.IsFalse(Advice(s).Any(h=>h.Key=="cancelHouse"));
    }
}
