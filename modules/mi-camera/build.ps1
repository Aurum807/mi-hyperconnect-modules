param([string]$OutDir="$PSScriptRoot\../../dist/mi-camera")
$ErrorActionPreference="Stop"
New-Item -ItemType Directory -Force $OutDir|Out-Null
& "$env:windir/Microsoft.NET/Framework64/v4.0.30319/csc.exe" /nologo /codepage:65001 /platform:x64 /optimize+ "/out:$OutDir\mi-camera.exe" "$PSScriptRoot\CameraFeed.cs"
if($LASTEXITCODE){throw 'compile camera'}
if(!(Get-Command cl.exe -ErrorAction SilentlyContinue)){
 & "C:/Program Files (x86)/Microsoft Visual Studio/2022/BuildTools/Common7/Tools/Launch-VsDevShell.ps1" -Arch amd64 -HostArch amd64 -SkipAutomaticLocation
}
& cl.exe /nologo /EHsc /O2 /MT /utf-8 "$PSScriptRoot\Host.cpp" "/Fo:$OutDir\Host.obj" "/Fe:$OutDir\RSCamera.exe" /link mfplat.lib mf.lib mfuuid.lib ole32.lib propsys.lib
if($LASTEXITCODE){throw 'compile host'}


& cl.exe /nologo /EHsc /O2 /MT /utf-8 /std:c++17 /LD "$PSScriptRoot\Camera.cpp" "/Fo:$OutDir\Camera.obj" "/Fe:$OutDir\RSMedia.dll" /link "/DEF:$PSScriptRoot\media.def" "/IMPLIB:$OutDir\RSMedia.lib" mfplat.lib mf.lib mfuuid.lib ole32.lib propsys.lib
if($LASTEXITCODE){throw 'compile media source'}
& "$env:windir/Microsoft.NET/Framework64/v4.0.30319/csc.exe" /nologo /codepage:65001 /platform:x64 /optimize+ /r:System.IO.Compression.dll "/resource:$OutDir\RSMedia.dll,RSMedia.dll" "/out:$OutDir\CameraSetup.exe" "$PSScriptRoot\Setup.cs"
if($LASTEXITCODE){throw 'compile camera setup'}
