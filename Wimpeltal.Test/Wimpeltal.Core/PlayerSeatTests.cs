using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Wimpeltal.Localization;
using Wimpeltal.UI;

namespace Wimpeltal.Test.Core;

// Every seat has its own color, name and place in the boxes of the Windows version.
[TestClass]
[DoNotParallelize]
public class PlayerSeatTests
{
    static readonly string[] Languages = ["en", "de", "it", "fr", "es", "nl", "pt", "pl", "tr", "sv", "zh", "hi", "ar"];

    static IEnumerable<int> Seats => Enumerable.Range(0, Game.MAX_PLAYER_COUNT);

    // The name follows from the color itself, not from its place in a list.
    static string ColorName(Color color)
    {
        float hue = System.Drawing.Color.FromArgb(color.Red, color.Green, color.Blue).GetHue();
        return hue switch
        {
            < 20 or > 340 => "Red",
            > 40 and < 75 => "Yellow",
            > 95 and < 150 => "Green",
            > 165 and < 250 => "Blue",
            > 260 and < 320 => "Violet",
            _ => throw new AssertFailedException($"No name for hue {hue}.")
        };
    }

    [TestMethod]
    public void VictoryMessage_NamesTheColorOfEverySeatInEveryLanguage()
    {
        var original = CultureInfo.CurrentUICulture;
        try
        {
            foreach (string language in Languages)
            {
                var culture = CultureInfo.GetCultureInfo(language);
                CultureInfo.CurrentUICulture = culture;
                var messages = new HashSet<string>();
                foreach (int seat in Seats)
                {
                    string name = ColorName(PlayerInfo.PlayerColors[seat]);
                    string label = $"{language}, seat {seat}, {name}";
                    string message = PopupBox.GetVictoryMessage(seat);

                    Assert.AreEqual(Strings.ResourceManager.GetString($"Popup_{name}Victory", culture), message, label);
                    Assert.IsTrue(messages.Add(message), label + ": text used twice");
                    if (language != "en")
                        Assert.IsNotNull(Strings.ResourceManager.GetResourceSet(culture, true, false)
                            .GetString($"Popup_{name}Victory"), label + ": not translated");

                    // Fits above the portrait.
                    foreach (var line in PopupBox.GetCenteredParagraphLayout(message, 15, 25, 35, 45))
                        Assert.IsTrue(line.X >= 8 && line.X + line.Text.Length * 8 <= 136, label);
                }
            }
        }
        finally
        {
            CultureInfo.CurrentUICulture = original;
        }
    }

    [TestMethod]
    public void DefaultColors_AreTheColorsOfTheSeats()
    {
        foreach (int seat in Seats)
        {
            var expected = PlayerInfo.PlayerColors[seat];
            var actual = Player.DefaultPlayerColors[seat];
            Assert.AreEqual((expected.Red, expected.Green, expected.Blue), (actual.Red, actual.Green, actual.Blue), $"Seat {seat}");
        }
    }

    [TestMethod]
    [DataRow(4)]
    [DataRow(5)]
    public void PlayerFaces_LieInsideTheBoxWithoutOverlap(int seats)
    {
        var cells = Enumerable.Range(0, seats).Select(i => PopupBox.GetPlayerFaceCell(i, seats)).ToArray();
        foreach (var (x, y, width, height) in cells)
        {
            Assert.IsTrue(x >= 8 && x + width <= 136 && y >= 9 && y + height <= 153, $"{x},{y} {width}x{height}");
            Assert.IsGreaterThanOrEqualTo(32, width, "The portrait must fit.");
        }
        for (int a = 0; a < seats; a++)
        for (int b = a + 1; b < seats; b++)
            Assert.IsTrue(cells[a].X + cells[a].Width <= cells[b].X || cells[b].X + cells[b].Width <= cells[a].X ||
                cells[a].Y + cells[a].Height <= cells[b].Y || cells[b].Y + cells[b].Height <= cells[a].Y, $"{a} and {b}");
        if (seats == 4) // the layout of the original
            CollectionAssert.AreEqual(new[] { (8, 9, 64, 72), (72, 9, 64, 72), (8, 81, 64, 72), (72, 81, 64, 72) }, cells);
    }

    [TestMethod]
    public void PlayerFaces_EverySeatHasItsOwnJump()
    {
        var actions = typeof(PopupBox).GetNestedType("Action", BindingFlags.Public | BindingFlags.NonPublic);
        int first = Convert.ToInt32(Enum.Parse(actions, "JumpToPlayer1"));
        foreach (int seat in Seats)
            Assert.AreEqual($"JumpToPlayer{seat + 1}", Enum.ToObject(actions, first + seat).ToString());
    }

    [TestMethod]
    public void JoiningPlayer_GetsAFaceOnEverySeat()
    {
        PlayerFace[] own = [PlayerFace.FriendBlue, PlayerFace.Friend, PlayerFace.FriendMagenta, PlayerFace.FriendYellow];
        foreach (int seat in Seats)
        {
            var face = GameInitBox.GetJoiningPlayerFace((uint)seat, _ => true);
            Assert.IsTrue(face.IsHuman(), $"Seat {seat}");
            if (seat < own.Length)
                Assert.AreEqual(own[seat], face);
            Assert.AreEqual(PlayerFace.FriendYellow,
                GameInitBox.GetJoiningPlayerFace((uint)seat, f => f == PlayerFace.FriendYellow), $"Seat {seat}, one face left");
            Assert.AreEqual(PlayerFace.Friend, GameInitBox.GetJoiningPlayerFace((uint)seat, _ => false), $"Seat {seat}, none left");
        }
    }
}
