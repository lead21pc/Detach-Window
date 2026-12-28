# Building and testing

C#, .NET 10 and Avalonia. `Core/` holds the rules without any UI, `Interop/` the Windows calls, `desktop/` the app.

```bash
# Run
dotnet run --project desktop/FoldCall.Desktop.csproj -- [folder]

# Tests with the real mouse and keyboard. Do not touch the computer for about two minutes.
dotnet run --project tests/FoldCall.DesktopTests

# The rules alone, without a window
dotnet run --project tests/FoldCall.Tests

# Windows only: the built app, driven from outside, with drags from Explorer. Takes over the mouse, keyboard and clipboard.
# Use a normal terminal: the Explorer drags are skipped in one that runs as administrator.
dotnet build desktop
dotnet run --project tests/FoldCall.UiTests -- [--only <text>] [--exe <path>]

# A package that runs without .NET installed (or win-x64, osx-arm64, osx-x64), written to dist/
packaging/package.sh linux-x64
```

CI runs the core tests on Windows and Linux, and the desktop and UI tests on Windows, for every pull request and push to master.

To release a version, set `<Version>` in `desktop/FoldCall.Desktop.csproj`, write `packaging/release-notes.md`, and push a branch named `release/v<version>`. GitHub builds the packages for Windows and Linux, starts each one, and attaches them to a draft release. Publishing the draft creates the tag. No package is built for macOS; `packaging/package.sh` makes one on a Mac.

On Linux the tests need `xdotool` and ImageMagick.

The animations in the README are films of the real app, made by `docs/make-demo.ps1` over a wallpaper it draws itself. Make them on GitHub: push a branch named `demo/<anything>`, and the workflow *Demo films* attaches the GIFs to its run. Look at every frame before committing them. The script also runs on your own Windows, but then a window that comes in front could end up in a film: the demo stops and deletes the film when it sees one.

The first version, made with WinUI 3 for Windows only, is still there [as v0.1.0](https://github.com/lead21pc/FoldCall/releases/tag/v0.1.0).
