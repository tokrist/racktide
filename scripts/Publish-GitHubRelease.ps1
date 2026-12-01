param([Parameter(Mandatory)][string]$Tag,[Parameter(Mandatory)][string]$NotesFile,[string]$Title,[switch]$Prerelease,[string]$GameRoot=$env:DATACENTER_GAME_ROOT)
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'GitHub.ps1')
. (Join-Path $PSScriptRoot 'WorkshopRelease.ps1')
$rackTideRoot=Split-Path $PSScriptRoot -Parent
Push-Location $rackTideRoot
try {
 if(git status --porcelain){throw 'Commit reviewed source before publishing.'}
 $rackTideCommit=git rev-parse HEAD
 $rackTideRuns=Invoke-RackTideGitHub ('repos/tokrist/racktide/actions/runs?head_sha='+$rackTideCommit+'&per_page=50')
 if(!@($rackTideRuns.workflow_runs|Where-Object {$_.name -eq 'Checks' -and $_.conclusion -eq 'success' -and $_.event -eq 'push' -and $_.head_branch -eq 'main' -and $_.head_sha -eq $rackTideCommit}).Count){throw 'Successful push-to-main Checks workflow required for this source commit.'}
 $rackTideFolder=Join-Path $rackTideRoot 'artifacts/release'
 $rackTideSums=Read-WorkshopChecksums (Get-Content -LiteralPath (Join-Path $rackTideFolder 'SHA256SUMS.txt') -Raw)
 $rackTideExpected=@((Get-Content -LiteralPath (Join-Path $rackTideRoot 'mods.json') -Raw | ConvertFrom-Json).mods | ForEach-Object {$_.name.Replace(' ','-')+'-'+$_.version+'.zip'})
 if($rackTideSums.Count -ne $rackTideExpected.Count){throw 'Release must include exactly the catalog packages.'}
 foreach($rackTideName in $rackTideSums.Keys){if($rackTideExpected -cnotcontains $rackTideName -or (Get-FileHash -LiteralPath (Join-Path $rackTideFolder $rackTideName)).Hash -ne $rackTideSums[$rackTideName]){throw 'Release package or checksum mismatch.'}}
 $rackTideNotes=Get-Content -LiteralPath $NotesFile -Raw
 if(!$Title){$Title='RackTide '+$Tag}
 $rackTideRelease=Invoke-RackTideGitHub 'repos/tokrist/racktide/releases' 'Post' @{tag_name=$Tag;target_commitish=$rackTideCommit;name=$Title;body=$rackTideNotes;draft=$true;prerelease=[bool]$Prerelease}
 $rackTideAssets=@($rackTideSums.Keys | Sort-Object | ForEach-Object {Get-Item -LiteralPath (Join-Path $rackTideFolder $_)})+@(Get-Item -LiteralPath (Join-Path $rackTideFolder 'SHA256SUMS.txt'))
 foreach($rackTideAsset in $rackTideAssets){
  $rackTideUpload=$rackTideRelease.upload_url.Split('{')[0]+'?name='+[Uri]::EscapeDataString($rackTideAsset.Name)
  $null=Invoke-RestMethod $rackTideUpload -Method Post -Headers (Get-RackTideGitHubHeaders) -ContentType 'application/octet-stream' -InFile $rackTideAsset.FullName
 }
 $rackTidePublished=Invoke-RackTideGitHub ('repos/tokrist/racktide/releases/'+$rackTideRelease.id) 'Patch' @{draft=$false}
 Write-Output $rackTidePublished.html_url
 if($GameRoot -and !$Prerelease){& (Join-Path $PSScriptRoot 'Sync-WorkshopRelease.ps1') -GameRoot $GameRoot -Tag $Tag}
}finally{Pop-Location}
