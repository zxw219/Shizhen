[CmdletBinding()]
param([switch]$Video,[switch]$Versioned)
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
Add-Type -AssemblyName System.IO.Compression.FileSystem
$root=(Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
$dist=Join-Path $root 'release'
if ($Versioned) {
    $manifest=[xml](Get-Content -LiteralPath (Join-Path $root 'app.manifest') -Raw)
    $expected=[version]$manifest.assembly.assemblyIdentity.version
    $dist=Join-Path $dist ("Shizhen-" + $expected.ToString(3))
}
$build=(Resolve-Path -LiteralPath (Join-Path $root 'build')).Path
$temp=Join-Path $build ('verify-' + [Guid]::NewGuid().ToString('N'))
$version=(Get-Item -LiteralPath (Join-Path $dist 'Shizhen.exe')).VersionInfo
$number="$($version.FileMajorPart).$($version.FileMinorPart).$($version.FileBuildPart)"
$base="Shizhen-$number"
$names=@('Shizhen.exe',"$base-windows-x64.zip","$base-source.zip")
$lines=@(Get-Content -LiteralPath (Join-Path $dist 'SHA256SUMS.txt'))
if ($lines.Count -ne $names.Count) { throw 'Unexpected release manifest' }
foreach ($name in $names) {
    $actual=(Get-FileHash -LiteralPath (Join-Path $dist $name) -Algorithm SHA256).Hash + '  ' + $name
    if ($actual -notin $lines) { throw "Hash mismatch: $name" }
}
function Assert-ShizhenFile([string]$Expected,[string]$Actual) {
    if (-not (Test-Path -LiteralPath $Actual -PathType Leaf) -or
        (Get-FileHash -LiteralPath $Actual -Algorithm SHA256).Hash -ne (Get-FileHash -LiteralPath $Expected -Algorithm SHA256).Hash) {
        throw "Missing or altered release file: $Actual"
    }
}

function Test-ShizhenGuide([string]$Directory) {
    $html=Get-Content -LiteralPath (Join-Path $Directory 'Guide.html') -Raw -Encoding UTF8
    if (-not $html.Contains($number)) { throw 'Guide version mismatch' }
    foreach ($image in [regex]::Matches($html,'(?:src|poster)="([^"]+)"')) {
        $file=$image.Groups[1].Value
        if ($file -notmatch '^docs/[a-z0-9-]+\.(png|mp4)$') { throw "Unexpected guide resource: $file" }
        Assert-ShizhenFile (Join-Path $root $file) (Join-Path $Directory $file)
    }
    foreach ($link in [regex]::Matches($html,'href="([^"]+)"')) {
        $anchor=$link.Groups[1].Value
        if (-not $anchor.StartsWith('#') -or -not $html.Contains('id="' + $anchor.Substring(1) + '"')) {
            throw "Broken offline guide link: $anchor"
        }
    }
    $script=[regex]::Match($html,'<script>([\s\S]*?)</script>').Groups[1].Value
    $sha=[Security.Cryptography.SHA256]::Create()
    try { $digest=[Convert]::ToBase64String($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($script))) }
    finally { $sha.Dispose() }
    if (-not $script -or -not $html.Contains("script-src 'sha256-$digest'")) { throw 'Guide script hash mismatch' }
}

New-Item -ItemType Directory -Path $temp | Out-Null
try {
    foreach ($name in $names[1..2]) {
        [IO.Compression.ZipFile]::ExtractToDirectory((Join-Path $dist $name),$temp)
    }
    $portable=Join-Path $temp $base
    $code=Join-Path $temp "$base-source"
    foreach ($folder in @($dist,$portable,$code)) {
        foreach ($item in @('LICENSE','Guide.html','docs\recorder-demo.mp4')) {
            Assert-ShizhenFile (Join-Path $root $item) (Join-Path $folder $item)
        }
        Test-ShizhenGuide $folder
    }
    foreach ($file in Get-ChildItem -LiteralPath $portable -Recurse -Force -File) {
        $name=$file.FullName.Substring($portable.Length+1)
        if ($name -notin @('Shizhen.exe','LICENSE','Guide.html') -and $name -notmatch '^docs\\[a-z0-9-]+\.(png|mp4)$') {
            throw "Unexpected portable file: $name"
        }
        Assert-ShizhenFile (Join-Path $dist $name) $file.FullName
    }
    foreach ($file in Get-ChildItem -LiteralPath $code -Recurse -Force -File) {
        $name=$file.FullName.Substring($code.Length+1)
        if ($file.Name -eq 'settings-v1.txt') { throw 'User preferences in source archive.' }
        Assert-ShizhenFile (Join-Path $root $name) $file.FullName
    }
    foreach ($dir in @('src','tests','tools')) {
        foreach ($file in Get-ChildItem -LiteralPath (Join-Path $root $dir) -File) {
            if ($file.Extension -in @('.cs','.xaml','.ps1')) {
                Assert-ShizhenFile $file.FullName (Join-Path $code "$dir\$($file.Name)")
            }
        }
    }
    foreach ($item in @('build.ps1','package.ps1','Shizhen.proj','app.manifest','README.md','DESIGN.md','docs\Testing.md','docs\PixPin.md')) {
        Assert-ShizhenFile (Join-Path $root $item) (Join-Path $code $item)
    }
    $manifest=[xml](Get-Content -LiteralPath (Join-Path $code 'app.manifest') -Raw)
    if ($manifest.assembly.assemblyIdentity.version -ne $version.FileVersion) { throw 'Manifest version mismatch' }
    if ($Video) {
        $clip=Join-Path $portable 'docs\recorder-demo.mp4'
        $json=& ffprobe.exe -v error -show_entries stream=codec_name,width,height,avg_frame_rate,nb_frames,duration,sample_rate,channels -of json $clip
        if ($LASTEXITCODE -ne 0) { throw 'Cannot probe demo clip' }
        $streams=($json | ConvertFrom-Json).streams
        $v=$streams[0]
        $a=$streams[1]
        if ($streams.Count -ne 2 -or $v.codec_name -ne 'h264' -or $v.width -ne 1200 -or $v.height -ne 720 -or
            $v.avg_frame_rate -ne '24/1' -or $v.nb_frames -ne 156 -or $a.codec_name -ne 'aac' -or
            $a.sample_rate -ne 48000 -or $a.channels -ne 2 -or [Math]::Abs([double]$v.duration-6.5) -gt .001 -or
            [Math]::Abs([double]$a.duration-6.5) -gt .001) { throw 'Invalid demo tracks' }
        Write-Output 'Verified demo clip: 1200x720, 156 frames, 24 fps, stereo AAC, 6.5 seconds.'
    }
    if (-not (Test-Path -LiteralPath (Join-Path $portable 'Shizhen.exe') -PathType Leaf)) { throw 'Missing portable executable' }
    if (@(Get-ChildItem -LiteralPath $code -Recurse -File -Filter '*.exe').Count) { throw 'Executable in source archive.' }
    & (Join-Path $code 'build.ps1') -Test -Video:$Video
    Write-Output 'Release hashes, offline guide, source files, archives and independent rebuild passed.'
}
finally {
    $checked=(Resolve-Path -LiteralPath $temp).Path
    if ([IO.Path]::GetDirectoryName($checked) -eq $build -and [IO.Path]::GetFileName($checked) -match '^verify-[a-f0-9]{32}$') {
        Remove-Item -LiteralPath $checked -Recurse -Force
    }
}
