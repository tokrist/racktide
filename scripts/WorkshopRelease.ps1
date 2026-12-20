# Pure package validation shared by the synchronizer and portable regression checks.
Set-StrictMode -Version Latest
Add-Type -AssemblyName System.IO.Compression.FileSystem
Add-Type -AssemblyName System.IO.Compression

function Test-WorkshopMainChecks($Runs,[string]$Commit) {
 if($Commit -cnotmatch '^[a-f0-9]{40}$'){return $false}
 return @($Runs | Where-Object {
  $_.name -ceq 'Checks' -and $_.status -ceq 'completed' -and $_.conclusion -ceq 'success' -and
  $_.event -cin @('push','workflow_dispatch') -and $_.head_branch -ceq 'main' -and $_.head_sha -ceq $Commit
 }).Count -gt 0
}

function Get-WorkshopTextHash([string]$Text) {
 $sha=[Security.Cryptography.SHA256]::Create()
 try {return [BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($Text))).Replace('-','')}
 finally {$sha.Dispose()}
}

function Get-WorkshopPackageAsset($Release,$Mod) {
 $prefix=[regex]::Escape($Mod.name.Replace(' ','-'))
 $packageAssets=@($Release.assets | Where-Object {$_.name -cmatch ('^'+$prefix+'-(\d+\.\d+\.\d+)\.zip$')})
 if($packageAssets.Count -ne 1){throw "Release must contain exactly one versioned ZIP for $($Mod.name)."}
 $asset=$packageAssets[0];$null=$asset.name -cmatch ('^'+$prefix+'-(\d+\.\d+\.\d+)\.zip$')
 if($asset.size -le 0 -or $asset.size -gt 100MB){throw 'Release package size is outside the permitted range.'}
 return @{asset=$asset;version=$Matches[1]}
}

function Read-WorkshopChecksums([string]$Text) {
 $result=@{}
 foreach($line in ($Text.TrimStart([char]0xFEFF) -split '\r?\n')){
  if(!$line.Trim()){continue}
  if($line -cnotmatch '^([a-fA-F0-9]{64})  ([A-Za-z0-9_.-]+\.zip)$'){throw 'Invalid release checksum record.'}
  if($result.ContainsKey($Matches[2])){throw 'Duplicate release checksum record.'}
  $result[$Matches[2]]=$Matches[1].ToLowerInvariant()
 }
 if(!$result.Count){throw 'Release has no package checksums.'}
 return $result
}

function Get-ConsoleWindowFiles([string]$Version) {
 'RackPilot.Window.exe','RackPilot.Window.dll','RackPilot.Window.deps.json','RackPilot.Window.runtimeconfig.json','racktide.ico'
 if([version]$Version -ge [version]'1.2.2'){
  'Microsoft.Web.WebView2.Core.dll','Microsoft.Web.WebView2.WinForms.dll','WebView2Loader.dll'
 }
}

function Get-WorkshopAllowedFiles($Mod,[string]$Version='1.2.2') {
 $files=@('README.md','LICENSE','THIRD_PARTY_NOTICES.md','preview.png','Install.ps1',('Mods/'+$Mod.assembly))
 if($Mod.id -eq 'console'){
  $files+=@(Get-ConsoleWindowFiles $Version | ForEach-Object {'Mods/RackPilot/'+$_})
  $files+=@('index.html','app.js','ui.js','layout.js','columns.js','theme.js','topology.js','style.css','brand.png','favicon.ico') | ForEach-Object {'Web/'+$_}
 }
 return $files
}

function Get-WorkshopScreenshotFiles($Mod) {
 $catalog=Get-Content -LiteralPath (Join-Path $PSScriptRoot '../assets/screenshots/gallery.json') -Raw | ConvertFrom-Json
 $gallery=@($catalog.mods | Where-Object {$_.id -ceq $Mod.id})
 if($gallery.Count -ne 1){throw 'Screenshot catalog must contain exactly one entry per mod.'}
 $files=@('Screenshots/README.txt')
 foreach($name in $gallery[0].files){
  if($name -cnotmatch '^[0-9]{2}-[a-z0-9-]+\.jpg$' -or $files -contains ('Screenshots/'+$name)){throw 'Invalid or duplicate screenshot filename.'}
  $files+=('Screenshots/'+$name)
 }
 return $files
}

