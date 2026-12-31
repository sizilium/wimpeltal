using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

[TestClass]
public class MonumentConstructionTests
{
    [TestMethod, TestCategory("HeadlessSmoke")]
    public void BuildEveryCommissionInItsOwnMission()
    {
        // A landmark's painting is determined by the mission, even for
        // commissions sharing a trade. Web/monument_construction.py visits
        // these saves one by one and inspects both construction passes.
        string folder = Environment.GetEnvironmentVariable("WIMPELTAL_MONUMENT_SITES");
        if (folder != null) Directory.CreateDirectory(folder);
        for (int cell = 0; cell < CampaignProject.Count; cell++)
        {
            var map = new Map(new MapGeometry(3), null);
            map.InitTiles(new FlatGrassMapGenerator(map));
            var game = new Game(map, new global::Wimpeltal.Random("8667715887436237"));
            try
            {
                game.CreateBuilding(0);
                game.CreateFlag(0);
                game.CreateSerf(0);
                var owner = game.InsertPlayer(0, 0, 10);
                owner.InitView(PlayerInfo.PlayerColors[0], PlayerFace.You);
                game.InitKnights();
                Assert.IsTrue(game.BuildCastle(map.Position(32, 47), owner));
                game.SetGameType((int)Game.GameType.Mission, cell + 4);
                game.StartMissionGoals();
                var project = game.Project;
                Assert.AreEqual(cell, project.Cell);
                uint x = 20, previous = 0;
                foreach (int stage in new[] { 28, 46, 58, 68, 78, 90, 100 })
                {
                    var site = game.PlaceBuilding(map.Position(x, 24), project.Type, owner);
                    Assert.IsNotNull(site, project.Key);
                    site.StartBuilding(project.Type, true);
                    Assert.AreSame(project, site.Monument);
                    while (!site.IsDone)
                    {
                        uint step = site.FrameFinished ? project.Recipe.Phase2 : project.Recipe.Phase1;
                        Assert.IsTrue(step > 0, project.Key);
                        if (stage < 100 && (site.Progress + step) * 100 > stage * 65536) break;
                        site.BuildProgress();
                    }
                    Assert.AreEqual(stage == 100, site.IsDone, project.Key);
                    if (!site.IsDone)
                    {
                        Assert.IsTrue(site.Progress > previous, project.Key);
                        Assert.AreEqual(stage > 50, site.FrameFinished, project.Key);
                        previous = site.Progress;
                    }
                    x += 3;
                }
                if (folder != null)
                    Assert.IsTrue(GameStore.Instance.Save(Path.Combine(folder, project.Key + ".save"), game));
            }
            finally { game.Close(); }
        }
    }
}
