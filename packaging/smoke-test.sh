#!/usr/bin/env bash
# Unpacks a package like a user would and checks that the app in it starts, opens a folder,
# and opens a second folder when it is started again: packaging/smoke-test.sh <package> [screenshot]
# Linux and macOS. On Windows the UI tests run against the package instead.
set -euo pipefail
package=$(cd "$(dirname "$1")" && pwd)/$(basename "$1")
shot=${2:-}
[ -z "$shot" ] || { mkdir -p "$(dirname "$shot")"; shot=$(cd "$(dirname "$shot")" && pwd)/$(basename "$shot"); }
dir=$(mktemp -d)
export FOLDERWORKSPACE_DATA_DIR=$dir/data
# The package has to bring everything itself.
unset DOTNET_ROOT DOTNET_ROOT_X64 DOTNET_ROOT_ARM64 || true
mkdir -p "$dir/Smoke one" "$dir/Smoke two"
touch "$dir/Smoke one/a.txt"
cd "$dir"
case $package in
  *.tar.gz) tar xzf "$package"; app=$dir/FolderWorkspace/FolderWorkspace ;;
  *.zip) ditto -x -k "$package" "$dir"; app=$dir/FolderWorkspace.app/Contents/MacOS/FolderWorkspace ;;
esac

windows() {
  if [ "$(uname)" = Darwin ]; then
    swift "$dir/windows.swift"
  else
    xdotool search --onlyvisible --name 'FolderWorkspace$' getwindowname %@ 2>/dev/null || true
  fi
}
# How many normal windows the app has on screen. Reading their titles would need a permission on macOS.
cat >"$dir/windows.swift" <<'SWIFT'
import CoreGraphics
let all = CGWindowListCopyWindowInfo([.optionOnScreenOnly], kCGNullWindowID) as! [[String: Any]]
for w in all where w["kCGWindowOwnerName"] as? String == "FolderWorkspace" && w["kCGWindowLayer"] as? Int == 0 {
  let b = w["kCGWindowBounds"] as! [String: Any]
  print("window \(b["Width"]!)x\(b["Height"]!) at \(b["X"]!),\(b["Y"]!)")
}
SWIFT
expect() {
  for _ in $(seq 30); do
    seen=$(windows)
    [ "$(grep -c . <<<"$seen" || true)" -eq "$1" ] && { echo "OK: $1 window(s)"; echo "$seen"; return; }
    sleep 1
  done
  echo "FAILED: expected $1 window(s), saw:"; echo "$seen"; cat "$dir/log"; exit 1
}

"$app" "$dir/Smoke one" >"$dir/log" 2>&1 &
pid=$!
trap 'kill $pid 2>/dev/null || true' EXIT
expect 1
"$app" "$dir/Smoke two"
expect 2
kill -0 $pid || { echo "FAILED: the app stopped"; cat "$dir/log"; exit 1; }
if [ -n "$shot" ]; then
  if [ "$(uname)" = Darwin ]; then screencapture -x "$shot"; else import -window root "$shot"; fi
fi
grep -q 'Smoke two' "$FOLDERWORKSPACE_DATA_DIR/state.json" && echo "OK: settings are saved"
