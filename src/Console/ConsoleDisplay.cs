namespace RackPilot;

internal static class ConsoleDisplay
{
    const string FileName = "display-mode.txt";
    public const string DefaultKey = "F7";
    public static string Shortcut(string? setting) => setting?.Trim().ToUpperInvariant() switch
    {
        "NONE" => "None",
        string key when key is "F1" or "F2" or "F3" or "F4" or "F5" or "F6"
            or "F7" or "F8" or "F9" or "F10" or "F11" or "F12" => key,
        _ => DefaultKey
    };
    // Workshop installs may replace only Mods/. Never let an earlier copy
    // of the UI hide the controls needed to exit the new overlay.
    public static bool MatchingWebFolder(string directory, string version)
    {
        try
        {
            var path = Path.Combine(directory, "web", "index.html");
            return File.Exists(path) && File.ReadAllText(path).Contains("Data Center · " + version + "</small>");
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    public static bool ReadWindowed(string directory)
    {
        try
        {
            var path = Path.Combine(directory, FileName);
            return File.Exists(path) && File.ReadAllText(path).Trim() == "Window";
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    public static void Save(string directory, bool windowed)
    {
        var path = Path.Combine(directory, FileName);
        File.WriteAllText(path + ".tmp", windowed ? "Window" : "Overlay");
        File.Move(path + ".tmp", path, true);
    }
}

internal enum ConsoleGesture { None, Show, Cable }

internal sealed class ConsoleShortcut
{
    long? started;

    public ConsoleGesture Poll(bool enabled, bool down, bool held, bool up, long now, bool cabling)
    {
        if (!enabled) { started = null; return ConsoleGesture.None; }
        if (down) started ??= now;
        if (started is not long since) return ConsoleGesture.None;
        if (!held && !up) { started = null; return ConsoleGesture.None; }
        if (cabling && now - since >= 2000)
        {
            started = null;
            return ConsoleGesture.Cable;
        }
        if (!up) return ConsoleGesture.None;
        started = null;
        return ConsoleGesture.Show;
    }
}
