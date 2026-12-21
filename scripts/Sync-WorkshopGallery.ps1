# Read-only unless the release script (or a maintainer retry) specifies -Publish and -Tag.
[CmdletBinding(DefaultParameterSetName='Inspect')]
param(
 [string]$GameRoot=$env:DATACENTER_GAME_ROOT,
 [Parameter(Mandatory,ParameterSetName='Upload')][switch]$Publish,
 [Parameter(Mandatory,ParameterSetName='Upload')][string]$Tag
)
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
. (Join-Path $PSScriptRoot 'ReleaseGallery.ps1')
. (Join-Path $PSScriptRoot 'WorkshopRelease.ps1')
. (Join-Path $PSScriptRoot 'GitHub.ps1')
$root=Split-Path $PSScriptRoot -Parent
$commit=git -C $root rev-parse HEAD
if($commit -cnotmatch '^[a-f0-9]{40}$'){throw 'Cannot determine gallery commit.'}
$mods=(Get-Content -LiteralPath (Join-Path $root 'mods.json') -Raw | ConvertFrom-Json).mods
$catalog=Get-Content -LiteralPath (Join-Path $root 'assets/screenshots/gallery.json') -Raw | ConvertFrom-Json
$api='repos/tokrist/racktide'
$pages='https://tokrist.github.io/racktide/assets/screenshots'
$publisher=Join-Path $PSScriptRoot 'WorkshopPublisher/bin/Release/net8.0/WorkshopPublisher.dll'
if(!$GameRoot -and $IsWindows -and (Test-Path 'HKCU:/Software/Valve/Steam')){
 $GameRoot=Join-Path (Get-ItemPropertyValue 'HKCU:/Software/Valve/Steam' SteamPath) 'steamapps/common/Data Center'
}
if(!$GameRoot -or !(Test-Path -LiteralPath (Join-Path $GameRoot 'Data Center_Data/Plugins/x86_64/steam_api64.dll'))){
 throw 'Set DATACENTER_GAME_ROOT or supply -GameRoot for the desktop Steam SDK.'
}
function Get-CurrentRelease {
 if((git -C $root status --porcelain) -or (git -C $root rev-parse HEAD) -cne $commit){throw 'Use a clean release checkout.'}
 $release=Invoke-RackTideGitHub "$api/releases/latest"
 $main=(Invoke-RackTideGitHub "$api/branches/main").commit.sha
 $tagSha=(Invoke-RackTideGitHub ("$api/commits/"+[uri]::EscapeDataString("refs/tags/$Tag"))).sha
 Assert-GalleryRelease $release $Tag $commit $main $tagSha
 foreach($mod in $mods){
  if((Get-WorkshopPackageAsset $release $mod).version -cne $mod.version){throw "Unexpected version of $($mod.id)."}
 }
 return $release
}
function Wait-WorkshopPackages {
 $release=Get-CurrentRelease
 $cloud=(Invoke-RackTideGitHub "$api/actions/variables/WORKSHOP_CLOUD_ENABLED").value
 if($cloud -ne 'true'){throw 'Cloud publication is disabled. Verify the Workshop packages before managing previews manually.'}
 $deadline=[datetime]::UtcNow.AddMinutes(32)
 do {
  $runs=Invoke-RackTideGitHub "$api/actions/workflows/workshop.yml/runs?event=workflow_dispatch&branch=main&per_page=30"
  if(Test-GalleryUploadReady $runs.workflow_runs $Tag $commit $release.published_at){return}
  Start-Sleep -Seconds 15
 }while([datetime]::UtcNow -lt $deadline)
 throw 'No successful Workshop package upload for this release. Retry gallery sync after the upload finishes.'
}
function Invoke-GallerySdk([string[]]$Arguments){
 $messages=@(dotnet $publisher @Arguments 2>&1 | ForEach-Object {$_.ToString()})
 if($LASTEXITCODE){throw "Steam preview operation failed. Check the desktop Steam login and item access. $($messages -match 'Exception:' | Select-Object -First 1)"}
 $messages | Where-Object { $_.StartsWith('{') } | ForEach-Object {ConvertFrom-Json -InputObject $_}
}
function Get-GalleryChanges {
 $previews=@(Invoke-GallerySdk @('previews',$GameRoot,$stage) | Where-Object {$_.PSObject.Properties['file']})
 Get-ChangedGalleryImages $files $previews {
  param($url)
  [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($http.GetByteArrayAsync($url).GetAwaiter().GetResult()))
 }
}

