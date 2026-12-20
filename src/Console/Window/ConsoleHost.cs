using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using RackPilot;

// One WebView survives hiding, reopening and changing displays. The two
// borderless surfaces are owned by the game, never desktop-wide topmost.
internal sealed class ConsoleHost : ApplicationContext
{
    readonly Process game;
    readonly string data;
    readonly Form panel = new()
    {
        Text = "RackTide Console",
        StartPosition = FormStartPosition.Manual,
        BackColor = Color.FromArgb(25, 35, 48),
        AutoScaleMode = AutoScaleMode.None
    };
    readonly Form shade = new()
    {
        Text = "RackTide backdrop",
        FormBorderStyle = FormBorderStyle.None,
        StartPosition = FormStartPosition.Manual,
        ShowInTaskbar = false,
        Opacity = .52,
        BackColor = Color.FromArgb(6, 12, 22)
    };
    readonly WebView2 web = new() { Dock = DockStyle.Fill, DefaultBackgroundColor = Color.FromArgb(25, 35, 48) };
    readonly System.Windows.Forms.Timer timer = new() { Interval = 60 };
    Rectangle windowBounds;
    bool windowed, ready, closing, pendingCabling;
    nint gameWindow;
    public Exception? Failure { get; private set; }

    internal static bool IsConsole(Uri uri) => uri.Scheme == "http" && uri.Host == "127.0.0.1" &&
        uri.Port == 8178 && uri.UserInfo.Length == 0 && uri.AbsolutePath is "/" or "/index.html";
    static bool Allowed(string url) => Uri.TryCreate(url, UriKind.Absolute, out var uri) && IsConsole(uri);

    public ConsoleHost(Process game, Uri address, string data, string profileRoot)
    {
        this.game = game;
        this.data = data;
        windowed = ConsoleDisplay.ReadWindowed(data);
        panel.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        panel.Controls.Add(web);
        panel.FormClosing += (_, e) =>
        {
            if (closing || e.CloseReason != CloseReason.UserClosing) return;
            e.Cancel = true;
            Dismiss();
        };
        shade.MouseUp += (_, _) => Dismiss();
        timer.Tick += (_, _) =>
        {
            if (game.HasExited) { Quit(); return; }
            if (windowed || !panel.Visible) return;
            if (!FollowGame()) Dismiss(false);
        };
        // Start after the STA message loop exists, including for the first
        // asynchronous WebView creation and command arriving during startup.
        _ = panel.Handle;
        panel.BeginInvoke(new Action(async () =>
        {
            try
            {
                Present(windowed);
                timer.Start();
                _ = ReadCommands();
                var environment = await CoreWebView2Environment.CreateAsync(null, Path.Combine(profileRoot, "console"));
                if (closing) return;
                await web.EnsureCoreWebView2Async(environment);
                if (closing) return;
                var core = web.CoreWebView2;
                core.Settings.AreHostObjectsAllowed = false;
                core.Settings.AreDevToolsEnabled = false;
                core.Settings.AreDefaultContextMenusEnabled = false;
                core.Settings.AreBrowserAcceleratorKeysEnabled = false;
                core.NavigationStarting += (_, e) =>
                {
                    if (!Allowed(e.Uri)) e.Cancel = true;
                    else ready = false;
                };
                core.NewWindowRequested += (_, e) =>
                {
                    e.Handled = true;
                    const string workshop = "https://steamcommunity.com/sharedfiles/filedetails/?id=3849340673";
                    if (!e.IsUserInitiated || e.Uri != workshop || !Allowed(core.Source)) return;
                    try { Process.Start(new ProcessStartInfo(workshop) { UseShellExecute = true })?.Dispose(); }
                    catch (System.ComponentModel.Win32Exception) { Notify("Could not open the Workshop page."); }
                };
                core.WebMessageReceived += (_, e) =>
                {
                    if (!Allowed(e.Source) || !Allowed(core.Source)) return;
                    string command;
                    try { command = e.TryGetWebMessageAsString(); } catch (ArgumentException) { return; }
                    Command(command);
                };
                core.Navigate(address.AbsoluteUri);
                if (panel.Visible) web.Focus();
            }
            catch (Exception ex) { if (!closing) { Failure = ex; Quit(); } }
        }));
    }

    async Task ReadCommands()
    {
        // This is the private pipe inherited from the launching mod. Reading
        // the WinExe's standard input can block, so keep it off the UI thread.
        try
        {
            using var input = new StreamReader(Console.OpenStandardInput());
            while (!closing)
            {
                var command = await Task.Run(input.ReadLine);
                if (closing) return;
                if (command == null) { Quit(); return; }
                if (command is not ("show" or "cabling")) continue;
                pendingCabling |= command == "cabling";
                if (!panel.Visible) Present(windowed);
                else { Activate(); Notify(); }
            }
        }
        catch (Exception ex) { if (!closing) { Failure = ex; Quit(); } }
    }

