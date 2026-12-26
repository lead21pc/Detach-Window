# Building, testing and the two versions

This repository holds two versions of the app. They share `Core/`, `Interop/` and their settings, and only one can run at a time: quit one from its tray icon before you start the other. An older build that saves the settings drops the buttons you recorded.

## The new version (`desktop/`)

C#, .NET 10 and Avalonia, for Windows, Linux and macOS.

```bash
# Run
dotnet run --project desktop/FolderWorkspace.Desktop.csproj -- [folder]

# Tests with the real mouse and keyboard. Do not touch the computer for about two minutes.
dotnet run --project tests/FolderWorkspace.DesktopTests

# A package that runs without .NET installed (or win-x64, osx-arm64, osx-x64), written to dist/
packaging/package.sh linux-x64
```

To release a version, set `<Version>` in `desktop/FolderWorkspace.Desktop.csproj`, write `packaging/release-notes.md`, and push a branch named `release/v<version>`. GitHub builds the packages, starts each one, and attaches them to a draft release. Publishing the draft creates the tag.

On Linux the tests need `xdotool` and ImageMagick.

The animations in the README are films of the real app. `docs/make-demo.sh` makes them again on a virtual Linux desktop.

## The original version (root folder)

WinUI 3, for Windows only.

- **Independent Windows ↔ Unified Group (`Attach` / `Detach`)**: Attaching places all selected panes inside one WinUI 3 `HWND` for contiguous Z-order; detaching restores exact pre-attach `DetachedBounds`.
- **Modular Layout & Splitters**: `Auto Grid`, `Horizontal`, and `Vertical` layouts with draggable column/row splitters, `Reset Ratios`, and **Saved Group Presets**.
- **Built-in File Management**: Async directory enumeration, `Details` and `Icons` (thumbnail) views, column sorting, quick filter, `Back`/`Forward`/`Up`, Copy/Cut/Paste (Windows Explorer clipboard compatible), Rename, New Folder, Delete to Recycle Bin, and Drag & Drop (`StorageItems`).
- **Global Hotkeys & `Reuse & Gather`**: Bind global shortcuts (`RegisterHotKey`) to summon a single folder or gather & attach a group of folders, reusing already-open windows.
- **System Tray & Single-Instance**: Closing the last window keeps the app resident in the System Tray; launch with `--tray` or pass a folder path to open/focus via single-instance IPC.
- **Opt-in Integrations (Zero Registry / Shell Edits)**:
  - Optional `Win+E` interception via user-mode `WH_KEYBOARD_LL` (default **OFF**).
  - Optional `Start in System Tray` shortcut (`.lnk` in the user's Windows `Startup` folder).

### System Requirements

- Windows 10 (`19041` / 20H1 or newer) or Windows 11, x64.
- `.NET 10 SDK` + Windows 10/11 SDK when building from source.

### Build, Test & Publish

```powershell
# Build (Debug x64)
dotnet build FolderWorkspace.csproj -p:Platform=x64

# Run Core & Interop unit tests
dotnet run --project tests\FolderWorkspace.Tests\FolderWorkspace.Tests.csproj -p:Platform=x64

# Run UI tests against the app you built last. They take over the mouse, keyboard and clipboard for about a minute.
# Use a normal terminal: the Explorer drag tests are skipped in one that runs as administrator.
dotnet run --project tests\FolderWorkspace.UiTests -- [--only <text>] [--exe <path>]

# Publish unpackaged self-contained x64 binary
dotnet publish FolderWorkspace.csproj -c Release -r win-x64 --self-contained true -o publish
```

Run `publish\FolderWorkspace.exe` directly without MSIX installation (or pass `--tray` to start minimized in the System Tray, or pass a folder path such as `FolderWorkspace.exe C:\Projects`).

The WPF prototype in `legacy/`, which steered real `explorer.exe` windows, is kept for reference only.
