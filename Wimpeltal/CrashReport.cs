using System;
using System.Collections;
using System.IO;
using System.Text;

namespace Wimpeltal;

internal static class CrashReport
{
    static readonly object WriteLock = new();

    internal static void Record(string source, Exception exception)
    {
        Environment.ExitCode = 1;
        string text = Format(source, exception);
        lock (WriteLock)
        {
            string folder = Path.GetDirectoryName(FileSystem.Paths.UserConfigPath);
            if (!TryAppend(Path.Combine(folder, "crash.log"), text))
                TryAppend(Path.Combine(Path.GetTempPath(), "Wimpeltal-crash.log"), text);

            Log.Error.Write(ErrorSystemType.Application, text);
        }
    }

    static string Format(string source, Exception exception)
    {
        var report = new StringBuilder()
            .AppendLine($"{DateTimeOffset.Now:O} | {Global.VERSION} | PID {Environment.ProcessId} | {source}")
            .AppendLine($"{Environment.OSVersion} | .NET {Environment.Version}");
        try
        {
            var manager = GameManager.Instance;
            var game = (exception as WimpeltalException)?.Game ?? manager.GetCurrentGame();
            if (game != null)
            {
                string save = Path.GetFileName(manager.GetCurrentGameSaveFile());
                report.AppendLine($"Game: {game.GameTime}s, speed {game.GameSpeed}, save {save ?? "(new game)"}");
            }
        }
        catch (Exception contextError)
        {
            report.AppendLine($"Game context unavailable: {contextError.Message}");
        }

        for (Exception current = exception; current != null; current = current.InnerException)
        {
            report.AppendLine($"{current.GetType().FullName}: {current.Message}");
            if (current is WimpeltalException wrapped && !string.IsNullOrEmpty(wrapped.SourceFile))
                report.AppendLine($"Reported at {Path.GetFileName(wrapped.SourceFile)}:{wrapped.SourceLineNumber}");
            foreach (DictionaryEntry entry in current.Data)
                report.AppendLine($"{entry.Key}: {entry.Value}");
            if (current.StackTrace != null)
                report.AppendLine(current.StackTrace);
        }
        return report.AppendLine().ToString();
    }

    static bool TryAppend(string path, string report)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.AppendAllText(path, report);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
