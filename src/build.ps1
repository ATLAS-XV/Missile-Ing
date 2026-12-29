# Builds Missile-Ing.exe with the compiler that ships with Windows. ASCII only: PowerShell 5.1 reads this file as ANSI.
#   -To <folder>     puts it there instead
param([string]$To)
$ErrorActionPreference = 'Stop'
$src = $PSScriptRoot
$net = "$env:windir\Microsoft.NET\Framework64\v4.0.30319"
$common = '/nologo', '/optimize+', '/platform:x64', '/codepage:65001', '/utf8output', '/warn:4', '/highentropyva+'
$wpf = 'PresentationCore', 'PresentationFramework', 'WindowsBase' | ForEach-Object { "/reference:$net\WPF\$_.dll" }
$refs = $wpf + "/reference:$net\System.Xaml.dll", "/reference:$net\System.Windows.Forms.dll", "/reference:$net\System.Drawing.dll"
$parts = "/resource:$src\Window.xaml,Window.xaml", "/resource:$src\app.ico,app.ico"
$code = Get-ChildItem -LiteralPath $src -Filter *.cs | ForEach-Object FullName
$out = Join-Path $(if ($To) { $To } else { Split-Path $src }) 'Missile-Ing.exe'
& "$net\csc.exe" $common /target:winexe "/out:$out" $refs $parts "/win32icon:$src\app.ico" "/win32manifest:$src\app.manifest" $code
if ($LASTEXITCODE) { throw 'build failed' }
"built Missile-Ing.exe: $([math]::Round((Get-Item -LiteralPath $out).Length / 1KB)) KB"
