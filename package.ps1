[CmdletBinding()]
param(
    [switch]$Video,
    [switch]$Versioned,
    [switch]$AudioConfig,
    [switch]$WindowsTest
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

function Write-ShizhenArchive([string]$Path,[string]$Folder,[hashtable]$Files) {
    $temporary = Join-Path $PSScriptRoot ('build\' + [Guid]::NewGuid().ToString('N') + '.zip')
    try {
        $zip = [System.IO.Compression.ZipFile]::Open($temporary,[System.IO.Compression.ZipArchiveMode]::Create)
        try {
            foreach ($entry in ($Files.Keys | Sort-Object)) {
                $source = Join-Path $PSScriptRoot $Files[$entry]
                $name = $Folder + '/' + $entry.Replace('\','/')
                [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,$source,$name,
                    [System.IO.Compression.CompressionLevel]::Optimal) | Out-Null
            }
        }
        finally { $zip.Dispose() }
        [System.IO.File]::Copy($temporary,$Path,$true)
    }
    finally { if (Test-Path -LiteralPath $temporary) { Remove-Item -LiteralPath $temporary } }
}

Push-Location -LiteralPath $PSScriptRoot
try {
    & .\build.ps1 -Test -Video:$Video -AudioConfig:$AudioConfig -WindowsTest:$WindowsTest
    $ver = (Get-Item -LiteralPath 'build\Shizhen.exe').VersionInfo
    $base = "Shizhen-$($ver.FileMajorPart).$($ver.FileMinorPart).$($ver.FileBuildPart)"
    $dist = Join-Path $PSScriptRoot 'release'
    if ($Versioned) { $dist=Join-Path $dist $base }
    New-Item -ItemType Directory -Path (Join-Path $dist 'docs') -Force | Out-Null
    $common = @{'LICENSE'='LICENSE';'Guide.html'='Guide.html'}
    foreach ($image in @('home','gallery','gallery-undo','selection','overlay','editor','compare','montage','settings','settings-conflict','record-setup','recording','day','dusk','marked','changes',
        'pin','spotlight','check-ready','check-mosaic','compare-areas','compare-detail','record-mixer','record-text','record-edit','record-protected',
        'record-fast','record-review','record-narrow','record-compact','gallery-select','scroll-example','scroll-preview','scroll-inspect','scroll-right','scroll-bar','order-join')) {
        $name = "docs\$image.png"
        Copy-Item -LiteralPath "build\review\$image.png" -Destination $name -Force
        $common[$name]=$name
    }
    $sample='docs\recorder-demo.mp4'
    if ($Video) { Copy-Item -LiteralPath 'build\review\recorder-demo.mp4' -Destination $sample -Force }
    $common[$sample]=$sample
    $portable=$common.Clone()
    $portable['Shizhen.exe']='build\Shizhen.exe'
    # If a previous version is still in use, leave its manual and assets intact.
    Copy-Item -LiteralPath $portable['Shizhen.exe'] -Destination (Join-Path $dist 'Shizhen.exe') -Force
    foreach ($entry in $common.Keys) {
        Copy-Item -LiteralPath $portable[$entry] -Destination (Join-Path $dist $entry) -Force
    }
    $code=$common.Clone()
    foreach ($name in @('.gitignore','README.md','DESIGN.md','docs\PixPin.md','docs\Testing.md',
        'app.manifest','src\Controls.xaml','Shizhen.proj','build.ps1','package.ps1','tools\Verify.ps1')) { $code[$name]=$name }
    foreach ($dir in @('src','tests','tools')) {
        foreach ($file in Get-ChildItem -LiteralPath $dir -Filter '*.cs' -File) {
            $name=$dir + '\' + $file.Name
            $code[$name]=$name
        }
    }
    $win=Join-Path $dist "$base-windows-x64.zip"
    $source=Join-Path $dist "$base-source.zip"
    Write-ShizhenArchive $win $base $portable
    Write-ShizhenArchive $source "$base-source" $code
    $digest = foreach ($file in @((Join-Path $dist 'Shizhen.exe'),$win,$source)) {
        $result=Get-FileHash -LiteralPath $file -Algorithm SHA256
        $result.Hash.ToLowerInvariant() + '  ' + [IO.Path]::GetFileName($result.Path)
    }
    Set-Content -LiteralPath (Join-Path $dist 'SHA256SUMS.txt') -Value $digest -Encoding ascii
    $digest
}
finally { Pop-Location }
