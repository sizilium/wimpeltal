using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using Wimpeltal.Localization;
using Wimpeltal.UI;

namespace Wimpeltal.Test.Core;

public partial class MilitaryPatrolTests
{
    [TestMethod]
    public void RivalLetterFollowsTheRealPostLossWithoutHidingIt()
    {
        var scene = new Scenario();
        try
        {
            scene.Invader.InitView(PlayerInfo.PlayerColors[1], PlayerFace.HomenDoublehorn);
            var post = scene.AddTower(36, 24, 0);
            var human = scene.Defender;
            while (human.HasAnyNotification) human.PopNotification();
            scene.Invader.BuildingCaptured(post);
            Assert.AreEqual(Notification.Type.LoseFight, human.PopNotification().NotificationType);
            var letter = human.PopNotification();
            Assert.AreEqual(Notification.Type.RivalLetter, letter.NotificationType);
            Assert.AreEqual(scene.Invader.Index, letter.Data);
            Assert.AreEqual(post.Position, letter.Position);
            Assert.IsTrue(letter.HasLocation);
            Assert.IsTrue(RivalLetters.AccompaniesAlarm(scene.Invader.Face));
            Assert.IsTrue(RivalLetters.AccompaniesAlarm(PlayerFace.Sollok));
            Assert.IsFalse(RivalLetters.AccompaniesAlarm(PlayerFace.LadyAmalie));
            Assert.IsFalse(Notification.IsStored(letter.NotificationType));
        }
        finally { scene.Game.Close(); }
    }
}

[TestClass, DoNotParallelize]
public class RivalLetterTests
{
    static Game Create(bool coop = false)
    {
        var map = new Map(new MapGeometry(3), null);
        map.InitTiles(new FlatGrassMapGenerator(map));
        var game = new Game(map, new global::Wimpeltal.Random("8667715887436237")) { IsCoop = coop };
        for (uint seat = 0; seat < 4; seat++)
            game.InsertPlayer(seat, 30, 30).InitView(PlayerInfo.PlayerColors[seat],
                seat == 0 ? PlayerFace.You : PlayerFace.Balduin);
        game.InitKnights();
        return game;
    }

    static void SetTime(Game game, uint second) =>
        ((GameState)typeof(Game).GetField("state", BindingFlags.Instance | BindingFlags.NonPublic)
            .GetValue(game)).GameTime = second;

    static void Event(Player rival, Player human, uint position)
    {
        switch (rival.Face)
        {
            case PlayerFace.Balduin or PlayerFace.LadyAmalie:
                RivalLetters.Border(rival, human, position);
                break;
            case PlayerFace.KumpyOnefinger or PlayerFace.Kallina or PlayerFace.Rasparuk:
                RivalLetters.Capture(human, rival, position);
                break;
            case PlayerFace.Sollok:
                RivalLetters.Revenge(rival, human, position);
                break;
            default:
                RivalLetters.Capture(rival, human, position);
                break;
        }
    }

    [TestMethod]
    public void TwentyBusyInboxesRespectOneBudgetAcrossAllOpponentsAndNeverRepeat()
    {
        // Scripted stress bound, not an estimate of organic campaign frequency.
        string output = Environment.GetEnvironmentVariable("WIMPELTAL_LETTER_OUTPUT");
        if (!string.IsNullOrEmpty(output)) Directory.CreateDirectory(output);
        for (int run = 0; run < 20; ++run)
        {
            var game = Create();
            try
            {
                var human = game.GetPlayer(0);
                var schedule = new List<uint>();
                var seen = new HashSet<(PlayerFace, bool)>();
                string random = game.GetRandom().ToString(), ai = game.GetAIRandom().ToString();
                for (uint seat = 1; seat <= 3; seat++)
                    game.GetPlayer(seat).InitView(PlayerInfo.PlayerColors[seat], (PlayerFace)((run + (int)seat - 1) % 10 + 1));
                for (uint minute = 0; minute < 90; minute++)
                {
                    SetTime(game, 60 * minute);
                    for (uint seat = 1; seat <= 3; seat++)
                        Event(game.GetPlayer(seat), human, (uint)run + minute + seat);
                    while (human.HasAnyNotification)
                    {
                        var letter = human.PopNotification();
                        Assert.AreEqual(Notification.Type.RivalLetter, letter.NotificationType);
                        Assert.IsTrue(seen.Add((game.GetPlayer(letter.Data).Face, letter.AlternateLetter)));
                        schedule.Add(game.GameTime);
                    }
                }
                if (!string.IsNullOrEmpty(output))
                    File.WriteAllText(Path.Combine(output, $"letters-{run}.csv"), string.Join(",", schedule));
                CollectionAssert.AreEqual(new uint[] { 0, 720, 1440, 2160 }, schedule);
                Assert.AreEqual(4u, human.Persona.LetterCount);
                Assert.AreEqual(random, game.GetRandom().ToString());
                Assert.AreEqual(ai, game.GetAIRandom().ToString());
            }
            finally { game.Close(); }
        }
    }

    [TestMethod]
    public void AlliesComputersOldRulesAndUnrelatedEventsSendNothing()
    {
        var game = Create(coop: true);
        try
        {
            var human = game.GetPlayer(0);
            var ally = game.GetPlayer(1);
            var rival = game.GetPlayer(2);
            Event(ally, human, 1);
            Event(rival, ally, 1);
            RivalLetters.Revenge(rival, human, 1);
            RivalLetters.Capture(rival, human, 1);
            game.RulesV55 = false;
            Event(rival, human, 1);
            Assert.IsTrue(game.Players.All(p => !p.HasAnyNotification && p.Persona.LetterCount == 0));
        }
        finally { game.Close(); }
    }

