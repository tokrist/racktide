$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot '../WorkshopRelease.ps1')
$count=0
function Check([bool]$Value,[string]$Name){if(!$Value){throw "FAIL: $Name"};$script:count++}
function Reject([scriptblock]$Action,[string]$Name){$rejected=$false;try{& $Action}catch{$rejected=$true};Check $rejected $Name}
$checkedCommit='a'*40
$items=@(@{id='console'},@{id='swap'},@{id='cableflow'})
$testCommand=New-WorkshopSteamCommand 'test_user' $PSScriptRoot $items -VerifyLoginOnly
Check (($testCommand -join ' ') -ceq '+@ShutdownOnFailedCommand 1 +@NoPromptForPassword 1 +login test_user +quit') 'login probe cannot publish'
$uploadCommand=New-WorkshopSteamCommand 'test_user' $PSScriptRoot $items
Check (@($uploadCommand|Where-Object {$_ -eq '+login'}).Count -eq 1 -and $uploadCommand[-1] -eq '+quit') 'single login for the batch'
Check (@($uploadCommand|Where-Object {$_ -eq '+workshop_build_item'}).Count -eq 3) 'complete Workshop batch'
foreach($item in $items){
 Check ((Join-Path $PSScriptRoot ($item.id+'.vdf')) -in $uploadCommand) "include $($item.id) in batch"
}
Reject {New-WorkshopSteamCommand '+quit' $PSScriptRoot $items} 'unsafe account option'
Reject {New-WorkshopSteamCommand 'test_user' $PSScriptRoot @(@{id='../foreign'})} 'unknown Workshop package'
$ok="[Logging On, 4, 3] [U:1:123] RecvMsgClientLogOnResponse() : [U:1:123] 'OK'"
$denied=$ok.Replace("'OK'","'InvalidPassword'")
Check ((Get-SteamLoginResult '' $ok) -eq 'authenticated-log') 'redirected output missing, fresh Steam log confirms the account'
Check ((Get-SteamLoginResult 'Waiting for user info...OK' '') -eq 'authenticated-console') 'console-only login receipt'
Check ((Get-SteamLoginResult 'Waiting for user info...OK' "$ok`n$denied") -eq 'InvalidPassword') 'a subsequent login failure wins'
Check ((Get-SteamLoginResult '' ($ok.Replace('[U:1:123]','[A:1:123]'))) -eq 'unexpected-account-type') 'anonymous session rejected'
Check ((Get-SteamLoginResult 'Connecting anonymously...Waiting for user info...OK' '') -eq 'unexpected-account-type') 'anonymous console receipt rejected'
Check ((Get-SteamLoginResult '' '') -eq 'no-login-receipt') 'exit code alone cannot prove login'
Check ((Get-SteamLoginResult 'Connected OK' 'processing complete') -eq 'no-login-receipt') 'transport is not authorization'
Check ((Get-SteamLoginResult '' ($ok.Replace("'OK'","'Expired'"))) -eq 'cached-session-rejected') 'renewal diagnostic'
Check ((Get-SteamLoginResult 'private' ($ok.Replace("'OK'","'unknown-private-data'"))) -eq 'steam-logon-rejected') 'unknown responses stay private'
Check ('WebView2Loader.dll' -notin (Get-ConsoleWindowFiles '1.2.1')) 'old Console releases keep the previous window allowlist'
Check ('WebView2Loader.dll' -in (Get-ConsoleWindowFiles '1.2.2')) 'overlay packages require the loader'
Check ('Microsoft.Web.WebView2.WinForms.dll' -in (Get-ConsoleWindowFiles '1.2.2')) 'overlay packages require the embedded browser control'
$checkedRun=@{name='Checks';status='completed';conclusion='success';event='push';head_branch='main';head_sha=$checkedCommit}
Check (Test-WorkshopMainChecks @([pscustomobject]$checkedRun) $checkedCommit) 'successful main push checks'
$checkedRun.event='workflow_dispatch'
Check (Test-WorkshopMainChecks @([pscustomobject]$checkedRun) $checkedCommit) 'successful exact-commit manual main checks'
foreach($fault in @(@{head_branch='feature'},@{head_sha=('b'*40)},@{status='queued'},@{conclusion='failure'},@{event='pull_request'},@{name='Unrelated'})){
 $invalidRun=$checkedRun.Clone();foreach($key in $fault.Keys){$invalidRun[$key]=$fault[$key]}
 Check (!(Test-WorkshopMainChecks @([pscustomobject]$invalidRun) $checkedCommit)) ('reject untrusted checks: '+($fault.Keys -join ','))
}
Check (!(Test-WorkshopMainChecks @() $checkedCommit)) 'missing main checks rejected'
Check (!(Test-WorkshopMainChecks @([pscustomobject]$checkedRun) 'invalid')) 'invalid source commit rejected'
Check (Test-SteamWorkshopReceipt 'Success. Published File Id: 3849340077' '' '3849340077') 'console Workshop receipt'
$receipt='[2026-12-02 01:09:49] [AppID 4170200] Upload finished for workshop item 3849340077 : OK'
Check (Test-SteamWorkshopReceipt '' $receipt '3849340077') 'fresh per-item Workshop log receipt'
Check (!(Test-SteamWorkshopReceipt '' $receipt '3849340577')) 'receipt cannot acknowledge a different item'
Check (!(Test-SteamWorkshopReceipt '' ($receipt.Replace(' : OK',' : Fail')) '3849340077')) 'failed log is not a receipt'
Check (!(Test-SteamWorkshopReceipt '' ($receipt.Replace('AppID 4170200','AppID 1007')) '3849340077')) 'receipt app identity'
foreach($scriptFile in (Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '..') -Recurse -Filter '*.ps1' -File)){
 $parseErrors=$null;$parseTokens=$null
 $null=[Management.Automation.Language.Parser]::ParseFile($scriptFile.FullName,[ref]$parseTokens,[ref]$parseErrors)
 Check ($parseErrors.Count -eq 0) ('PowerShell syntax: '+$scriptFile.Name)
}
$mod=[pscustomobject]@{id='swap';name='RackTide Swap';assembly='QuickSwap.dll'}
$release=[pscustomobject]@{assets=@([pscustomobject]@{name='RackTide-Swap-1.2.3.zip';size=1000})}
Check ((Get-WorkshopPackageAsset $release $mod).version -eq '1.2.3') 'versioned asset discovery'
Reject {Get-WorkshopPackageAsset ([pscustomobject]@{assets=@()}) $mod} 'missing ZIP'
Reject {Get-WorkshopPackageAsset ([pscustomobject]@{assets=@($release.assets[0],$release.assets[0])}) $mod} 'ambiguous ZIP'
Reject {Get-WorkshopPackageAsset ([pscustomobject]@{assets=@([pscustomobject]@{name='RackTide-Swap-1.2.3.zip';size=101MB})}) $mod} 'oversized ZIP'
$hash='a'*64;$other='b'*64
Check ((Read-WorkshopChecksums "$hash  RackTide-Swap-1.2.3.zip").Count -eq 1) 'release checksums'
Reject {Read-WorkshopChecksums "$hash  ../outside.zip"} 'unsafe checksum filename'
Reject {Read-WorkshopChecksums "$hash  sample.zip`n$other  sample.zip"} 'duplicate checksum filename'
Check ((Get-WorkshopUpdateDecision $null '1.2.3' $hash) -eq 'upload') 'first upload'
$previous=@{version='1.2.3';sha256=$hash}
Check ((Get-WorkshopUpdateDecision $previous '1.2.3' $hash) -eq 'skip') 'completed upload is skipped'
Reject {Get-WorkshopUpdateDecision $previous '1.2.2' $other} 'downgrade'
Reject {Get-WorkshopUpdateDecision $previous '1.2.3' $other} 'same-version replacement'
Check ((Get-WorkshopUpdateDecision $previous '1.2.4' $other) -eq 'upload') 'next version'
Check ((Get-WorkshopUpdateDecision $previous '1.2.4' $hash) -eq 'upload') 'renamed old ZIP must still pass version preflight'
$vdf=New-WorkshopVdf '3849340577' 'C:\demo\payload' 'C:\demo\preview.png' 'Release "demo"'
Check ($vdf.Contains('"publishedfileid" "3849340577"')) 'VDF updates the existing item'
Check (!$vdf.Contains('"visibility"') -and !$vdf.Contains('"description"')) 'VDF preserves Workshop metadata'
Check ($vdf.Contains('C:\\demo\\payload') -and $vdf.Contains('\"demo\"')) 'VDF escapes paths and notes'
Reject {New-WorkshopVdf '0' '/demo' '/preview' 'demo'} 'cloud uploader cannot create an item'
$described=New-WorkshopVdf '3849340577' '/demo' '/preview' 'demo' "[h2]Install[/h2]`nUse `"repair`"."
Check ($described.Contains('"description" "[h2]Install[/h2]'+"`n"+'Use \"repair\"."') -and !$described.Contains('\n')) 'explicit description preserves actual lines and quotes'
Reject {New-WorkshopVdf '3849340577' '/demo' '/preview' 'demo' ('x'*8001)} 'oversized Workshop description rejected'
Check ((Get-SteamCmdFailure 'Cached credentials not available') -eq 'cached-session-unavailable') 'missing cache diagnostic'
Check ((Get-SteamCmdFailure 'ERROR! Failed to login: InvalidPassword') -eq 'InvalidPassword') 'bounded login diagnostic'
Check ((Get-SteamCmdFailure 'Enter Steam Guard verification code') -eq 'steam-guard-approval-required') 'guard diagnostic'
Check ((Get-SteamCmdFailure 'private-account private-token') -eq 'unclassified-steamcmd-error') 'diagnostic never echoes arbitrary authentication output'
$temp=Join-Path ([IO.Path]::GetTempPath()) ('racktide-package-check-'+[guid]::NewGuid().ToString('N'))
$null=New-Item -ItemType Directory -Path $temp
function Make-Zip([string]$Name,[string]$Fault='') {
 $zip=Join-Path $temp ($Name+'.zip');$archive=[IO.Compression.ZipFile]::Open($zip,[IO.Compression.ZipArchiveMode]::Create)
 try {
  $fixtureFiles=@(Get-WorkshopAllowedFiles $mod)
  if($Fault -eq 'screenshots'){$fixtureFiles+=@(Get-WorkshopScreenshotFiles $mod)}
  $files=@();foreach($name in $fixtureFiles){
   $bytes=[Text.Encoding]::UTF8.GetBytes('fixture '+$name);$digest=Get-WorkshopTextHash ('fixture '+$name)
   $files+=@{path=$name;sha256=$(if($Fault -eq 'hash' -and $name -eq 'Mods/QuickSwap.dll'){$hash}else{$digest})}
   if($Fault -eq 'missing' -and $name -eq 'preview.png'){continue}
   $entry=$archive.CreateEntry($name);if($Fault -eq 'symlink' -and $name -eq 'Mods/QuickSwap.dll'){$entry.ExternalAttributes=-1577058304}
   $stream=$entry.Open();try{$stream.Write($bytes,0,$bytes.Length)}finally{$stream.Dispose()}
  }
  if($Fault -in @('extra','traversal','duplicate','unlisted-image')){
   $entry=$archive.CreateEntry($(switch($Fault){extra{'Mods/Foreign.dll'}traversal{'../outside.dll'}duplicate{'mods/quickswap.dll'}unlisted-image{'Screenshots/not-reviewed.jpg'}}))
  }
  $manifest=@{name=$mod.name;version=$(if($Fault -eq 'version'){'9.9.9'}else{'1.2.3'});files=$files} | ConvertTo-Json -Depth 5
  $stream=[IO.StreamWriter]::new($archive.CreateEntry('manifest.json').Open());try{$stream.Write($manifest)}finally{$stream.Dispose()}
 }finally{$archive.Dispose()};return $zip
}
try {
 $valid=Make-Zip 'valid';$destination=Join-Path $temp 'expanded';$result=Expand-WorkshopPackage $valid $destination $mod '1.2.3'
 Check ($result.version -eq '1.2.3' -and (Test-Path -LiteralPath (Join-Path $destination 'Mods/QuickSwap.dll'))) 'valid package extraction'
 $media=Make-Zip 'with-media' 'screenshots';$mediaDestination=Join-Path $temp 'media-expanded'
 $null=Expand-WorkshopPackage $media $mediaDestination $mod '1.2.3'
 Check (@(Get-ChildItem -LiteralPath (Join-Path $mediaDestination 'Screenshots') -Filter '*.jpg').Count -eq 3) 'reviewed screenshot assets are accepted and extracted'
 Reject {Expand-WorkshopPackage $valid $destination $mod '1.2.3'} 'existing destination'
 foreach($fault in @('hash','missing','extra','traversal','duplicate','symlink','version','unlisted-image')){
  $zip=Make-Zip $fault $fault
  Reject {Expand-WorkshopPackage $zip (Join-Path $temp ($fault+'-expanded')) $mod '1.2.3'} $fault
 }
}finally{
 $resolved=(Resolve-Path -LiteralPath $temp).Path;$expected=[IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\','/')+[IO.Path]::DirectorySeparatorChar
 if(!$resolved.StartsWith($expected,[StringComparison]::OrdinalIgnoreCase) -or [IO.Path]::GetFileName($resolved) -notlike 'racktide-package-check-*'){throw 'Unsafe test cleanup path.'}
 Remove-Item -LiteralPath $resolved -Recurse -Force
}
Write-Output "$count Workshop release checks passed. No Steam client or network access used."
