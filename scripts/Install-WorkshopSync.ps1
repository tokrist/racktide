param([string]$GameRoot=$env:DATACENTER_GAME_ROOT,[string]$StateRoot,[switch]$Uninstall)
$ErrorActionPreference='Stop'
if($env:OS -ne 'Windows_NT'){throw 'The Steam client synchronizer requires Windows.'}
$root=Split-Path $PSScriptRoot -Parent
if(!$StateRoot){$StateRoot=Join-Path $root 'artifacts/workshop-sync'}
$StateRoot=[IO.Path]::GetFullPath($StateRoot)
$taskName='RackTide Workshop Sync'
$existing=Get-ScheduledTask -TaskName $taskName -ErrorAction SilentlyContinue
if($existing){
 $workerPrefix=(Join-Path $StateRoot 'workers')+[IO.Path]::DirectorySeparatorChar
 if(!@($existing.Actions | Where-Object {$_.Arguments -like ('*'+$workerPrefix+'*')}).Count){throw 'A task with this name belongs to another installation.'}
}
if($Uninstall){
 if($existing){Stop-ScheduledTask -TaskName $taskName;Unregister-ScheduledTask -TaskName $taskName -Confirm:$false}
 if(Test-Path -LiteralPath $StateRoot){@{status='disabled';reason='Local scheduled task uninstalled';checkedAt=[DateTimeOffset]::UtcNow.ToString('o')} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $StateRoot 'status.json') -Encoding utf8}
 Write-Output 'Workshop sync task removed. Upload receipts and local files were retained.';return
}
if(!$GameRoot -or !(Test-Path -LiteralPath (Join-Path $GameRoot 'Data Center_Data/Plugins/x86_64/steam_api64.dll'))){throw 'Supply the owned Data Center installation with -GameRoot.'}
$GameRoot=[IO.Path]::GetFullPath($GameRoot)
$pwsh=Join-Path $env:SystemRoot 'System32/WindowsPowerShell/v1.0/powershell.exe'
if(!(Test-Path -LiteralPath $pwsh)){throw 'Windows PowerShell was not found.'}
$worker=Join-Path $StateRoot ('workers/'+[guid]::NewGuid().ToString('N'))
foreach($value in @($GameRoot,$StateRoot,$worker,$pwsh)){if($value -match '["\r\n]'){throw 'Unsupported quote/newline in task path.'}}
# Freeze the trusted worker. It never checks out branches or executes code from releases/PRs.
foreach($relative in @('scripts/Sync-WorkshopRelease.ps1','scripts/WorkshopRelease.ps1','mods.json','docs/workshop/console.txt','docs/workshop/swap.txt','docs/workshop/cableflow.txt')){
 $target=Join-Path $worker $relative;$null=New-Item -ItemType Directory -Force -Path (Split-Path $target -Parent)
 Copy-Item -LiteralPath (Join-Path $root $relative) -Destination $target
}
$publisher=Join-Path $worker 'scripts/WorkshopPublisher/bin/Release/net8.0'
& dotnet publish (Join-Path $PSScriptRoot 'WorkshopPublisher/WorkshopPublisher.csproj') -c Release --self-contained false --nologo -o $publisher
if($LASTEXITCODE -ne 0){throw 'Trusted Workshop publisher build failed.'}
$argsText='-NoLogo -NoProfile -NonInteractive -ExecutionPolicy RemoteSigned -WindowStyle Hidden -File "'+(Join-Path $worker 'scripts/Sync-WorkshopRelease.ps1')+'" -GameRoot "'+$GameRoot+'" -StateRoot "'+$StateRoot+'"'
$action=New-ScheduledTaskAction -Execute $pwsh -Argument $argsText -WorkingDirectory $worker
$user=[Security.Principal.WindowsIdentity]::GetCurrent().Name
$principal=New-ScheduledTaskPrincipal -UserId $user -LogonType Interactive -RunLevel Limited
$triggers=@((New-ScheduledTaskTrigger -AtLogOn -User $user),(New-ScheduledTaskTrigger -Once -At (Get-Date).AddMinutes(5) -RepetitionInterval (New-TimeSpan -Minutes 5)))
$settings=New-ScheduledTaskSettingsSet -MultipleInstances IgnoreNew -ExecutionTimeLimit (New-TimeSpan -Minutes 30) -StartWhenAvailable -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -Hidden
if($existing){Stop-ScheduledTask -TaskName $taskName}
$null=Register-ScheduledTask -TaskName $taskName -Action $action -Trigger $triggers -Principal $principal -Settings $settings -Description 'Updates the three existing RackTide Workshop items from stable, reviewed GitHub releases. Uses the logged-in Steam client; no password is stored.' -Force
@{task=$taskName;worker=$worker;stateRoot=$StateRoot;gameRoot=$GameRoot;installedAt=[DateTimeOffset]::UtcNow.ToString('o')} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $StateRoot 'installation.json') -Encoding utf8
Start-ScheduledTask -TaskName $taskName
Write-Output "Installed ${taskName}: every five minutes while logged in. Status: $(Join-Path $StateRoot 'status.json')"
