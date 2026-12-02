param([Parameter(Mandatory)][string]$WikiRoot)
$ErrorActionPreference='Stop'
$repoRoot=Split-Path $PSScriptRoot -Parent
$WikiRoot=(Resolve-Path -LiteralPath $WikiRoot).Path
if((git -C $WikiRoot remote get-url origin) -cne 'https://github.com/tokrist/racktide.wiki.git'){throw 'Expected the RackTide Wiki checkout.'}
if(git -C $WikiRoot status --porcelain){throw 'Wiki checkout must be clean before projecting documentation.'}
$output=Join-Path $repoRoot ('artifacts/wiki-publish/'+[guid]::NewGuid().ToString('N'))
& (Join-Path $PSScriptRoot 'Build-Docs.ps1') -OutputRoot $output
git -C $WikiRoot pull --ff-only
if($LASTEXITCODE -ne 0){throw 'Wiki pull failed.'}
$files=Get-ChildItem -LiteralPath (Join-Path $output 'wiki') -File -Filter '*.md'
foreach($file in $files){Copy-Item -LiteralPath $file.FullName -Destination (Join-Path $WikiRoot $file.Name)}
git -C $WikiRoot add -- @($files.Name)
if($LASTEXITCODE -ne 0){throw 'Wiki stage failed.'}
git -C $WikiRoot diff --cached --quiet
if($LASTEXITCODE -eq 0){Write-Output 'Wiki already matches the canonical guides.';return}
if($LASTEXITCODE -ne 1){throw 'Wiki diff failed.'}
git -C $WikiRoot commit -m 'Update RackTide guides from reviewed source'
if($LASTEXITCODE -ne 0){throw 'Wiki commit failed.'}
git -C $WikiRoot push origin HEAD
if($LASTEXITCODE -ne 0){throw 'Wiki push failed.'}