if($Publish){Wait-WorkshopPackages}
$state=Join-Path $root 'artifacts/release-gallery'
$null=New-Item -ItemType Directory -Force -Path $state
$stage=Join-Path $state ([guid]::NewGuid().ToString('N'))
$shots=Join-Path $stage 'assets/screenshots'
$handler=[Net.Http.HttpClientHandler]::new()
$handler.AllowAutoRedirect=$false
$http=[Net.Http.HttpClient]::new($handler)
$http.Timeout=[timespan]::FromSeconds(30)
$http.MaxResponseContentBufferSize=1MB
$lock=$null
try{
 $lock=[IO.File]::Open((Join-Path $state 'sync.lock'),'OpenOrCreate','ReadWrite','None')
 $null=New-Item -ItemType Directory -Path $shots
 Copy-Item -LiteralPath (Join-Path $root 'mods.json') -Destination $stage
 foreach($mod in $mods){$null=New-Item -ItemType Directory -Path (Join-Path $shots $mod.id)}
 # Cache-bust Pages edge caches. Reject a mixed deployment even if all filenames exist.
 for($attempt=0;$attempt -lt 6;$attempt++){
  $json=$http.GetStringAsync("$pages/demo-gallery.json?ref=$commit&attempt=$attempt").GetAwaiter().GetResult()
  $manifest=ConvertFrom-Json -InputObject $json
  if($manifest.commit -ceq $commit -or !$Publish){break}
  Start-Sleep -Seconds 10
 }
 $files=@(Get-DemoGalleryFiles $manifest $commit)
 foreach($file in $files){
  $destination=Join-Path $shots $file.path
  $uri="$pages/$($file.path)?sha256=$($file.sha256)"
  [IO.File]::WriteAllBytes($destination,$http.GetByteArrayAsync($uri).GetAwaiter().GetResult())
  Assert-DemoGalleryImage $file $destination
 }
 Write-Output "Validated $($files.Count) Pages images at $commit."
 dotnet build (Join-Path $PSScriptRoot 'WorkshopPublisher/WorkshopPublisher.csproj') -c Release --nologo
 if($LASTEXITCODE){throw 'WorkshopPublisher build failed.'}
 $changed=@(Get-GalleryChanges)
 foreach($mod in $mods){
  $total=@($files | Where-Object id -CEQ $mod.id).Count
  $pending=@($changed | Where-Object id -CEQ $mod.id).Count
  Write-Output "$($mod.name) needs $pending of $total previews updated."
 }
 if(!$Publish){Write-Output 'Read-only gallery check finished. No Workshop changes.';return}
 if(!$changed.Count){Write-Output 'All Workshop previews match Pages.';return}
 $selection=New-GallerySelection $catalog $changed
 $selection | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $shots 'gallery.json') -Encoding utf8
 foreach($mod in $selection.mods){
  $null=Get-CurrentRelease
  foreach($file in $changed | Where-Object id -CEQ $mod.id){Assert-DemoGalleryImage $file (Join-Path $shots $file.path)}
  $receipts=@(Invoke-GallerySdk @('gallery',$GameRoot,$stage,$mod.id) | Where-Object {$_.PSObject.Properties['galleryUploaded']})
  $item=($mods | Where-Object id -CEQ $mod.id).workshopId
  if($receipts.Count -ne 1 -or !$receipts[0].galleryUploaded -or $receipts[0].id -ne $item -or $receipts[0].verifiedImages -ne $mod.galleryFiles.Count){
   throw "Missing or invalid gallery receipt for $($mod.id)."
  }
 }
 for($attempt=0;$attempt -lt 5;$attempt++){
  if(@(Get-GalleryChanges).Count -eq 0){Write-Output 'Verified all Workshop previews against Pages.';return}
  Start-Sleep -Seconds 10
 }
 throw 'Workshop returned different preview bytes. Inspect the galleries before retrying.'
}finally{
 $http.Dispose()
 if($lock){$lock.Dispose()}
 if(Test-Path -LiteralPath $stage){
  $resolved=(Resolve-Path -LiteralPath $stage).Path
  $prefix=[IO.Path]::GetFullPath($state)+[IO.Path]::DirectorySeparatorChar
  if($resolved.StartsWith($prefix,[StringComparison]::OrdinalIgnoreCase) -and (Split-Path $resolved -Leaf) -cmatch '^[0-9a-f]{32}$'){
   Remove-Item -LiteralPath $resolved -Recurse -Force
  }
 }
}