function Expand-WorkshopPackage([string]$Zip,[string]$Destination,$Mod,[string]$Version) {
 $archive=[IO.Compression.ZipFile]::OpenRead($Zip)
 try {
  $entries=@{};$total=0L
  $required=@('manifest.json')+@(Get-WorkshopAllowedFiles $Mod $Version)
  # Older releases remain valid; new media is restricted to the reviewed catalog.
  $allowed=$required+@(Get-WorkshopScreenshotFiles $Mod)
  foreach($entry in $archive.Entries){
   $name=$entry.FullName.Replace('\','/')
   if($name -cne $entry.FullName -or $name -match '(^/|:|(^|/)\.\.?(/|$))' -or (($entry.ExternalAttributes -shr 16) -band 0xF000) -eq 0xA000){throw 'Unsafe ZIP path or symbolic link.'}
   if($name.EndsWith('/')){if(!@($allowed | Where-Object {$_.StartsWith($name,[StringComparison]::Ordinal)}).Count){throw 'Unexpected ZIP directory.'};continue}
   if($allowed -cnotcontains $name -or $entries.ContainsKey($name)){throw "Unexpected or duplicate ZIP entry: $name"}
   if($name.StartsWith('Screenshots/') -and $entry.Length -ge 1MB){throw 'Screenshot files must be smaller than one MiB.'}
   $total+=$entry.Length;if($entry.Length -gt 100MB -or $total -gt 200MB){throw 'Expanded package is too large.'}
   $entries[$name]=$entry
  }
  if(!$entries.ContainsKey('manifest.json') -or $entries['manifest.json'].Length -gt 1MB){throw 'Package manifest is missing or too large.'}
  $reader=[IO.StreamReader]::new($entries['manifest.json'].Open())
  try {$manifest=$reader.ReadToEnd() | ConvertFrom-Json}finally{$reader.Dispose()}
  if($manifest.name -cne $Mod.name -or $manifest.version -cne $Version){throw 'Package name/version does not match release asset.'}
  $expected=@{}
  foreach($file in $manifest.files){
   if($allowed -cnotcontains $file.path -or $file.path -eq 'manifest.json' -or $expected.ContainsKey($file.path) -or $file.sha256 -notmatch '^[a-fA-F0-9]{64}$'){throw 'Invalid package manifest record.'}
   $expected[$file.path]=$file.sha256
  }
  if($expected.Count -ne $entries.Count-1){throw 'Package file list is incomplete.'}
  foreach($name in $required){if(!$entries.ContainsKey($name)){throw "Missing package file: $name"}}
  foreach($name in $expected.Keys){if(!$entries.ContainsKey($name)){throw "Missing package file: $name"}}
  foreach($name in $entries.Keys){if($name -ne 'manifest.json' -and !$expected.ContainsKey($name)){throw "Unmanifested package file: $name"}}
  if(Test-Path -LiteralPath $Destination){throw 'Extraction destination must be new.'}
  $null=New-Item -ItemType Directory -Path $Destination
  foreach($name in $entries.Keys){
   $target=Join-Path $Destination $name;$null=New-Item -ItemType Directory -Force -Path (Split-Path $target -Parent)
   $inputStream=$entries[$name].Open();$outputStream=[IO.File]::Open($target,[IO.FileMode]::CreateNew)
   try {$inputStream.CopyTo($outputStream)}finally{$inputStream.Dispose();$outputStream.Dispose()}
   if($name -ne 'manifest.json' -and (Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash -ne $expected[$name]){throw "Package checksum mismatch: $name"}
  }
  if((Get-Item -LiteralPath (Join-Path $Destination 'preview.png')).Length -ge 1MB){throw 'Preview must be smaller than one MiB.'}
  return $manifest
 } finally {$archive.Dispose()}
}

function Get-WorkshopUpdateDecision($Previous,[string]$Version,[string]$Hash) {
 if(!$Previous){return 'upload'}
 if([version]$Version -lt [version]$Previous.version){throw 'Automatic Workshop downgrade refused.'}
 if($Hash -eq $Previous.sha256 -and [version]$Version -eq [version]$Previous.version){return 'skip'}
 if([version]$Version -eq [version]$Previous.version){throw 'A published version was replaced with different bytes. Publish a new mod version.'}
 return 'upload'
}

function New-WorkshopVdf([string]$ItemId,[string]$Content,[string]$Preview,[string]$Note,[string]$Description='') {
 if($ItemId -notmatch '^[1-9][0-9]+$'){throw 'SteamCMD updates require an existing Workshop item ID.'}
 function Escape-Vdf([string]$Value){if($Value.Contains([char]0)){throw 'Invalid VDF value.'};return $Value.Replace('\','\\').Replace('"','\"').Replace("`r",' ').Replace("`n",' ')}
 $metadata=''
 if($Description){
  if($Description.Length -gt 8000 -or $Description.Contains([char]0)){throw 'Invalid Workshop description.'}
  # SteamCMD retains literal backslash-n text. KeyValues quoted strings accept
  # actual line breaks, which must survive into the Workshop BBCode description.
  $escaped=$Description.Replace('\','\\').Replace('"','\"').Replace("`r",'')
  $metadata=' "description" "'+$escaped+'"'+"`n"
 }
 return '"workshopitem" {'+"`n"+' "appid" "4170200"'+"`n"+' "publishedfileid" "'+$ItemId+'"'+"`n"+' "contentfolder" "'+(Escape-Vdf $Content)+'"'+"`n"+' "previewfile" "'+(Escape-Vdf $Preview)+'"'+"`n"+' "changenote" "'+(Escape-Vdf $Note)+'"'+"`n"+$metadata+'}'+"`n"
}

function Get-SteamCmdFailure([string]$Output) {
 if($Output -match '(?i)Failed to (?:load|parse).*(?:build|config)|Cannot open.*\.vdf'){return 'workshop-build-config-unreadable'}
 if($Output -match '(?i)(?:Failed|Error)[^\r\n]*(?:update|publish|upload|workshop)[^\r\n]*\(([0-9]{1,4})\)'){return ('workshop-result-'+$Matches[1])}
 if($Output -match '(?i)cached credentials? (?:not available|unavailable)|no cached credentials'){return 'cached-session-unavailable'}
 if($Output -match '(?i)(InvalidPassword|InvalidLoginAuthCode|ExpiredLoginAuthCode|TwoFactorCodeMismatch|AccountLogonDenied|AccountNotFound|RateLimitExceeded|ServiceUnavailable|NoConnection|Timeout|AccessDenied|LoggedInElsewhere|InvalidSignature|AccountLoginDeniedNeedTwoFactor)'){return $Matches[1]}
 if($Output -match '(?i)\b(?:expired|revoked|invalid password|invalid login token|invalid refresh token)\b'){return 'cached-session-rejected'}
 if($Output -match '(?i)Steam Guard|two.factor|authenticator|verification code'){return 'steam-guard-approval-required'}
 if($Output -match '(?i)needs? to be online|failed to update|failed to install'){return 'steamcmd-bootstrap-or-network'}
 if($Output -match '(?i)workshop.*(?:failed|error)|failed.*workshop'){return 'workshop-update-rejected'}
 return 'unclassified-steamcmd-error'
}

function New-WorkshopSteamCommand([string]$Account,[string]$WorkRoot,[object[]]$Packages,[switch]$VerifyLoginOnly) {
 if($Account -notmatch '^[A-Za-z0-9_]+$'){throw 'Invalid SteamCMD account setting.'}
 $command=@('+@ShutdownOnFailedCommand','1','+@NoPromptForPassword','1','+login',$Account)
 if(!$VerifyLoginOnly){
  foreach($package in $Packages){
   if($package.id -cnotin @('console','swap','cableflow')){throw 'Unexpected Workshop package.'}
   $command+=@('+workshop_build_item',(Join-Path $WorkRoot ($package.id+'.vdf')))
  }
 }
 return $command+'+quit'
}

function Get-SteamLoginResult([string]$Output,[string]$FreshConnectionLog) {
 # Inspect only the last account logon reply from this SteamCMD process.
 # Network connectivity, anonymous logins and a zero exit code are insufficient.
 $responses=[regex]::Matches($FreshConnectionLog,"(?im)RecvMsgClientLogOnResponse\(\)\s*:\s*\[([A-Za-z]):\d+:(\d+)\]\s*'([^'\r\n]+)'")
 if($responses.Count){
  $last=$responses[$responses.Count-1]
  if($last.Groups[3].Value -ne 'OK'){
   $reason=Get-SteamCmdFailure $last.Groups[3].Value
   if($reason -eq 'unclassified-steamcmd-error'){return 'steam-logon-rejected'}
   return $reason
  }
  if($last.Groups[1].Value -ne 'U' -or $last.Groups[2].Value -eq '0'){return 'unexpected-account-type'}
  return 'authenticated-log'
 }
 $reason=Get-SteamCmdFailure $Output
 if($reason -ne 'unclassified-steamcmd-error'){return $reason}
 if($Output -match '(?i)anonymous'){return 'unexpected-account-type'}
 if($Output -match '(?i)Waiting for user info[.\s]+OK\b'){return 'authenticated-console'}
 if($Output -match '(?i)failed to (?:log in|login)|login failure|login failed'){return 'steam-logon-failed'}
 return 'no-login-receipt'
}

function Test-SteamWorkshopReceipt([string]$Output,[string]$FreshWorkshopLog,[string]$ItemId) {
 if($ItemId -notmatch '^[1-9][0-9]+$'){throw 'Invalid receipt item ID.'}
 $id=[regex]::Escape($ItemId)
 # Windows SteamCMD can omit the final console line when stdout is redirected.
 # The caller supplies only the log from this newly created ephemeral instance.
 return ($Output -match ('(?im)Success\.\s+Published File Id:\s*'+$id+'\b')) -or ($FreshWorkshopLog -match ('(?im)^\[[^\r\n]+\] \[AppID 4170200\] Upload finished for workshop item '+$id+' : OK\s*$'))
}
