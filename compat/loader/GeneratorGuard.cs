using System;
using System.IO;
using MelonLoader.Utils;

namespace MelonLoader.Il2CppAssemblyGenerator;

// Added to the pinned upstream assembly generator by Build-LoaderCompatibility.
internal partial class Core
{
    private static int Run()
    {
        try
        {
            if (File.Exists(Path.Combine(MelonEnvironment.UserDataDirectory, "RackTide", "loader-safe-mode")))
            {
                Logger.Warning("RackTide loader safe mode: mods skipped for this session; Unity can continue without them.");
                return 1;
            }
            using var metadata = File.OpenRead(Path.Combine(MelonEnvironment.Il2CppDataDirectory, "Metadata", "global-metadata.dat"));
            var engine = InternalUtils.UnityInformationHandler.EngineVersion;
            if (!RackTide.Runtime.MetadataPreflight.EngineSupported(engine.Major, engine.Minor))
            {
                Logger.Error($"Unity {engine} is newer than this compatibility build supports. Mods skipped for this session; Unity can continue without them.");
                return 1;
            }
            if (!RackTide.Runtime.MetadataPreflight.Check(metadata, out var diagnostic))
            {
                Logger.Error(diagnostic + " Mods skipped for this session; update the compatibility layer. Unity can continue without mods.");
                return 1;
            }
            return RunCompatible();
        }
        catch (Exception ex)
        {
            Logger.Error("Mod assembly generation stopped safely: " + ex);
            return 1;
        }
    }
}
