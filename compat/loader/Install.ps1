param([Parameter(Mandatory)][string]$GameRoot,[switch]$ValidateOnly)
$ErrorActionPreference='Stop'
$game=(Resolve-Path -LiteralPath $GameRoot).Path.TrimEnd('\','/')
if(!(Test-Path -LiteralPath (Join-Path $game 'Data Center.exe'))){throw 'Choose the folder containing Data Center.exe.'}
if(Get-Process -Name 'Data Center' -ErrorAction SilentlyContinue){throw 'Close Data Center before changing its loader.'}
$loader=Join-Path $game 'MelonLoader/net6/MelonLoader.dll'
if(!(Test-Path -LiteralPath $loader) -or [Reflection.AssemblyName]::GetAssemblyName($loader).Version.ToString() -ne '0.7.3.0'){throw 'This repair requires an existing MelonLoader 0.7.3 x64 installation. Do not apply it to a newer loader.'}
$provenance=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'provenance.json') -Raw | ConvertFrom-Json
$managed=@('MelonLoader.dll','Il2CppInterop.Common.dll','Il2CppInterop.Generator.dll','Il2CppInterop.Runtime.dll','Il2CppInterop.HarmonySupport.dll','AsmResolver.dll','AsmResolver.DotNet.dll','AsmResolver.PE.dll','AsmResolver.PE.File.dll','AssetRipper.Primitives.dll','TerraFX.Interop.Windows.dll')
$expected=$managed+@('Il2CppAssemblyGenerator.dll','Cpp2IL.exe')
foreach($name in $expected){
 $entry=@($provenance.files | Where-Object name -CEQ $name)
 if($entry.Count -ne 1 -or (Get-FileHash -LiteralPath (Join-Path $PSScriptRoot $name)).Hash -cne $entry[0].sha256){throw "Kit checksum mismatch: $name"}
}
$generator=Join-Path $game 'MelonLoader/Dependencies/Il2CppAssemblyGenerator'
$config=Join-Path $generator 'Config.cfg'
if(!(Test-Path -LiteralPath $config)){throw 'Generator Config.cfg is missing. Run the existing loader once before applying this repair.'}
$original=Get-Content -LiteralPath $config -Raw
foreach($key in @('DumperVersion','GameAssemblyHash')){if([regex]::Matches($original,"(?m)^$key\s*=.*$").Count -ne 1){throw "Expected one $key configuration line."}}
$updated=$original -replace '(?m)^DumperVersion\s*=.*$','DumperVersion = "2022.1.0-development.1772"' -replace '(?m)^GameAssemblyHash\s*=.*$','GameAssemblyHash = ""'
if($ValidateOnly){Write-Output 'Validated all 13 kit binaries, loader version and regeneration configuration. No files changed.';return}
$backup=Join-Path $game ('UserData/RackTide/backups/loader-repair-'+(Get-Date -Format yyyyMMdd-HHmmssfff))
$paths=@('MelonLoader/net6','MelonLoader/Il2CppAssemblies','MelonLoader/Dependencies/Il2CppAssemblyGenerator','UserData/Loader.cfg')
foreach($relative in $paths){
 $source=Join-Path $game $relative
 if(Test-Path -LiteralPath $source){$target=Join-Path $backup $relative;New-Item -ItemType Directory -Force (Split-Path $target -Parent) | Out-Null;Copy-Item -LiteralPath $source -Destination $target -Recurse}
}
# All backup copies complete before the first loader mutation. No saves or native bootstrap files are changed.
foreach($name in $managed){Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination (Join-Path $game ('MelonLoader/net6/'+$name)) -Force}
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Il2CppAssemblyGenerator.dll') -Destination $generator -Force
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Cpp2IL.exe') -Destination (Join-Path $generator 'Cpp2IL/Cpp2IL.exe') -Force
foreach($relative in @('MelonLoader/Il2CppAssemblies','MelonLoader/Dependencies/Il2CppAssemblyGenerator/Cpp2IL/Plugins')){
 $target=Join-Path $game $relative
 if(Test-Path -LiteralPath $target){
  $resolved=(Resolve-Path -LiteralPath $target).Path
  if(!$resolved.StartsWith($game+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)){throw 'Loader target escaped the game directory.'}
  $retired=Join-Path $backup ('retired/'+$relative);New-Item -ItemType Directory -Force (Split-Path $retired -Parent) | Out-Null
  Move-Item -LiteralPath $resolved -Destination $retired
 }
}
$updated | Set-Content -LiteralPath $config -Encoding utf8
$receipt=Join-Path $game 'UserData/RackTide/loader-compat';New-Item -ItemType Directory -Force $receipt | Out-Null
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'provenance.json') -Destination $receipt -Force
Write-Output "Installed. Start through Steam; the first launch regenerates bindings. Backup: $backup"
Write-Output 'To roll back with the game closed, restore the backed-up MelonLoader directories and UserData/Loader.cfg.'
