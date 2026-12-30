param(
    [string]$OutDir = "",
    [ValidateSet("x64", "arm64")][string]$Arch = "x64",
    [string]$RustToolchain = "",
    [string]$RustTarget = "",
    [switch]$SkipExtractorBuild
)

$ErrorActionPreference = "Stop"
$ModRoot = $PSScriptRoot
$RepoRoot = (Resolve-Path -LiteralPath (Join-Path $ModRoot "..\..")).Path
if ([string]::IsNullOrWhiteSpace($OutDir)) {
    $OutDir = Join-Path $RepoRoot "dist\modules-mi-mirror"
}

function Get-PeMachine([string]$Path) {
    $fs = [System.IO.File]::OpenRead($Path)
    try {
        $br = New-Object System.IO.BinaryReader($fs)
        if ($br.ReadUInt16() -ne 0x5A4D) { throw "Invalid PE (missing MZ): $Path" }
        $fs.Position = 0x3C
        $peOff = $br.ReadInt32()
        $fs.Position = $peOff
        if ($br.ReadUInt32() -ne 0x00004550) { throw "Invalid PE signature: $Path" }
        return [int]$br.ReadUInt16()
    } finally {
        $fs.Dispose()
    }
}

# Prepend WinGet MinGW if available for GNU Rust targets (x64 default)
if ($Arch -eq "x64" -and [string]::IsNullOrWhiteSpace($RustToolchain)) {
    $mingw = Get-ChildItem "$env:LOCALAPPDATA\Microsoft\WinGet\Packages" -Filter "BrechtSanders.WinLibs.POSIX.UCRT*" -Directory -ErrorAction SilentlyContinue |
        Select-Object -First 1
    if ($mingw) {
        $bin = Join-Path $mingw.FullName "mingw64\bin"
        if (Test-Path $bin) { $env:PATH = "$bin;$env:PATH" }
    }
}

$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path -LiteralPath $csc)) {
    throw "Missing Windows built-in .NET Framework csc.exe at $csc"
}

$suffix = if ($Arch -eq "x64") { "win64" } else { "win-arm64" }
$manifestPlatform = if ($Arch -eq "x64") { "windows-x86_64" } else { "windows-aarch64" }
$cscPlatform = if ($Arch -eq "x64") { "/platform:x64" } else { "/platform:anycpu" }
$rustTarget = if (-not [string]::IsNullOrWhiteSpace($RustTarget)) { $RustTarget } elseif ($Arch -eq "arm64") { "aarch64-pc-windows-msvc" } else { "" }
$expectedMachine = if ($Arch -eq "arm64") { 0xAA64 } else { 0x8664 }
$sumsName = if ($Arch -eq "x64") { "mi-mirror-SHA256SUMS.txt" } else { "mi-mirror-arm64-SHA256SUMS.txt" }

New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
$stageMod = Join-Path $OutDir "mi-mirror-$suffix"
$stageExt = Join-Path $OutDir "mi-mirror-extract-$suffix"
if (Test-Path $stageMod) { Remove-Item -LiteralPath $stageMod -Recurse -Force }
if (Test-Path $stageExt) { Remove-Item -LiteralPath $stageExt -Recurse -Force }
New-Item -ItemType Directory -Force -Path $stageMod | Out-Null
New-Item -ItemType Directory -Force -Path $stageExt | Out-Null

# 1. Compile mi-mirror.exe bridge + navbar plugin
$mirrorExe = Join-Path $stageMod "mi-mirror.exe"
Write-Host "=== Compiling mi-mirror.exe ($Arch -> $cscPlatform) ==="
& $csc /nologo /codepage:65001 /optimize+ $cscPlatform /target:winexe `
    /r:System.Web.Extensions.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll `
    /out:$mirrorExe `
    (Join-Path $ModRoot "src\Bridge.cs") `
    (Join-Path $ModRoot "src\Nav.cs")
if ($LASTEXITCODE -ne 0) { throw "csc compilation failed with exit code $LASTEXITCODE" }

# 2. Compile mi-mirror-extract.exe
$extractorDir = Join-Path $ModRoot "extractor"
if (-not $SkipExtractorBuild) {
    Write-Host "=== Building mi-mirror-extract.exe ($Arch) ==="
    Push-Location -LiteralPath $extractorDir
    try {
        $cargoArgs = @()
        if (-not [string]::IsNullOrWhiteSpace($RustToolchain)) {
            $cargoArgs += "+$RustToolchain"
        }
        $cargoArgs += @("build", "--release", "--locked")
        if (-not [string]::IsNullOrWhiteSpace($rustTarget)) {
            $cargoArgs += @("--target", $rustTarget)
        }
        & cargo @cargoArgs
        if ($LASTEXITCODE -ne 0) { throw "cargo build --release failed for extractor" }
    } finally {
        Pop-Location
    }
}
$extExeSrc = if (-not [string]::IsNullOrWhiteSpace($rustTarget)) {
    Join-Path $extractorDir "target\$rustTarget\release\mi-mirror-extract.exe"
} else {
    Join-Path $extractorDir "target\release\mi-mirror-extract.exe"
}
if (-not (Test-Path -LiteralPath $extExeSrc)) {
    throw "Missing extractor binary: $extExeSrc"
}
$extMachine = Get-PeMachine $extExeSrc
if ($extMachine -ne $expectedMachine) {
    throw ("mi-mirror-extract.exe PE Machine mismatch: got 0x{0:X4}, expected 0x{1:X4}" -f $extMachine, $expectedMachine)
}
Write-Host ("Verified mi-mirror-extract.exe PE Machine: 0x{0:X4}" -f $extMachine)
$extExe = Join-Path $stageMod "mi-mirror-extract.exe"
Copy-Item -LiteralPath $extExeSrc -Destination $extExe -Force

