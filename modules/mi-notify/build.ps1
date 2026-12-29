param([string]$OutDir="$PSScriptRoot\../../dist/mi-notify")
$ErrorActionPreference="Stop"
New-Item -ItemType Directory -Force $OutDir|Out-Null
& "$env:windir/Microsoft.NET/Framework64/v4.0.30319/csc.exe" /nologo /codepage:65001 /platform:x64 /optimize+ /r:System.Web.Extensions.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll "/out:$OutDir\mi-notify.exe" "$PSScriptRoot\Notify.cs"
if($LASTEXITCODE){throw 'compile notify'}

