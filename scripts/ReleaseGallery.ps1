# Both Pages and the desktop publisher use filenames from the checked-out catalog.
function Get-DemoGalleryFiles($Manifest,[string]$Commit) {
 if($Commit -cnotmatch '^[a-f0-9]{40}$' -or $Manifest.schema -ne 1 -or $Manifest.commit -cne $Commit){
  throw 'The demo gallery is not from this commit.'
 }
 $mods=(Get-Content -LiteralPath (Join-Path $PSScriptRoot '../mods.json') -Raw | ConvertFrom-Json).mods
 $galleries=(Get-Content -LiteralPath (Join-Path $PSScriptRoot '../assets/screenshots/gallery.json') -Raw | ConvertFrom-Json).mods
 $expected=@{}
 foreach($mod in $mods){
  $id=$mod.id
  if($id -cnotin @('console','swap','cableflow') -or $Manifest.versions.$id -cne $mod.version){throw "Unexpected demo version for $id."}
  $gallery=@($galleries | Where-Object id -CEQ $id)
  if($gallery.Count -ne 1){throw "Missing or duplicate gallery for $id."}
  $gallery=$gallery[0]
  $names=if($gallery.PSObject.Properties['galleryFiles']){$gallery.galleryFiles}else{$gallery.files}
  if(!$names){throw "Empty gallery for $id."}
  foreach($name in $names){
   if($name -cnotmatch '^[0-9]{2}-[a-z0-9-]+\.jpg$' -or $name -cnotin $gallery.files -or
      ($gallery.PSObject.Properties['retiredGalleryFiles'] -and $name -in $gallery.retiredGalleryFiles)){throw 'Invalid gallery catalog.'}
   $expected.Add("$id/$name",@{id=$id;name=$name;item=$mod.workshopId})
  }
 }
 $seen=@{}
 $files=@(foreach($entry in $Manifest.files){
  $path="$($entry.id)/$($entry.name)"
  $trusted=$expected[$path]
  if(!$trusted -or $entry.id -cne $trusted.id -or $entry.name -cne $trusted.name -or
     $entry.sha256 -cnotmatch '^[0-9a-f]{64}$' -or $entry.size -isnot [long] -or
     $entry.size -le 10000 -or $entry.size -ge 1MB){throw 'Unexpected file or invalid image metadata.'}
  $expected.Remove($path)
  $seen.Add($entry.sha256,$true)
  [pscustomobject]@{path=$path;id=$trusted.id;item=$trusted.item;name=$trusted.name;size=$entry.size;sha256=$entry.sha256}
 })
 if($expected.Count -or !$files.Count){throw 'Incomplete demo gallery.'}
 return $files
}

function Assert-DemoGalleryImage($File,[string]$Path) {
 if((Get-Item -LiteralPath $Path).Length -ne $File.size -or (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash -ne $File.sha256){
  throw "Image size or checksum mismatch for $($File.path)."
 }
 $bytes=[IO.File]::ReadAllBytes((Resolve-Path -LiteralPath $Path).Path)
 if($bytes[0] -ne 255 -or $bytes[1] -ne 216 -or $bytes[2] -ne 255 -or $bytes[-2] -ne 255 -or $bytes[-1] -ne 217){
  throw "Invalid JPEG for $($File.path)."
 }
}

function Assert-GalleryRelease($Release,[string]$Tag,[string]$Commit,[string]$Main,[string]$TagCommit) {
 if(!$Tag -or $Release.draft -or $Release.prerelease -or $Release.tag_name -cne $Tag -or
    $Commit -cnotmatch '^[a-f0-9]{40}$' -or $Commit -cne $Main -or $Commit -cne $TagCommit){
  throw 'The gallery requires the latest stable release, its tag and a matching main checkout.'
 }
}

function Test-GalleryUploadReady($Runs,[string]$Tag,[string]$Commit,[datetimeoffset]$Published) {
 $run=$Runs | Where-Object {
  $_.event -ceq 'workflow_dispatch' -and $_.head_branch -ceq 'main' -and $_.head_sha -ceq $Commit -and
  $_.display_title -ceq "Upload Workshop packages for $Tag" -and [datetimeoffset]$_.created_at -ge $Published
 } | Sort-Object id -Descending | Select-Object -First 1
 if(!$run -or $run.status -ne 'completed'){return $false}
 if($run.conclusion -ne 'success'){throw 'The Workshop package upload failed. Retry that upload before syncing screenshots.'}
 return $true
}

function Get-ChangedGalleryImages($Files,$Previews,[scriptblock]$ReadHash) {
 foreach($file in $Files){
  $matchesForFile=@($Previews | Where-Object { $_.item -eq $file.item -and $_.file -eq $file.name })
  if($matchesForFile.Count -gt 1){throw "Duplicate preview for $($file.path)."}
  if(!$matchesForFile.Count -or !$matchesForFile[0].url){$file;continue}
  $url=$matchesForFile[0].url
  if($url -cnotmatch '^https://images\.steamusercontent\.com/ugc/[0-9]+/[a-fA-F0-9]{40}/$'){throw "Unexpected preview URL for $($file.path)."}
  if((& $ReadHash $url) -ne $file.sha256){$file}
 }
}

function New-GallerySelection($Catalog,$Changed) {
 # The automatic job never retires a preview or replays a previous successful upload.
 $selection=@(foreach($mod in $Catalog.mods){
  $names=@($Changed | Where-Object id -CEQ $mod.id | ForEach-Object name)
  if($names.Count){[ordered]@{id=$mod.id;files=$mod.files;galleryFiles=$names}}
 })
 return [ordered]@{schema=1;mods=$selection}
}