# 3. Generate module-manifest.json with exact hashes, sizes & platform
$mirrorHash = (Get-FileHash -Algorithm SHA256 $mirrorExe).Hash.ToLowerInvariant()
$mirrorSize = (Get-Item -LiteralPath $mirrorExe).Length
$extHash = (Get-FileHash -Algorithm SHA256 $extExe).Hash.ToLowerInvariant()
$extSize = (Get-Item -LiteralPath $extExe).Length

$manifest = Get-Content -LiteralPath (Join-Path $ModRoot "manifest.template.json") -Raw -Encoding UTF8 | ConvertFrom-Json
$manifest.platform = $manifestPlatform
foreach ($f in $manifest.files) {
    if ($f.name -eq "mi-mirror.exe") {
        $f.sha256 = $mirrorHash
        $f.size_bytes = [int64]$mirrorSize
    } elseif ($f.name -eq "mi-mirror-extract.exe") {
        $f.sha256 = $extHash
        $f.size_bytes = [int64]$extSize
    }
}
$manifestJson = $manifest | ConvertTo-Json -Depth 10
$manifestPath = Join-Path $stageMod "module-manifest.json"
[System.IO.File]::WriteAllText($manifestPath, $manifestJson, (New-Object System.Text.UTF8Encoding($false)))

# 4. Copy docs/licenses into module package
Copy-Item -LiteralPath (Join-Path $ModRoot "README.md") -Destination (Join-Path $stageMod "README.md") -Force
Copy-Item -LiteralPath (Join-Path $RepoRoot "LICENSE") -Destination (Join-Path $stageMod "LICENSE") -Force
Copy-Item -LiteralPath (Join-Path $RepoRoot "THIRD_PARTY_NOTICES.md") -Destination (Join-Path $stageMod "THIRD_PARTY_NOTICES.md") -Force

# 5. Stage standalone extractor package
Copy-Item -LiteralPath $extExe -Destination (Join-Path $stageExt "mi-mirror-extract.exe") -Force
Copy-Item -LiteralPath $manifestPath -Destination (Join-Path $stageExt "module-manifest.json") -Force
Copy-Item -LiteralPath (Join-Path $ModRoot "提取官方依赖.bat") -Destination (Join-Path $stageExt "提取官方依赖.bat") -Force
Copy-Item -LiteralPath (Join-Path $ModRoot "README.md") -Destination (Join-Path $stageExt "README.md") -Force
Copy-Item -LiteralPath (Join-Path $RepoRoot "LICENSE") -Destination (Join-Path $stageExt "LICENSE") -Force

# Safety check: assert ZERO Xiaomi proprietary binaries entered either staging dir
$forbidden = @("MiScreenShare.exe", "libmirror.dll", "avcodec.dll", "avutil.dll", "DuiLib.dll", "MiDropTransfer.dll", "SDL2.dll")
foreach ($dir in @($stageMod, $stageExt)) {
    foreach ($bad in $forbidden) {
        if (Get-ChildItem -LiteralPath $dir -Recurse -Filter $bad -ErrorAction SilentlyContinue) {
            throw "SECURITY VIOLATION: Forbidden official binary '$bad' found in $dir"
        }
    }
}

$modZip = Join-Path $OutDir "mi-mirror-$suffix.zip"
$extZip = Join-Path $OutDir "mi-mirror-extract-$suffix.zip"
if (Test-Path $modZip) { Remove-Item -LiteralPath $modZip -Force }
if (Test-Path $extZip) { Remove-Item -LiteralPath $extZip -Force }

Compress-Archive -Path "$stageMod\*" -DestinationPath $modZip -Force
Compress-Archive -Path "$stageExt\*" -DestinationPath $extZip -Force

$modZipHash = (Get-FileHash -Algorithm SHA256 $modZip).Hash.ToLowerInvariant()
$extZipHash = (Get-FileHash -Algorithm SHA256 $extZip).Hash.ToLowerInvariant()
$modZipSize = (Get-Item -LiteralPath $modZip).Length
$extZipSize = (Get-Item -LiteralPath $extZip).Length
$manifestHash = (Get-FileHash -Algorithm SHA256 $manifestPath).Hash.ToLowerInvariant()

$sumsPath = Join-Path $OutDir $sumsName
@"
$modZipHash  mi-mirror-$suffix.zip
$extZipHash  mi-mirror-extract-$suffix.zip
"@ | Set-Content -LiteralPath $sumsPath -Encoding ASCII

Write-Host "=== Packaged mi-mirror module cleanly ($Arch) ==="
Write-Host "mi-mirror-$suffix.zip         size=$modZipSize sha256=$modZipHash manifest_sha256=$manifestHash"
Write-Host "mi-mirror-extract-$suffix.zip size=$extZipSize sha256=$extZipHash"
