# Building and testing

C#, .NET 10 and Avalonia. `Core/` holds the rules without any UI, `Interop/` the Windows calls, `desktop/` the app.

```bash
# Run
dotnet run --project desktop/FolderWorkspace.Desktop.csproj -- [folder]

# Tests with the real mouse and keyboard. Do not touch the computer for about two minutes.
dotnet run --project tests/FolderWorkspace.DesktopTests

# The rules alone, without a window
dotnet run --project tests/FolderWorkspace.Tests

# Windows only: the built app, driven from outside, with drags from Explorer. Takes over the mouse, keyboard and clipboard.
# Use a normal terminal: the Explorer drags are skipped in one that runs as administrator.
dotnet build desktop
dotnet run --project tests/FolderWorkspace.UiTests -- [--only <text>] [--exe <path>]

# A package that runs without .NET installed (or win-x64, osx-arm64, osx-x64), written to dist/
packaging/package.sh linux-x64
```

To release a version, set `<Version>` in `desktop/FolderWorkspace.Desktop.csproj`, write `packaging/release-notes.md`, and push a branch named `release/v<version>`. GitHub builds the packages, starts each one, and attaches them to a draft release. Publishing the draft creates the tag.

On Linux the tests need `xdotool` and ImageMagick.

The animations in the README are films of the real app. `docs/make-demo.sh` makes them again on a virtual Linux desktop.

The first version, made with WinUI 3 for Windows only, is still there [as v0.1.0](https://github.com/lead21pc/Detach-Window/releases/tag/v0.1.0).
