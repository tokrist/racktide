using System.Net;

namespace RackPilot;

// CableFlow registers with the Console host rather than opening another server
// or browser. Both pages retain the same loopback Host/Origin checks.
public static class CablingModule
{
    public const int ApiVersion = 1;
    static Func<HttpListenerContext, Task>? handler;
    internal static Action? OpenConsole;
    internal static Action? ConnectRack;
    public static void RegisterRackConnect(Action connect) => ConnectRack = connect;
    internal static bool Available => Volatile.Read(ref handler) != null;

    public static void Register(Func<HttpListenerContext, Task> requestHandler)
        => Interlocked.Exchange(ref handler, requestHandler ?? throw new ArgumentNullException(nameof(requestHandler)));
    public static void Unregister(Func<HttpListenerContext, Task> requestHandler)
    {
        if (Interlocked.CompareExchange(ref handler, null, requestHandler) == requestHandler)
            ConnectRack = null;
    }
    public static void Open() => OpenConsole?.Invoke();
    internal static Task? Handle(HttpListenerContext context) => Volatile.Read(ref handler)?.Invoke(context);
}
