$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$fw = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319"
$csc = Join-Path $fw "csc.exe"
if (-not (Test-Path -LiteralPath $csc)) {
    $fw = Join-Path $env:WINDIR "Microsoft.NET\Framework\v4.0.30319"
    $csc = Join-Path $fw "csc.exe"
}
if (-not (Test-Path -LiteralPath $csc)) { throw "找不到 .NET Framework 4.x csc.exe" }

$out = Join-Path $root "现场右键菜单管理器.exe"
$manifest = Join-Path $root "src\app.manifest"
$ico = Join-Path $root "assets\app.ico"
$iconPng = Join-Path $root "assets\app_icon_128.png"
$sources = Get-ChildItem -LiteralPath (Join-Path $root "src") -Recurse -Filter "*.cs" | Sort-Object FullName | ForEach-Object { $_.FullName }
if ($sources.Count -eq 0) { throw "src 下没有 .cs 源码" }

$cscArgs = @(
    "/nologo",
    "/target:winexe",
    "/platform:anycpu",
    "/optimize+",
    "/debug-",
    "/utf8output",
    ("/win32manifest:" + $manifest),
    "/reference:System.dll",
    "/reference:System.Core.dll",
    "/reference:System.Drawing.dll",
    "/reference:System.Windows.Forms.dll",
    "/reference:System.Web.Extensions.dll",
    ("/out:" + $out)
)
if (Test-Path -LiteralPath $ico) {
    $winIconArg = "/win32icon:" + $ico
    $resIconArg = "/resource:" + $ico + ",cme_app.ico"
    $cscArgs += @($winIconArg, $resIconArg)
}
if (Test-Path -LiteralPath $iconPng) {
    $resPngArg = "/resource:" + $iconPng + ",cme_app_icon.png"
    $cscArgs += $resPngArg
}
$cscArgs += $sources

Write-Output ("编译 " + $sources.Count + " 个源码文件 -> " + $out)
& $csc @cscArgs
if ($LASTEXITCODE -ne 0) { throw ("编译失败，退出码 " + $LASTEXITCODE) }
if (-not (Test-Path -LiteralPath $out)) { throw "未生成 EXE" }
$fi = Get-Item -LiteralPath $out
$sha = [System.Security.Cryptography.SHA256]::Create()
$fs = [System.IO.File]::OpenRead($out)
try { $hash = ([System.BitConverter]::ToString($sha.ComputeHash($fs))).Replace("-", "") } finally { $fs.Close(); $sha.Dispose() }
Write-Output ("编译成功：" + $fi.Length + " 字节，SHA256=" + $hash)
