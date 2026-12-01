#requires -Version 7.0
param([Parameter(Mandatory)][string]$Tag,[string]$WorkRoot,[switch]$ValidateOnly)
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
. (Join-Path $PSScriptRoot 'WorkshopRelease.ps1')
$root=Split-Path $PSScriptRoot -Parent
if(!$WorkRoot){$WorkRoot=Join-Path $root ('artifacts/workshop-cloud/'+[guid]::NewGuid().ToString('N'))}
$WorkRoot=[IO.Path]::GetFullPath($WorkRoot)
if(Test-Path -LiteralPath $WorkRoot){throw 'Cloud publication work directory must be new.'}
$null=New-Item -ItemType Directory -Path $WorkRoot
$prepared=Join-Path $WorkRoot 'prepared'
& (Join-Path $PSScriptRoot 'Sync-WorkshopRelease.ps1') -Tag $Tag -StateRoot (Join-Path $WorkRoot 'validation') -PrepareRoot $prepared
$plan=Get-Content -LiteralPath (Join-Path $prepared 'plan.json') -Raw | ConvertFrom-Json
foreach($package in $plan.packages){
 $vdf=New-WorkshopVdf $package.workshopId $package.content (Join-Path $package.content 'preview.png') ($package.name+' '+$package.version+'; GitHub release '+$Tag)
 $vdf | Set-Content -LiteralPath (Join-Path $WorkRoot ($package.id+'.vdf')) -Encoding utf8NoBOM
}
if($ValidateOnly){Write-Output 'Cloud dry run passed: all release ZIPs, package manifests and three update-only VDFs verified. Steam was not contacted.';return}
if($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted' -or $env:GITHUB_REF -ne 'refs/heads/main'){throw 'Authenticated cloud publication runs only on GitHub-hosted runners from main.'}
if($env:WORKSHOP_CLOUD_ENABLED -ne 'true'){throw 'Cloud upload is not activated. Configure the protected environment and enable WORKSHOP_CLOUD_ENABLED explicitly.'}
if($env:STEAM_USERNAME -notmatch '^[A-Za-z0-9_]+$' -or !$env:STEAM_CONFIG_VDF_BASE64){throw 'Set STEAM_USERNAME and STEAM_CONFIG_VDF_BASE64 in the steam-workshop environment. Never paste them in chat or commit them.'}
$steamRoot=Join-Path $WorkRoot 'steamcmd'
$null=New-Item -ItemType Directory -Path $steamRoot
$process=$null
try {
 # Only Valve's official SteamCMD distribution is installed on the ephemeral runner.
 $installer=Join-Path $WorkRoot 'steamcmd.zip'
 Invoke-WebRequest 'https://steamcdn-a.akamaihd.net/client/installer/steamcmd.zip' -OutFile $installer -TimeoutSec 120
 Expand-Archive -LiteralPath $installer -DestinationPath $steamRoot
 $configDirectory=Join-Path $steamRoot 'config';$null=New-Item -ItemType Directory -Force -Path $configDirectory
 [IO.File]::WriteAllBytes((Join-Path $configDirectory 'config.vdf'),[Convert]::FromBase64String($env:STEAM_CONFIG_VDF_BASE64))
 $start=[Diagnostics.ProcessStartInfo]::new((Join-Path $steamRoot 'steamcmd.exe'))
 $start.WorkingDirectory=$steamRoot;$start.UseShellExecute=$false;$start.CreateNoWindow=$true;$start.RedirectStandardOutput=$true;$start.RedirectStandardError=$true
 foreach($arg in @('+@ShutdownOnFailedCommand','1','+@NoPromptForPassword','1','+login',$env:STEAM_USERNAME)){$start.ArgumentList.Add($arg)}
 foreach($package in $plan.packages){$start.ArgumentList.Add('+workshop_build_item');$start.ArgumentList.Add((Join-Path $WorkRoot ($package.id+'.vdf')))}
 $start.ArgumentList.Add('+quit');$process=[Diagnostics.Process]::Start($start)
 $stdout=$process.StandardOutput.ReadToEndAsync();$stderr=$process.StandardError.ReadToEndAsync()
 if(!$process.WaitForExit(900000)){$process.Kill($true);throw 'SteamCMD timed out. Refresh the authorized SteamCMD session if Steam Guard is requesting a new approval.'}
 $output=$stdout.GetAwaiter().GetResult()+$stderr.GetAwaiter().GetResult()
 # Raw authentication output and Steam config are deliberately not logged or uploaded.
 if($process.ExitCode -ne 0){throw 'SteamCMD failed. Check/refresh the authorized SteamCMD session; no new Workshop items were requested.'}
 foreach($package in $plan.packages){
  if($output -notmatch ('(?im)Success\.\s+Published File Id:\s*'+[regex]::Escape([string]$package.workshopId)+'\b')){throw "No SteamCMD success receipt for $($package.id). The same fixed item ID can be retried."}
  Write-Output "Updated $($package.name) $($package.version): $($package.workshopId)"
 }
} finally {
 if($process){$process.Dispose()}
 if(Test-Path -LiteralPath $steamRoot){
  $resolved=(Resolve-Path -LiteralPath $steamRoot).Path
  if(!$resolved.StartsWith($WorkRoot.TrimEnd('\','/')+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)){throw 'SteamCMD cleanup escaped the work directory.'}
  Remove-Item -LiteralPath $resolved -Recurse -Force
 }
}
