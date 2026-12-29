<#
  OSTool 构建脚本
  需要：Windows + .NET Framework 4.x（csc.exe 是系统自带的，不用装 SDK）
  用法：powershell -ExecutionPolicy Bypass -File build.ps1
  产物：dist\OSTool.exe
#>
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Definition
Set-Location $root
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
if (-not (Test-Path $csc)) { throw '找不到 csc.exe（需要 .NET Framework 4.x）' }
"csc = $csc"
New-Item -ItemType Directory -Force -Path "$root\dist" | Out-Null
$out = "$root\dist\OSTool.exe"
if (Test-Path $out) { Remove-Item $out -Force }
$args2 = @(
  '/nologo', '/target:winexe', '/platform:anycpu', '/optimize+', '/codepage:65001',
  "/win32manifest:$root\app.manifest",
  "/win32icon:$root\app.ico",
  "/resource:$root\payload\dwmapi.dll,dwmapi.dll",
  "/resource:$root\payload\xinput1_4.dll,xinput1_4.dll",
  "/resource:$root\payload\OpenSteamTool.dll,OpenSteamTool.dll",
  "/resource:$root\app.ico,app.ico",
  '/r:System.dll', '/r:System.Drawing.dll', '/r:System.Windows.Forms.dll',
  "/out:$out",
  "$root\src\Program.cs"
)
& $csc @args2
if ($LASTEXITCODE -ne 0) { throw "编译失败，退出码 $LASTEXITCODE" }
"OK -> $out  (" + (Get-Item $out).Length + " bytes)"
