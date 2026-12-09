using System;
using System.IO;

namespace RackTide.Runtime;

// Run before Cpp2IL, interop generation or loading any game-dependent mods.
internal static class MetadataPreflight
{
    public const int MaximumVersion = 108;
    public static bool EngineSupported(int major, int minor) => major > 0 && minor >= 0 && (major < 6000 || major == 6000 && minor <= 6);
    public static bool Check(Stream metadata, out string error)
    {
        try
        {
            using var reader = new BinaryReader(metadata, System.Text.Encoding.UTF8, leaveOpen: true);
            if (reader.ReadUInt32() != 0xFAB11BAF) { error = "Invalid IL2CPP metadata header."; return false; }
            var version = reader.ReadInt32();
            if (version < 23 || version > MaximumVersion)
            { error = $"IL2CPP metadata {version} is unsupported by this compatibility build (23–{MaximumVersion})."; return false; }
            error = ""; return true;
        }
        catch (Exception ex) when (ex is IOException || ex is ObjectDisposedException || ex is NotSupportedException)
        { error = "Cannot read IL2CPP metadata: " + ex.Message; return false; }
    }
}
