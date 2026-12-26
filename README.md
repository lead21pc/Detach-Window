# FolderWorkspace

Folder windows that gather into one with a click, and go back to exactly where they were. For **Windows, Linux and macOS**, built with C#, .NET 10 and Avalonia.

Each folder window is owned directly by the app with its own independent position and size on the desktop. Press the bind button on a title bar and click another folder window to **bind** them into a single unified group window (`Auto Grid`, `Horizontal`, or `Vertical` with draggable splitters), and **Detach** individual panes or the whole group at any time to restore every window to its exact pre-attach position and size.

> The earlier WPF prototype that coordinated external `explorer.exe` windows is archived in `legacy/` for behavioral reference only.

> This repository holds two versions: the new one in `desktop/`, described first, and the original WinUI version for Windows in the root folder. They share settings and only one can run at a time, so quit one from its tray icon before you start the other.

## The new version

- **Click to bind**: press the link button on a title bar, then click the folder windows to join. Escape stops. `Detach` sends every window back to its exact place, also on a second monitor.
- **Everything on the title bar**: the settings button holds layout, transparency and hotkeys. Choose there which buttons stay on the bar.
- **Your own buttons**: press record, open, bind and arrange folders, press it again. The arrangement becomes a button with a name of your choice. Press it to call the folders, press it again in one of them to send them back. Saved groups become buttons too.
- **See-through windows**: blurred, clear or solid, with a slider for how solid they are.

```bash
# Run
dotnet run --project desktop/FolderWorkspace.Desktop.csproj -- [folder]

# Tests with the real mouse and keyboard. Do not touch the computer for about two minutes.
dotnet run --project tests/FolderWorkspace.DesktopTests

# One folder that runs without .NET installed (or linux-x64, osx-arm64)
dotnet publish desktop/FolderWorkspace.Desktop.csproj -c Release -r win-x64 --self-contained -o publish
```

| | Windows 10 and 11 | Linux with X11 or XWayland | macOS |
|---|---|---|---|
| Global hotkeys | yes | yes, not on a native Wayland session | yes |
| `Win+E` | optional | no | no |
| Blurred background | yes | only if the desktop provides it; otherwise less see-through | yes |
| Start at sign-in | yes | yes | yes |

On Linux the tests need `xdotool` and ImageMagick.

## The WinUI version

- **Independent Windows ↔ Unified Group (`Attach` / `Detach`)**: Attaching places all selected panes inside one WinUI 3 `HWND` for contiguous Z-order; detaching restores exact pre-attach `DetachedBounds`.
- **Modular Layout & Splitters**: `Auto Grid`, `Horizontal`, and `Vertical` layouts with draggable column/row splitters, `Reset Ratios`, and **Saved Group Presets**.
- **Built-in File Management**: Async directory enumeration, `Details` and `Icons` (thumbnail) views, column sorting, quick filter, `Back`/`Forward`/`Up`, Copy/Cut/Paste (Windows Explorer clipboard compatible), Rename, New Folder, Delete to Recycle Bin, and Drag & Drop (`StorageItems`).
- **Global Hotkeys & `Reuse & Gather`**: Bind global shortcuts (`RegisterHotKey`) to summon a single folder or gather & attach a group of folders, reusing already-open windows.
- **System Tray & Single-Instance**: Closing the last window keeps the app resident in the System Tray; launch with `--tray` or pass a folder path to open/focus via single-instance IPC.
- **Opt-in Integrations (Zero Registry / Shell Edits)**:
  - Optional `Win+E` interception via user-mode `WH_KEYBOARD_LL` (default **OFF**).
  - Optional `Start in System Tray` shortcut (`.lnk` in the user's Windows `Startup` folder).

## System Requirements

- Windows 10 (`19041` / 20H1 or newer) or Windows 11, x64.
- `.NET 10 SDK` + Windows 10/11 SDK when building from source.

## Build, Test & Publish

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

## Keyboard Shortcuts (Inside a Pane)

| Shortcut | Action |
|---|---|
| `Enter` / Double-click | Open selected folder or launch file |
| `Backspace` | Go to parent folder |
| `F5` | Refresh folder |
| `F2` | Rename selected item |
| `Delete` | Delete to Recycle Bin (or prompt on removable/network drives) |
| `Ctrl+C` / `Ctrl+X` / `Ctrl+V` | Copy / Cut / Paste (`StorageItems`) |
| `Ctrl+Shift+N` | Create new folder |

## Known Limitations & Security Notes

- **No Telemetry / No Registry Edits**: Everything stays local. User preferences, presets, and hotkeys are stored atomically in `%LOCALAPPDATA%\FolderWorkspace\state.json`.
- **`Win+E` Privilege Boundary (UIPI)**: Because the optional `Win+E` hook runs strictly in user-mode without elevated privileges or shell edits, Windows blocks key interception whenever an Administrator-elevated window has focus.
- **Unsigned Release Binaries**: Unpackaged self-contained builds are unsigned unless you sign them yourself, so Windows SmartScreen may show an initial prompt on first download.

## License

Licensed under the [MIT License](LICENSE).
