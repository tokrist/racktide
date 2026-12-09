param([Parameter(Mandatory)][string]$KitRoot,[Parameter(Mandatory)][string]$MelonLoaderArchive,[Parameter(Mandatory)][string]$InteropArchive)
$ErrorActionPreference='Stop'
$repo=Split-Path $PSScriptRoot -Parent
$archives=@(@{path=$MelonLoaderArchive;name='MelonLoader-v0.7.3.zip';hash='247285390B2BEB47AAE1C23C5C0F3B333E1A5C2B1A8330AFDE18C2FA9D8E69C8'},@{path=$InteropArchive;name='Il2CppInterop-0d422e3.zip';hash='CAE33BAEE71461DF8C02C7896967DA88E5631C84AD129E05D5795E3D258C7B76'})
foreach($archive in $archives){if((Get-FileHash -LiteralPath $archive.path).Hash -cne $archive.hash){throw 'Pinned upstream source archive checksum mismatch.'}}
$provenance=Get-Content -LiteralPath (Join-Path $KitRoot 'provenance.json') -Raw | ConvertFrom-Json
$names=@('MelonLoader.dll','Il2CppInterop.Common.dll','Il2CppInterop.Generator.dll','Il2CppInterop.Runtime.dll','Il2CppInterop.HarmonySupport.dll','AsmResolver.dll','AsmResolver.DotNet.dll','AsmResolver.PE.dll','AsmResolver.PE.File.dll','AssetRipper.Primitives.dll','TerraFX.Interop.Windows.dll','Il2CppAssemblyGenerator.dll','Cpp2IL.exe')
$stage=Join-Path $repo ('artifacts/loader-package-'+(Get-Date -Format yyyyMMdd-HHmmssfff))
$binary=Join-Path $stage 'binary';$source=Join-Path $stage 'source'
New-Item -ItemType Directory -Force $binary,$source | Out-Null
foreach($name in $names){
 $item=@($provenance.files | Where-Object name -CEQ $name)
 if($item.Count -ne 1 -or (Get-FileHash -LiteralPath (Join-Path $KitRoot $name)).Hash -cne $item[0].sha256){throw "Kit checksum mismatch: $name"}
 Copy-Item -LiteralPath (Join-Path $KitRoot $name) -Destination $binary
}
foreach($name in @('provenance.json','LICENSE-MelonLoader.txt','NOTICE-MelonLoader.txt','LICENSE-Il2CppInterop.txt')){Copy-Item -LiteralPath (Join-Path $KitRoot $name) -Destination $binary}
Copy-Item -LiteralPath (Join-Path $repo 'compat/loader/Install.ps1') -Destination $binary
Copy-Item -LiteralPath (Join-Path $repo 'compat/loader/README.md') -Destination $binary
Copy-Item -LiteralPath (Join-Path $repo 'compat/loader/licenses') -Destination $binary -Recurse
# Corresponding source is a separate, adjacent release asset. Only original
# source archives and our tracked adaptation/build files are included: no local
# build trees, game references, generated bindings, saves or captures.
foreach($archive in $archives){Copy-Item -LiteralPath $archive.path -Destination (Join-Path $source $archive.name)}
$adapt=Join-Path $source 'racktide/compat/loader';New-Item -ItemType Directory -Force $adapt,(Join-Path $source 'racktide/scripts') | Out-Null
Get-ChildItem -LiteralPath (Join-Path $repo 'compat/loader') -File | ForEach-Object {Copy-Item -LiteralPath $_.FullName -Destination $adapt}
Copy-Item -LiteralPath (Join-Path $repo 'scripts/Build-LoaderCompatibility.ps1') -Destination (Join-Path $source 'racktide/scripts')
Copy-Item -LiteralPath (Join-Path $repo 'compat/loader/licenses') -Destination $adapt -Recurse
$archives | ForEach-Object {$_.hash+'  '+$_.name} | Set-Content -LiteralPath (Join-Path $source 'UPSTREAM-SHA256SUMS.txt')
$release=Join-Path $repo 'artifacts/release';New-Item -ItemType Directory -Force $release | Out-Null
$sums=@()
foreach($entry in @(@{folder=$binary;name='RackTide-Loader-Compatibility-1.2.1-r1.zip'},@{folder=$source;name='RackTide-Loader-Compatibility-1.2.1-r1-Sources.zip'})){
 $zip=Join-Path $release $entry.name
 Compress-Archive -Path (Join-Path $entry.folder '*') -DestinationPath $zip -Force
 $sums+=((Get-FileHash -LiteralPath $zip).Hash.ToLowerInvariant()+'  '+$entry.name)
 Write-Output "Packaged $zip"
}
$sums | Set-Content -LiteralPath (Join-Path $release 'LOADER-SHA256SUMS.txt')
