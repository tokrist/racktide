param(
 [string]$GameRoot,
 [string]$Tag,
 [string]$StateRoot,
 [switch]$ValidateOnly,
 [string]$PrepareRoot
)
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
. (Join-Path $PSScriptRoot 'WorkshopRelease.ps1')
$rackTideRoot=Split-Path $PSScriptRoot -Parent
if(!$GameRoot -and !$ValidateOnly -and !$PrepareRoot){throw 'Supply -GameRoot for a native upload, or use -ValidateOnly/-PrepareRoot.'}
if(!$StateRoot){$StateRoot=Join-Path $rackTideRoot 'artifacts/workshop-sync'}
$StateRoot=[IO.Path]::GetFullPath($StateRoot)
$null=New-Item -ItemType Directory -Force -Path $StateRoot
$rackTideLock=$null;$rackTideStage=$null
function Write-SyncJson([string]$Name,$Value) {
 $target=Join-Path $StateRoot $Name;$temp=$target+'.'+[guid]::NewGuid().ToString('N')+'.tmp'
 $Value | ConvertTo-Json -Depth 20 | Set-Content -LiteralPath $temp -Encoding utf8
 if(Test-Path -LiteralPath $target){[IO.File]::Replace($temp,$target,[NullString]::Value)}else{[IO.File]::Move($temp,$target)}
}
function Get-PublicGitHub([string]$Path) {
 $headers=@{Accept='application/vnd.github+json';'X-GitHub-Api-Version'='2022-11-28';'User-Agent'='RackTide-Workshop-Sync'}
 if($env:GITHUB_ACTIONS -eq 'true' -and $env:GITHUB_TOKEN){$headers.Authorization='Bearer '+$env:GITHUB_TOKEN}
 Invoke-RestMethod -Uri ('https://api.github.com/repos/tokrist/racktide/'+$Path) -Headers $headers -TimeoutSec 60
}
function Get-ReleaseAsset($Release,$Asset,[string]$Destination) {
 if($Asset.state -ne 'uploaded'){throw 'GitHub release asset is not fully uploaded.'}
 $expected='https://github.com/tokrist/racktide/releases/download/'+[uri]::EscapeDataString($Release.tag_name)+'/'+[uri]::EscapeDataString($Asset.name)
 if($Asset.browser_download_url -cne $expected){throw 'Release asset URL is outside the configured repository/tag.'}
 Invoke-WebRequest -Uri $expected -OutFile $Destination -TimeoutSec 180 -UseBasicParsing | Out-Null
 if((Get-Item -LiteralPath $Destination).Length -ne $Asset.size){throw 'GitHub asset length mismatch.'}
 if($Asset.PSObject.Properties['digest'] -and $Asset.digest){
  if($Asset.digest -cnotmatch '^sha256:([a-f0-9]{64})$' -or (Get-FileHash -LiteralPath $Destination -Algorithm SHA256).Hash -ne $Matches[1]){throw 'GitHub asset digest mismatch.'}
 }
}
try {
 try {$rackTideLock=[IO.File]::Open((Join-Path $StateRoot 'sync.lock'),[IO.FileMode]::OpenOrCreate,[IO.FileAccess]::ReadWrite,[IO.FileShare]::None)}catch [IO.IOException]{Write-Output 'Another Workshop sync is running; skipped.';return}
 $catalog=Get-Content -LiteralPath (Join-Path $rackTideRoot 'mods.json') -Raw | ConvertFrom-Json
 if($catalog.appId -ne 4170200 -or $catalog.repository -cne 'tokrist/racktide' -or $catalog.mods.Count -ne 3){throw 'Unexpected local Workshop catalog.'}
 foreach($mod in $catalog.mods){if($mod.workshopId -notmatch '^[1-9][0-9]+$'){throw 'Automatic updates require an existing Workshop ID for every mod.'}}
 $statePath=Join-Path $StateRoot 'state.json'
 $state=@{mods=@{}}
 if(Test-Path -LiteralPath $statePath){
  $saved=Get-Content -LiteralPath $statePath -Raw | ConvertFrom-Json
  foreach($property in $saved.mods.PSObject.Properties){$state.mods[$property.Name]=$property.Value}
  if($saved.PSObject.Properties['completedFingerprint']){$state.completedFingerprint=$saved.completedFingerprint}
 }
 $release=Get-PublicGitHub $(if($Tag){'releases/tags/'+[uri]::EscapeDataString($Tag)}else{'releases/latest'})
 if($release.draft -or $release.prerelease -or !$release.published_at){throw 'Only published stable releases are synchronized.'}
 $fingerprint=($release.assets | Sort-Object name | ForEach-Object {'{0}:{1}:{2}:{3}' -f $_.id,$_.name,$_.size,$_.updated_at}) -join '|'
 $fingerprint=Get-WorkshopTextHash "$($release.id)|$fingerprint"
 if(!$ValidateOnly -and !$PrepareRoot -and $state.ContainsKey('completedFingerprint') -and $state.completedFingerprint -eq $fingerprint){
  Write-SyncJson 'status.json' @{status='up-to-date';tag=$release.tag_name;checkedAt=[DateTimeOffset]::UtcNow.ToString('o')}
  Write-Output "Workshop already synchronized: $($release.tag_name)";return
 }
 # Resolve the tag, require it on protected main, and require successful portable CI.
 # Downloaded scripts, source archives and DLLs are never executed on this machine.
 $commit=Get-PublicGitHub ('commits/'+[uri]::EscapeDataString($release.tag_name))
 if($commit.sha -cnotmatch '^[a-f0-9]{40}$'){throw 'Invalid release source commit.'}
 $comparison=Get-PublicGitHub ('compare/'+$commit.sha+'...main')
 if($comparison.status -notin @('ahead','identical')){throw 'Release source is not an ancestor of main.'}
 $runs=Get-PublicGitHub ('actions/workflows/ci.yml/runs?head_sha='+$commit.sha+'&per_page=100')
 if(!@($runs.workflow_runs | Where-Object {$_.event -eq 'push' -and $_.head_branch -eq 'main' -and $_.head_sha -eq $commit.sha -and $_.conclusion -eq 'success'}).Count){throw 'A successful main-branch Checks workflow is required for the release source.'}
 $packages=@($catalog.mods | ForEach-Object {@{mod=$_;package=(Get-WorkshopPackageAsset $release $_)}})
 $sumsAssets=@($release.assets | Where-Object {$_.name -ceq 'SHA256SUMS.txt'})
 if($sumsAssets.Count -ne 1 -or $sumsAssets[0].size -gt 64KB){throw 'Release must include one bounded SHA256SUMS.txt.'}
 $rackTideStage=Join-Path $StateRoot ('staging/'+[guid]::NewGuid().ToString('N'))
 $null=New-Item -ItemType Directory -Path $rackTideStage
 $sumsFile=Join-Path $rackTideStage 'SHA256SUMS.txt';Get-ReleaseAsset $release $sumsAssets[0] $sumsFile
 $sums=Read-WorkshopChecksums (Get-Content -LiteralPath $sumsFile -Raw)
 # Preflight every package before starting any upload; partial successes are recorded separately.
 foreach($item in $packages){
  $asset=$item.package.asset;$mod=$item.mod
  if(!$sums.ContainsKey($asset.name)){throw "No release checksum for $($asset.name)."}
  $item.hash=$sums[$asset.name]
  $previous=if($state.mods.ContainsKey($mod.id)){$state.mods[$mod.id]}else{$null}
  $item.decision=Get-WorkshopUpdateDecision $previous $item.package.version $item.hash
  if($item.decision -eq 'skip' -and !$PrepareRoot){continue}
  $zip=Join-Path $rackTideStage $asset.name;Get-ReleaseAsset $release $asset $zip
  if((Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash -ne $item.hash){throw 'Release ZIP checksum mismatch.'}
  $item.content=Join-Path $rackTideStage $mod.id
  $null=Expand-WorkshopPackage $zip $item.content $mod $item.package.version
 }
 if($PrepareRoot){
  $PrepareRoot=[IO.Path]::GetFullPath($PrepareRoot)
  if(Test-Path -LiteralPath $PrepareRoot){throw 'Prepared release directory must be new.'}
  $null=New-Item -ItemType Directory -Path $PrepareRoot
  $plan=@{tag=$release.tag_name;commit=$commit.sha;packages=@()}
  foreach($item in $packages){
   $destination=Join-Path $PrepareRoot $item.mod.id
   Copy-Item -LiteralPath $item.content -Destination $destination -Recurse
   $plan.packages+=@{id=$item.mod.id;name=$item.mod.name;workshopId=$item.mod.workshopId;version=$item.package.version;sha256=$item.hash;content=$destination}
  }
  $plan | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath (Join-Path $PrepareRoot 'plan.json') -Encoding utf8
  Write-Output "Prepared and verified $($release.tag_name). No Steam connection or upload.";return
 }
 if($ValidateOnly){
  Write-SyncJson 'status.json' @{status='validated-only';tag=$release.tag_name;commit=$commit.sha;checkedAt=[DateTimeOffset]::UtcNow.ToString('o')}
  Write-Output "Validated release $($release.tag_name); no Workshop items changed.";return
 }
 $publisher=Join-Path $PSScriptRoot 'WorkshopPublisher/bin/Release/net8.0/WorkshopPublisher.dll'
 if(!(Test-Path -LiteralPath $publisher)){throw 'Build or install the trusted local WorkshopPublisher before synchronization.'}
 Write-SyncJson 'status.json' @{status='synchronizing';tag=$release.tag_name;checkedAt=[DateTimeOffset]::UtcNow.ToString('o')}
 foreach($item in $packages){
  if($item.decision -eq 'skip'){continue}
  $mod=$item.mod;$note="$($mod.name) $($item.package.version) from GitHub release $($release.tag_name)."
  # Windows PowerShell 5 treats native stderr as ErrorRecord even on exit 0.
  $ErrorActionPreference='Continue'
  try {$output=& dotnet $publisher update $GameRoot $rackTideRoot $mod.id $item.content $note 2>&1;$exitCode=$LASTEXITCODE}
  finally {$ErrorActionPreference='Stop'}
  $output | Set-Content -LiteralPath (Join-Path $StateRoot ($mod.id+'-last-upload.log')) -Encoding utf8
  if($exitCode -ne 0){throw "Workshop update for $($mod.id) failed (exit $exitCode). See its local upload log; successful mods will not be replayed."}
  $resultLine=@($output | Where-Object {$_.ToString().StartsWith('{')}) | Select-Object -Last 1
  if(!$resultLine){throw 'Workshop publisher returned no success receipt.'}
  $receipt=$resultLine.ToString() | ConvertFrom-Json
  if(!$receipt.uploaded -or $receipt.needsLegalAgreement -or [string]$receipt.id -ne [string]$mod.workshopId){throw 'Unexpected Workshop success receipt.'}
  $state.mods[$mod.id]=@{version=$item.package.version;sha256=$item.hash;workshopId=$mod.workshopId;tag=$release.tag_name;uploadedAt=[DateTimeOffset]::UtcNow.ToString('o')}
  Write-SyncJson 'state.json' $state
  Write-Output "Updated $($mod.name) $($item.package.version): $($mod.workshopId)"
 }
 $state.completedFingerprint=$fingerprint;Write-SyncJson 'state.json' $state
 Write-SyncJson 'status.json' @{status='synchronized';tag=$release.tag_name;commit=$commit.sha;checkedAt=[DateTimeOffset]::UtcNow.ToString('o')}
} catch {
 Write-SyncJson 'status.json' @{status='failed';error=$_.Exception.Message;checkedAt=[DateTimeOffset]::UtcNow.ToString('o')}
 throw
} finally {
 if($rackTideStage -and (Test-Path -LiteralPath $rackTideStage)){
  $stagingRoot=[IO.Path]::GetFullPath((Join-Path $StateRoot 'staging')).TrimEnd('\','/')+[IO.Path]::DirectorySeparatorChar
  $resolved=(Resolve-Path -LiteralPath $rackTideStage).Path
  if($resolved.StartsWith($stagingRoot,[StringComparison]::OrdinalIgnoreCase)){Remove-Item -LiteralPath $resolved -Recurse -Force}
 }
 if($rackTideLock){$rackTideLock.Dispose()}
}
