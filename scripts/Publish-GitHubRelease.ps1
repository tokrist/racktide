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
 if($GameRoot -and !$Prerelease){& (Join-Path $PSScriptRoot 'Sync-WorkshopRelease.ps1') -GameRoot $GameRoot -Tag $Tag}
}finally{Pop-Location}
