namespace RackAutoCableFix.Wiring;

public static class LocalAccess
{
    public static bool Allows(string? host,string? origin,string? site,int port) =>
        host==$"127.0.0.1:{port}" && (origin==null||origin==$"http://127.0.0.1:{port}") && (site==null||site is "same-origin" or "none");
}
