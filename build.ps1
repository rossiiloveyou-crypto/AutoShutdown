$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path $compiler)) { $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
if (!(Test-Path $compiler)) { throw '需要 Windows .NET Framework 4.x C# 编译器。' }
& $compiler /nologo /target:winexe /platform:anycpu /optimize+ /codepage:65001 /out:AutoShutdown.exe /win32icon:app.ico /resource:app.ico,AutoShutdown.AppIcon /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Xml.dll AutoShutdown.cs
if ($LASTEXITCODE -ne 0) { throw '编译失败。' }
Write-Host '已生成 AutoShutdown.exe'