    [TestMethod]
    public void HintsAndAttackWarningsComeFirstAndFilteringDoesNotChangeTheBudget()
    {
        var game = Create();
        try
        {
            var human = game.GetPlayer(0);
            var rival = game.GetPlayer(1);
            Event(rival, human, 1);
            human.CollectNewMessages(_ => true);
            human.AddNotification(Notification.Type.HintNoRoad, 2, 0);
            human.WarnOfAttack(3, rival.Index);
            Assert.AreEqual(Notification.Type.UnderAttack, human.CollectNewMessages(_ => true));
            Assert.AreEqual(Notification.Type.HintNoRoad, human.PopNotification().NotificationType);
            Assert.AreEqual(Notification.Type.UnderAttack, human.PopNotification().NotificationType);
            Assert.AreEqual(Notification.Type.RivalLetter, human.PopNotification().NotificationType);
            SetTime(game, 719);
            Event(rival, human, 2);
            Assert.IsFalse(human.HasAnyNotification);
            SetTime(game, 720);
            Event(rival, human, 2);
            Assert.AreEqual(Notification.Type.None, human.CollectNewMessages(t => Interface.MessageEnabled(t, Option.MessagesImportant)));
            Assert.IsFalse(human.HasAnyNotification);
            Assert.AreEqual(2u, human.Persona.LetterCount);
        }
        finally { game.Close(); }
    }

    [TestMethod]
    public void IntroductionsRequireTwoStandingCastlesAndTheNewRule()
    {
        var game = Create();
        try
        {
            var human = game.GetPlayer(0);
            var rival = game.GetPlayer(1);
            SetTime(game, 2400);
            Assert.IsTrue(game.BuildCastle(game.Map.Geometry.First(p => game.CanBuildCastle(p, human)), human));
            RivalLetters.Settlements(game);
            Assert.AreEqual(0u, human.Persona.LetterCount);
            Assert.IsTrue(game.BuildCastle(game.Map.Geometry.First(p => game.CanBuildCastle(p, rival)), rival));
            game.RulesV55 = false;
            RivalLetters.Settlements(game);
            Assert.AreEqual(0u, human.Persona.LetterCount);
            game.RulesV55 = true;
            string random = game.GetRandom().ToString(), ai = game.GetAIRandom().ToString();
            RivalLetters.Settlements(game);
            Assert.AreEqual(1u, human.Persona.LetterCount);
            Assert.AreEqual(random, game.GetRandom().ToString());
            Assert.AreEqual(ai, game.GetAIRandom().ToString());
            SetTime(game, 3119);
            Event(rival, human, 1);
            Assert.AreEqual(1u, human.Persona.LetterCount);
            SetTime(game, 3120);
            RivalLetters.Settlements(game); // no post yet
            Assert.AreEqual(1u, human.Persona.LetterCount);
            Event(rival, human, 1);
            Assert.AreEqual(2u, human.Persona.LetterCount);
        }
        finally { game.Close(); }
    }

    [TestMethod]
    public void AFallenRealmNeitherSendsNorReceivesLetters()
    {
        foreach (uint fallen in new uint[] { 0, 1 })
        {
            var game = Create();
            try
            {
                var human = game.GetPlayer(0);
                var rival = game.GetPlayer(1);
                foreach (var realm in new[] { human, rival })
                    Assert.IsTrue(game.BuildCastle(game.Map.Geometry.First(p => game.CanBuildCastle(p, realm)), realm));
                game.StandingCastle(game.GetPlayer(fallen)).BurnUp();
                Assert.IsTrue(game.IsRealmEliminated(game.GetPlayer(fallen)));
                Event(rival, human, 1);
                Assert.AreEqual(0u, human.Persona.LetterCount);
            }
            finally { game.Close(); }
        }
    }

    [TestMethod]
    public void EveryFaceHasItsOwnDescriptionAndSixLettersInAllThirteenLanguages()
    {
        foreach (string language in "en de fr es it nl pt sv pl tr zh hi ar".Split(' '))
        {
            var culture = language == "en" ? CultureInfo.InvariantCulture : CultureInfo.GetCultureInfo(language);
            var resources = Strings.ResourceManager.GetResourceSet(culture, true, false);
            Assert.IsNotNull(resources, language);
            for (int index = 1; index <= 10; ++index)
            {
                var face = (PlayerFace)index;
                string Text(string key)
                {
                    string value = resources.GetString(key);
                    Assert.IsFalse(string.IsNullOrWhiteSpace(value), $"{language} {key}");
                    return value;
                }
                var name = Text($"Character_{face}_Name");
                var description = Text($"Character_{face}_Description");
                Assert.IsFalse(description.Any(char.IsDigit), $"{language} {face}");
                var letters = new HashSet<string>();
                foreach (char variant in "ABCDEF")
                {
                    string letter = Text($"RivalLetter_{face}_{variant}");
                    Assert.IsTrue(letters.Add(letter), $"{language} {face} {variant}");
                    Assert.IsFalse(letter.Contains('\n'));
                    MessageText.Wrap(name + "\n" + letter, MessageText.Columns, 6, $"{language} {face}");
                }
            }
        }
    }
}
