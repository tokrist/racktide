param([Parameter(Mandatory)][string]$Tag,[Parameter(Mandatory)][string]$NotesFile,[string]$Title,[switch]$Prerelease,[string]$GameRoot=$env:DATACENTER_GAME_ROOT,[string[]]$AdditionalAsset=@())
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'GitHub.ps1')
. (Join-Path $PSScriptRoot 'WorkshopRelease.ps1')
$rackTideRoot=Split-Path $PSScriptRoot -Parent
Push-Location $rackTideRoot
try {
 if(git status --porcelain){throw 'Commit reviewed source before publishing.'}
 $rackTideCommit=git rev-parse HEAD
 $rackTideRuns=Invoke-RackTideGitHub 'repos/tokrist/racktide/actions/workflows/ci.yml/runs?per_page=100'
 if(!(Test-WorkshopMainChecks $rackTideRuns.workflow_runs $rackTideCommit)){throw 'Successful main-branch Checks workflow required for this source commit (push or manual dispatch).'}
 if(!$Prerelease){
  if((Invoke-RackTideGitHub 'repos/tokrist/racktide/branches/main').commit.sha -cne $rackTideCommit){throw 'Publish stable releases from the current main checkout.'}
  $rackTideCloud=(Invoke-RackTideGitHub 'repos/tokrist/racktide/actions/variables/WORKSHOP_CLOUD_ENABLED').value -eq 'true'
  if($rackTideCloud){
   $pagesRun=(Invoke-RackTideGitHub "repos/tokrist/racktide/actions/workflows/pages.yml/runs?branch=main&head_sha=$rackTideCommit&per_page=10").workflow_runs | Where-Object {$_.event -in @('push','workflow_dispatch')} | Sort-Object id -Descending | Select-Object -First 1
   if(!$pagesRun -or $pagesRun.conclusion -ne 'success'){throw 'Wait for the demo gallery and Pages deployment for this commit before publishing.'}
  }
 }
 $rackTideFolder=Join-Path $rackTideRoot 'artifacts/release'
 $rackTideSums=Read-WorkshopChecksums (Get-Content -LiteralPath (Join-Path $rackTideFolder 'SHA256SUMS.txt') -Raw)
 $rackTideExpected=@((Get-Content -LiteralPath (Join-Path $rackTideRoot 'mods.json') -Raw | ConvertFrom-Json).mods | ForEach-Object {$_.name.Replace(' ','-')+'-'+$_.version+'.zip'})
 if($rackTideSums.Count -ne $rackTideExpected.Count){throw 'Release must include exactly the catalog packages.'}
 foreach($rackTideName in $rackTideSums.Keys){if($rackTideExpected -cnotcontains $rackTideName -or (Get-FileHash -LiteralPath (Join-Path $rackTideFolder $rackTideName)).Hash -ne $rackTideSums[$rackTideName]){throw 'Release package or checksum mismatch.'}}
 $rackTideNotes=Get-Content -LiteralPath $NotesFile -Raw
 $rackTideExtraNames=@('RackTide-Loader-Compatibility-1.2.1-r1.zip','RackTide-Loader-Compatibility-1.2.1-r1-Sources.zip','LOADER-SHA256SUMS.txt')
 $rackTideExtras=@(foreach($rackTideExtra in $AdditionalAsset){
  if($rackTideExtraNames -cnotcontains $rackTideExtra){throw 'Unknown supplemental release asset.'}
  Get-Item -LiteralPath (Join-Path $rackTideFolder $rackTideExtra)
 })
 if($rackTideExtras.Count -ne 0){
  if($rackTideExtras.Count -ne 3 -or @($AdditionalAsset | Sort-Object -Unique).Count -ne 3){throw 'Include the complete loader binary/source/checksum supplement.'}
  $rackTideLoaderSums=Read-WorkshopChecksums (Get-Content -LiteralPath (Join-Path $rackTideFolder 'LOADER-SHA256SUMS.txt') -Raw)
  if($rackTideLoaderSums.Count -ne 2){throw 'Expected two loader supplement checksums.'}
  foreach($rackTideExtra in ($rackTideExtraNames | Where-Object {$_ -like '*.zip'})){
   if(!$rackTideLoaderSums.ContainsKey($rackTideExtra) -or (Get-FileHash -LiteralPath (Join-Path $rackTideFolder $rackTideExtra)).Hash -ne $rackTideLoaderSums[$rackTideExtra]){throw 'Loader supplement checksum mismatch.'}
  }
 }
 if(!$Title){$Title='RackTide '+$Tag}
 $rackTideRelease=Invoke-RackTideGitHub 'repos/tokrist/racktide/releases' 'Post' @{tag_name=$Tag;target_commitish=$rackTideCommit;name=$Title;body=$rackTideNotes;draft=$true;prerelease=[bool]$Prerelease}
 $rackTideAssets=@($rackTideSums.Keys | Sort-Object | ForEach-Object {Get-Item -LiteralPath (Join-Path $rackTideFolder $_)})+@(Get-Item -LiteralPath (Join-Path $rackTideFolder 'SHA256SUMS.txt'))+$rackTideExtras
 foreach($rackTideAsset in $rackTideAssets){
  $rackTideUpload=$rackTideRelease.upload_url.Split('{')[0]+'?name='+[Uri]::EscapeDataString($rackTideAsset.Name)
  $null=Invoke-RestMethod $rackTideUpload -Method Post -Headers (Get-RackTideGitHubHeaders) -ContentType 'application/octet-stream' -InFile $rackTideAsset.FullName
 }
 $rackTidePublished=Invoke-RackTideGitHub ('repos/tokrist/racktide/releases/'+$rackTideRelease.id) 'Patch' @{draft=$false}
 Write-Output $rackTidePublished.html_url
 if(!$Prerelease){
  if($rackTideCloud){
   Write-Output 'Waiting for the cloud Workshop package upload before syncing the demo gallery.'
   try {& (Join-Path $PSScriptRoot 'Sync-WorkshopGallery.ps1') -GameRoot $GameRoot -Tag $Tag -Publish}
   catch {throw "GitHub release is already public. Retry only scripts/Sync-WorkshopGallery.ps1 -Tag $Tag -Publish after fixing the error. $_"}
  }elseif($GameRoot){
   & (Join-Path $PSScriptRoot 'Sync-WorkshopRelease.ps1') -GameRoot $GameRoot -Tag $Tag
  }
 }
}finally{Pop-Location}
