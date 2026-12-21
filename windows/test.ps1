param([string]$OutputDirectory = (Join-Path $PSScriptRoot 'bin'))
$ErrorActionPreference = 'Stop'
& (Join-Path $PSScriptRoot 'build.ps1') -OutputDirectory $OutputDirectory
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
if (!(Test-Path (Join-Path $framework 'csc.exe'))) { $framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319' }
$refs = @('System.dll','System.Core.dll','System.Drawing.dll','System.Windows.Forms.dll','System.Xml.dll','Microsoft.CSharp.dll','System.Xaml.dll','WPF\WindowsBase.dll','WPF\PresentationCore.dll','WPF\PresentationFramework.dll')
foreach ($test in Get-ChildItem (Join-Path $PSScriptRoot 'tests') -Filter '*Tests.cs') {
    $name = $test.BaseName
    $exe = Join-Path $OutputDirectory "$name.exe"
    $arguments = @('/nologo','/target:exe','/platform:anycpu','/codepage:65001','/unsafe',"/out:$exe","/main:NourLauncher.$name")
    if ($name -in @('PreviewTests','WindowDockTests','LauncherOriginTests','LowerGridTests')) { $arguments += "/win32manifest:$(Join-Path $PSScriptRoot 'app.manifest')" }
    foreach ($ref in $refs) { $arguments += "/reference:$(Join-Path $framework $ref)" }
    foreach ($asset in 'Launcher.xaml','Launcher.png') { $arguments += "/resource:$(Join-Path $PSScriptRoot $asset),$asset" }
    $arguments += (Get-ChildItem -Path $PSScriptRoot -Filter '*.cs').FullName
    $arguments += $test.FullName
    & (Join-Path $framework 'csc.exe') @arguments
    if ($LASTEXITCODE -ne 0) { throw "$name did not compile" }
    & $exe
    if ($LASTEXITCODE -ne 0) { throw "$name failed" }
}
