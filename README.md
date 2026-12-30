<h1 align="center">FoldCall</h1>

<p align="center"><b>Folders that come when you call, and go home when you're done.</b></p>

<p align="center">
  <a href="https://github.com/lead21pc/FoldCall/actions/workflows/ci.yml"><img src="https://github.com/lead21pc/FoldCall/actions/workflows/ci.yml/badge.svg?branch=master" alt="CI"></a>
  <a href="https://github.com/lead21pc/FoldCall/releases/latest"><img src="https://img.shields.io/github/v/release/lead21pc/FoldCall?color=4c6da3" alt="Latest release"></a>
  <img src="https://img.shields.io/badge/made%20for-Windows%2010%20%7C%2011-4c6da3" alt="Made for Windows 10 and 11">
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-8a7fa6" alt="MIT license"></a>
</p>

<p align="center">
  <a href="#install">Install</a> ·
  <a href="#features">Features</a> ·
  <a href="#keyboard-shortcuts">Keyboard shortcuts</a> ·
  <a href="CONTRIBUTING.md">Contributing</a> ·
  <a href="https://github.com/lead21pc/FoldCall/releases">Changelog</a>
</p>

<img src="docs/images/story.gif" width="100%" alt="Ctrl+Alt+F brings the folders Footage and Music of a film side by side. Ctrl+Alt+F again: they go home, and the windows Road trip and Export stay where they were.">

FoldCall does one thing. It is for people who work in the same few folders, job after job: the footage and the music of a film, the source and the build of a program, the scans and the invoices of a month.

You know the routine. Open four folders, drag them around until you can see them all, lose them under other windows, and do it all again tomorrow. FoldCall remembers the arrangement, brings it with one key, and puts everything back when you are done.

## Contents

