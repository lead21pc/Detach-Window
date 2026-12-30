# FoldCall guide

[← Overview and demos](../README.md) · [Releases](https://github.com/lead21pc/FoldCall/releases)

How presets return folders, how to work across panes, and the details behind the features in the README.

- [Presets and going home](#call-them-send-them-home)
- [Binding and detaching](#point-at-the-window-skip-the-menu)
- [Working across panes](#work-in-a-group)
- [Open and Save dialogs](#save-from-any-program-into-your-folders)
- [Searching subfolders](#find-it-in-the-subfolders)
- [Styles](#three-styles-light-or-dark)
- [More file tools](#small-things-that-help)
- [Keyboard shortcuts](#keyboard-shortcuts)
- [Settings and your data](#settings-and-your-data)
- [Scope](#what-it-will-not-do)
- [Other platforms](#linux-and-macos)

## Call them. Send them home.

Make a preset for a job you do often. One press brings its folders, in the places you gave them. Press it again while you are working in them, and they go home.

To record a preset: press Record, open and arrange the folders you want, then press Record again and name it. You can also save a preset from an existing window.

Right click the preset and press the keys you want for it. They work from any program:

| When you press them | What happens |
|---|---|
| The folders are not there | they come |
| They are there, but covered | they come to the front, just as you left them |
| You are working in them | they go home, and you are back in the program you came from |

Going home means what it says. What the preset opened is closed. What was open before returns to its old place, even into the group it was taken from. Two presets can share a folder: it stays with the one you called last, and goes home only when neither needs it. Bind or detach a folder yourself, and it is yours: no preset moves it again.

FoldCall tells you when Windows or another program already uses those keys, and warns you before you take away something you need, like `Ctrl+C`.

## Point at the window. Skip the menu.

Press 🔗 on a title bar, then point at another folder window. The half under your mouse lights up: left, right, top or bottom. Click, and the folder goes there. Press detach, and they all go home.

Nothing to pick from a list, no layout to choose first: you build the shape by pointing. Or hold `Ctrl` and drag one folder window onto another.

## Work in a group

Every pane of a group has a number.

- **Move or copy across.** `Alt+2` moves what you chose to pane 2, and `Alt+Shift+2` copies it there.
- **Compare two folders.** `Ctrl+Shift+D`, or the right-click menu, compares a pane with another. What only one side has is selected there, so `Alt+Shift+2` copies it over, and the status line names the files of the same name with another size or date. It goes by name, size and date: two files it does not name may still differ inside. Only what is listed is compared, so a filter such as `*.pdf` narrows it down. To see what differs inside, the same menu opens the two folders in [WinMerge](https://winmerge.org/) when you have it, or the two files when one is chosen on each side.
- **Two panes that go together.** `Ctrl+Shift+L`, or the right-click menu, links a pane with another, from the folders they show now. Open `Month 2` on one side and the other goes to its own `Month 2`; where it has none, it stays and says which folder is missing, and the two line up again at the next month. Back, Forward and Up go along too, and either pane can lead. The number of each pane shows the link, such as `1 ↔ 2`. The link ends when you press the key again, a pane leaves the group or closes, or the group comes apart, and it is not kept for the next start.
- **One pane for a moment.** `F11` lets a pane fill the window, and `F11` again shows them all as they were. The other folders stay open and up to date meanwhile.

## Save from any program into your folders

Under the Save or Open dialog of another program, a strip lists the folders you have open in FoldCall and your presets. Click one and the dialog is there, with the file name it proposed. The key of a preset does the same while the dialog is in front. A preset of several folders goes to its first one, or to the one you choose for it in the settings, such as *Export*.

FoldCall does only what you could do yourself: it types the folder into the name box of the dialog, presses Open, and puts the name back.

## Find it in the subfolders

Type in the filter box of a folder, then press the button beside it, or `Ctrl+Shift+F`. FoldCall looks in that folder and every folder under it, and the list fills while it looks. A *Folder* column says where each one is, so two files of the same name are never mixed up. Open, copy, rename or delete what it found as in any folder; `Ctrl+Enter` goes to the folder it is in, with it selected, and `Alt+←` comes back.

- Words match any part of a name, and every word must match: `invoice 2026`.
- `*` and `?` stand for any text and one letter: `*.pdf` finds PDFs only.
- Hidden items are left out unless you show them. Folders it cannot read are counted and named in the status line, and the search goes on.
- It stops at 10,000 results: type more to narrow it down.

It looks only where you are, each time, so there is no index to build and nothing runs in the background. It reads names, not what is inside the files. Only the open folder is watched: what another program changes deeper down shows after `F5`.

## Three styles, light or dark

*Glass* is see-through, blurred or clear, with a slider. *Paper* is warm and quiet, with serif names and fine lines. *Ink* is flat and square, with strong lines and one bright colour. Every colour and size is in a small file you can change.

## Small things that help

- **How much it holds.** The status line adds up the size of the files you choose. The size of a folder is not counted, and the status says so.
- **It remembers.** Your windows are back the next time you start it. You can switch that off.
- **The title bar is yours.** Bind, record, settings and your presets sit there, and you choose which ones stay.
- **Everyday file work, the Windows way.** Copy and move with Windows' own progress and questions, `Ctrl+Z` to take it back, the right-click menu of Windows with `Shift`, an address bar you click step by step, This PC with your drives, and details, icons or a list as Explorer has them, one click on the title bar of the pane apart. Names with numbers go by the number, so `scan2` comes before `scan10`. A whole drive dropped or pasted into a folder is copied only after you say so. A right click on Back or Forward lists the folders that way, to go straight to one.
- **Room for long names.** In list view, columns grow to fit the full file name and extension, within the width of the pane. Widening the window reveals more of a long name; `…` is used only while there is not enough room.
- **Names to paste.** *Copy Name* in the right-click menu copies the names of the chosen items, one a line, in the order the list shows. For items found in the subfolders it becomes *Copy Relative Path* and copies their way from the folder you searched, such as `Client A\Invoice.pdf`, so two files of one name stay apart.
- **Go to another folder.** `Ctrl+G`, or the button beside Up, opens a panel over the pane. *Go to an open pane* brings that pane forward as it is, with what you chose in it; *Visited in this pane* lists where this pane has been; *Browse other folders...* opens a tree from the folder above, where an arrow only opens a branch and a name takes the pane there. Nothing else moves, and the panel closes once you are there.
- **Gather, then copy.** *Add to the collection* in the right-click menu keeps the chosen files in a list, from any window, also files found in the subfolders or picked out by comparing. *Copy the collection here* in the menu of the folder you want them in shows that folder in full and every file with the folder it is in, and copies them all at once, as one step for `Ctrl+Z`. Files of one name all arrive, the later ones with a new name, and nothing there is replaced. What arrived leaves the list; a file that did not stays in it with the reason, so copying again tries only what is missing. It takes files only, copies and never moves, and is forgotten when FoldCall exits.
- **Tidy up in one go.** *Put into a new folder...* in the right-click menu asks a name and moves the chosen items into that new folder beside them; one `Ctrl+Z` brings them back and removes the folder if nothing else went into it. *Paste into 'folder'* pastes the files you copied into the one folder you chose, without opening it; `Ctrl+V` still pastes into the folder you are in. *Paste as a file...* saves copied text as a `.txt` file, or a picture such as a screenshot as a `.png` file, under the name you give.
- **Told as it went.** After a copy or move the status counts what arrived, what was skipped, stopped or failed, and a folder that arrived only in part is named with where it is. A file that Windows gave another name, because its own was taken, is named with the new one, a folder that went into a folder of its name that was there is said to have gone into it, and what arrived in the folder you are in is chosen.
- **What `Ctrl+Z` takes back.** Only what the step made and what is still as it was made: a file that was changed or put in the place of a copy since, or anything that came into a copied or new folder later, stays where it is, and the status says how much stayed. A folder merged into one that was there, a file that replaced another, and a move to another drive that stopped half way cannot be taken back in full; the status says so right away, so that `Ctrl+Z` is not pressed for it and takes back the step before instead.
- **Rename many at once.** Select several files and press `F2`: number them with a pattern such as `HD##` (HD01, HD02, in the order the list shows, or from any number you choose, 0 too), or find and replace a piece of text, capitals counted. Each file is shown with the name it will get before anything changes, the extension always stays, and nothing is put over another file. One `Ctrl+Z` takes the whole batch back.
- **Who holds it.** When Windows will not rename a file or folder because a program has it open, FoldCall says which program, and for a folder what it holds inside, such as a terminal standing in a subfolder. *Who is using this?* in the right-click menu asks the same before you try, with *Check again* once the program lets go. It only looks; closing is up to you. Programs of another user or running as administrator cannot be seen.
- **English or Vietnamese.** It speaks the language of Windows when it knows it, and you can choose another in the settings. A translation is one small file you can change, or copy to add a language.
- **Shown from Everything.** Started with the path of a file, FoldCall opens the folder it is in with that file chosen, also when it is already running. To have *Open Path* of [Everything](https://www.voidtools.com/) show results in FoldCall, set its command in Everything's *Tools → Options → Context Menu* to `$exec("C:\Programs\FoldCall\FoldCall.exe" "%1")`, with the place of your `FoldCall.exe`. FoldCall keeps no index of its own.
- **Where you are.** A folder you call comes to the virtual desktop and the screen you work on.
- **Out of the way.** Close the last window and it waits in the tray. Starting at sign-in and opening with `Win+E` are there if you want them, off until you switch them on.
- **Private.** No account, no telemetry, nothing leaves your computer.

The Windows undo safeguards and remaining limits are documented in the [undo verification report](undo-safety-verification.md).

## Keyboard shortcuts

These are the keys FoldCall comes with. **Settings → Change keys...** shows every key in one table, the keys of your presets too: click a key to press another one instead, right click to take it away. A key that already does something is refused, with the reason.

Global keys and the keys of presets work only while FoldCall runs. To have it ready after you sign in, switch on *Start in the tray when signing in* in **Settings → System**.

| Shortcut | Action |
|---|---|
| `Enter` / Double-click | Open selected folder or launch file |
| `Backspace` / `Alt+Up` | Go to parent folder (above a drive is This PC) |
| `Alt+Left` / `Alt+Right`, mouse side buttons | Back / Forward; right click on the buttons for the list |
| `Ctrl+L` / `Alt+D` / `F4` | Type a path; `Tab` completes it |
| `Ctrl+F` / `F3` | Filter |
| `Ctrl+Shift+F` | Search the subfolders too |
| `Ctrl+Enter` | Go to the folder a found item is in |
| Type a name | Jump to it |
| `F5` | Refresh folder |
| `F2` | Rename selected item; several files at once, with a preview |
| `Delete` | Delete to Recycle Bin (or prompt on removable/network drives) |
| `Ctrl+A` | Select all |
| `Ctrl+C` / `Ctrl+X` / `Ctrl+V` | Copy / Cut / Paste |
| `Ctrl+Shift+N` | Create new folder |
| `Ctrl+Shift+T` | Open the folder you closed last, where it was |
| `Ctrl+G` | Go to another folder: an open pane, a folder this pane visited, or the tree |
| `Alt+1` … `Alt+9` | In a group: move the selection to that pane (`Alt+Shift` copies) |
| `Ctrl+Shift+D` | In a group: compare with another pane |
| `Ctrl+Shift+L` | In a group: let this pane and another go together, or alone again |
| `F11` | In a group: let this pane fill the window, or show all again |
| `Ctrl+Z` | Undo the latest copy, move, rename, new folder or delete |
| `Alt+Enter` | Properties |
| `Shift` + right click | The right-click menu of Windows, with what other programs add |


## Settings and your data

- Settings live in one file on your computer, `state.json`, in `%LOCALAPPDATA%\FoldCall`.
- **Your own colours and sizes:** every style is a small file in `styles` beside `state.json`. **Settings → Edit colours and sizes** opens it; save, and every window changes at once. Leave out what you do not change. A mistake is named in the settings, and the style looks as it came until it is fixed.
- **Languages:** every language is a file in `languages` beside `state.json`, such as `vi.json`, with each English text and what to show instead. **Settings → Edit the translation** opens it; the change shows at the next start. A text that is left out stays in English. A new file named after a language code, such as `de.json`, adds that language to the settings.
- **Portable:** put an empty file named `portable` (or `portable.txt`) next to `FoldCall.exe`, and everything is kept in a `data` folder beside it instead, as on a USB stick.
- Windows does not pass `Win+E` on while a window that runs as administrator has the focus.

## What it will not do

- **Hook into Explorer or other programs.** That is how tab add-ons break after updates. With an Open or Save dialog it only does what you could do yourself, when you click: type the folder into its name box.
- **Tabs, a folder tree that stays beside the list, cloud sync or plugins.** Each would make it a file manager like the others, only worse. The tree of *Go to another folder* opens only when asked and closes once you are there.
- **Change your system for good.** Nothing is written to the Windows Registry, and Explorer stays exactly as it is.

## Linux and macOS

FoldCall is made and tested for Windows, and only Windows is supported. The code also builds on Linux (X11 or XWayland) and macOS, and the rules without the windows are tested on Linux, but nobody uses it there and nothing else is checked.

- **Linux:** a package is attached to each release. The build starts it once; nobody tries it by hand.
- **macOS:** there is no package. You can [build it yourself](../README.md#build-it-yourself), or make a package on a Mac with `packaging/package.sh osx-arm64`.

On both, `Win+E`, holding `Ctrl` to drag a window onto another, and the strip under Open and Save dialogs are missing, and the keys of presets do not work in a native Wayland session. Fixes that keep Windows as it is are welcome.
