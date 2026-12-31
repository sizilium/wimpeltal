using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Wimpeltal.Network;

namespace Wimpeltal.Test.Network;

[TestClass]
public class LobbyDataTests
{
    sealed class Receiver : IRemote
    {
        public byte[] Data { get; private set; }
        public void Send(byte[] rawData) => Data = rawData;
    }

    [TestMethod]
    public void LobbyRoundTripKeepsSuppliesAndAISkillAcrossEmptySlots()
    {
        var receiver = new Receiver();
        var lobby = new LobbyData(1, new LobbyServerInfo(false, false, 4, "1234567812345678"),
        [
            new LobbyPlayerInfo("127.0.0.1", 0, (int)PlayerFace.You, 0, 40),
            new LobbyPlayerInfo(null, 2, (int)PlayerFace.LadyAmalie, 13, 29),
            new LobbyPlayerInfo("127.0.0.2", 4, (int)PlayerFace.Friend, 40, 40)
        ]);
        lobby.Send(receiver);
        // Header + server settings + human + AI + human
        Assert.AreEqual(5 + 18 + 8 + 5 + 8, receiver.Data.Length);
        var parsed = (LobbyData)NetworkDataParser.Parse(receiver.Data).Single();
        Assert.AreEqual(5, parsed.Players.Count);
        Assert.AreEqual(0, parsed.Players[0].Supplies);
        Assert.IsNull(parsed.Players[1]);
        Assert.AreEqual(13, parsed.Players[2].Supplies);
        Assert.AreEqual(29, parsed.Players[2].Intelligence);
        Assert.IsNull(parsed.Players[3]);
        Assert.AreEqual("127.0.0.2", parsed.Players[4].Identification);
        Assert.AreEqual(40, parsed.Players[4].Supplies);
    }

    [TestMethod]
    public void ClientChangesOnlyStartingSupplies()
    {
        var receiver = new Receiver();
        UserActionData.CreateChangeValuesUserAction(1, 37).Send(receiver);
        var action = (UserActionData)NetworkDataParser.Parse(receiver.Data).Single();
        Assert.AreEqual(UserAction.ChangeValues, action.UserAction);
        CollectionAssert.AreEqual(new byte[] { 37 }, action.Parameters);
    }
}
