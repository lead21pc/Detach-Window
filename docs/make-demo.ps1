# Films the README scenes with the real app and writes docs/images/*.gif. Windows only.
# Needs the .NET SDK and ffmpeg on the PATH (winget install Gyan.FFmpeg).
#
# The films are taken from the top left 1280x800 pixels of the main screen, over a wallpaper the demo draws itself,
# so nothing else on the screen is in them. The folders they show are made in <Folder>\Road trip (C:\Users\Public by
# default, so that no user name shows in the address bars) and deleted afterwards, with the raw films.
# The app runs with a data folder of its own: your presets and settings are not used or changed.
#
# Do not touch the mouse or the keyboard until it is done, about three minutes.
param([string]$Folder = $env:PUBLIC)

$ErrorActionPreference = 'Stop'
Set-Location (Split-Path $PSScriptRoot)
$images = Join-Path $PWD 'docs\images'
$trip = Join-Path $Folder 'Road trip'
if (Test-Path $trip) { throw "$trip is there already. Move it away first." }
if (-not (Get-Command ffmpeg -ErrorAction SilentlyContinue)) { throw 'ffmpeg is not on the PATH: winget install Gyan.FFmpeg' }

$films = (New-Item -ItemType Directory (Join-Path ([IO.Path]::GetTempPath()) "foldcall-films-$([guid]::NewGuid().ToString('N').Substring(0, 8))")).FullName
try {
    dotnet build tests/FoldCall.DesktopTests -c Release -v q --nologo
    if ($LASTEXITCODE) { throw 'The build failed.' }
    & tests/FoldCall.DesktopTests/bin/Release/net10.0/FoldCall.DesktopTests.exe --demo $Folder --films $films
    if ($LASTEXITCODE) { throw 'The demo failed.' }

    # Captions the demo said while filming: "start end key|line text". A key is drawn as a key cap above the line.
    Copy-Item "$env:WINDIR\Fonts\seguisb.ttf" (Join-Path $films 'font.ttf')
    function Get-Captions([string]$Scene) {
        $file = Join-Path $films "$Scene.captions"
        if (-not (Test-Path $file)) { return '' }
        $n = 0
        $filters = ''
        foreach ($line in Get-Content $file) {
            $start, $end, $kind, $text = $line -split ' ', 4
            $n++
            $name = "$Scene.$n.txt"
            [IO.File]::WriteAllText((Join-Path $films $name), $text)
            $filters += if ($kind -eq 'key') {
                "drawtext=fontfile=font.ttf:textfile=${name}:enable='between(t,$start,$end)':x=(w-text_w)/2:y=h-150:fontsize=40:fontcolor=0x1b1d22:box=1:boxcolor=0xffffffee:boxborderw=16|20,"
            } else {
                "drawtext=fontfile=font.ttf:textfile=${name}:enable='between(t,$start,$end)':x=(w-text_w)/2:y=h-78:fontsize=32:fontcolor=white:box=1:boxcolor=0x1b1d22d9:boxborderw=14|22,"
            }
        }
        $filters
    }

    Push-Location $films
    try {
        foreach ($scene in 'story', 'bind', 'button') {
            $filter = "[0:v]$(Get-Captions $scene)fps=20,split[a][b];[a]palettegen=stats_mode=full[p];[b][p]paletteuse=dither=none:diff_mode=rectangle"
            [IO.File]::WriteAllText((Join-Path $films "$scene.filter"), $filter)
            ffmpeg -y -loglevel error -i "$scene.mkv" -/filter_complex "$scene.filter" (Join-Path $images "$scene.gif")
            if ($LASTEXITCODE) { throw "ffmpeg could not make $scene.gif." }
        }
    } finally {
        Pop-Location
    }
    Get-ChildItem $images -Filter *.gif | Select-Object Name, Length
} finally {
    Remove-Item -Recurse -Force $trip, $films -ErrorAction SilentlyContinue
}
