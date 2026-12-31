using System.IO;
using System.Linq;
using Wimpeltal.AIStates;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core
{
    [TestClass]
    public class AIPersistenceAndTargetTests
    {
        sealed class LegacyCraftOrder(AIState followUp) : AIState(AI.State.CraftTool)
        {
            public override void Update(AI ai, Game game, Player player, PlayerInfo playerInfo, int tick) =>
                Assert.Fail("Legacy orders must never execute.");

            public override void WriteTo(string name, SaveWriterText writer)
            {
                NextState = followUp;
                base.WriteTo(name, writer);
            }
        }

        [TestMethod]
        public void LoadingDropsRetiredOrdersWithoutLosingNextStateOrStackOrder()
        {
            var game = CreateGame();
            var ai = CreateAI(game.InsertPlayer(0, 0, 0));
            ai.PushStates(new LegacyCraftOrder(new AIStateIdle { Delay = 57 }),
                new AIStateBuildBuilding(Building.Type.ToolMaker), new LegacyCraftOrder(null),
                new AIStateFindMinerals(Map.Minerals.Coal));

            var restored = AI.Read(Serialize(ai, false), game, false);

            Assert.AreEqual(57, restored.PopState().Delay);
            Assert.IsInstanceOfType<AIStateFindMinerals>(restored.PopState());
            Assert.IsNull(restored.PopState());
        }

        [TestMethod]
        public void SavedStatesRetainTheirExecutionOrder()
        {
            var game = CreateGame();
            var player = game.InsertPlayer(0, 0, 0);
            var ai = CreateAI(player);
            ai.PushStates(new AIStateAttack(), new AIStateIdle() { Delay = 37 }, new AIStateIdle() { Delay = 18 });

            var restored = AI.Read(Serialize(ai, false), game, false);

            Assert.IsInstanceOfType<AIStateAttack>(restored.PopState());
            Assert.AreEqual(37, restored.PopState().Delay);
            Assert.AreEqual(18, restored.PopState().Delay);
            Assert.IsNull(restored.PopState());
        }

        [TestMethod]
        public void SavedMineralSpotsRetainTheirSize()
        {
            var game = CreateGame();
            var player = game.InsertPlayer(0, 0, 0);
            var ai = CreateAI(player);
            game.AIMineralMemory.Memorize(9, Map.Minerals.Gold, false);
            game.AIMineralMemory.Memorize(11, Map.Minerals.Gold, true);

            var restoredGame = CreateGame();
            restoredGame.InsertPlayer(0, 0, 0);
            Assert.IsFalse(restoredGame.AIMineralMemory.Get(Map.Minerals.Gold, false).Any());
            AI.Read(Serialize(ai, true), restoredGame, true);

            CollectionAssert.AreEqual(new uint[] { 9, 11 }, restoredGame.AIMineralMemory.Get(Map.Minerals.Gold, false).ToArray());
            CollectionAssert.AreEqual(new uint[] { 11 }, restoredGame.AIMineralMemory.Get(Map.Minerals.Gold, true).ToArray());
        }

        [TestMethod]
        public void TargetSelectionUsesOccupiedSlots()
        {
            var game = CreateGame();
            var opponent = game.InsertPlayer(0, 0, 0);
            var attacker = game.InsertPlayer(2, 0, 0);
            var attack = new AIStateAttack();

            Assert.AreEqual(0, attack.GetTargetPlayer(CreateAI(attacker), game, attacker.Index));
            Assert.AreEqual(2, attack.GetTargetPlayer(CreateAI(opponent), game, opponent.Index));
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        public void CastleSearchRunsWithASkippedPlayerSlot()
        {
            var game = HeadlessGame.Create("8667715887436237", 3, 3);
            game.Players.Erase(1);
            for (int i = 0; i < 6000 && !game.GetPlayer(2).HasCastle; ++i)
                game.Update();

            Assert.IsNull(game.GetPlayer(1));
            Assert.IsTrue(game.GetPlayer(2).HasCastle);
        }

        [TestMethod]
        [DataRow(0x40, 0x33, 0, 1)]
        [DataRow(0x42, 0x41, 0, 1)]
        [DataRow(0x41, 0x41, 1, 0)]
        public void WorstProtectedRanksMaximumMinimumAndThenKnights(int firstOccupation, int secondOccupation,
            int firstKnights, int secondKnights)
        {
            var game = CreateGame();
            var first = game.InsertPlayer(0, 0, 0);
            var second = game.InsertPlayer(1, 0, 0);
            var attacker = game.InsertPlayer(2, 0, 0);
            first.SetKnightOccupation(3, (byte)firstOccupation);
            second.SetKnightOccupation(3, (byte)secondOccupation);
            first.GetSerfCounts()[(int)Serf.Type.Knight0] = (uint)firstKnights;
            second.GetSerfCounts()[(int)Serf.Type.Knight0] = (uint)secondKnights;
            var ai = CreateAI(attacker, PlayerFace.KingRolph);

            Assert.AreEqual((int)second.Index, new AIStateAttack().GetTargetPlayer(ai, game, attacker.Index));
        }

        [TestMethod]
        [DataRow(32, 13, 16, 30, -3)]
        [DataRow(32, 13, 16, 19, 16)]
        [DataRow(7, 13, 4, 20, 3)]
        [DataRow(0, 13, 1, 20, int.MinValue)]
        public void ExperiencedAiEstimatesTheKnightsItCanSendInOneAttack(
            int availableKnights, int attackLimit, int defenders, int intelligence, int expected)
        {
            Assert.AreEqual(expected, AIStateAttack.EstimateAttackMargin(availableKnights, attackLimit, defenders, intelligence));
        }

        static Game CreateGame() => new Game(new Map(new MapGeometry(3), null));

        static AI CreateAI(Player player, PlayerFace face = PlayerFace.KumpyOnefinger) =>
            new AI(player, PlayerInfo.Create(0, face, 20, 20));

        static SaveReaderText Serialize(AI ai, bool firstAI)
        {
            using var stream = new MemoryStream();
            using (var writer = new StreamWriter(stream, leaveOpen: true))
            {
                var save = new SaveWriterTextSection("player_ai", 0);
                ai.WriteTo(save, firstAI);
                Assert.IsTrue(save.Write(writer));
            }

            stream.Position = 0;
            using var reader = new StreamReader(stream);
            return new SaveReaderTextFile(reader).GetSections("player_ai").Single();
        }
    }
}
