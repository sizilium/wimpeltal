using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Wimpeltal
{
    public sealed record HeadlessPlayerSnapshot(
        uint Index, PlayerFace Face, bool HasCastle, bool CastleEstablished,
        int CompletedBuildings, int IncompleteBuildings, uint LandArea,
        uint BuildingScore, uint MilitaryScore, uint Score, int Serfs, int Knights);

    /// <summary>Creates and inspects deterministic AI matches driven by <see cref="Game.Update"/>.</summary>
    public static class HeadlessGame
    {
        static readonly PlayerFace[] DefaultFaces =
        [
            PlayerFace.KingRolph, PlayerFace.HomenDoublehorn, PlayerFace.Sollok, PlayerFace.CountAldaba, PlayerFace.Kallina
        ];

        public static Game Create(string seed, uint mapSize = 3, int playerCount = 2)
        {
            if (playerCount < 2 || playerCount > Game.MAX_PLAYER_COUNT)
                throw new ArgumentOutOfRangeException(nameof(playerCount), $"Choose between 2 and {Game.MAX_PLAYER_COUNT} AI players.");

            var players = new PlayerInfo[playerCount];
            for (int i = 0; i < players.Length; ++i)
                players[i] = new PlayerInfo(DefaultFaces[i], PlayerInfo.PlayerColors[i], 40, 40);

            return Create(seed, mapSize, players);
        }

        public static Game Create(string seed, uint mapSize, IReadOnlyList<PlayerInfo> players)
        {
            ArgumentNullException.ThrowIfNull(seed);
            ArgumentNullException.ThrowIfNull(players);
            if (seed.Length != 16 || seed.Any(digit => digit is < '1' or > '8'))
                throw new ArgumentException("Use a 16-digit map seed containing only digits 1 through 8.", nameof(seed));
            if (mapSize is < 3 or > Game.MaxMapSize)
                throw new ArgumentOutOfRangeException(nameof(mapSize), $"Choose a map size between 3 and {Game.MaxMapSize}.");
            if (players.Count < 2 || players.Count > Game.MAX_PLAYER_COUNT)
                throw new ArgumentException($"Choose between 2 and {Game.MAX_PLAYER_COUNT} AI players.", nameof(players));

            var roster = new PlayerInfo[players.Count];
            for (int i = 0; i < roster.Length; ++i)
            {
                var player = players[i];
                if (player == null || player.Face is < PlayerFace.LadyAmalie or > PlayerFace.Sollok ||
                    player.Intelligence > 40 || player.Supplies > 40)
                {
                    throw new ArgumentException("Each slot needs an AI character and settings between 0 and 40.", nameof(players));
                }

                // Capture the settings so callers cannot change an in-progress match through PlayerInfo.
                roster[i] = new PlayerInfo(player.Face, PlayerInfo.PlayerColors[i],
                    player.Intelligence, player.Supplies);
            }

            var random = new Random(seed);
            var game = new GameInfo(random, mapSize, roster).Instantiate(null, null, random);
            return game ?? throw new InvalidOperationException("Could not initialize the match.");
        }

        /// <summary>Loads a game using the regular save reader, without graphics or audio.</summary>
        public static Game Load(string path)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(path);
            if (!GameStore.Instance.Load(path, GameSave.CreateHeadlessGame, out var game))
                throw new IOException($"Could not load save game '{path}'.");

            game.Resume();
            return game;
        }

        /// <summary>Loads and resumes a save without accessing the host's filesystem.</summary>
        public static Game Load(Stream source, bool legacyAmiga = false)
        {
            var game = GameSave.Load(source, legacyAmiga);
            game.Resume();
            return game;
        }

        public static IReadOnlyList<HeadlessPlayerSnapshot> GetPlayers(Game game)
        {
            ArgumentNullException.ThrowIfNull(game);
            return game.Players.OrderBy(player => player.Index).Select(player =>
            {
                var buildings = game.GetPlayerBuildings(player).Where(building => !building.IsBurning).ToArray();
                var serfs = game.GetPlayerSerfs(player).Where(serf => serf.SerfType != Serf.Type.None).ToArray();
                return new HeadlessPlayerSnapshot(player.Index, player.Face,
                    buildings.Any(building => building.BuildingType == Building.Type.Castle), player.HasCastle,
                    buildings.Count(building => building.BuildingType != Building.Type.Castle && building.IsDone),
                    buildings.Count(building => building.BuildingType != Building.Type.Castle && !building.IsDone),
                    player.LandArea, player.BuildingScore, player.MilitaryScore, player.Score,
                    serfs.Length, serfs.Count(serf => serf.IsKnight));
            }).ToArray();
        }
    }
}
