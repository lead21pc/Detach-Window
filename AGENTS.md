# FoldCall

Called FolderWorkspace (repository Detach-Window) until version 0.3.

## Purpose

FoldCall is a single-user, local desktop utility for managing independent app-owned folder windows that can be temporarily attached into a unified workspace group and detached back to their original desktop geometry.

It is not:
- a SaaS product
- a multi-user product
- a shell replacement or a competitor to established file managers (no tabs, permanent folder tree, search index, preview, sync; a temporary tree opened on demand to go somewhere is allowed, see the panel for going to another folder)
- a shell extension framework or plugin ecosystem (Windows' own right-click menu is shown as it is, never extended)
- a cloud sync tool

Do not design for those use cases unless explicitly requested.

## Technology constraints

C#, Avalonia 12, `.NET 10 LTS`. The app is made for Windows; it also builds and runs on Linux (X11 or XWayland) and macOS, where fixes come from contributors.

**Windows only, by the owner's decision.** Do no work for macOS or Linux: no features, fixes, packages, tests or CI repairs for them, and do not wait for their jobs or let them block a merge or a release. Their code stays as it is, and a change for Windows must not break it on purpose. CI runs the core tests on Windows and Linux and everything else on Windows only; releases have a Linux package and none for macOS. Do not add macOS jobs or desktop tests of other systems back.

- `Core/` holds the rules without any UI, `Interop/` the Windows calls, `desktop/` the app.
- What differs per system goes into `desktop/Platform/` or `Interop/`, never into `Core/` beyond path rules and opening files.
- Do not migrate UI framework or runtime without explicit approval.
- Avoid adding external dependencies when platform APIs already provide the required functionality.
- Do not control foreign `explorer.exe` `CabinetWClass` HWNDs to emulate grouping.

## Behavioral invariants

### Independent Windows & Detached Bounds

- Each `FolderWindowState` owns an `Id`, `Directory`, and `DetachedBounds`.
- `DetachedBounds` is updated only while the window is independent (`GroupId == null`).
- Attaching, resizing, splitting, or changing the shape inside a `FolderGroupWindow` must never overwrite any member's `DetachedBounds`.

### Attach & Detach

- Two or more `FolderWindowState` items can be attached into a single `FolderGroupWindow` (one real window, so its panes always stay together).
- `Detach` (individual pane or `Detach All`) returns each detached window to its exact pre-attach `DetachedBounds`.
- Detaching or closing a member that leaves fewer than 2 remaining members in a group dissolves the group and restores the last remaining window to its `DetachedBounds`.

### Shape of a group

- `PaneLayout` is a tree: every part is a pane or is divided into columns or rows of parts. Its panes, depth first, are `FolderGroupState.MemberIds` in order. There are never holes.
- A pane never gets less than `PaneLayout.MinSize` (15 %) of the part it is in. A `PaneSplitter` moves only the two parts beside it.
- Binding goes by direction: the half of the window or pane under the mouse lights up, and a click puts the folders there. The middle leaves it to the app. No zone editor.

### Presets

- Recorded arrangements, saved groups and saved folders are all a `Preset`. It stores the result (folders, shape, places), never the clicks. A key belongs to a preset.
- Calling reuses open windows (`Reuse & Gather`), keeping `DetachedBounds`. One meaning of sending home, in `WorkspaceCoordinator.TakeBack`, proven by the core tests "Presets sharing folders ..." and the ones after it:
  - Every called preset is a layer on the folders it uses (`CalledPreset`, `CalledWindow`); a folder sits where the latest of them put it. Sending one home takes its layer away: the folder goes to the preset below, stays put if this one was not on top, and with no layer left goes home.
  - Home (`FolderHome`) is noted when the first preset starts using a folder and kept until it is home again: a later call never moves it. A call that opened the folder closes it; a group a call took folders from (`HomeGroup`) is bound again exactly, with its id, once all of it is free, never in part.
  - Moving, resizing and reshaping a called window do not stay. Binding or detaching by the user (`Attach`, `Join`, `DetachMember`, `DetachGroup`) frees the folders on both sides, the rest of a group included, from the presets called then, and forgets their homes (`Forget`). Internal changes use `Bind`, `Detach`, `Dissolve`, `Close`, which do not.
  - Folder and group windows minimised before the call are minimised again (`SentHome.Minimise`). Sending home never opens a window; `WindowOpened` and `WindowClosed` let tests see that.
  - Calls saved before 0.4.2 (`OldCall`) cannot be sent home exactly; they are let go once, with a note (`LetGo`), and nothing moves.
- Pressed while its folders are in use, a preset sends them home and the focus returns to the program used before (Windows only). While they are covered, it only brings them to the front as they are. The first press after recording sends home what was recorded; a preset saved from a window has that window as its home, so pressing it there only steps aside.
- On an Open or Save dialog, a preset's key and its button on the strip go to `Preset.DialogTarget()`: the folder chosen in the settings (`DialogFolder`) while the preset has it, else its first.
- `Shortcut.Judge` decides whether a key is fine, doubtful (the user must insist) or impossible. Windows refuses only keys that another program has registered, never those that programs use by themselves, such as Ctrl+C.
- Settings of versions before 0.3 are converted by `OldSettings`, once.

### System

- Global hotkeys use `RegisterHotKey` on Windows, `XGrabKey` on X11 and Carbon hotkeys on macOS. A native Wayland session has none, and the app says so.
- `Win+E` interception (`WH_KEYBOARD_LL`) and starting at sign-in (a `.lnk` in the Startup folder) are opt-in, without Registry edits. The hook is removed when switched off and on exit.
- One instance runs per user and lives in the tray; later starts hand their folder over through a named pipe. A path given at the start may be a file (`StartupArgs.Place`): its folder opens or comes forward as a folder would, and the file is chosen once the list has it, so that Everything's *Open Path* can point at FoldCall. FoldCall never indexes or asks Everything itself.
- The windows are remembered for the next start (`RememberWindows`, on by default). Started with `--tray`, they stay asleep in the coordinator until somebody asks for a window, and are saved all the same.

### Threading & Responsiveness

- Directory enumeration, file copy/move, Recycle Bin delete, thumbnail extraction, and debounced `FileSystemWatcher` notifications must not block the UI thread.

### User interface

- `WindowHost.Sync()` makes the open windows match the coordinator. A `FolderPane` belongs to a folder and moves between windows, so history, selection and scroll position survive binding.
- Everything the user needs is on the title bar. Do not add function buttons inside the window. The one exception, by the owner's choice, is the button beside the filter that searches the subfolders.
- One click binds: after the bind button, a click on another folder window puts the folders there. Escape stops.
- Keyboard focus must follow the selected row when the list refreshes.
- Drops are copied or moved by the app itself, which always answers "copied" to the source, so no other program deletes a file that failed to arrive.
- On Windows, copy and move go through Windows' own file operation `IFileOperation` (`Interop/ShellFileOperation.cs`, on an STA thread of its own), so the user gets Windows' progress window and its question about taken names; taking a move back uses `SHFileOperation` (`ShellInterop.Transfer`).
- A copy or move tells each source by what Windows reported for it (`TransferredItem`, `MissedItem`): arrived whole, only in part, skipped, stopped, failed, gone or refused before it began, and the name Windows gave an item whose own was taken. A move within one drive is reported as `COPYENGINE_S_DONT_PROCESS_CHILDREN` with the path it went to, and that path is taken, never guessed from the old name; only a source Windows says nothing about is judged by what is there. A folder merged into one of its name that was there (`COPYENGINE_S_MERGE`) arrived and is chosen, but is `Merged` and never in a step for Ctrl+Z. A skip does not stop the work: only a cancel tells that it was stopped. Windows reports a folder as made before it copies what is inside, so a folder in which something was skipped or failed, or in which the work was stopped (`Sink.Current`), is in both lists: it stays for Ctrl+Z, is named with where it is, and is never counted as copied. Skipping and stopping are only counted; failures are named. What arrives in the folder a pane shows is chosen there.
- Every copy, move, rename, new folder and delete is pushed to `WindowHost.History`; Ctrl+Z takes back the latest one in any window. Undo touches only what the step made: never a file it replaced. A step that made items (`CreatedStep`) notes right after it each item and all inside a folder, with the size and times of its files (`ItemMark`); Ctrl+Z sends to the bin only what is still so (`UndoHistory.Unchanged`), removes the folders it made only once they are empty, and keeps and tells what was added, changed or replaced since. A target that could not be read before a copy or move gives no step. When the work changed files that its step does not hold all of (a merge, a replace, a move to another drive stopped half way), the report says that Ctrl+Z cannot take it back, or only part of it.
- The only thing done in another program is in its Open or Save dialog, on a click or a preset key: the folder is typed into its file name box, Open is pressed, and the name that was there is put back (`FileDialogs`, `DialogStrip`). The strip never takes the keyboard (`WS_EX_NOACTIVATE`).
- Virtual desktops go only through the documented `IVirtualDesktopManager`: a called window of the app is moved to the desktop the user is on before it is shown. Never make, switch or name desktops.
- File work of the windows (copy, move, rename, new folder, delete, Ctrl+Z) lives in `Core/FileActions.cs`, behind `IFileShell`; a pane only asks the user and shows the `FileReport`. An undo step holds exactly what the operation reported it made (`TransferredItem`), never what a folder listing shows afterwards: another program may write there meanwhile. Test new file work in the core tests with a shell of their own.
- The collection (`Core/FileCollection.cs`, `FileActions.CopyCollectedAsync`, `desktop/UI/CollectionDialog.cs`) is one list in `WindowHost.Collection` for all windows, by full path, so found and compared items can be added. It lives for the run only, is never saved and is not on the clipboard. Files only: a selection with a folder is told and adds nothing; a file is in it once. It is copied only, never moved, into the folder of the pane whose menu was used, after a look that names that folder in full and each file with its folder; files that are gone are marked there and not copied. The copy always keeps both (`keepBoth`, `FOF_RENAMEONCOLLISION`): no question, nothing replaced. It is one step for Ctrl+Z. Afterwards each file that arrived leaves the list and each that did not stays with why, from what Windows reported for that source (`MissedItem`: gone, skipped, stopped, refused), never from its messages.
- Copying or moving a drive root (`PathResolver.IsDriveRoot`), by dropping, pasting or Alt with a number, asks first in `FolderPane.TransferAsync`, naming the drive and the folder; a drive meant to be copied still can be.
- Renaming several items at once (`Core/BatchRename.cs`, `FileActions.RenameManyAsync`, `desktop/UI/BatchRenameDialog.cs`) takes files only: with a folder in the selection it says so and opens nothing, and one item keeps the single rename. The table of paths and new names is taken in the order shown when the preview opens and renamed exactly so. Numbering is one sequence over all of it, across folders; find and replace is exact text, capitals counted, and the extension always stays. A name that Windows refuses or would change (a dot or space at the end, CON and the other device names), two files to one name in one folder (`PathResolver.Comparer`) or a name held by an item outside the batch stops Apply. Nothing is ever put over an item: `IFileShell.MoveFile` refuses a taken name, also one that came up after the preview. Renames that depend on each other (a chain, a cycle through a `.rename_` name in the same folder) succeed or are put back together, the others go on, and a file that could not be put back is named with where it is now. One `RenamedManyStep` holds exactly what moved; one Ctrl+Z takes it back the same way and leaves alone an item that took an old name meanwhile. A batch that changed nothing adds no step.
- When Windows refuses a rename (or its Ctrl+Z) as it does for an item in use, the error names the programs that hold the item or, for a folder, anything inside it (`IFileShell.WhoUsesAsync`, `Interop/ItemUsers.cs`, ported from File Locksmith of PowerToys under its MIT licence, which stays in that file). It only reads the handle table of the system: it never closes a handle or stops a program, and it adds nothing when it finds nobody. *Who is using this?* (`desktop/UI/ItemUsersDialog.cs`) asks the same for one chosen item when the user wants, with *Check again*; it shows only its latest check and says that this check found nobody, never that nobody holds the item.
- Saving goes through `StateSaver`: a failed save is told in the windows once, and on exit in a message, never swallowed.
- Every text a user reads goes through `Texts.Tr("English text", values)` (or `{ui:Tr 'Text'}` in XAML), with `{0}` for values, never an interpolated `$"..."`. Add its Vietnamese to `languages/vi.json` in the same change: a core test fails for a text without one, and for one the app no longer uses. Names of controls, ids saved in `state.json` and trace lines stay English and are not translated.
- Keys inside FoldCall's windows go through `KeyTable` (Settings → Change keys...), never a fixed `Key` in a handler. No key does two things: not two actions, not an action and a preset, not an action and Alt with a number. A preset's key that an action uses is doubtful, not impossible. Only what the user changed is saved, as text such as `Ctrl+L`.
- Ctrl+Shift+T reopens folders closed by the user in this run, latest first, at their place. Closing by a preset going home does not count.
- A file named `portable` next to the app moves all data to `data` beside it (`WorkspaceStorage.PortableDirectory`).
- The look comes from a style, Glass, Paper or Ink (`LookStyle`, `Looks`): colours, corners, sizes and fonts are resources filled from `styles/<name>.json`, which the user may edit; what a file leaves out comes from the defaults, and a broken file gives the defaults and is reported, never rewritten. Write colours, corners and font sizes in new UI as `DynamicResource` from the style, not as fixed values. What is drawn differently per style goes in `App.axaml` under `Window.paper` or `Window.ink`. Only Glass is see-through.
- Searching the subfolders (`Core/FolderSearch.cs`, `desktop/UI/PaneSearch.cs`) looks only below the open folder, never This PC: no index, no service in the background, no search inside files. It skips hidden items unless they are shown, does not go into links or junctions, and counts and names the folders it cannot read instead of passing over them (`IgnoreInaccessible` stays off). The filter and the search read words, `*` and `?` the same way (`SearchQuery`).
- Every search has its number in `PaneSearch`; what an older one finds or reports after a newer one started is dropped. Cancelling only saves work: never rely on it for what is shown.
- Found items live in other folders than the open one. Work on them goes by each item's `FullPath`, and Windows' menu and Properties get the folder the items are really in: items of several folders are refused there with a message, never passed with the open folder. `ShellMenu` checks this too.
- Comparing two panes (`Core/FolderComparison.cs`) reads only what both list, by name, size and date (two seconds apart is the same date; a folder goes by its name only). It selects in each pane what the other lacks and never copies, and it never says that two files are the same: that would take reading them.
- What is inside two folders or two files is left to WinMerge (`Interop/WinMerge.cs`), only when the user has it (App Paths or its usual folders): the menu of a pane in a group opens the two open folders with `/r`, or the two files when exactly one file is chosen on each side. FoldCall never installs or requires it and never compares contents itself.
- *Put into a new folder...* (`FileActions.MoveIntoNewFolderAsync`) takes items of one folder only, asks the name and refuses one that is taken or that Windows would change before anything is made. It moves with Windows' file operation; one `IntoNewFolderStep` brings home what moved and removes the folder only while it is empty, never with what another program put there. A move that moved nothing removes the folder again and adds no step.
- *Paste into '<folder>'* shows only when exactly one folder is chosen and the clipboard holds files (`ShellInterop.ClipboardHasFiles`, asked without opening the clipboard); `KeyTable.PasteInto` has no key by default. Ctrl+V always pastes into the folder shown.
- *Paste as a file...* (`FileActions.CreateFileAsync`) saves the text on the clipboard as UTF-8, or else its picture as PNG, in the folder shown, under a name the user confirms; the file is made only if the name is free at that moment (`FileMode.CreateNew`), and it is one `CreatedStep`. It never changes Ctrl+V.
- Each pane has its own Back and Forward (`Core/PaneHistory.cs`). The place in the history moves at the press, not when the folder has been read, so quick presses add up and a folder chosen in the list of Back or Forward (a right click on the button) is reached in one go; a folder that turns out to be gone is left out and the pane stays where it is. The pane shows the folder last reached, never one that is still being looked for.
- *Copy Name* copies the names of the chosen items in the order shown, one a line; for found items it is *Copy Relative Path*, with their way from the folder searched (`FileEntry.Within`), never the path above it. It has no key and no setting.
- Two panes of a group may go together (`Core/PaneLink.cs`, `WindowHost.Link`). The folders open when they were linked are the anchors and never move: when the user takes one pane to `anchor\way`, the other goes to `its anchor\way` if that folder is there, else it stays and the missing path is told in the status, never as an error. Back and Forward go along by where the leading pane arrived, not by the other pane's history. Only what the user did leads (`NavigateAsync(byUser)`), so the panes never send each other back and forth. A link is never saved and ends when the panes are no longer in one group.
- A pane may fill its group window for a while (`GroupWindow.Zoom`). Only the view changes: the shape, the sizes and the other panes stay, and any change of the group shows all panes again. It is never saved.
- The status adds up the size of the chosen files (`FileOperationService.DescribeSelection`) from what the list already knows; chosen folders are named apart and never gone through.
- The panel for going to another folder (`desktop/UI/JumpPanel.cs`, `Core/FolderTree.cs`, `KeyTable.Jump`, Ctrl+G and the button beside Up) is a popup over the list of the pane that opened it, tied to that pane, never a permanent tree or a part of the layout: it changes no shape, place or `DetachedBounds` and nothing of it is saved. *Go to an open pane* only brings that pane's window forward with the keyboard in it (`WindowHost.GoToPane`), never navigating the pane that opened the panel. *Visited in this pane* is that pane's own history, each folder once. *Browse other folders...* alone shows the tree, from the folder above the current one; a branch is read off the UI thread only when it is opened, a branch that cannot be read says why with *Try again*. Only choosing a folder's name navigates, by `NavigateAsync(byUser)` as the address bar does, so a linked pane follows by its anchors; the panel closes once the pane is there, or with Escape or a click outside.
- `PathResolver.ThisPc` lists the drives. It is above every drive on Windows, and nothing can be pasted or dropped there.

## Generated files

Generated IDE/build/cache output must not be treated as source.

Expected ignored paths include:
- `.vs/`
- `bin/`
- `obj/`
- `publish/`
- `desktop/bin/`, `desktop/obj/`
- `__pycache__/`

`docs/images/*.gif` are films of the real app, made by `docs/make-demo.ps1` on a Windows machine of GitHub (the workflow *Demo films*, started by pushing a branch `demo/<anything>`), never on a computer of a person, whose screen could show in them. Make them again when the look of the windows changes, and look at every film before committing it.

## Verification priority

1. Independent `FolderWindow` creation and `DetachedBounds` tracking.
2. `Attach` preserves every member's `DetachedBounds` and hosts all panes in one `FolderGroupWindow`.
3. `DetachMember` and `DetachGroup` restore exact pre-attach `DetachedBounds` (and dissolve when `< 2` remain).
4. `SummonDirectory` and `Call` reuse open windows, and `TakeBack` follows the layers of the presets that share folders and restores every place and group.
5. `PaneLayout` without holes, and atomic JSON state persistence/recovery including the conversion of old settings.
6. Async directory enumeration, filtering/sorting, copy/move/rename/new-folder/cycle-guard, and debounced watching.
7. Search in the subfolders: what it finds and leaves out, unreadable folders, that only the latest search is shown, and that found items of the same name in different folders are never mixed up.
