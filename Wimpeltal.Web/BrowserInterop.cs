using System.Runtime.InteropServices.JavaScript;

namespace Wimpeltal.Web;

internal static partial class BrowserInterop
{
    internal const string Module = "wimpeltal";

    [JSImport("start", Module)] internal static partial void Start();
    [JSImport("hasTurnArt", Module)] internal static partial bool HasTurnArt();
    [JSImport("finishWorkerArt", Module)] internal static partial void FinishWorkerArt();
    [JSImport("buildingDetail", Module)] internal static partial int BuildingDetail();
    [JSImport("atlasLimit", Module)] internal static partial int AtlasLimit();
    [JSImport("ready", Module)] internal static partial void Ready(int width, int height, string version);
    [JSImport("fail", Module)] internal static partial void Fail(string message);
    [JSImport("texture", Module)] internal static partial void Texture(int id, int width, int height, int density,
        [JSMarshalAs<JSType.MemoryView>] Span<byte> rgba, int firstRow);
    [JSImport("controlPixels", Module)]
    internal static partial byte[] ControlPixels(int width, int height, string icon, int color, int phase);
    [JSImport("isMapPointVisible", Module)]
    internal static partial bool IsMapPointVisible(double x, double y);
    [JSImport("mapOccluders", Module)]
    internal static partial double[] MapOccluders();
    [JSImport("showLetter", Module)] internal static partial void ShowLetter(string text, string kind, int portrait, string color, string name, int[] cargo, int senderSlot);
    [JSImport("markLetter", Module)] internal static partial void MarkLetter(double x, double y, double width);
    [JSImport("font", Module)] internal static partial byte[] Font();
    [JSImport("smallFont", Module)] internal static partial byte[] SmallFont(bool shadow);
    [JSImport("material", Module)] internal static partial byte[] Material(int index);
    [JSImport("skiffPixels", Module)]
    internal static partial byte[] SkiffPixels(int view, int frame, int width, int height, int seatX, int seatY);
    [JSImport("cargoPixels", Module)]
    internal static partial byte[] CargoPixels(int good, int direction, double lift, int width, int height);
    [JSImport("surveyPixels", Module)]
    internal static partial byte[] SurveyPixels(int direction, bool walking);
    [JSImport("tradePixels", Module)]
    internal static partial byte[] TradePixels(string trade, int direction);
    [JSImport("guardKit", Module)]
    internal static partial byte[] GuardKit(int view, int rank);

    [JSImport("foresterPixels", Module)]
    internal static partial byte[] ForesterPixels(int direction, bool woman);
    [JSImport("paintedSprite", Module)]
    internal static partial byte[] PaintedSprite(int sheet, int cell, int width, int height, bool mirror);
    [JSImport("constructionPlan", Module)]
    internal static partial byte[] ConstructionPlan(int image, int width, int height, bool scaffold);
    [JSImport("rememberMission", Module)] internal static partial void RememberMission(int number);
    [JSImport("unlockedMissions", Module)] internal static partial int UnlockedMissions();
    [JSImport("beginFrame", Module)] internal static partial void BeginFrame(bool menu, bool mission, bool options, int selection, int missionCount, int mapLimit);
    [JSImport("stockCounts", Module)] internal static partial void StockCounts(int[] counts, int[] ranks, bool warehouse);
    [JSImport("workforceCounts", Module)] internal static partial void WorkforceCounts(int[] counts);
    [JSImport("realmReport", Module)] internal static partial void RealmReport(string[] names, int[] values);
    [JSImport("showGameMenu", Module)] internal static partial void ShowGameMenu(string menu, int team, int demolitionType, string flagEffect);
    [JSImport("reportSurvey", Module)] internal static partial void ReportSurvey(string result);
    [JSImport("surveyMarker", Module)]
    internal static partial void SurveyMarker(int index, float x, float y, string stage, float zoom = 1);
    [JSImport("drawSurveyMarkers", Module)]
    internal static partial void DrawSurveyMarkers();
    [JSImport("renderDeposits", Module)]
    internal static partial void RenderDeposits(int[] levels);
    [JSImport("renderHud", Module)]
    internal static partial void RenderHud(string[] actions, int playback, int seconds, bool sites, bool castle,
        int messages, bool canReturn, bool canToggleSites, bool awayFromHome, int fastFactor, int team, bool reading,
        bool watching, bool canMerge, bool founding);
    [JSImport("uploadGround", Module)]
    internal static partial void UploadGround([JSMarshalAs<JSType.MemoryView>] Span<byte> instances);
    [JSImport("drawGround", Module)]
    internal static partial void DrawGround(int texture, int count, float panX, float panY);
    [JSImport("draw", Module)]
    internal static partial void Draw(int texture, int count, int clipBottom, int layer,
        [JSMarshalAs<JSType.MemoryView>] Span<byte> instances);
    [JSImport("fullscreen", Module)] internal static partial void Fullscreen(bool enabled);
    [JSImport("takeSave", Module)] internal static partial byte[] TakeSave(string name);
    [JSImport("getSaves", Module)] internal static partial Task<string> GetSaves(int format);
    [JSImport("storeSave", Module)] internal static partial Task<bool> StoreSave(string name, byte[] bytes, byte[] expected);
    [JSImport("saveStarted", Module)] internal static partial void SaveStarted();
    [JSImport("saveStatus", Module)] internal static partial void SaveStatus(bool saved, bool protectedSlot);
    [JSImport("languagePreference", Module)] internal static partial string LanguagePreference();
    [JSImport("releaseVersion", Module)] internal static partial string ReleaseVersion();
    [JSImport("applyLanguage", Module)] internal static partial void ApplyLanguage(string preference, string language);
    [JSImport("registerSound", Module)] internal static partial void RegisterSound(int track, int sampleRate, byte[] pcm);
    [JSImport("sound", Module)] internal static partial void Sound(int track, double gain);
    [JSImport("buildingLoop", Module)] internal static partial void BuildingLoop(int track, double gain);
    [JSImport("stopSounds", Module)] internal static partial void StopSounds();
    [JSImport("soundGain", Module)] internal static partial void SoundGain(double gain);
    [JSImport("audioVolume", Module)] internal static partial void AudioVolume(string preference, double volume);
    [JSImport("volumePreference", Module)] internal static partial double VolumePreference(string preference, double fallback);
    [JSImport("musicEnabled", Module)] internal static partial void MusicEnabled(bool enabled);
    [JSImport("togglePreference", Module)] internal static partial bool TogglePreference(string name, bool fallback);
    [JSImport("rememberToggle", Module)] internal static partial void RememberToggle(string name, bool enabled);

    [JSImport("siegeMusic", Module)] internal static partial void SiegeMusic(bool active);
    [JSImport("pauseMusic", Module)] internal static partial void PauseMusic(bool paused);
}