    void Command(string command)
    {
        if (command == "ready") { ready = true; Notify(); return; }
        if (!ready || !panel.Visible) return;
        if (command == "hide") { Dismiss(); return; }
        if (command is not ("overlay" or "window")) return;
        var next = command == "window";
        if (next == windowed) return;
        if (!next && !FindGame())
        {
            Notify("Restore the game window before switching to the overlay.");
            return;
        }
        try
        {
            ConsoleDisplay.Save(data, next);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Notify("Unable to save the display mode.");
            return;
        }
        Present(next);
    }

    void Notify(string? error = null)
    {
        if (!ready || closing) return;
        web.CoreWebView2.PostWebMessageAsJson(System.Text.Json.JsonSerializer.Serialize(new
        {
            display = windowed ? "window" : "overlay",
            visible = panel.Visible,
            cabling = pendingCabling,
            error
        }));
        pendingCabling = false;
    }

    void Present(bool separate)
    {
        if (windowed && panel.Visible)
            windowBounds = panel.WindowState == FormWindowState.Normal ? panel.Bounds : panel.RestoreBounds;
        panel.Hide();
        shade.Hide();
        panel.Owner = null;
        panel.WindowState = FormWindowState.Normal;
        windowed = separate || !FindGame();
        timer.Interval = windowed ? 1000 : 60;
        panel.FormBorderStyle = windowed ? FormBorderStyle.Sizable : FormBorderStyle.None;
        panel.ShowInTaskbar = windowed;
        if (windowed)
        {
            var area = Screen.FromHandle(gameWindow).WorkingArea;
            var w = Math.Min(1440, area.Width);
            var h = Math.Min(1000, area.Height);
            panel.Bounds = windowBounds.IsEmpty || !Screen.AllScreens.Any(s => s.WorkingArea.IntersectsWith(windowBounds))
                ? new Rectangle(area.X + (area.Width - w) / 2, area.Y + (area.Height - h) / 2, w, h) : windowBounds;
            panel.Show();
        }
        else
        {
            FollowGame();
            shade.Show(new GameOwner(gameWindow));
            panel.Show(shade);
        }
        Activate();
        Notify();
    }

    void Activate()
    {
        if (panel.WindowState == FormWindowState.Minimized) panel.WindowState = FormWindowState.Normal;
        panel.Activate();
        SetForegroundWindow(panel.Handle);
        web.Focus();
    }

    void Dismiss(bool focusGame = true)
    {
        timer.Interval = 1000;
        if (windowed) windowBounds = panel.WindowState == FormWindowState.Normal ? panel.Bounds : panel.RestoreBounds;
        panel.Hide();
        shade.Hide();
        Notify();
        if (focusGame && FindGame()) SetForegroundWindow(gameWindow);
    }

    bool FindGame()
    {
        if (game.HasExited) return false;
        game.Refresh();
        gameWindow = game.MainWindowHandle;
        return ClientArea(out _);
    }

    bool ClientArea(out Rectangle bounds)
    {
        bounds = default;
        if (gameWindow == 0 || IsIconic(gameWindow) || !IsWindowVisible(gameWindow) ||
            GetWindowThreadProcessId(gameWindow, out var pid) == 0 || pid != game.Id ||
            !GetClientRect(gameWindow, out var rect) || rect.Right <= 0 || rect.Bottom <= 0) return false;
        Point origin = default;
        if (!ClientToScreen(gameWindow, ref origin)) return false;
        bounds = new Rectangle(origin.X, origin.Y, rect.Right, rect.Bottom);
        return true;
    }

    bool FollowGame()
    {
        if (!ClientArea(out var area)) return false;
        if (shade.Bounds != area) shade.Bounds = area;
        int inset = Math.Min(area.Width, area.Height) / 30;
        var bounds = Rectangle.Inflate(area, -inset, -inset);
        if (panel.Bounds != bounds) panel.Bounds = bounds;
        return true;
    }

    void Quit()
    {
        if (closing) return;
        closing = true;
        timer.Stop();
        panel.Close();
        shade.Close();
        ExitThread();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { closing = true; timer.Dispose(); panel.Dispose(); shade.Dispose(); }
        base.Dispose(disposing);
    }

    sealed record GameOwner(nint Handle) : IWin32Window;
    [StructLayout(LayoutKind.Sequential)] struct Rect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] static extern bool GetClientRect(nint window, out Rect bounds);
    [DllImport("user32.dll")] static extern bool ClientToScreen(nint window, ref Point point);
    [DllImport("user32.dll")] static extern bool IsIconic(nint window);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(nint window, out int pid);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(nint window);
}
