#!/usr/bin/env bash
# Films the README scenes with the real app on a virtual desktop and writes docs/images/*.gif.
# Needs Linux with Xvfb, xfwm4, picom, feh, xdotool, ffmpeg, ImageMagick and the .NET SDK.
set -euo pipefail
cd "$(dirname "$0")/.."
out=$PWD/docs
home=${DEMO_HOME:-$(mktemp -d)}   # Shown in the address bars
trip="$home/Road trip"
mkdir -p "$trip"/{Footage,Music,Script,Export}

# Six small landscapes, from morning to night.
i=0
for look in 'Sunrise #ffd9a0 #ff9a76 #fff3d6 #b5651d #7a3e1d' 'Coast #bfe9ff #6fc3e8 #ffffff #2f8f83 #1c5d63' \
            'Mountains #dfe9f5 #8fb0d8 #ffffff #6b7f9e #3b4d6b' 'Forest #e6f5c9 #9fd08a #fffbe0 #3f7d4a #22502f' \
            'Desert #ffe7b8 #f7b267 #ffffff #d9793d #8f4a26' 'Night #1d2a55 #4b3f8f #f5f3ff #1b1f3d #0d1024'; do
  read -r name top bottom sun hill front <<<"$look"
  i=$((i + 1))
  convert -size 480x320 "gradient:$top-$bottom" -fill "$sun" -draw "circle $((90 + i * 50)),$((130 - i * 12)) $((90 + i * 50)),$((160 - i * 12))" \
    -fill "$hill" -draw "polygon 0,230 $((60 + i * 20)),$((120 + i * 8)) 240,240 $((300 + i * 15)),150 480,250 480,320 0,320" \
    -fill "$front" -draw "polygon 0,290 $((140 + i * 25)),215 480,300 480,320 0,320" "$trip/Footage/$i $name.jpg"
done
for song in '01 Leaving town' '02 Open road' '03 By the sea' '04 Night drive'; do head -c $((3000000 + RANDOM * 60)) /dev/zero >"$trip/Music/$song.mp3"; done
head -c 48000000 /dev/zero >"$trip/Export/Road trip, first cut.mp4"; head -c 9000000 /dev/zero >"$trip/Export/Teaser.mp4"
printf 'Day one\n' >"$trip/Script/Voice-over.md"; printf 'Shot,Place\n' >"$trip/Script/Shot list.csv"; printf 'Sam, Kim\n' >"$trip/Script/Credits.txt"

# A calm wallpaper.
convert -size 1280x800 'gradient:#5b7db1-#e9b9a0' -fill '#ffffff2e' -draw 'circle 1040,170 1040,330' \
  -fill '#3f5f8a55' -draw 'path "M 0,560 C 300,430 520,650 800,540 S 1180,470 1280,540 L 1280,800 L 0,800 Z"' \
  -fill '#2c426655' -draw 'path "M 0,680 C 260,600 560,760 860,660 S 1200,640 1280,670 L 1280,800 L 0,800 Z"' "$home/wallpaper.png"

dotnet build tests/FolderWorkspace.DesktopTests -c Release -v q --nologo
export app=$PWD/tests/FolderWorkspace.DesktopTests/bin/Release/net10.0/FolderWorkspace.DesktopTests home out
unset WAYLAND_DISPLAY
xvfb-run -a -s '-screen 0 1280x800x24' dbus-run-session -- bash -c '
  xfwm4 --compositor=off >/dev/null 2>&1 & sleep 1
  picom --config "$out/demo-picom.conf" >/dev/null 2>&1 & sleep 1
  XCURSOR_THEME=DMZ-White XCURSOR_SIZE=32 xsetroot -cursor_name left_ptr
  timeout 60 feh --no-fehbg --bg-fill "$home/wallpaper.png"
  "$app" --demo "$home"
  kill %1 %2'

for scene in bind button; do
  ffmpeg -y -loglevel error -i "$home/$scene.mkv" -filter_complex \
    'fps=20,split[a][b];[a]palettegen=stats_mode=full[p];[b][p]paletteuse=dither=none:diff_mode=rectangle' "$out/images/$scene.gif"
  gifsicle -O3 --lossy=30 -b "$out/images/$scene.gif"
done
ls -l "$out"/images/*.gif
