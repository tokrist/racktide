param([string]$GameRoot=$env:DATACENTER_GAME_ROOT,[switch]$SkipTests,[switch]$Rebuild,[ValidateSet('console','swap','cableflow')][string[]]$Mod=@('console','swap','cableflow'))
$ErrorActionPreference='Stop'
$rackTideRoot=Split-Path $PSScriptRoot -Parent
. (Join-Path $PSScriptRoot 'WorkshopRelease.ps1')
if(!$GameRoot){throw 'Supply -GameRoot or DATACENTER_GAME_ROOT.'}
if(!(Test-Path -LiteralPath (Join-Path $GameRoot 'Data Center.exe'))){throw 'Data Center.exe was not found.'}
if(!$SkipTests){& (Join-Path $PSScriptRoot 'Test.ps1') -GameRoot $GameRoot}
$rackTideCatalog=Get-Content (Join-Path $rackTideRoot 'mods.json') -Raw|ConvertFrom-Json
$rackTideHelper=Join-Path $rackTideRoot 'artifacts/window'
if($Mod -contains 'console'){
 & dotnet publish (Join-Path $rackTideRoot 'src/Console/Window/RackPilot.Window.csproj') -c Release --self-contained false -o $rackTideHelper --nologo
 if($LASTEXITCODE -ne 0){throw 'Window helper publish failed.'}
}
$rackTideRelease=Join-Path $rackTideRoot 'artifacts/release'
New-Item -ItemType Directory -Force $rackTideRelease | Out-Null
$rackTideSums=@()
$rackTidePreviousSums=if(Test-Path -LiteralPath (Join-Path $rackTideRelease 'SHA256SUMS.txt')){Read-WorkshopChecksums (Get-Content -LiteralPath (Join-Path $rackTideRelease 'SHA256SUMS.txt') -Raw)}else{@{}}
foreach($rackTideMod in $rackTideCatalog.mods){
 $rackTideName=$rackTideMod.name.Replace(' ','-')
 $rackTideZip=Join-Path $rackTideRelease ($rackTideName+'-'+$rackTideMod.version+'.zip')
 if($Mod -notcontains $rackTideMod.id){
  $rackTideAsset=[IO.Path]::GetFileName($rackTideZip)
  if(!(Test-Path -LiteralPath $rackTideZip) -or !$rackTidePreviousSums.ContainsKey($rackTideAsset) -or (Get-FileHash -LiteralPath $rackTideZip).Hash -ne $rackTidePreviousSums[$rackTideAsset]){throw "No verified unchanged package for $rackTideAsset. Restore its published ZIP/checksum or select that mod for a versioned build."}
  $rackTideSums+=($rackTidePreviousSums[$rackTideAsset]+'  '+$rackTideAsset)
  Write-Output ('Reused unchanged package '+$rackTideZip);continue
 }
 $rackTidePackage=Join-Path $rackTideRoot ('artifacts/packages/'+$rackTideMod.id+'/'+$rackTideMod.version)
 if(Test-Path -LiteralPath $rackTidePackage){
  if(!$Rebuild){throw "Package already exists: $rackTidePackage. Use -Rebuild to replace generated artifacts."}
  $rackTideAllowed=[IO.Path]::GetFullPath((Join-Path $rackTideRoot 'artifacts/packages')).TrimEnd('\','/')+[IO.Path]::DirectorySeparatorChar
  $rackTideResolved=(Resolve-Path -LiteralPath $rackTidePackage).Path
  if(!$rackTideResolved.StartsWith($rackTideAllowed,[StringComparison]::OrdinalIgnoreCase)){throw 'Package cleanup escaped the artifact directory.'}
  Remove-Item -LiteralPath $rackTideResolved -Recurse -Force
 }
 $rackTideMods=Join-Path $rackTidePackage 'Mods'
 New-Item -ItemType Directory -Force $rackTideMods | Out-Null
 $rackTideProject=Join-Path $rackTideRoot $rackTideMod.project
 & dotnet build $rackTideProject -c Release ('-p:GameRoot='+$GameRoot) --nologo
 if($LASTEXITCODE -ne 0){throw ('Build failed: '+$rackTideMod.name)}
 $rackTideSource=Split-Path $rackTideProject -Parent
 Copy-Item -LiteralPath (Join-Path $rackTideSource ('bin/Release/net6.0/'+$rackTideMod.assembly)) -Destination $rackTideMods
 if($rackTideMod.id -eq 'console'){
  $rackTideWindow=Join-Path $rackTideMods 'RackPilot';New-Item -ItemType Directory -Force $rackTideWindow | Out-Null
  foreach($rackTideFile in (Get-ConsoleWindowFiles $rackTideMod.version)){Copy-Item -LiteralPath (Join-Path $rackTideHelper $rackTideFile) -Destination $rackTideWindow}
  $rackTideWeb=Join-Path $rackTidePackage 'Web';New-Item -ItemType Directory -Force $rackTideWeb | Out-Null
  Get-ChildItem -LiteralPath (Join-Path $rackTideSource 'Web') -File | ForEach-Object {Copy-Item -LiteralPath $_.FullName -Destination $rackTideWeb}
 }
 Copy-Item -LiteralPath (Join-Path $rackTideSource 'README.md') -Destination (Join-Path $rackTidePackage 'README.md')
 Copy-Item -LiteralPath (Join-Path $rackTideRoot 'LICENSE') -Destination $rackTidePackage
 Copy-Item -LiteralPath (Join-Path $rackTideRoot 'THIRD_PARTY_NOTICES.md') -Destination $rackTidePackage
 if($rackTideMod.id -eq 'console'){
  foreach($notice in @('WebView2-LICENSE.txt','WebView2-NOTICE.txt')){
   $contents=Get-Content -LiteralPath (Join-Path $rackTideHelper $notice) -Raw
   Add-Content -LiteralPath (Join-Path $rackTidePackage 'THIRD_PARTY_NOTICES.md') -Encoding utf8 -Value ("`n## "+$notice+"`n`n"+$contents)
  }
 }
 Copy-Item -LiteralPath (Join-Path $rackTideRoot 'assets/brand/racktide.png') -Destination (Join-Path $rackTidePackage 'preview.png')
 Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Install-Mod.ps1') -Destination (Join-Path $rackTidePackage 'Install.ps1')
 foreach($rackTideMedia in (Get-WorkshopScreenshotFiles $rackTideMod)){
  $rackTideMediaTarget=Join-Path $rackTidePackage $rackTideMedia
  New-Item -ItemType Directory -Force (Split-Path $rackTideMediaTarget -Parent) | Out-Null
  Copy-Item -LiteralPath (Join-Path $rackTideRoot ('assets/screenshots/'+$rackTideMod.id+'/'+[IO.Path]::GetFileName($rackTideMedia))) -Destination $rackTideMediaTarget
 }
 $rackTideFiles=@(Get-ChildItem -LiteralPath $rackTidePackage -Recurse -File | ForEach-Object {@{path=[IO.Path]::GetRelativePath($rackTidePackage,$_.FullName).Replace('\','/');sha256=(Get-FileHash -LiteralPath $_.FullName).Hash}})
 @{name=$rackTideMod.name;version=$rackTideMod.version;files=$rackTideFiles} | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $rackTidePackage 'manifest.json') -Encoding utf8
 Compress-Archive -Path (Join-Path $rackTidePackage '*') -DestinationPath $rackTideZip -Force
 $rackTideSums+=((Get-FileHash -LiteralPath $rackTideZip).Hash.ToLowerInvariant()+'  '+[IO.Path]::GetFileName($rackTideZip))
 Write-Output ('Packaged '+$rackTideZip)
}
$rackTideSums | Set-Content -LiteralPath (Join-Path $rackTideRelease 'SHA256SUMS.txt') -Encoding utf8
