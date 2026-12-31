/*
 * GameManager.cs - Gameplay related functions
 *
 * Copyright (C) 2017  Wicked_Digger
 * Copyright (C) 2018  Robert Schneckenhaus
 *
 * This file is part of freeserf.net. freeserf.net is based on freeserf.
 *
 * freeserf.net is free software: you can redistribute it and/or modify
 * it under the terms of the GNU General Public License as published by
 * the Free Software Foundation, either version 3 of the License, or
 * (at your option) any later version.
 *
 * freeserf.net is distributed in the hope that it will be useful,
 * but WITHOUT ANY WARRANTY; without even the implied warranty of
 * MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
 * GNU General Public License for more details.
 *
 * You should have received a copy of the GNU General Public License
 * along with freeserf.net. If not, see <http://www.gnu.org/licenses/>.
 */

using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Wimpeltal
{
    internal interface IAsyncSaveStore
    {
        Task<bool> LastPersistence { get; }
    }

    public class GameManager
    {
        public interface IHandler
        {
            void OnNewGame(Game game);
            void OnEndGame(Game game);
        }

        const int MinTimeForSaveConcern = 10000;
        Game currentGame = null;
        DateTime lastSaveTime = DateTime.MinValue;
        // Loading updates lastSaveTime too, but only an acknowledged write
        // permits an immediate exit. Invalidate even during an async write.
        uint inputRevision;
        uint? savedRevision;
        internal void ContinuePlaying()
        {
            inputRevision++;
            savedRevision = null;
        }
        internal bool CanLeaveAfterSave => currentGame != null && savedRevision == inputRevision && !NeedSave();
        string currentGameSaveFile = null;
        // A3: one rolling quick save per session of a game. Runtime only, so
        // the save format stays unchanged; quick saves from earlier sessions
        // are never replaced.
        string quickSaveFile = null;
        readonly List<IHandler> handlers = new List<IHandler>();
        readonly GameStore store;

        static GameManager instance = null;

        public static GameManager Instance
        {
            get
            {
                if (instance == null)
                    instance = new GameManager();

                return instance;
            }
        }

        GameManager() : this(GameStore.Instance)
        {
        }

        internal GameManager(GameStore store)
        {
            this.store = store;
        }

        public void AddHandler(IHandler handler)
        {
            handlers.Add(handler);
        }

        public void DeleteHandler(IHandler handler)
        {
            handlers.Remove(handler);
        }

        public Game GetCurrentGame()
        {
            return currentGame;
        }

        public bool StartRandomGame(Render.IRenderView renderView, Audio.IAudioInterface audioInterface, bool aiPlayersOnly)
        {
            return StartGame(new GameInfo(new Random(), aiPlayersOnly), renderView, audioInterface);
        }

        public bool StartGame(GameInfo gameInfo, Render.IRenderView renderView, Audio.IAudioInterface audioInterface)
        {
            var newGame = gameInfo.Instantiate(renderView, audioInterface);

            if (newGame == null)
            {
                return false;
            }

            lastSaveTime = DateTime.MinValue;
            currentGameSaveFile = null;
            quickSaveFile = null;
            SetCurrentGame(newGame);

            return true;
        }

        public Game PrepareMultiplayerGame(GameInfo gameInfo, Render.IRenderView renderView, Audio.IAudioInterface audioInterface)
        {
            var newGame = gameInfo.Instantiate(renderView, audioInterface);

            if (newGame == null)
            {
                return null;
            }

            // Multiplayer games start paused.
            newGame.TogglePause();

            return newGame;
        }

        public bool StartMultiplayerGame(Game game)
        {
            if (game == null)
            {
                return false;
            }

            lastSaveTime = DateTime.MinValue;
            currentGameSaveFile = null;
            quickSaveFile = null;
            SetCurrentGame(game);

            return true;
        }

        public void CloseGame()
        {
            if (currentGame == null)
                return;

            lastSaveTime = DateTime.MinValue;
            currentGameSaveFile = null;
            quickSaveFile = null;
            SetCurrentGame(null);
        }

        internal const float LoadedGameZoom = 1.0f;

        public bool LoadGame(string path, Render.IRenderView renderView, Audio.IAudioInterface audioInterface, ref Viewer viewer)
        {
            if (!store.Load(path, () => new Game(renderView, audioInterface), out Game newGame))
            {
                return false;
            }

            return ActivateSave(newGame, path, renderView, ref viewer);
        }

        // Recovery snapshots have no user-selected filename. A later quicksave
        // must never inherit a temporary name or the slot of a previous game.
        internal bool ResumeGame(System.IO.Stream source, Render.IRenderView renderView,
            Audio.IAudioInterface audioInterface, ref Viewer viewer)
        {
            Game restored;
            try { restored = GameSave.Load(source, renderView, audioInterface); }
            catch (Exception) { return false; }
            return ActivateSave(restored, null, renderView, ref viewer);
        }

        bool ActivateSave(Game newGame, string path, Render.IRenderView renderView, ref Viewer viewer)
        {
            // Do not tear down the running game until the replacement has loaded.
            CloseGame();
            if (viewer != null && newGame.GetPlayer(0)?.IsAI != false)
                viewer = viewer.ChangeTo(Viewer.Type.LocalSpectator);

            lastSaveTime = DateTime.Now;
            currentGameSaveFile = path;
            quickSaveFile = null;
            SetCurrentGame(newGame);
            renderView?.SetZoom(LoadedGameZoom);
            newGame.TogglePause();

            return true;
        }

        // Synchronous callers (including F5) can only check whether the store
        // accepted a pending write. Dialogs await the actual commit below.
        static bool Accepted(Task<bool> save) => !save.IsCompleted || save.GetAwaiter().GetResult();

        public bool QuickSaveCurrentGame() => Accepted(SaveCurrentGameAsync(quick: true));

        public bool SaveCurrentGame(string path = null) => Accepted(SaveCurrentGameAsync(path));

        internal async Task<bool> SaveCurrentGameAsync(string path = null, bool quick = false)
        {
            var game = currentGame;
            if (game == null || game.Online != null)
                return false;

            ContinuePlaying();
            uint revision = inputRevision;
            string target = store.SaveTarget(string.IsNullOrWhiteSpace(path) ? currentGameSaveFile : path);
            quick |= string.IsNullOrWhiteSpace(target);
            if (quick)
            {
                // The first quick save of a session creates a new timestamped
                // file. Later quick saves of the same game replace that file
                // instead of adding one per F5 or unnamed "save and quit".
                // If the rolling file cannot be replaced (it no longer reads as
                // a save, failed to load, or changed in another tab), the quick
                // save goes to a new file and leaves the old one as it is.
                target = null;
                string rolling = quickSaveFile;
                if (rolling != null && System.IO.File.Exists(rolling) &&
                    await Committed(store.Save(rolling, game)))
                    target = rolling;
                if (target == null)
                {
                    if (game != currentGame ||
                        !store.QuickSave("quicksave", game, out string fresh) || !await Committed(true))
                        return false;
                    target = fresh;
                }
            }
            else if (GameStore.IsLegacyPath(target))
            {
                if (!store.SaveImportedGame(target, game, out var savedPath))
                    return false;
                target = savedPath;
            }
            else if (!store.Save(target, game))
                return false;

            if (store is IAsyncSaveStore pending && !await pending.LastPersistence)
                return false;
            if (game != currentGame)
                return false;
            if (quick)
                quickSaveFile = target;
            else
            {
                currentGameSaveFile = target;
                // A file the player saved by name is never replaced by a quick save.
                if (quickSaveFile != null && SamePath(quickSaveFile, target))
                    quickSaveFile = null;
            }
            lastSaveTime = DateTime.Now;
            if (revision == inputRevision) savedRevision = revision;

            return true;
        }

        async Task<bool> Committed(bool accepted) =>
            accepted && (store is not IAsyncSaveStore pending || await pending.LastPersistence);

        static bool SamePath(string a, string b)
        {
            try
            {
                return string.Equals(System.IO.Path.GetFullPath(a), System.IO.Path.GetFullPath(b),
                    OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
            }
            catch (Exception) { return string.Equals(a, b, StringComparison.Ordinal); }
        }

        void SetCurrentGame(Game newGame)
        {
            ContinuePlaying();
            if (currentGame != null)
            {
                for (int i = handlers.Count - 1; i >= 0; --i)
                {
                    handlers[i].OnEndGame(currentGame);
                }

                // Note: Call this after the handlers are notified so the game and render
                //       data is valid while destroying things like the viewport.
                currentGame.Close();
            }

            currentGame = newGame;

            if (currentGame == null)
            {
                return;
            }

            foreach (var handler in handlers)
            {
                handler.OnNewGame(currentGame);
            }
        }

        public bool NeedSave()
        {
            if (currentGame == null)
                return false;

            return (DateTime.Now - lastSaveTime).TotalMilliseconds >= MinTimeForSaveConcern;
        }

        public string GetCurrentGameSaveFile()
        {
            return currentGameSaveFile;
        }

        /// <summary>The rolling quick save of the current session, if one was written.</summary>
        public string GetCurrentQuickSaveFile()
        {
            return quickSaveFile;
        }
    }
}
