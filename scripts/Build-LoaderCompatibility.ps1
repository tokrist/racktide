param(
 [Parameter(Mandatory)][string]$GameRoot,
 [Parameter(Mandatory)][string]$MelonLoaderSource,
 [Parameter(Mandatory)][string]$InteropSource,
 [Parameter(Mandatory)][string]$Cpp2ILPath
)
$ErrorActionPreference='Stop'
$repo=Split-Path $PSScriptRoot -Parent
$ml=(Resolve-Path -LiteralPath $MelonLoaderSource).Path
$interop=(Resolve-Path -LiteralPath $InteropSource).Path
$cpp=(Resolve-Path -LiteralPath $Cpp2ILPath).Path
if((Get-FileHash -LiteralPath $cpp).Hash -ne '20D283EF3613C3C2D882D039BB7513119AE07B6B8A2924A41C15209A41667D6F'){throw 'Expected official Cpp2IL development.1772 (e57e5d5) binary; do not substitute another build.'}
& "$repo/compat/loader/Apply-UpstreamCompatibility.ps1" -MelonLoaderSource $ml -InteropSource $interop
$libs=Join-Path $interop 'Il2CppInterop.Runtime/Libs';New-Item -ItemType Directory -Force $libs | Out-Null
Copy-Item -LiteralPath (Join-Path $GameRoot 'MelonLoader/Il2CppAssemblies/Il2Cppmscorlib.dll') -Destination $libs
& dotnet build "$ml/MelonLoader/MelonLoader.csproj" -c Release -p:DotNetTarget=net6.0 -p:AsmResolverVersion=6.0.1 "-p:SolutionDir=$ml/" --nologo
if($LASTEXITCODE -ne 0){throw 'Managed loader build failed.'}
$loader=@(Get-ChildItem "$ml/Output" -Recurse -Filter MelonLoader.dll | Where-Object {$_.Directory.Name -eq 'net6.0'})
if($loader.Count -ne 1){throw 'Expected one managed loader output.'}
$output=Join-Path $repo ('artifacts/loader-compat-'+(Get-Date -Format yyyyMMdd-HHmmssfff));New-Item -ItemType Directory -Force "$output/build","$output/kit" | Out-Null
$compile=[Security.SecurityElement]::Escape("$ml/Dependencies/Il2CppAssemblyGenerator/**/*.cs")
$refs=[Security.SecurityElement]::Escape($loader[0].Directory.FullName+'/*.dll')
$preflight=[Security.SecurityElement]::Escape("$repo/compat/loader/MetadataPreflight.cs")
$guard=[Security.SecurityElement]::Escape("$repo/compat/loader/GeneratorGuard.cs")
$ui=[Security.SecurityElement]::Escape("$repo/compat/loader/ManagedUiRepair.cs")
$generic=[Security.SecurityElement]::Escape("$repo/compat/loader/GeneratedMethodRepair.cs")
@"
<Project Sdk="Microsoft.NET.Sdk">
<PropertyGroup><TargetFramework>net6.0</TargetFramework><AssemblyName>Il2CppAssemblyGenerator</AssemblyName><EnableDefaultCompileItems>false</EnableDefaultCompileItems><DefineConstants>WINDOWS</DefineConstants><LangVersion>latest</LangVersion><GenerateAssemblyInfo>false</GenerateAssemblyInfo></PropertyGroup>
<ItemGroup><Compile Include="$compile"/><Compile Include="$preflight"/><Compile Include="$guard"/><Compile Include="$ui"/><Compile Include="$generic"/><Reference Include="$refs" Private="false"/></ItemGroup></Project>
"@ | Set-Content "$output/build/Generator.csproj"
& dotnet build "$output/build/Generator.csproj" -c Release --nologo
if($LASTEXITCODE -ne 0){throw 'Guarded generator build failed.'}
$names=@('MelonLoader.dll','Il2CppInterop.Common.dll','Il2CppInterop.Generator.dll','Il2CppInterop.Runtime.dll','Il2CppInterop.HarmonySupport.dll','AsmResolver.dll','AsmResolver.DotNet.dll','AsmResolver.PE.dll','AsmResolver.PE.File.dll','AssetRipper.Primitives.dll','TerraFX.Interop.Windows.dll')
foreach($name in $names){Copy-Item -LiteralPath (Join-Path $loader[0].Directory.FullName $name) -Destination "$output/kit/$name"}
Copy-Item "$output/build/bin/Release/net6.0/Il2CppAssemblyGenerator.dll" "$output/kit/Il2CppAssemblyGenerator.dll"
Copy-Item -LiteralPath $cpp -Destination "$output/kit/Cpp2IL.exe"
Copy-Item -LiteralPath "$ml/LICENSE.md" -Destination "$output/kit/LICENSE-MelonLoader.txt"
Copy-Item -LiteralPath "$ml/NOTICE.txt" -Destination "$output/kit/NOTICE-MelonLoader.txt"
Copy-Item -LiteralPath "$interop/LICENSE" -Destination "$output/kit/LICENSE-Il2CppInterop.txt"
@{game='1.2.1';metadataMaximum=108;unityMaximum='6000.6';melonLoader='v0.7.3';interopCommit='0d422e3339dc68af78ed8c34361f551bf91717b7';cpp2ilCommit='e57e5d5f1ccf7e59ee8e6ef90c4d267a2ab84d5b';files=@(Get-ChildItem "$output/kit" -File | ForEach-Object {@{name=$_.Name;sha256=(Get-FileHash -LiteralPath $_.FullName).Hash}})} | ConvertTo-Json -Depth 4 | Set-Content "$output/kit/provenance.json"
Write-Output "Built local compatibility kit: $output/kit. See compat/loader/README.md before installing."
