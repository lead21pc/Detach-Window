<p align="center">
  <img src="docs/images/hero.svg" width="100%" alt="FoldCall: folders that come when you call, and go home when you're done. Four folder windows gather into one, then each returns to where it was.">
</p>

<p align="center">
  <a href="https://github.com/lead21pc/FoldCall/actions/workflows/ci.yml"><img src="https://github.com/lead21pc/FoldCall/actions/workflows/ci.yml/badge.svg?branch=master" alt="CI"></a>
  <img src="https://img.shields.io/badge/Windows%20%7C%20Linux%20%7C%20macOS-4c6da3" alt="Windows, Linux, macOS">
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-8a7fa6" alt="MIT license"></a>
</p>

You start a job and open four folders. You drag them around until you can see them all. Ten minutes later they are buried, and you do it again.

FoldCall remembers it for you. Your folders are ordinary windows, each with its own place on the desktop. When a job needs several, they gather into one window. When the job is done, each goes back to **exactly** where it was.

## Point at the window. Skip the menu.

Press 🔗 on a title bar, then point at another folder window. The half under your mouse lights up: left, right, top or bottom. Click, and the folder goes there. Press detach, and they all go home.

<img src="docs/images/bind.gif" width="100%" alt="Three clicks join four folder windows into one, each on the side that lit up. One click on detach sends all four back to where they were.">

Nothing to pick from a list, no layout to choose first: you build the shape by pointing. Put a folder beside one pane or beside all of them, and drag any bar you like.

On Windows you can also hold `Ctrl` and drag one folder window onto another.

## Call them. Send them home.

Make a preset for a job you do often. One press brings its folders, in the places you gave them. Press it again, and they leave.

<img src="docs/images/button.gif" width="100%" alt="The button 'Cut the film' brings three folders into place. Pressed again, it sends them away.">

You don't set this up in a form. You **show** it once:

<img src="docs/images/record.svg" width="100%" alt="1. Press record. 2. Arrange your folders. 3. Press record again: the arrangement is now a button, and you can name it.">

### One key, from any program

Right click a preset and press the keys you want for it. From then on:

| When you press them | What happens |
|---|---|
| The folders are not there | they come |
| They are there, but covered | they come to the front, just as you left them |
| You are working in them | they go home, and on Windows you are back in the program you came from |

Going home means what it says. What the preset opened is closed. What was open before returns to its old place, even into the group it was taken from.

FoldCall tells you when Windows or another program already uses those keys, and warns you before you take away something you need, like `Ctrl+C`.

## Small things that help

- **It remembers.** Your windows are back the next time you start it. You can switch that off.
- **The title bar is yours.** Bind, record, settings and your presets sit there, and you choose which ones stay.
- **See-through windows.** Blurred, clear or solid, with a slider.
- **Everyday file work.** Copy, paste, rename, drag and drop, thumbnails, filter, delete to the bin.
- **Out of the way.** Close the last window and it waits in the tray.
- **Private.** No account, no telemetry, nothing leaves your computer.

It is not a new file manager to move into. There are no tabs, no tree and no cloud, and your usual file manager stays just as it is.

## Try it

**[Download the latest version](https://github.com/lead21pc/FoldCall/releases/latest)**, unpack it and start it. There is nothing else to install.

The app is not signed with a paid certificate, so your system asks once whether you trust it. On Windows choose *More info*, then *Run anyway*. On a Mac go to *System Settings → Privacy & Security* and choose *Open Anyway*.

Or build it yourself with the [.NET 10 SDK](https://dotnet.microsoft.com/download):

```bash
git clone https://github.com/lead21pc/FoldCall.git
```

```bash
dotnet run -c Release --project FoldCall/desktop/FoldCall.Desktop.csproj
```

> **Coming from FolderWorkspace?** That was the name until version 0.3. Exit the old app from its tray icon, then start FoldCall. It takes over your presets, keys and settings.

### What works where

FoldCall is made for Windows, and that is where it is used every day. It runs on Linux and macOS too, with automatic tests, but nobody uses it there daily yet. If you do, [tell me](https://github.com/lead21pc/FoldCall/issues) what is odd, or send a fix.

| | Windows 10 and 11 | Linux (X11 or XWayland) | macOS |
|---|---|---|---|
| Bind, detach, presets | yes | yes | yes |
| Keys for presets | yes | yes, but not in a native Wayland session | yes |
| Hold `Ctrl` and drag to bind | yes | no | no |
| Blurred background | yes | if the desktop provides it | yes |
| Start at sign-in | yes | yes | yes |
| Open with `Win+E` | optional, off by default | no | no |

<details>
<summary><b>Keyboard shortcuts</b></summary>

| Shortcut | Action |
|---|---|
| `Enter` / Double-click | Open selected folder or launch file |
| `Backspace` | Go to parent folder |
| `F5` | Refresh folder |
| `F2` | Rename selected item |
| `Delete` | Delete to Recycle Bin (or prompt on removable/network drives) |
| `Ctrl+C` / `Ctrl+X` / `Ctrl+V` | Copy / Cut / Paste |
| `Ctrl+Shift+N` | Create new folder |

On a Mac, use `Cmd` instead of `Ctrl`.

</details>

<details>
<summary><b>Good to know</b></summary>

- Settings live in one file on your computer, `state.json`. On Windows it is in `%LOCALAPPDATA%\FoldCall`.
- Windows does not pass `Win+E` on while a window that runs as administrator has the focus.

</details>

## Look inside

Built with C#, .NET 10 and [Avalonia](https://avaloniaui.net). [How to build and test it](docs/development.md).

[MIT License](LICENSE)
