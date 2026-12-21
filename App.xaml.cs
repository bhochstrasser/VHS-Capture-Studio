using System;
using System.IO;
using System.Windows;

namespace Studio;

public partial class App : Application
{
    internal static readonly string Home = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VHS Capture Studio");
    internal static readonly string SettingsFile = Path.Combine(Home, "settings.json");
    internal static readonly string Logs = Path.Combine(Home, "Logs");

    private static readonly object logGate = new();
    internal static void Log(string message)
    {
        try
        {
            Directory.CreateDirectory(Logs);
            lock (logGate) File.AppendAllText(Path.Combine(Logs, $"{DateTime.Today:yyyy-MM-dd}.log"),
                $"{DateTimeOffset.Now:O}  {message}{Environment.NewLine}");
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
