param([Parameter(Mandatory)][string]$Tag,[Parameter(Mandatory)][string]$NotesFile,[string]$Title,[switch]$Prerelease)
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'GitHub.ps1')
$rackTideRoot=Split-Path $PSScriptRoot -Parent
Push-Location $rackTideRoot
try {
 if(git status --porcelain){throw 'Commit reviewed source before publishing.'}
 $rackTideCommit=git rev-parse HEAD
 $rackTideRuns=Invoke-RackTideGitHub ('repos/tokrist/racktide/actions/runs?head_sha='+$rackTideCommit+'&per_page=50')
 if(!@($rackTideRuns.workflow_runs|Where-Object {$_.name -eq 'Checks' -and $_.conclusion -eq 'success'}).Count){throw 'Successful Checks workflow required for this source commit.'}
 $rackTideFolder=Join-Path $rackTideRoot 'artifacts/release'
 $rackTideSums=Get-Content -LiteralPath (Join-Path $rackTideFolder 'SHA256SUMS.txt')
 foreach($rackTideLine in $rackTideSums){$rackTideParts=$rackTideLine -split '  ',2;if($rackTideParts.Length -ne 2){throw 'Malformed checksum record.'};if((Get-FileHash -LiteralPath (Join-Path $rackTideFolder $rackTideParts[1])).Hash -ne $rackTideParts[0]){throw 'Release checksum mismatch.'}}
 $rackTideNotes=Get-Content -LiteralPath $NotesFile -Raw
 if(!$Title){$Title='RackTide '+$Tag}
 $rackTideRelease=Invoke-RackTideGitHub 'repos/tokrist/racktide/releases' 'Post' @{tag_name=$Tag;target_commitish=$rackTideCommit;name=$Title;body=$rackTideNotes;draft=$true;prerelease=[bool]$Prerelease}
 foreach($rackTideAsset in Get-ChildItem -LiteralPath $rackTideFolder -File){
  if($rackTideAsset.Extension -notin @('.zip','.txt')){continue}
  $rackTideUpload=$rackTideRelease.upload_url.Split('{')[0]+'?name='+[Uri]::EscapeDataString($rackTideAsset.Name)
  $null=Invoke-RestMethod $rackTideUpload -Method Post -Headers (Get-RackTideGitHubHeaders) -ContentType 'application/octet-stream' -InFile $rackTideAsset.FullName
 }
 $rackTidePublished=Invoke-RackTideGitHub ('repos/tokrist/racktide/releases/'+$rackTideRelease.id) 'Patch' @{draft=$false}
 Write-Output $rackTidePublished.html_url
}finally{Pop-Location}
