param([string]$OutputDirectory = (Join-Path $PSScriptRoot 'bin'))
$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
if (!(Test-Path (Join-Path $framework 'csc.exe'))) {
    $framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319'
}
$refs = @('System.dll','System.Core.dll','System.Drawing.dll','System.Windows.Forms.dll',
    'System.Xml.dll','Microsoft.CSharp.dll','System.Xaml.dll','WPF\WindowsBase.dll',
    'WPF\PresentationCore.dll','WPF\PresentationFramework.dll')
$arguments = @('/nologo','/target:winexe','/platform:anycpu','/optimize+','/utf8output','/codepage:65001','/unsafe')
foreach ($ref in $refs) { $arguments += "/reference:$(Join-Path $framework $ref)" }
[void][IO.Directory]::CreateDirectory($OutputDirectory)
$arguments += "/out:$(Join-Path $OutputDirectory 'Nour Launcher.exe')"
$arguments += "/win32icon:$(Join-Path $PSScriptRoot 'Launcher.ico')"
$arguments += "/win32manifest:$(Join-Path $PSScriptRoot 'app.manifest')"
foreach ($asset in 'Launcher.xaml','Launcher.png') {
    $arguments += "/resource:$(Join-Path $PSScriptRoot $asset),$asset"
}
$fonts = Join-Path $OutputDirectory 'fonts.resources'
& (Join-Path $PSScriptRoot 'fonts.ps1') -Path $fonts
$arguments += "/resource:$fonts,Nour Launcher.g.resources"
$arguments += (Get-ChildItem -Path $PSScriptRoot -Filter '*.cs').FullName
& (Join-Path $framework 'csc.exe') @arguments
if ($LASTEXITCODE -ne 0) { throw 'The launcher failed to compile.' }
