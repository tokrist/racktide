param([Parameter(Mandatory)][string]$MelonLoaderSource,[Parameter(Mandatory)][string]$InteropSource)
$ErrorActionPreference='Stop'
function Replace-One([string]$Path,[string]$Before,[string]$After){
 $text=Get-Content -LiteralPath $Path -Raw
 if(([regex]::Matches($text,[regex]::Escape($Before))).Count -ne 1){throw "Pinned source does not match expected patch: $Path / $Before"}
 [IO.File]::WriteAllText($Path,$text.Replace($Before,$After))
}
$ml=$MelonLoaderSource;$interop=$InteropSource
# Compile-time name only: MonoField was removed from Unity's new mscorlib.
Replace-One "$interop/Il2CppInterop.Runtime/Injection/Hooks/Class_GetFieldDefaultValue_Hook.cs" 'nameof(Il2CppSystem.Reflection.MonoField.GetValueInternal)' '"GetValueInternal"'
# Preserve MelonLoader 0.7.3's RuntimeConfiguration ABI. Internal handlers still
# use upstream's UnityVersion and its updated Unity 6.6 native structures.
$runtime="$interop/Il2CppInterop.Runtime/Startup/Il2CppInteropRuntime.cs"
Replace-One $runtime 'public UnityVersion UnityVersion { get; init; }' 'public System.Version UnityVersion { get; init; }'
Replace-One $runtime 'UnityVersion = configuration.UnityVersion,' 'UnityVersion = new UnityVersion((ushort)configuration.UnityVersion.Major, (ushort)configuration.UnityVersion.Minor, (ushort)configuration.UnityVersion.Build),'
$project="$ml/MelonLoader/MelonLoader.csproj"
Replace-One $project '<TargetFrameworks>$(MonoTarget);$(MonoBleedingEdgeTarget);$(DotNetTarget)</TargetFrameworks>' '<TargetFramework>net6.0</TargetFramework>'
foreach($part in @('Common','Runtime','Generator','HarmonySupport')){
 $path=[Security.SecurityElement]::Escape("$interop/Il2CppInterop.$part/Il2CppInterop.$part.csproj")
 Replace-One $project ('<PackageReference Include="Il2CppInterop.'+$part+'" Version="$(Il2CppInteropVersion)" />') ('<ProjectReference Include="'+$path+'" />')
}
# Rebuilding against AsmResolver 6 also updates optional-argument call sites in
# MelonLoader's assembly verifier; copying only the generator is insufficient.
Replace-One "$ml/MelonLoader/SupportModule/SupportModule.cs" 'MelonDebug.Error($"Support Module' 'MelonLogger.Error($"Support Module'
Replace-One "$ml/MelonLoader/InternalUtils/BootstrapInterop.cs" 'throw new("Error at start");' '// Keep Unity running if managed mod startup fails.'
$generator="$ml/Dependencies/Il2CppAssemblyGenerator"
Replace-One "$generator/Core.cs" 'internal class Core : MelonModule' 'internal partial class Core : MelonModule'
Replace-One "$generator/Core.cs" 'private static int Run()' 'private static int RunCompatible()'
Replace-One "$generator/Core.cs" '            OldFiles_Cleanup();' "            if (RackTide.Runtime.ManagedUiRepair.Repair(Path.Combine(il2cppinterop.OutputFolder, `"UnityEngine.IMGUIModule.dll`"))) Logger.Msg(`"Restored the stripped managed GUI control-ID forwarding method.`");`n            OldFiles_Cleanup();"
Replace-One "$generator/Core.cs" '            OldFiles_Cleanup();' "            Logger.Msg(`"Restored generic component constraints: `" + RackTide.Runtime.GeneratedMethodRepair.Repair(Path.Combine(il2cppinterop.OutputFolder, `"UnityEngine.CoreModule.dll`")));`n            OldFiles_Cleanup();"
Replace-One "$generator/Core.cs" '&& (cpp2IL_netcore.VersionSem < Cpp2IL.NetCoreMinVersion)' '&& cpp2IL_netcore.Version != "2022.1.0-development.1772" && (cpp2IL_netcore.VersionSem < Cpp2IL.NetCoreMinVersion)'
Replace-One "$generator/Packages/Cpp2IL.cs" 'Version = LoaderConfig.Current.UnityEngine.ForceIl2CppDumperVersion;' 'Version = "2022.1.0-development.1772";'
Replace-One "$generator/Packages/Cpp2IL_StrippedCodeRegSupport.cs" 'if (VersionSem < Cpp2IL.NetCoreMinVersion)' 'if (Version == "2022.1.0-development.1772" || VersionSem < Cpp2IL.NetCoreMinVersion)'
Replace-One "$generator/Packages/Il2CppInterop.cs" 'Resolve(string name)' 'Resolve(string name, ModuleDefinition context)'
Replace-One "$generator/Packages/Il2CppInterop.cs" 'new ModuleReaderParameters() { ModuleResolver = resolver }' 'new ModuleReaderParameters() { ModuleResolver = resolver }, createRuntimeContext: false'
$exec="$generator/Packages/Models/ExecutablePackage.cs"
Replace-One $exec 'processStartInfo.RedirectStandardOutput = true;' "processStartInfo.RedirectStandardInput = true;`n                processStartInfo.RedirectStandardOutput = true;"
Replace-One $exec 'process.Start();' "process.Start();`n                process.StandardInput.Close();"
Replace-One $exec 'process.WaitForExit();' @'
if (!process.WaitForExit(120000))
                {
                    process.Kill(entireProcessTree: true);
                    Core.Logger.Error("Generator timed out; mod loading skipped instead of blocking Unity.");
                    return false;
                }
                process.WaitForExit();
'@
