using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Site = Wimpeltal.Building.Type;

namespace Wimpeltal.Test.Core;

[TestClass]
public class ConstructionViewTests
{
    // Each row is one site at successively later stages. Keep the footprints
    // seven rows apart from flags and the columns level in the map projection.
    // Web/construction_view.py takes the screenshots with the actual renderer.
    [TestMethod, TestCategory("HeadlessSmoke")]
    public void BuildEveryFootprintFromScaffoldingToRoof()
    {
        var map = new Map(new MapGeometry(5), null);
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
            Assert.IsTrue(game.BuildCastle(map.Position(64, 64), owner));
            Site[] first = [Site.Fortress, Site.Tower, Site.Hut, Site.TrainingArena, Site.Stock, Site.Residence, Site.Mill, Site.Farm];
            var ordinary = first.Concat(Enum.GetValues<Site>().Where(t =>
                Building.IsAvailable(t) && !Game.IsSeaHouse(t) && t != Site.Castle && !first.Contains(t))).Append(Site.Merchant).ToArray();
            int[] percent = [15, 36, 52, 59, 64, 70, 78, 86, 94, 100];
            int row = 0;
            void Show(Site type, bool monument = false)
            {
                Console.WriteLine($"{row:00} {type} {(monument ? game.Project.Find(type).Key : "")}");
                bool castle = type == Site.Castle;
                uint y = castle ? 84 : (uint)(12 + row % 8 * 8);
                uint x = castle ? 44 : (uint)(row / 8 * 32 + 2 + y / 2);
                foreach (int stage in castle ? Enumerable.Range(1, 10).Select(n => n * 10) : percent)
                {
                    // The merchant is normally only available to network seats.
                    var site = game.PlaceBuilding(map.Position(x % map.Columns, y),
                        castle || type == Site.Merchant ? Site.Stock : type, owner);
                    Assert.IsNotNull(site, type.ToString());
                    if (monument || type == Site.Merchant) site.StartBuilding(type, monument);
                    if (castle)
                    {
                        // Keep the ruler's live castle and builder separate from these static views.
                        map.SetObject(site.Position, site.StartBuilding(type), (int)site.Index);
                        var stock = site.Inventory = game.CreateInventory();
                        stock.Building = site.Index;
                        stock.Flag = site.FlagIndex;
                        stock.Player = owner.Index;
                    }
                    var plan = site.Monument?.Recipe ?? Building.RecipeFor(game, type);
                    while (!site.IsDone)
                    {
                        uint step = site.FrameFinished ? plan.Phase2 : plan.Phase1;
                        Assert.IsTrue(step > 0, type.ToString());
                        if (stage < 100 && (site.Progress + step) * 100 > stage * 65536) break;
                        site.BuildProgress();
                    }
                    Assert.AreEqual(stage == 100, site.IsDone, type + " " + stage);
                    x += 3;
                }
                row++;
            }
            foreach (var type in ordinary) Show(type);
            game.SetGameType((int)Game.GameType.Mission, 30);
            game.StartMissionGoals();
            foreach (var project in game.Project.Monuments()) Show(project.Type, true);
            Assert.AreEqual(32, row);
            Show(Site.Castle);
            if (Environment.GetEnvironmentVariable("WIMPELTAL_CONSTRUCTION_VIEW") is { } path)
                Assert.IsTrue(GameStore.Instance.Save(path, game));
        }
        finally { game.Close(); }
    }
}
