using System.Diagnostics;
using System.Text.RegularExpressions;
if (args.Length == 3 && args[0] == "overlay") { OverlaySmoke.Run(args[1],args[2]); return; }
if (args.Length == 1 && args[0] == "fixture") { await Task.Delay(TimeSpan.FromSeconds(45)); return; }
var root = Path.GetFullPath(args[0]);
Directory.CreateDirectory(root);
var helper = Path.GetFullPath(args[1]);
var gameStart = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false, CreateNoWindow = true };
gameStart.ArgumentList.Add("fixture");
using var fixture = Process.Start(gameStart)!;
var helperStart = new ProcessStartInfo(helper) { UseShellExecute = false, CreateNoWindow = true };
foreach (var value in new[] { fixture.Id.ToString(), "http://127.0.0.1:8178/", Path.Combine(root, "browser") }) helperStart.ArgumentList.Add(value);
using var watcher = Process.Start(helperStart)!;
var log = Path.Combine(root, "window.log");
int browserPid = 0;
try
{
    var deadline = DateTime.UtcNow.AddSeconds(15);
    while (DateTime.UtcNow < deadline && !watcher.HasExited)
    {
        if (File.Exists(log))
        {
            var matches = Regex.Matches(File.ReadAllText(log), @"game PID (\d+); browser PID (\d+)");
            foreach (Match match in matches) if (int.Parse(match.Groups[1].Value) == fixture.Id) browserPid = int.Parse(match.Groups[2].Value);
            if (browserPid > 0) break;
        }
        await Task.Delay(250);
    }
    if (browserPid <= 0) throw new Exception("Managed browser did not open: " + (File.Exists(log) ? File.ReadAllText(log) : "no log"));
    using var browser = Process.GetProcessById(browserPid);
    await Task.Delay(2500);
    if (browser.HasExited) throw new Exception("Browser exited while fixture was running.");
    fixture.Kill(); await fixture.WaitForExitAsync();
    await watcher.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(12));
    browser.Refresh();
    if (!browser.HasExited || watcher.ExitCode != 0) throw new Exception("Managed browser did not close with fixture.");
    Console.WriteLine($"PASS: owned browser PID {browserPid} opened, stayed open while fixture ran, and closed after fixture exit. Watcher exit 0.");
}
finally { if (!fixture.HasExited) fixture.Kill(); }
