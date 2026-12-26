#!/usr/bin/env bash
# Builds one ready-to-run package: packaging/package.sh <win-x64|linux-x64|osx-arm64|osx-x64>
# The result goes to dist/. The macOS packages have to be made on a Mac, which signs them for itself.
set -euo pipefail
cd "$(dirname "$0")/.."
rid=$1
version=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' desktop/FoldCall.Desktop.csproj)
name=FoldCall-v$version-$rid
work=dist/$rid
rm -rf "$work" && mkdir -p "$work"

# One program file and a few drawing libraries beside it, compiled ahead so that it starts quickly.
dotnet publish desktop/FoldCall.Desktop.csproj -c Release -r "$rid" --self-contained \
  -p:PublishSingleFile=true -p:PublishReadyToRun=true -p:DebugType=none -o "$work/FoldCall"

# The licences of everything inside, from the very packages that went in.
cp LICENSE "$work/FoldCall/LICENSE.txt"
cp -r packaging/licenses "$work/FoldCall/"
packages=$(dotnet nuget locals global-packages --list | sed 's/^[^:]*: //' | tr -d '\r' | tr '\\' '/')
native=${rid%%-*}; native=${native/win/win32}; native=${native/osx/macos}
copy_licences() { # <name in the package> <NuGet package>
  local from file
  from=$(ls -d "$packages/$2"/* | sort -V | tail -1)
  for file in "$from"/*; do
    case $(basename "$file" | tr 'a-z' 'A-Z') in
      LICENSE*|THIRD-PARTY-NOTICES*) file_name=$(basename "$file"); cp "$file" "$work/FoldCall/licenses/$1-${file_name%.*}.txt" ;;
    esac
  done
}
copy_licences dotnet "microsoft.netcore.app.runtime.$rid"
copy_licences skiasharp "skiasharp.nativeassets.$native"
copy_licences harfbuzzsharp "harfbuzzsharp.nativeassets.$native"
[ "$native" != win32 ] || copy_licences angle avalonia.angle.windows.natives

case $rid in
  win-*)
    (cd "$work" && 7z a -bso0 "../$name.zip" FoldCall) ;;
  linux-*)
    cp packaging/icon.png "$work/FoldCall/"
    chmod +x "$work/FoldCall/FoldCall"
    tar -C "$work" -czf "dist/$name.tar.gz" FoldCall ;;
  osx-*)
    app=$work/FoldCall.app/Contents
    mkdir -p "$app/Resources" "$work/icon.iconset"
    mv "$work/FoldCall" "$app/MacOS"
    mv "$app/MacOS/LICENSE.txt" "$app/MacOS/licenses" "$app/Resources/"
    for size in 16 32 128 256; do
      sips -z $size $size packaging/icon.png --out "$work/icon.iconset/icon_${size}x$size.png" >/dev/null
    done
    iconutil -c icns "$work/icon.iconset" -o "$app/Resources/icon.icns"
    sed "s/@VERSION@/$version/" packaging/Info.plist >"$app/Info.plist"
    # Not a paid Apple signature, but without any an app does not start on Apple silicon.
    codesign --force --deep --sign - "$work/FoldCall.app"
    codesign --verify --deep --strict "$work/FoldCall.app"
    ditto -c -k --keepParent "$work/FoldCall.app" "dist/$name.zip" ;;
esac
ls -l dist
