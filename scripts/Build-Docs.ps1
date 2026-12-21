param([string]$OutputRoot,[string]$GalleryRoot)
$ErrorActionPreference='Stop'
$repoRoot=Split-Path $PSScriptRoot -Parent
if(!$OutputRoot){$OutputRoot=Join-Path $repoRoot 'artifacts/docs'}
$OutputRoot=[IO.Path]::GetFullPath($OutputRoot)
if(Test-Path -LiteralPath $OutputRoot){throw 'Use a new documentation output directory.'}
$pages=[ordered]@{
 Home='docs/wiki/Home.md';Installation='docs/INSTALLATION.md';Console='docs/wiki/Console.md'
 Swap='docs/wiki/Swap.md';CableFlow='docs/wiki/CableFlow.md';Troubleshooting='docs/wiki/Troubleshooting.md'
 Development='CONTRIBUTING.md';Releasing='docs/RELEASING.md'
}
$site=Join-Path $OutputRoot 'site';$wiki=Join-Path $OutputRoot 'wiki'
New-Item -ItemType Directory -Force $site,$wiki | Out-Null
$catalog=Get-Content (Join-Path $repoRoot 'mods.json') -Raw | ConvertFrom-Json
foreach($name in $pages.Keys){
 $source=Join-Path $repoRoot $pages[$name];$text=Get-Content -LiteralPath $source -Raw
 # Resolve repository-relative references before projecting into either destination.
 $text=[regex]::Replace($text,'(?<!!)\[([^\]]+)\]\(([^\s)]+)\)',{
  param($match)
  $label=$match.Groups[1].Value;$href=$match.Groups[2].Value
  if($href -match '^(https?://|mailto:|#)'){return $match.Value}
  $parts=$href.Split('#',2);$fragment=if($parts.Length -eq 2){'#'+$parts[1]}else{''}
  if($pages.Keys -contains [IO.Path]::GetFileNameWithoutExtension($parts[0])){$target=[IO.Path]::GetFileNameWithoutExtension($parts[0])}
  else{
   $resolved=[IO.Path]::GetFullPath((Join-Path (Split-Path $source -Parent) $parts[0]))
   $relative=[IO.Path]::GetRelativePath($repoRoot,$resolved).Replace('\','/')
   $target=@($pages.Keys | Where-Object {$pages[$_] -ceq $relative}) | Select-Object -First 1
   if(!$target){return "[$label](https://github.com/tokrist/racktide/blob/main/$relative$fragment)"}
  }
  return "[$label]($target.md$fragment)"
 })
 $wikiText=[regex]::Replace($text,'\]\(([A-Za-z]+)\.md([#][^)]*)?\)',{param($m) ']('+$m.Groups[1].Value+$m.Groups[2].Value+')'})
 Set-Content -LiteralPath (Join-Path $wiki ($name+'.md')) -Value $wikiText -Encoding utf8
 $siteText=[regex]::Replace($text,'\]\(([A-Za-z]+)\.md([#][^)]*)?\)',{param($m) $slug=if($m.Groups[1].Value -eq 'Home'){''}else{$m.Groups[1].Value+'/'}; '](/racktide/'+$slug+$m.Groups[2].Value+')'})
 $siteText=$siteText.Replace('https://raw.githubusercontent.com/tokrist/racktide/main/assets/screenshots/','/racktide/assets/screenshots/')
 $permalink=if($name -eq 'Home'){'/'}else{'/'+$name+'/'}
 $front="---`nlayout: default`ntitle: $name`npermalink: $permalink`n---`n"
 Set-Content -LiteralPath (Join-Path $site ($name+'.md')) -Value ($front+$siteText) -Encoding utf8
}
$nav=($pages.Keys | ForEach-Object {"- [$_]($_)"}) -join "`n"
Set-Content -LiteralPath (Join-Path $wiki '_Sidebar.md') -Value ("## RackTide`n`n"+$nav) -Encoding utf8
Set-Content -LiteralPath (Join-Path $wiki '_Footer.md') -Value 'Maintained in [the main repository](https://github.com/tokrist/racktide). [Website](https://tokrist.github.io/racktide/) · [Issues](https://github.com/tokrist/racktide/issues/new/choose)' -Encoding utf8
Copy-Item -LiteralPath (Join-Path $repoRoot 'docs/site/_config.yml') -Destination $site
Copy-Item -LiteralPath (Join-Path $repoRoot 'docs/site/_layouts') -Destination $site -Recurse
$assets=Join-Path $site 'assets';New-Item -ItemType Directory $assets | Out-Null
Copy-Item -LiteralPath (Join-Path $repoRoot 'docs/site/style.css') -Destination $assets
Copy-Item -LiteralPath (Join-Path $repoRoot 'docs/site/gallery.js') -Destination $assets
Copy-Item -LiteralPath (Join-Path $repoRoot 'assets/brand/racktide.png') -Destination $assets
Copy-Item -LiteralPath (Join-Path $repoRoot 'assets/brand/racktide.ico') -Destination $assets
Copy-Item -LiteralPath (Join-Path $repoRoot 'assets/screenshots/console/02-console-topology.jpg') -Destination $assets
$shots=Join-Path $assets 'screenshots';New-Item -ItemType Directory $shots | Out-Null
foreach($mod in @('console','swap','cableflow')){
 $target=Join-Path $shots $mod;New-Item -ItemType Directory $target | Out-Null
 Get-ChildItem -LiteralPath (Join-Path $repoRoot ('assets/screenshots/'+$mod)) -File -Filter '*.jpg' | ForEach-Object {Copy-Item -LiteralPath $_.FullName -Destination $target}
}
if($GalleryRoot){
 . (Join-Path $PSScriptRoot 'ReleaseGallery.ps1')
 $manifest=Get-Content -LiteralPath (Join-Path $GalleryRoot 'demo-gallery.json') -Raw | ConvertFrom-Json
 $commit=git -C $repoRoot rev-parse HEAD
 $files=Get-DemoGalleryFiles $manifest $commit
 foreach($file in $files){
  $source=Join-Path $GalleryRoot $file.path
  Assert-DemoGalleryImage $file $source
  Copy-Item -LiteralPath $source -Destination (Join-Path $shots $file.path)
 }
 Copy-Item -LiteralPath (Join-Path $shots 'console/02-console-topology.jpg') -Destination $assets
 Copy-Item -LiteralPath (Join-Path $GalleryRoot 'demo-gallery.json') -Destination $shots
 Write-Output "Validated $($files.Count) demo images for $commit."
}
New-Item -ItemType Directory (Join-Path $site '_data') | Out-Null
$catalog | ConvertTo-Json -Depth 6 | Set-Content (Join-Path $site '_data/mods.json') -Encoding utf8
Write-Output "Built $($pages.Count) Pages articles and Wiki pages in $OutputRoot"
