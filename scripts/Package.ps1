param(
    [Parameter(Mandatory=$true)][string]$PublishDir,
    [switch]$Replace,
    [switch]$MusicOnly,
    [ValidateSet('1','1.1','1.2')][string]$MusicVersion='1'
)
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
$Root = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
$ReleaseDir = if($MusicOnly){Join-Path $Root ('release\music-v'+$MusicVersion)}else{Join-Path $Root 'release'}
$Publish = (Resolve-Path -LiteralPath $PublishDir).Path
if (!$Publish.StartsWith($Root.TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase)) { throw 'PublishDir must be inside project.' }
if (!(Test-Path -LiteralPath (Join-Path $Publish 'WECH.Island.exe') -PathType Leaf)) { throw 'Published WECH.Island.exe not found.' }
if (!(Test-Path -LiteralPath (Join-Path $Publish 'hostfxr.dll') -PathType Leaf)) { throw 'Self-contained multi-file publish required (hostfxr.dll missing).' }
$csc = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $csc)) { throw 'Windows .NET Framework C# compiler not found.' }
$framework = Split-Path -Parent $csc
$icon = Join-Path $PSScriptRoot 'wech-island.ico'
$setupSource = Join-Path $PSScriptRoot 'Setup.cs'
$guide = if($MusicOnly -and $MusicVersion -eq '1.2'){Join-Path $PSScriptRoot 'README.music-v1.2.ru.md'}elseif($MusicOnly -and $MusicVersion -eq '1.1'){Join-Path $PSScriptRoot 'README.music-v1.1.ru.md'}elseif($MusicOnly){Join-Path $PSScriptRoot 'README.music.ru.md'}else{Join-Path $PSScriptRoot 'README.ru.md'}
foreach($p in @($icon,$setupSource,$guide)){if(!(Test-Path -LiteralPath $p -PathType Leaf)){throw "Required file missing: $p"}}
[void](New-Item -ItemType Directory -Path $ReleaseDir -Force)
$names=@('WECH-Island-Setup.exe','WECH-Island-Portable.zip','WECH-Island-Source.zip','SHA256SUMS.txt')
foreach($n in $names){ if((Test-Path -LiteralPath (Join-Path $ReleaseDir $n)) -and !$Replace){throw "Already exists: $n (use -Replace explicitly to update artifacts)."} }
$work=Join-Path $PSScriptRoot ('.pack-'+[Guid]::NewGuid().ToString('N'))
[void](New-Item -ItemType Directory -Path $work)
$resolvedWork=(Resolve-Path -LiteralPath $work).Path
if(!$resolvedWork.StartsWith((Resolve-Path -LiteralPath $PSScriptRoot).Path.TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase)){ throw 'Unsafe packaging work directory.' }
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
function Invoke-Csc([string]$output,[string[]]$extras) {
  $args = @('/nologo','/target:winexe','/optimize+','/codepage:65001',"/out:$output","/win32icon:$icon",
    "/reference:$(Join-Path $framework 'System.Windows.Forms.dll')",
    "/reference:$(Join-Path $framework 'System.Drawing.dll')",
    "/reference:$(Join-Path $framework 'System.IO.Compression.dll')",
    "/reference:$(Join-Path $framework 'System.IO.Compression.FileSystem.dll')")+$extras+@($setupSource)
  & $csc @args
  if($LASTEXITCODE -ne 0){throw "Installer compiler returned $LASTEXITCODE"}
}
function Add-SourceTree([System.IO.Compression.ZipArchive]$zip,[string]$tree) {
  if(!(Test-Path -LiteralPath $tree -PathType Container)){return}
  foreach($entry in Get-ChildItem -LiteralPath $tree -Force) {
    if(($entry.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0){continue}
    if($MusicOnly){
      $relative=$entry.FullName.Substring($Root.Length+1).Replace('\','/')
      if($relative -in @('src/WECH.Island/Design','src/WECH.Island/Extras','tests/UI-Smoke','tests/Demo-Smoke','tests/QA-CHECKLIST.md','tests/idle-perf.json','scripts/README.ru.md','src/WECH.Island/Licenses/QRCoder-LICENSE.txt')){continue}
      if($MusicVersion -in @('1.1','1.2') -and $relative -in @('tests/Music-QA.md','tests/music-perf.json')){continue}
      if($MusicVersion -eq '1.2' -and $relative -in @('tests/Music-QA-v1.1.md','tests/music-v1.1-perf.json')){continue}
      if($relative -like 'src/WECH.Island/Core/*' -and $relative -ne 'src/WECH.Island/Core/AudioNative.cs'){continue}
    }
    if($entry.PSIsContainer){
      if($entry.Name -in @('bin','obj','node_modules','.git','.tools','.vs','demo-frames','screens','__pycache__') -or $entry.Name.StartsWith('.pack-')){continue}
      Add-SourceTree $zip $entry.FullName
    } else {
      if($entry.Name -like '*.user' -or $entry.Name -like '*.pfx' -or $entry.Name -like '*.key' -or $entry.Name -like '*.coverage' -or $entry.Name -like '*.log'){continue}
      $rel=$entry.FullName.Substring($Root.Length+1).Replace('\','/')
      [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,$entry.FullName,$rel,[IO.Compression.CompressionLevel]::Optimal)
    }
  }
}
try {
  $stage=Join-Path $work 'app'
  [void](New-Item -ItemType Directory -Path $stage)
  foreach($entry in Get-ChildItem -LiteralPath $Publish -Force){
    if(($entry.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0){throw "Publish contains a reparse point: $($entry.FullName)"}
    Copy-Item -LiteralPath $entry.FullName -Destination $stage -Recurse
  }
  if($MusicOnly){$unused=Join-Path $stage 'Licenses\QRCoder-LICENSE.txt';if(Test-Path -LiteralPath $unused -PathType Leaf){Remove-Item -LiteralPath $unused}}
  Copy-Item -LiteralPath $guide -Destination (Join-Path $stage 'README.ru.md') -Force
  $portable=Join-Path $work 'WECH-Island-Portable.zip'
  [IO.Compression.ZipFile]::CreateFromDirectory($stage,$portable,[IO.Compression.CompressionLevel]::Optimal,$false)
  $maintenance=Join-Path $work 'WECH-Island-Uninstall.exe'
  $setup=Join-Path $work 'WECH-Island-Setup.exe'
  if($MusicOnly){Invoke-Csc $maintenance @('/define:MAINTENANCE,MUSIC_EDITION')}else{Invoke-Csc $maintenance @('/define:MAINTENANCE')}
  if($MusicOnly){Invoke-Csc $setup @('/define:MUSIC_EDITION',"/resource:$portable,App.zip","/resource:$maintenance,Maintenance.exe")}else{Invoke-Csc $setup @("/resource:$portable,App.zip","/resource:$maintenance,Maintenance.exe")}
  $check=Start-Process -FilePath $setup -ArgumentList '--verify-payload' -PassThru -Wait -WindowStyle Hidden
  if($check.ExitCode -ne 0){throw "Embedded setup archive failed verification: $($check.ExitCode)"}
  $source=Join-Path $work 'WECH-Island-Source.zip'
  $z=[IO.Compression.ZipFile]::Open($source,[IO.Compression.ZipArchiveMode]::Create)
  try {
    foreach($name in @('src','scripts','tests')) { Add-SourceTree $z (Join-Path $Root $name) }
    foreach($f in Get-ChildItem -LiteralPath $Root -File -Force){
      if($f.Name -match '\.(md|txt|slnx?|json|gitignore)$'){[void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($z,$f.FullName,$f.Name,[IO.Compression.CompressionLevel]::Optimal)}
    }
  } finally {$z.Dispose()}
  $hashLines = foreach($file in @($setup,$portable,$source)){
    $h=Get-FileHash -LiteralPath $file -Algorithm SHA256
    $h.Hash.ToLowerInvariant()+'  '+(Split-Path -Leaf $file)
  }
  $hashLines | Set-Content -LiteralPath (Join-Path $work 'SHA256SUMS.txt') -Encoding ascii
  foreach($n in $names) {Copy-Item -LiteralPath (Join-Path $work $n) -Destination (Join-Path $ReleaseDir $n) -Force}
  Get-ChildItem -LiteralPath $ReleaseDir -File | Where-Object {$_.Name -in $names} | Select-Object Name,Length
  'Packaged and validated embedded installer payload; installer not installed.'
} finally {
  # Never recursively remove an unverified path.
  if(Test-Path -LiteralPath $work){
    $live=(Resolve-Path -LiteralPath $work).Path
    $expectedParent=(Resolve-Path -LiteralPath $PSScriptRoot).Path.TrimEnd('\')+'\'
    if(($live -eq $resolvedWork) -and $live.StartsWith($expectedParent,[StringComparison]::OrdinalIgnoreCase) -and ((Split-Path -Leaf $live) -match '^\.pack-[0-9a-f]{32}$')){
      Remove-Item -LiteralPath $live -Recurse -Force
    }
  }
}
