#requires -Version 7.0
param([Parameter(Mandatory)][string]$Tag,[string]$WorkRoot,[switch]$ValidateOnly,[switch]$VerifyLoginOnly)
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
 $description=Get-Content -LiteralPath (Join-Path $PSScriptRoot ('../docs/workshop/'+$package.id+'.txt')) -Raw
 $vdf=New-WorkshopVdf $package.workshopId $package.content (Join-Path $package.content 'preview.png') ($package.name+' '+$package.version+'; GitHub release '+$Tag) $description
 $vdf | Set-Content -LiteralPath (Join-Path $WorkRoot ($package.id+'.vdf')) -Encoding utf8NoBOM
}
if($ValidateOnly){Write-Output 'Cloud dry run passed: all release ZIPs, package manifests and three update-only VDFs verified. Steam was not contacted.';return}
if($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted' -or $env:GITHUB_REF -ne 'refs/heads/main'){throw 'Authenticated cloud publication runs only on GitHub-hosted runners from main.'}
if($env:WORKSHOP_CLOUD_ENABLED -ne 'true'){throw 'Cloud upload is not activated. Configure the protected environment and enable WORKSHOP_CLOUD_ENABLED explicitly.'}
if($env:STEAM_USERNAME -notmatch '^[A-Za-z0-9_]+$' -or !$env:STEAM_CONFIG_VDF_BASE64){throw 'Set STEAM_USERNAME and STEAM_CONFIG_VDF_BASE64 in the steam-workshop environment. Never paste them in chat or commit them.'}
$steamRoot=Join-Path $WorkRoot 'steamcmd'
$null=New-Item -ItemType Directory -Path $steamRoot
function Invoke-CloudSteamCmd([string[]]$Arguments,[string]$Stage,[switch]$FirstInstall) {
 $start=[Diagnostics.ProcessStartInfo]::new((Join-Path $steamRoot 'steamcmd.exe'))
 foreach($key in @('GITHUB_TOKEN','STEAM_CONFIG_VDF_BASE64','STEAM_USERNAME')){$null=$start.Environment.Remove($key)}
 $start.WorkingDirectory=$steamRoot;$start.UseShellExecute=$false;$start.CreateNoWindow=$true;$start.RedirectStandardOutput=$true;$start.RedirectStandardError=$true
 foreach($argument in $Arguments){$start.ArgumentList.Add($argument)}
 $process=[Diagnostics.Process]::Start($start)
 try {
  $stdout=$process.StandardOutput.ReadToEndAsync();$stderr=$process.StandardError.ReadToEndAsync()
  if(!$process.WaitForExit(900000)){$process.Kill($true);throw "SteamCMD $Stage timed out."}
  $output=$stdout.GetAwaiter().GetResult()+$stderr.GetAwaiter().GetResult()
  if($process.ExitCode -ne 0 -and !($FirstInstall -and $process.ExitCode -eq 7)){
   $reason=Get-SteamCmdFailure $output
   if($reason -eq 'unclassified-steamcmd-error' -and $Stage -in @('login-test','workshop-upload')){
    $reason=Get-SteamLoginResult $output (Read-ConnectionLog)
   }
   throw "SteamCMD $Stage failed: $reason (exit $($process.ExitCode)). Raw authentication output was not logged."
  }
  return $output
 }finally{$process.Dispose()}
}
function Read-ConnectionLog {
 $log=Join-Path $steamRoot 'logs/connection_log.txt'
 if(Test-Path -LiteralPath $log){return Get-Content -LiteralPath $log -Raw}
 return ''
}
try {
 # Only Valve's official SteamCMD distribution is installed on the ephemeral runner.
 $installer=Join-Path $WorkRoot 'steamcmd.zip'
 Invoke-WebRequest 'https://steamcdn-a.akamaihd.net/client/installer/steamcmd.zip' -OutFile $installer -TimeoutSec 120
 Expand-Archive -LiteralPath $installer -DestinationPath $steamRoot
 # Finish SteamCMD's first-install/update pass before restoring the authorized cache.
 # The Windows self-updater exits 7 on its first installation. Require a second,
 # clean startup before restoring any credentials; uploads never accept exit 7.
 $null=Invoke-CloudSteamCmd @('+quit') 'first-install' -FirstInstall
 $null=Invoke-CloudSteamCmd @('+quit') 'bootstrap'
 $configDirectory=Join-Path $steamRoot 'config';$null=New-Item -ItemType Directory -Force -Path $configDirectory
 [IO.File]::WriteAllBytes((Join-Path $configDirectory 'config.vdf'),[Convert]::FromBase64String($env:STEAM_CONFIG_VDF_BASE64))
 # Discard bootstrap evidence. Only receipts from this invocation count.
 foreach($file in @('connection_log.txt','workshop_log.txt')){
  $logPath=Join-Path $steamRoot "logs/$file"
  if(Test-Path -LiteralPath $logPath){Clear-Content -LiteralPath $logPath}
 }
 # Authenticate once. Redirected Windows output may omit the last line of
 # a separate login process even when Steam accepted the cached session.
 $commands=New-WorkshopSteamCommand $env:STEAM_USERNAME $WorkRoot $plan.packages -VerifyLoginOnly:$VerifyLoginOnly
 $stage=if($VerifyLoginOnly){'login-test'}else{'workshop-upload'}
 $output=Invoke-CloudSteamCmd $commands $stage
 $login=Get-SteamLoginResult $output (Read-ConnectionLog)
 if($VerifyLoginOnly){
  if($login -notin @('authenticated-log','authenticated-console')){throw "SteamCMD login test failed: $login. No Workshop update requested."}
  Write-Output "SteamCMD login verified ($login). No Workshop update requested."
  return
 }
 $workshopLogPath=Join-Path $steamRoot 'logs/workshop_log.txt'
 $workshopLog=if(Test-Path -LiteralPath $workshopLogPath){Get-Content -LiteralPath $workshopLogPath -Raw}else{''}
 foreach($package in $plan.packages){
  if(!(Test-SteamWorkshopReceipt $output $workshopLog ([string]$package.workshopId))){throw "No SteamCMD success receipt for $($package.id): $(Get-SteamCmdFailure $output), login: $login. The same fixed item ID can be retried."}
  Write-Output "Updated $($package.name) $($package.version): $($package.workshopId)"
 }
} finally {
 if(Test-Path -LiteralPath $steamRoot){
  $resolved=(Resolve-Path -LiteralPath $steamRoot).Path
  if(!$resolved.StartsWith($WorkRoot.TrimEnd('\','/')+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)){throw 'SteamCMD cleanup escaped the work directory.'}
  Remove-Item -LiteralPath $resolved -Recurse -Force
 }
}
