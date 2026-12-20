using System.Diagnostics;
using Microsoft.Win32;

internal static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length is not (3 or 4) || !int.TryParse(args[0], out var gamePid) ||
            !Uri.TryCreate(args[1], UriKind.Absolute, out var address) ||
            !ConsoleHost.IsConsole(address) || (args.Length == 4 && args[3] != "--managed")) return 2;
        using var single = new Mutex(true, "Local\\RackPilot.Window." + gamePid, out var first);
        if (!first) return 0;
        var profileRoot = Path.GetFullPath(args[2]);
        var data = Path.GetDirectoryName(profileRoot)!;
        var log = Path.Combine(data, "window.log");
        if (args.Length == 4)
        {
            try
            {
                ApplicationConfiguration.Initialize();
                using var game = Process.GetProcessById(gamePid);
                if (game.HasExited) return 0;
                using var host = new ConsoleHost(game, address, data, profileRoot);
                Application.Run(host);
                if (host.Failure == null || game.HasExited) return 0;
                File.AppendAllText(log, $"{DateTime.UtcNow:O} Console host unavailable: {host.Failure.Message}{Environment.NewLine}");
            }
            catch (Exception ex)
            {
                try { File.AppendAllText(log, $"{DateTime.UtcNow:O} Console host unavailable: {ex.Message}{Environment.NewLine}"); } catch { }
            }
        }
        // Older Console versions and systems without the embedded runtime.
        return Task.Run(() => BrowserWindow(gamePid, address, profileRoot, log)).GetAwaiter().GetResult();
    }

    static async Task<int> BrowserWindow(int gamePid, Uri address, string profileRoot, string log)
    {
        Process? browser = null;

        // Never attach to a user's existing Chromium session.
        var profile = Path.Combine(profileRoot, gamePid.ToString(System.Globalization.CultureInfo.InvariantCulture));

        try
        {
            using var game = Process.GetProcessById(gamePid);
            if (game.HasExited) return 0;
            Directory.CreateDirectory(profile);
            var executable = FindBrowser() ?? throw new FileNotFoundException("Chrome or Edge is required for the managed RackPilot window.");
            var start = new ProcessStartInfo(executable) { UseShellExecute = false };
            foreach (var argument in new[] { "--app=" + address.AbsoluteUri, "--user-data-dir=" + profile,
        "--no-first-run", "--no-default-browser-check", "--disable-session-crashed-bubble", "--window-size=1440,1000" }) start.ArgumentList.Add(argument);
            browser = Process.Start(start) ?? throw new InvalidOperationException("The browser did not start.");
            using var identity = await WindowIdentity.Attach(browser, Path.Combine(AppContext.BaseDirectory, "racktide.ico"));
            File.AppendAllText(log, $"{DateTime.UtcNow:O} Opened owned window; game PID {gamePid}; browser PID {browser.Id}.{Environment.NewLine}");
            await Task.WhenAny(game.WaitForExitAsync(), browser.WaitForExitAsync());
            if (browser.HasExited) return 0;
            if (!browser.HasExited)
            {
                browser.Refresh();
                browser.CloseMainWindow();
                if (!browser.WaitForExit(4000)) browser.Kill(entireProcessTree: true);
            }
            File.AppendAllText(log, $"{DateTime.UtcNow:O} Game exited; owned window closed.{Environment.NewLine}");
            return 0;
        }
        catch (Exception ex)
        {
            try { File.AppendAllText(log, $"{DateTime.UtcNow:O} {ex.Message}{Environment.NewLine}"); } catch { }
            return 1;
        }
        finally { browser?.Dispose(); }

        static string? FindBrowser()
        {
            var candidates = new List<string>();
            using (var choice = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\Shell\Associations\UrlAssociations\https\UserChoice"))
            {
                var id = choice?.GetValue("ProgId") as string;
                using var command = id == null ? null : Registry.ClassesRoot.OpenSubKey(id + @"\shell\open\command");
                var text = command?.GetValue(null) as string;
                if (text?.StartsWith('"') == true) { var end = text.IndexOf('"', 1); if (end > 1) candidates.Add(text[1..end]); }
            }
            foreach (var hive in new[] { Registry.CurrentUser, Registry.LocalMachine })
                foreach (var app in new[] { "chrome.exe", "msedge.exe" })
                {
                    using var key = hive.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\App Paths\" + app);
                    if (key?.GetValue(null) is string path) candidates.Add(path.Trim('"'));
                }
            candidates.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Google", "Chrome", "Application", "chrome.exe"));
            candidates.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Microsoft", "Edge", "Application", "msedge.exe"));
            return candidates.FirstOrDefault(x => File.Exists(x) && Path.GetFileName(x).ToLowerInvariant() is "chrome.exe" or "msedge.exe");
        }
    }
}
