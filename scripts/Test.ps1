param([switch]$PortableOnly,[string]$GameRoot=$env:DATACENTER_GAME_ROOT)
$ErrorActionPreference='Stop'
$rackTideRoot=Split-Path $PSScriptRoot -Parent
function Invoke-Checked([string]$Command,[string[]]$Arguments){ & $Command @Arguments; if($LASTEXITCODE -ne 0){throw "$Command failed with exit code $LASTEXITCODE"} }
Push-Location $rackTideRoot
try {
 & (Join-Path $PSScriptRoot 'tests/WorkshopRelease.Tests.ps1')
 & (Join-Path $PSScriptRoot 'tests/ReleaseGallery.Tests.ps1')
 Invoke-Checked node @('--test','scripts/tests/issue-forms.test.js')
 Invoke-Checked node @('--check','scripts/gallery/capture.mjs')
 Invoke-Checked node @('--check','scripts/gallery/views.mjs')
 Invoke-Checked dotnet @('run','--project','scripts/tests/WorkshopPublisher/Checks.csproj','-c','Release')
 Invoke-Checked dotnet @('run','--project','src/Console/tests/GuardTests.csproj','-c','Release')
 Invoke-Checked dotnet @('run','--project','compat/loader/tests/Checks.csproj','-c','Release')
 Invoke-Checked node @('--test','src/Console/tests/ui.test.js','src/Console/tests/columns.test.js','src/Console/tests/preview.test.js','src/Console/tests/theme.test.js')
 Invoke-Checked node @('--test','src/CableFlow/tests/overhead-map.test.cjs','src/CableFlow/tests/port-panel.test.cjs','src/CableFlow/tests/review.test.cjs','src/CableFlow/tests/route-preview.test.cjs')
 Invoke-Checked dotnet @('run','--project','src/Swap/tests/Checks.csproj','-c','Release')
 Invoke-Checked node @('--check','src/CableFlow/Planner/Web/app.js')
 Invoke-Checked node @('--check','src/CableFlow/Planner/Web/review.js')
 Invoke-Checked node @('--check','src/CableFlow/Planner/Web/route-editor.js')
 Invoke-Checked node @('--check','docs/site/gallery.js')
 Invoke-Checked node @('--check','src/CableFlow/Planner/Web/map-view.js')
 Invoke-Checked node @('--check','src/CableFlow/Planner/Web/workspace.js')
 Invoke-Checked node @('--check','src/CableFlow/Planner/Web/overhead-map.js')
 if($PortableOnly){Invoke-Checked dotnet @('run','--project','src/CableFlow/tests/Checks.csproj','-c','Release')}
 else {
  if(!$GameRoot){throw 'Supply -GameRoot or DATACENTER_GAME_ROOT for native checks.'}
  $rackTideOriginal=Join-Path $GameRoot 'Mods/RackAutoCable.dll'
  if(Test-Path -LiteralPath $rackTideOriginal){Invoke-Checked dotnet @('run','--project','src/CableFlow/tests/Checks.csproj','-c','Release','--',$rackTideOriginal)}
  else{Invoke-Checked dotnet @('run','--project','src/CableFlow/tests/Checks.csproj','-c','Release')}
  foreach($rackTideMod in (Get-Content mods.json -Raw|ConvertFrom-Json).mods){Invoke-Checked dotnet @('build',$rackTideMod.project,'-c','Release',('-p:GameRoot='+$GameRoot),'--nologo')}
  Invoke-Checked dotnet @('run','--project','src/Swap/tests/Checks.csproj','-c','Release','--no-build','--','src/Swap/bin/Release/net6.0/QuickSwap.dll',(Join-Path $GameRoot 'MelonLoader/Il2CppAssemblies/UnityEngine.IMGUIModule.dll'))
 }
 if($IsWindows){Invoke-Checked dotnet @('build','src/Console/Window/RackPilot.Window.csproj','-c','Release','--nologo')}
 Invoke-Checked dotnet @('build','scripts/WorkshopPublisher/WorkshopPublisher.csproj','-c','Release','--nologo')
 New-Item -ItemType Directory -Force artifacts | Out-Null
 @{passed=$true;scope=$(if($PortableOnly){'portable'}else{'portable-and-native-build'});checkedAt=(Get-Date -Format o);nativeGameBehavior='Requires separate live verification'} | ConvertTo-Json | Set-Content artifacts/test-report.json -Encoding utf8
}finally{Pop-Location}
