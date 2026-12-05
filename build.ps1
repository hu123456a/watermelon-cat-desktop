param([switch]$RebuildArt, [string]$Review, [string]$OutputDirectory, [string]$DanceModel)

$ErrorActionPreference = 'Stop'
$project = $PSScriptRoot
$output = if ($OutputDirectory) { $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory) }
          else { Join-Path $project 'app' }
$art = Join-Path $project 'art'
$artPack = Join-Path $art 'art.pack'
$dancePack = Join-Path $art 'dance.pack'
$danceMusic = Join-Path $project 'assets\dance\跳舞音乐.wav'
$icon = Join-Path $art 'pet.ico'
New-Item -ItemType Directory -Force -Path $output, $art | Out-Null
if ($RebuildArt -or !(Test-Path -LiteralPath $artPack) -or !(Test-Path -LiteralPath $icon)) {
    $arguments = @((Join-Path $project 'tools\prepare_art.py'), '--output', $artPack)
    if ($Review) { $arguments += @('--review', $Review) }
    & python @arguments
    if ($LASTEXITCODE -ne 0) { throw 'Artwork preparation failed.' }
}
if ($DanceModel) {
    & python (Join-Path $project 'tools\prepare_dance.py') --core $artPack --output $dancePack --model $DanceModel
    if ($LASTEXITCODE -ne 0) { throw 'Dance preparation failed.' }
}
if (!(Test-Path -LiteralPath $dancePack)) { throw 'Dance artwork is missing. Build it with -DanceModel.' }

$framework = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
$wpf = Join-Path $framework 'WPF'
$compiler = Join-Path $framework 'csc.exe'
$references = @(
    (Join-Path $wpf 'PresentationCore.dll'),
    (Join-Path $wpf 'PresentationFramework.dll'),
    (Join-Path $wpf 'WindowsBase.dll'),
    (Join-Path $wpf 'UIAutomationClient.dll'),
    (Join-Path $wpf 'UIAutomationTypes.dll'),
    (Join-Path $framework 'System.Xaml.dll'),
    (Join-Path $framework 'System.Drawing.dll'),
    (Join-Path $framework 'System.Windows.Forms.dll'),
    (Join-Path $framework 'System.IO.Compression.dll')
)
$compilerOptions = @(
    '/nologo', '/target:winexe', '/platform:x64', '/optimize+', '/unsafe+', '/codepage:65001',
    ('/out:' + (Join-Path $output 'WatermelonCat.exe')),
    ('/win32manifest:' + (Join-Path $project 'src\app.manifest')),
    ('/win32icon:' + $icon), ('/resource:' + $icon + ',WatermelonCat.Icon'),
    ('/resource:' + $artPack + ',WatermelonCat.Art'), ('/resource:' + $dancePack + ',WatermelonCat.Dance'),
    ('/resource:' + $danceMusic + ',WatermelonCat.DanceMusic')
)
$compilerOptions += $references | ForEach-Object { '/reference:' + $_ }
$compilerOptions += Get-ChildItem -LiteralPath (Join-Path $project 'src') -Filter '*.cs' | ForEach-Object FullName
& $compiler @compilerOptions
if ($LASTEXITCODE -ne 0) { throw 'Application build failed.' }
Get-Item -LiteralPath (Join-Path $output 'WatermelonCat.exe')
