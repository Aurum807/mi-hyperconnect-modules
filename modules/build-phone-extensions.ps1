param([string]$OutDir="$PSScriptRoot/../dist/phone-preview")
$ErrorActionPreference='Stop'
$OutDir=[IO.Path]::GetFullPath($OutDir)
foreach($id in 'mi-camera','mi-notify'){
    & "$PSScriptRoot/$id/build.ps1" -OutDir (Join-Path $OutDir $id)
}
python -X utf8 "$PSScriptRoot/pack-phone-extensions.py" $OutDir
if($LASTEXITCODE){throw 'module packaging failed'}
Write-Host "Use metadata.json to synchronize archive hashes, sizes and manifest pins in RS. Do not replace just the ZIP."