- [Is it for you?](#is-it-for-you)
- [Install](#install)
- [Features](#features)
- [What it will not do](#what-it-will-not-do)
- [Keyboard shortcuts](#keyboard-shortcuts)
- [Settings and your data](#settings-and-your-data)
- [Linux and macOS](#linux-and-macos)
- [Contributing](#contributing)
- [Acknowledgements](#acknowledgements)
- [License](#license)

## Is it for you?

**Yes, if** you open the same groups of folders again and again, you like your windows where you put them, and you would rather press a key than look for a menu.

**No, if** you want a file manager to live in, with tabs, a folder tree always beside the list, a search index of the whole computer or a preview pane. [Directory Opus](https://www.gpsoft.com.au), [Total Commander](https://www.ghisler.com) and [Files](https://files.community) do that well, and FoldCall does not try to beat them at it.

### Why not just use…

| | What it does well | Why it is not this |
|---|---|---|
| **Tabs in File Explorer** | Many folders in one window | A tab does not know which folders belong to a job, and it does not take you back to where you were. |
| **Snap layouts, FancyZones** | Put any window into a zone | They place windows. Opening the right folders, and closing them again, is still your work. |
| **PowerToys Workspaces** | Start a whole desk of apps in their places | It sets up your day. FoldCall works smaller: a few folders that come and go many times a day, while your other programs stay where they are. |
| **QTTabBar, Groupy** | Tabs and groups inside Explorer | They work by reaching into Explorer, so a Windows update can [break them](https://github.com/indiff/qttabbar/issues/431) or make Explorer [hang](https://forums.stardock.com/486710/reply/3703647). FoldCall never touches Explorer. |

FoldCall opens its own windows, so nothing it does depends on how Explorer works this month.

## Install

**[Download the latest version](https://github.com/lead21pc/FoldCall/releases/latest)** for Windows 10 or 11 (x64), unpack it and start `FoldCall.exe`. There is nothing else to install: .NET comes inside.

The app is not signed with a paid certificate, so Windows asks once whether you trust it: choose *More info*, then *Run anyway*.

To update, exit FoldCall from its tray icon and unpack the new version over the old one. Your presets and settings are kept.

> **Coming from FolderWorkspace?** That was the name until version 0.3. Exit the old app from its tray icon, then start FoldCall. It takes over your presets, keys and settings.

### Build it yourself

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```bash
git clone https://github.com/lead21pc/FoldCall.git
```

```bash
dotnet run -c Release --project FoldCall/desktop/FoldCall.Desktop.csproj
```

How to run the tests and make a package is in [docs/development.md](docs/development.md).

## Features

### Call them. Send them home.

Make a preset for a job you do often. One press brings its folders, in the places you gave them. Press it again, and they leave.

<img src="docs/images/button.gif" width="100%" alt="The button 'Cut the film' brings three folders into place. Pressed again, it sends them away.">

You don't set this up in a form. You **show** it once:

<img src="docs/images/record.svg" width="100%" alt="1. Press record. 2. Arrange your folders. 3. Press record again: the arrangement is now a button, and you can name it.">

Then right click the preset and press the keys you want for it. They work from any program:

| When you press them | What happens |
|---|---|
| The folders are not there | they come |
| They are there, but covered | they come to the front, just as you left them |
| You are working in them | they go home, and you are back in the program you came from |

Going home means what it says. What the preset opened is closed. What was open before returns to its old place, even into the group it was taken from. Two presets can share a folder: it stays with the one you called last, and goes home only when neither needs it. Bind or detach a folder yourself, and it is yours: no preset moves it again.

FoldCall tells you when Windows or another program already uses those keys, and warns you before you take away something you need, like `Ctrl+C`.

### Point at the window. Skip the menu.

Press 🔗 on a title bar, then point at another folder window. The half under your mouse lights up: left, right, top or bottom. Click, and the folder goes there. Press detach, and they all go home.

<img src="docs/images/bind.gif" width="100%" alt="Three clicks join four folder windows into one, each on the side that lit up. One click on detach sends all four back to where they were.">

Nothing to pick from a list, no layout to choose first: you build the shape by pointing. Or hold `Ctrl` and drag one folder window onto another.

### Work in a group

Every pane of a group has a number.

- **Move or copy across.** `Alt+2` moves what you chose to pane 2, and `Alt+Shift+2` copies it there.
- **Compare two folders.** `Ctrl+Shift+D`, or the right-click menu, compares a pane with another. What only one side has is selected there, so `Alt+Shift+2` copies it over, and the status line names the files of the same name with another size or date. It goes by name, size and date: two files it does not name may still differ inside. Only what is listed is compared, so a filter such as `*.pdf` narrows it down. To see what differs inside, the same menu opens the two folders in [WinMerge](https://winmerge.org/) when you have it, or the two files when one is chosen on each side.
- **Two panes that go together.** `Ctrl+Shift+L`, or the right-click menu, links a pane with another, from the folders they show now. Open `Month 2` on one side and the other goes to its own `Month 2`; where it has none, it stays and says which folder is missing, and the two line up again at the next month. Back, Forward and Up go along too, and either pane can lead. The number of each pane shows the link, such as `1 ↔ 2`. The link ends when you press the key again, a pane leaves the group or closes, or the group comes apart, and it is not kept for the next start.
- **One pane for a moment.** `F11` lets a pane fill the window, and `F11` again shows them all as they were. The other folders stay open and up to date meanwhile.

### Save from any program into your folders

Under the Save or Open dialog of another program, a strip lists the folders you have open in FoldCall and your presets. Click one and the dialog is there, with the file name it proposed. The key of a preset does the same while the dialog is in front. A preset of several folders goes to its first one, or to the one you choose for it in the settings, such as *Export*.

FoldCall does only what you could do yourself: it types the folder into the name box of the dialog, presses Open, and puts the name back.

### Find it in the subfolders

Type in the filter box of a folder, then press the button beside it, or `Ctrl+Shift+F`. FoldCall looks in that folder and every folder under it, and the list fills while it looks. A *Folder* column says where each one is, so two files of the same name are never mixed up. Open, copy, rename or delete what it found as in any folder; `Ctrl+Enter` goes to the folder it is in, with it selected, and `Alt+←` comes back.

- Words match any part of a name, and every word must match: `invoice 2026`.
- `*` and `?` stand for any text and one letter: `*.pdf` finds PDFs only.
- Hidden items are left out unless you show them. Folders it cannot read are counted and named in the status line, and the search goes on.
- It stops at 10,000 results: type more to narrow it down.

It looks only where you are, each time, so there is no index to build and nothing runs in the background. It reads names, not what is inside the files. Only the open folder is watched: what another program changes deeper down shows after `F5`.

### Three styles, light or dark

*Glass* is see-through, blurred or clear, with a slider. *Paper* is warm and quiet, with serif names and fine lines. *Ink* is flat and square, with strong lines and one bright colour. Every colour and size is in a small file you can change.

<img src="docs/images/styles.png" width="100%" alt="The same group of two folders in six looks: Glass, Paper and Ink, each light and dark.">

### Small things that help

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

## What it will not do

- **Hook into Explorer or other programs.** That is how tab add-ons break after updates. With an Open or Save dialog it only does what you could do yourself, when you click: type the folder into its name box.
- **Tabs, a folder tree that stays beside the list, cloud sync or plugins.** Each would make it a file manager like the others, only worse. The tree of *Go to another folder* opens only when asked and closes once you are there.
- **Change your system for good.** Nothing is written to the Windows Registry, and Explorer stays exactly as it is.

## Keyboard shortcuts

These are the keys FoldCall comes with. **Settings → Change keys...** shows every key in one table, the keys of your presets too: click a key to press another one instead, right click to take it away. A key that already does something is refused, with the reason.

Global keys and the keys of presets work only while FoldCall runs. To have it ready after you sign in, switch on *Start in the tray when signing in* in **Settings → System**.

<details>
<summary><b>All keys</b></summary>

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

</details>

## Settings and your data

- Settings live in one file on your computer, `state.json`, in `%LOCALAPPDATA%\FoldCall`.
- **Your own colours and sizes:** every style is a small file in `styles` beside `state.json`. **Settings → Edit colours and sizes** opens it; save, and every window changes at once. Leave out what you do not change. A mistake is named in the settings, and the style looks as it came until it is fixed.
- **Languages:** every language is a file in `languages` beside `state.json`, such as `vi.json`, with each English text and what to show instead. **Settings → Edit the translation** opens it; the change shows at the next start. A text that is left out stays in English. A new file named after a language code, such as `de.json`, adds that language to the settings.
- **Portable:** put an empty file named `portable` (or `portable.txt`) next to `FoldCall.exe`, and everything is kept in a `data` folder beside it instead, as on a USB stick.
- Windows does not pass `Win+E` on while a window that runs as administrator has the focus.

## Linux and macOS

FoldCall is made and tested for Windows, and only Windows is supported. The code also builds on Linux (X11 or XWayland) and macOS, and the rules without the windows are tested on Linux, but nobody uses it there and nothing else is checked.

- **Linux:** a package is attached to each release. The build starts it once; nobody tries it by hand.
- **macOS:** there is no package. You can [build it yourself](#build-it-yourself), or make a package on a Mac with `packaging/package.sh osx-arm64`.

On both, `Win+E`, holding `Ctrl` to drag a window onto another, and the strip under Open and Save dialogs are missing, and the keys of presets do not work in a native Wayland session. Fixes that keep Windows as it is are welcome.

## Contributing

Bug reports, translations and fixes are welcome. Please read [CONTRIBUTING.md](CONTRIBUTING.md) first: it says what FoldCall will and will not become, how to build and test it, and what a pull request needs. Everyone taking part follows the [Code of Conduct](CODE_OF_CONDUCT.md).

Found a security problem? Do not open an issue: see [SECURITY.md](SECURITY.md).

## Acknowledgements

- [Avalonia](https://avaloniaui.net), which draws every window of FoldCall.
- [File Locksmith](https://github.com/microsoft/PowerToys) of Microsoft PowerToys, from which FoldCall learned how to find the programs that hold a file (MIT, kept in `Interop/ItemUsers.cs`).

The licences of everything inside a package are listed in [packaging/licenses](packaging/licenses/README.txt).

## License

FoldCall is under the [MIT License](LICENSE).
