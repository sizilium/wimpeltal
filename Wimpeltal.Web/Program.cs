using System.Runtime.InteropServices.JavaScript;
using System.Text.Json;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using Microsoft.JSInterop;
using Wimpeltal.Localization;

namespace Wimpeltal.Web;

internal static partial class Program
{
    [JSImport("globalThis.wimpeltalStartupFailed")]
    static partial void StartupFailed();

    static async Task Main(string[] args)
    {
        try
        {
            var builder = WebAssemblyHostBuilder.CreateDefault(args);
            await JSHost.ImportAsync(BrowserInterop.Module, new Uri(new Uri(builder.HostEnvironment.BaseAddress), "wimpeltal.js").AbsoluteUri);
            Global.UseReleaseVersion(BrowserInterop.ReleaseVersion());
            BrowserGame.RestoreLanguage();
            BrowserInterop.Start();
            await builder.Build().RunAsync();
        }
        catch (Exception error)
        {
            StartupFailed();
            Console.Error.WriteLine(error);
            throw;
        }
    }
}

public static partial class BrowserGame
{
    static BrowserView view;
    static string MenuVersion => $"{Global.APP_NAME} {Global.MenuVersion}";
    static BrowserGameStore store;
    static string lastLanguage;

    internal static void RestoreLanguage()
    {
        var preference = BrowserInterop.LanguagePreference();
        UserConfig.Game.Language = LanguageSettings.IsSupported(preference) ? preference : "system";
        SyncLanguage();
    }

    static void SyncLanguage()
    {
        var preference = UserConfig.Game.Language;
        if (lastLanguage == preference)
            return;

        lastLanguage = preference;
        BrowserInterop.ApplyLanguage(preference, Strings.Culture.TwoLetterISOLanguageName);
    }

    [JSInvokable]
    public static async Task<string> PrepareMenu()
    {
        store = BrowserGameStore.Install();
        foreach (var name in JsonSerializer.Deserialize<string[]>(await BrowserInterop.GetSaves(SaveFormat.Current)))
            RestoreSlot(name);
        return MenuVersion;
    }

    [JSInvokable]
    public static async Task StartGame()
    {
        if (view != null)
            return;

        var source = new WebAssets();
        source.Load();

        view = await BrowserView.Create(source);
        BrowserInterop.Ready(view.VirtualScreen.Size.Width, view.VirtualScreen.Size.Height, MenuVersion);
    }

    // True while a paused game leaves the picture to the player alone.
    [JSInvokable]
    public static bool Frame(int quality, bool weak, int cropX, int cropY)
    {
        try
        {
            view?.Render(quality, weak, cropX, cropY);
            SyncLanguage();
            return view?.Paused == true;
        }
        catch (Exception error)
        {
            var cause = error.GetBaseException();
            BrowserInterop.Fail($"{cause.GetType().Name}: {error.Message}\n{cause.StackTrace}");
            return false;
        }
    }

    [JSInvokable]
    public static bool Input(int type, int x, int y, int dx, int dy, int button) =>
        view?.Input((Event.Type)type, x, y, dx, dy, (Event.Button)button) == true;

    [JSInvokable]
    public static bool EditingText() => UI.GuiObject.EditingText;

    [JSInvokable]
    public static void Keyboard(int x, int y, int tabAction) => view?.Keyboard(x, y, tabAction);

    [JSInvokable]
    public static bool ChooseMenu(string choice) => view?.ChooseMenu(choice) == true;

    [JSInvokable]
    public static bool ChooseGameMenu(string action) => view?.ChooseGameMenu(action) == true;

    // The part of the map on the screen, as a player shares it in the chat.
    [JSInvokable]
    public static int[] CameraView() => view?.CameraView() ?? [];

    [JSInvokable]
    public static bool ShowCameraView(int position, int width, int height) => view?.ShowCameraView(position, width, height) == true;

    [JSInvokable]
    public static bool VisitMapTile(int column, int row) => view?.VisitMapTile(column, row) == true;

    [JSInvokable]
    public static int BeerInterval() => view?.BeerInterval ?? 0;

    [JSInvokable]
    public static int[] DistributionValues(string menu) => view?.DistributionValues(menu) ?? [];

    [JSInvokable]
    public static bool SetDistributionValue(string menu, int index, int value) =>
        view?.SetDistributionValue(menu, index, value) == true;

    [JSInvokable]
    public static void FullscreenChanged(bool enabled) => view?.SetFullscreenState(enabled);

    static void RestoreSlot(string name)
    {
        var bytes = BrowserInterop.TakeSave(name);
        if (IsSaveName(name))
            File.WriteAllBytes(Path.Combine(store.FolderPath, name), bytes);
    }

    static bool IsSaveName(string name) => !string.IsNullOrWhiteSpace(name) &&
        !name.Contains('/') && !name.Contains('\\') && !name.Contains('\0') &&
        string.Equals(Path.GetExtension(name), ".save", StringComparison.OrdinalIgnoreCase);

    static bool quitting;

    [JSInvokable]
    public static async Task<bool> SaveBeforeLeaving()
    {
        if (quitting || view?.CanSaveBeforeLeaving != true) return false;
        quitting = true;
        try
        {
            return await GameManager.Instance.SaveCurrentGameAsync() &&
                view.CanSaveBeforeLeaving && view.ChooseGameMenu("QuitConfirm");
        }
        catch (Exception)
        {
            return false;
        }
        finally { quitting = false; }
    }
}

sealed class BrowserGameStore : GameStore, IAsyncSaveStore
{
    BrowserGameStore() : base("/wimpeltal-saves") { }

    public Task<bool> LastPersistence { get; private set; }

    public override bool Save(string path, Game game, bool overwrite = true)
    {
        path = path.Replace(Path.AltDirectorySeparatorChar, Path.DirectorySeparatorChar).ReplaceInvalidPathChars('_');
        if (LastPersistence?.IsCompleted == false || (!overwrite && File.Exists(path)))
            return false;

        LastOperationResult = LastOperationStatus.None;
        LastPersistence = Persist(path, game);
        return !LastPersistence.IsCompleted || LastPersistence.Result;
    }

    async Task<bool> Persist(string path, Game game)
    {
        try
        {
            BrowserInterop.SaveStarted();
            // The local file is the snapshot seen by this tab, not necessarily
            // the latest IndexedDB value. Check both before replacing a slot.
            byte[] expected = Array.Empty<byte>();
            if (File.Exists(path))
            {
                EnsureCanReplace(path);
                expected = File.ReadAllBytes(path);
            }
            var bytes = BrowserGame.SnapshotGame(game);
            if (!await BrowserInterop.StoreSave(Path.GetFileName(path), bytes, expected))
                throw new InvalidDataException("Save slot changed in another tab.");
            // Only committed snapshots may replace entries in the in-memory load list.
            File.WriteAllBytes(path, bytes);
            LastOperationResult = LastOperationStatus.SaveSuccess;
            BrowserInterop.SaveStatus(true, false);
            return true;
        }
        catch (Exception error)
        {
            LastOperationResult = LastOperationStatus.SaveFail;
            BrowserInterop.SaveStatus(false, error is InvalidDataException);
            return false;
        }
    }

    internal static BrowserGameStore Install()
    {
        var store = new BrowserGameStore();
        instance = store;
        return store;
    }
}
