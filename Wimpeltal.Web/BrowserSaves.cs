using Microsoft.JSInterop;

namespace Wimpeltal.Web;

public static partial class BrowserGame
{
    [JSInvokable]
    public static byte[] RecoverySnapshot()
    {
        if (view?.RecoverableGame is not { } game) return null;
        return SnapshotGame(game);
    }

    internal static byte[] SnapshotGame(Game game)
    {
        view?.StoreChronicle(game);
        using var snapshot = new MemoryStream();
        GameSave.Write(snapshot, game);
        return snapshot.ToArray();
    }

    [JSInvokable]
    public static bool ResumeGame(byte[] bytes) => bytes is { Length: > 0 } && view?.ResumeGame(bytes) == true;

    // The browser only calls this after committing a remote change to IndexedDB.
    [JSInvokable]
    public static bool RefreshSyncedSave(string file, bool deleted)
    {
        if (quitting || !IsSaveName(file) || store.LastPersistence?.IsCompleted == false ||
            CurrentSaveNames().Contains(Path.GetFileNameWithoutExtension(file))) return false;
        try
        {
            if (deleted) File.Delete(Path.Combine(store.FolderPath, file));
            else RestoreSlot(file);
            return true;
        }
        catch (IOException) { return false; }
    }

    [JSInvokable]
    public static string[] SaveNames() => store.GetSavedGames().Select(s => s.Name).Order().ToArray();

    // A3: four values per entry of SaveNames(), in the same order: game type,
    // mission level, tutorial level, played seconds (-1 = unknown). Reads
    // only the head of each file; the game is never loaded for the list.
    [JSInvokable]
    public static int[] SaveDetails()
    {
        var result = new List<int>();
        foreach (var save in store.GetSavedGames().OrderBy(s => s.Name))
        {
            var summary = GameStore.ReadSummary(save.Path);
            result.Add(summary.GameType);
            result.Add(summary.MissionLevel);
            result.Add(summary.TutorialLevel);
            result.Add((int)Math.Min(int.MaxValue, summary.GameSeconds));
        }
        return result.ToArray();
    }

    // Slots this tab is playing: the file it was loaded from or saved to and
    // its rolling quick save. The list never deletes these, and other tabs
    // learn about them through a Web Lock (saves.js).
    [JSInvokable]
    public static string[] CurrentSaveNames()
    {
        var manager = GameManager.Instance;
        if (manager.GetCurrentGame() == null) return [];
        return new[] { manager.GetCurrentGameSaveFile(), manager.GetCurrentQuickSaveFile() }
            .Where(path => !string.IsNullOrEmpty(path) && IsSaveName(Path.GetFileName(path)) &&
                string.Equals(Path.GetDirectoryName(path), store.FolderPath, StringComparison.Ordinal))
            .Select(Path.GetFileNameWithoutExtension).Distinct().ToArray();
    }

    // Checked before the IndexedDB entry is removed: an existing regular
    // slot, not in use by this tab and no save running.
    [JSInvokable]
    public static bool CanDeleteSave(string name) =>
        !quitting && IsSaveName(name + ".save") && !CurrentSaveNames().Contains(name) &&
        store.GetSavedGames().Exists(s => s.Name == name && s.SaveType == GameStore.SaveInfo.Type.Regular &&
            string.Equals(Path.GetDirectoryName(s.Path), store.FolderPath, StringComparison.Ordinal));

    [JSInvokable]
    public static byte[] SaveSnapshot(string name)
    {
        if (!CanDeleteSave(name)) return null;
        return File.ReadAllBytes(Path.Combine(store.FolderPath, name + ".save"));
    }

    // Called only after IndexedDB committed the deletion.
    [JSInvokable]
    public static bool ForgetSave(string name)
    {
        if (!IsSaveName(name + ".save")) return false;
        string path = Path.Combine(store.FolderPath, name + ".save");
        if (!File.Exists(path)) return false;
        File.Delete(path);
        return true;
    }

    [JSInvokable]
    public static bool LoadNamedGame(string name)
    {
        if (!IsSaveName(name + ".save")) return false;
        var selected = store.GetSavedGames().Find(s => s.Name == name);
        return selected != null && view.LoadStoredGame(selected.Path);
    }

    [JSInvokable]
    public static async Task<bool> SaveNamedGame(string name, bool replace)
    {
        if (!view.CanSaveNamedGame || quitting || string.IsNullOrWhiteSpace(name) ||
            name.Length > 128 || System.Text.Encoding.UTF8.GetByteCount(name) > 250 || name.Any(char.IsControl) || !IsSaveName(name + ".save"))
            return false;
        string path = Path.Combine(store.FolderPath, name + ".save");
        if (File.Exists(path) != replace) return false;

        quitting = true;
        try
        {
            // Keep the dialog open until IndexedDB has committed the transaction.
            return await GameManager.Instance.SaveCurrentGameAsync(path);
        }
        catch (Exception) { return false; }
        finally { quitting = false; }
    }
}

internal sealed partial class BrowserView
{
    // A tutorial must not replace a settlement the player may want to resume.
    internal Game RecoverableGame => gui.ActiveViewer.MainInterface is
        { Ingame: true, AccessRights: Viewer.Access.Player, Game: { TutorialLevel: 0, Online: null } game } &&
        game == GameManager.Instance.GetCurrentGame() ? game : null;

    internal bool ResumeGame(byte[] bytes)
    {
        if (choosingSave || gui.ActiveViewer.MainInterface?.GameInitBox is not { Displayed: true } menu)
            return false;
        using var snapshot = new MemoryStream(bytes, writable: false);
        return menu.LoadStoredGame(null, snapshot);
    }

    bool choosingSave;
    internal bool CanSaveNamedGame => gui.ActiveViewer.MainInterface is
        { AccessRights: Viewer.Access.Player, Game.Online: null, PopupBox.ExternalMenu: "save" };

    internal bool LoadStoredGame(string path)
    {
        if (!choosingSave || gui.ActiveViewer.MainInterface?.GameInitBox is not { Displayed: true } menu ||
            MultiplayerSaveInfo.Read(path) != null || !menu.LoadStoredGame(path))
            return false;
        choosingSave = false;
        return true;
    }
}
