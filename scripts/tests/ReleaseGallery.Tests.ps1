$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
. (Join-Path $PSScriptRoot '../ReleaseGallery.ps1')
$count=0
function Check([bool]$Value,[string]$Name){if(!$Value){throw "FAIL: $Name"};$script:count++}
function Reject([scriptblock]$Action,[string]$Name){$rejected=$false;try{$null=& $Action}catch{$rejected=$true};Check $rejected $Name}
$commit='a'*40
$mods=(Get-Content (Join-Path $PSScriptRoot '../../mods.json') -Raw | ConvertFrom-Json).mods
$catalog=Get-Content (Join-Path $PSScriptRoot '../../assets/screenshots/gallery.json') -Raw | ConvertFrom-Json
$versions=@{}
foreach($mod in $mods){$versions[$mod.id]=$mod.version}
$i=0
$entries=@(foreach($mod in $catalog.mods){
 $names=if($mod.PSObject.Properties['galleryFiles']){$mod.galleryFiles}else{$mod.files}
 foreach($name in $names){
  $i++
  @{id=$mod.id;name=$name;size=20000;sha256=$i.ToString('x64')}
 }
})
$json=@{schema=1;commit=$commit;versions=$versions;files=$entries} | ConvertTo-Json -Depth 6
$manifest=ConvertFrom-Json $json
$files=@(Get-DemoGalleryFiles $manifest $commit)
Check ($files.Count -eq $entries.Count -and $files.Count -ge 22) 'all active images'
Reject {Get-DemoGalleryFiles $manifest ('b'*40)} 'other commit'
Reject {$m=ConvertFrom-Json $json;$m.versions.console='0.0.0';Get-DemoGalleryFiles $m $commit} 'wrong version'
Reject {$m=ConvertFrom-Json $json;$m.files=$m.files[1..($m.files.Count-1)];Get-DemoGalleryFiles $m $commit} 'incomplete'
Reject {$m=ConvertFrom-Json $json;$m.files+=$m.files[0];Get-DemoGalleryFiles $m $commit} 'duplicate'
Reject {$m=ConvertFrom-Json $json;$m.files[0].name='../bad.jpg';Get-DemoGalleryFiles $m $commit} 'path escape'
Reject {$m=ConvertFrom-Json $json;$m.files[-1].name='18-cableflow-before.jpg';Get-DemoGalleryFiles $m $commit} 'retired image'
Reject {$m=ConvertFrom-Json $json;$m.files[0].size=1MB;Get-DemoGalleryFiles $m $commit} 'too large'
Reject {$m=ConvertFrom-Json $json;$m.files[0].sha256='invalid';Get-DemoGalleryFiles $m $commit} 'bad digest'
Reject {$m=ConvertFrom-Json $json;$m.files[0].sha256=$m.files[1].sha256;Get-DemoGalleryFiles $m $commit} 'same bytes in two views'

$path=[IO.Path]::GetTempFileName()
try {
 $bytes=[byte[]]::new(20000)
 $bytes[0]=255;$bytes[1]=216;$bytes[2]=255;$bytes[-2]=255;$bytes[-1]=217
 [IO.File]::WriteAllBytes($path,$bytes)
 $file=$files[0]
 $file.sha256=(Get-FileHash $path).Hash.ToLowerInvariant()
 Assert-DemoGalleryImage $file $path
 $bytes[1]=0
 [IO.File]::WriteAllBytes($path,$bytes)
 Reject {Assert-DemoGalleryImage $file $path} 'changed bytes'
 $file.sha256=(Get-FileHash $path).Hash
 Reject {Assert-DemoGalleryImage $file $path} 'not JPEG'
}finally{Remove-Item -LiteralPath $path}

$tag='console-v1.2.4'
$release=@{tag_name=$tag;draft=$false;prerelease=$false}
Assert-GalleryRelease $release $tag $commit $commit $commit
Reject {Assert-GalleryRelease $release 'another' $commit $commit $commit} 'superseded release'
Reject {Assert-GalleryRelease $release $tag $commit ('c'*40) $commit} 'newer main'
Reject {Assert-GalleryRelease $release $tag $commit $commit ('c'*40)} 'wrong tag SHA'
$release.prerelease=$true
Reject {Assert-GalleryRelease $release $tag $commit $commit $commit} 'prerelease'
$release.draft=$true;$release.prerelease=$false
Reject {Assert-GalleryRelease $release $tag $commit $commit $commit} 'draft'
$published=[datetimeoffset]::UtcNow
$run=@{event='workflow_dispatch';head_branch='main';head_sha=$commit;display_title="Upload Workshop packages for $tag";created_at=$published;status='completed';conclusion='success';id=1}
Check (Test-GalleryUploadReady @($run) $tag $commit $published) 'matching successful upload'
Check (!(Test-GalleryUploadReady @($run) 'other-tag' $commit $published)) 'wrong run'
Check (!(Test-GalleryUploadReady @($run) $tag $commit $published.AddSeconds(1))) 'old run'
Check (!(Test-GalleryUploadReady @($run) $tag ('d'*40) $published)) 'different SHA'
$next=$run.Clone();$next.id=2;$next.status='queued'
Check (!(Test-GalleryUploadReady @($run,$next) $tag $commit $published)) 'newest pending upload'
$next.status='completed';$next.conclusion='failure'
Reject {Test-GalleryUploadReady @($run,$next) $tag $commit $published} 'failed upload'
$run.display_title='Steam Workshop workflow_dispatch'
Check (!(Test-GalleryUploadReady @($run) $tag $commit $published)) 'dry run or login probe'

$preview=[pscustomobject]@{item=$file.item;file=$file.name;url=('https://images.steamusercontent.com/ugc/111/'+('A'*40)+'/')}
$read={param($url) $files[0].sha256}
Check (@(Get-ChangedGalleryImages $files @($preview) $read).Count -eq $files.Count-1) 'unchanged preview is skipped'
Check (@(Get-ChangedGalleryImages $files @($preview) {'other'}).Count -eq $files.Count) 'changed preview'
Reject {Get-ChangedGalleryImages $files @($preview,$preview) $read} 'duplicate gallery slots'
$preview.url=''
Check (@(Get-ChangedGalleryImages $files @($preview) $read).Count -eq $files.Count) 'empty preview URL needs replacement'
$preview.url='https://invalid.example/ugc/123/'
Reject {Get-ChangedGalleryImages $files @($preview) $read} 'unexpected download host'
$selected=New-GallerySelection $catalog @($file)
Check ($selected.mods.Count -eq 1 -and $selected.mods[0].galleryFiles.Count -eq 1 -and $selected.mods[0].galleryFiles[0] -ceq $file.name) 'only changed preview staged'
Check (!$selected.mods[0].Contains('retiredGalleryFiles')) 'no preview cleanup in automatic sync'
Check ((New-GallerySelection $catalog @()).mods.Count -eq 0) 'idempotent staging'
Write-Output "$count release gallery checks passed."
