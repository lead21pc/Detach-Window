# FolderWorkspace (Detach-Window)

## Purpose

FolderWorkspace is a single-user, local desktop utility for managing independent app-owned folder windows that can be temporarily attached into a unified workspace group and detached back to their original desktop geometry.

It is not:
- a SaaS product
- a multi-user product
- a shell replacement or a competitor to established file managers (no tabs, tree, deep search, preview, sync)
- a shell extension framework or plugin ecosystem
- a cloud sync tool

Do not design for those use cases unless explicitly requested.

## Technology constraints

There are two versions of the app, which share `Core/` and `Interop/`:

- `desktop/`: C#, Avalonia 12, `.NET 10 LTS`, for Windows, Linux (X11 or XWayland) and macOS. New work goes here.
- The project in the root folder: WinUI 3, Windows App SDK, Windows only. It must keep building and passing its tests until the owner decides to remove it.

Rules for both:

- What differs per system goes into `desktop/Platform/` or `Interop/`, never into `Core/` beyond path rules and opening files.
- Do not migrate UI framework or runtime without explicit approval.
- Avoid adding external dependencies when platform APIs already provide the required functionality.
- Do not control foreign `explorer.exe` `CabinetWClass` HWNDs to emulate grouping (`legacy/` is kept as behavioral reference only).

## Behavioral invariants

### Independent Windows & Detached Bounds

- Each `FolderWindowState` owns an `Id`, `Directory`, and `DetachedBounds`.
- `DetachedBounds` is updated only while the window is independent (`GroupId == null`).
- Attaching, resizing, splitting, or changing layout inside a `FolderGroupWindow` must never overwrite any member's `DetachedBounds`.

### Attach & Detach

- Two or more `FolderWindowState` items can be attached into a single `FolderGroupWindow` (one real window, so its panes always stay together).
- `Detach` (individual pane or `Detach All`) returns each detached window to its exact pre-attach `DetachedBounds`.
- Detaching or closing a member that leaves fewer than 2 remaining members in a group dissolves the group and restores the last remaining window to its `DetachedBounds`.

### Layout & Splitters

- Supported layouts: `AutoGrid`, `Horizontal`, `Vertical`.
- `PaneSplitter` ratios are clamped (`>= 0.15`) and persisted per group/preset; `Reset Ratios` restores equal division.

### Hotkeys & Reuse Semantics

- Global hotkeys use `RegisterHotKey` on Windows, `XGrabKey` on X11 and Carbon hotkeys on macOS. A native Wayland session has none, and the app says so.
- Milestone 2 adds opt-in `Win+E` interception via user-mode `WH_KEYBOARD_LL` (default OFF, toggled in the Hotkeys dialog, unhooked immediately on disable or app exit, with zero Registry or Windows Shell edits).
- Milestone 3 adds System Tray resident lifecycle, single-instance named-pipe activation (`--tray` and optional target directory), and opt-in Startup-folder `.lnk` creation (zero Registry edits).
- Summoning a directory or group uses `Reuse & Gather`: existing open `FolderWindowState` items matching the target directory are reused (preserving `DetachedBounds`, detaching cleanly from another group if needed) rather than duplicating.
- Summoning a group whose exact folders are already attached together focuses that group and keeps its bounds, layout and ratios; restoring a saved preset re-applies the preset's layout and ratios in place.

### Threading & Responsiveness

- Directory enumeration, file copy/move, Recycle Bin delete, thumbnail extraction, and debounced `FileSystemWatcher` notifications must not block the UI thread.

### Avalonia version

- `WindowHost.Sync()` makes the open windows match the coordinator. A `FolderPane` belongs to a folder and moves between windows, so history, selection and scroll position survive binding.
- Everything the user needs is on the title bar. Do not add function buttons inside the window.
- One click binds: after the bind button, a click anywhere on another folder window joins it. Escape stops.
- A macro stores the result of what was done while recording (folders, layout, places), not the clicks. Playing it again from one of its own windows closes what it opened and returns the rest to where it was.
- Keyboard focus must follow the selected row when the list refreshes.
- Drops are copied or moved by the app itself, which always answers "copied" to the source, so no other program deletes a file that failed to arrive.

## Generated files

Generated IDE/build/cache output must not be treated as source.

Expected ignored paths include:
- `.vs/`
- `bin/`
- `obj/`
- `publish/`
- `desktop/bin/`, `desktop/obj/`
- `legacy/**/bin/`
- `legacy/**/obj/`
- `__pycache__/`

`docs/images/*.gif` are films of the real app, made by `docs/make-demo.sh`. Make them again when the look of the windows changes.

## Verification priority

1. Independent `FolderWindow` creation and `DetachedBounds` tracking.
2. `Attach` preserves every member's `DetachedBounds` and hosts all panes in one `FolderGroupWindow`.
3. `DetachMember` and `DetachGroup` restore exact pre-attach `DetachedBounds` (and dissolve when `< 2` remain).
4. `SummonDirectory` and `SummonGroup` enforce `Reuse & Gather` without losing `DetachedBounds`.
5. Layout dimensions, splitter ratio clamping/reset, and atomic JSON state persistence/recovery.
6. Async directory enumeration, filtering/sorting, copy/move/rename/new-folder/cycle-guard, and debounced watching.
