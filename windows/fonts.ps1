# Packs the Inter font the way WPF looks for it inside a program: as <program>.g.resources.
param([Parameter(Mandatory=$true)][string]$Path)
$ErrorActionPreference = 'Stop'
$Path = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Path)
$writer = New-Object Resources.ResourceWriter $Path
try {
    foreach ($font in 'Inter-Regular.ttf','Inter-Bold.ttf') {
        $stream = New-Object IO.MemoryStream (,[IO.File]::ReadAllBytes((Join-Path $PSScriptRoot "fonts\$font")))
        $writer.AddResource("fonts/$($font.ToLowerInvariant())", [object]$stream)
    }
    $writer.Generate()
} finally { $writer.Close() }
