<h1 align="center">FoldCall</h1>

<p align="center"><b>Folders that come when you call, and go home when you're done.</b></p>

<p align="center">
  <a href="https://github.com/lead21pc/FoldCall/actions/workflows/ci.yml"><img src="https://github.com/lead21pc/FoldCall/actions/workflows/ci.yml/badge.svg?branch=master" alt="CI"></a>
  <a href="https://github.com/lead21pc/FoldCall/releases/latest"><img src="https://img.shields.io/github/v/release/lead21pc/FoldCall?color=4c6da3" alt="Latest release"></a>
  <img src="https://img.shields.io/badge/made%20for-Windows%2010%20%7C%2011-4c6da3" alt="Made for Windows 10 and 11">
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-8a7fa6" alt="MIT license"></a>
</p>

<p align="center">
  <a href="https://github.com/lead21pc/FoldCall/releases/latest"><b>Download for Windows</b></a> ·
  <a href="#features">Features</a> ·
  <a href="docs/guide.md">User guide</a> ·
  <a href="https://github.com/lead21pc/FoldCall/releases">Changelog</a>
</p>

Independent folder windows. Bring them together, save an arrangement, and call it back when you need it. A local desktop app for Windows 10 and 11, with no account or telemetry.

## Features

### Bring folders together. Put them back exactly.

Click **Bind**, then click the side of another folder window. Your folders become panes of one window. **Detach** returns each to its original size and position.

<img src="docs/images/bind.gif" width="100%" alt="Four independent folder windows join into one group, then detach back to their original places.">

### Show it once. Keep it as a button.

Press **Record**, open and arrange your folders, then press **Record** again. Name the preset. Next time, one click brings that arrangement back.

<img src="docs/images/record.svg" width="100%" alt="Three steps: press Record, open and arrange folders, then press Record again and name the preset.">

<img src="docs/images/button.gif" width="100%" alt="The recorded Cut the film preset calls a Footage and Music group plus the Script window, then sends them home on a second click.">

### One key brings them. The same key sends them home.

Give a preset a shortcut that works from any program. Call the folders of a job, work in them, and send them home. Windows already open return to where they were; windows opened by the call close.

<img src="docs/images/story.gif" width="100%" alt="A two-folder preset: Ctrl+Alt+F calls Footage and Music, then sends them home while Road trip and Export stay in place.">

[How calling, bringing to front and sending home work →](docs/guide.md#call-them-send-them-home)

### More you can do

| In your workspace | With your files |
| --- | --- |
| **Send across panes** — `Alt+2` moves; `Alt+Shift+2` copies. | **Search below the open folder** — names and patterns, without an index. |
| **Compare and link panes** — select differences, or navigate matching subfolders together. | **Gather, then copy** — collect files from several folders and copy them in one step. |
| **Open and Save where you work** — take another app's file dialog to an open folder or preset. | **Rename a batch** — preview numbering or text replacement before applying. |
| **Find your way** — per-pane history, a folder popup and reopening closed folders. | **Windows file operations** — native copy/move questions and progress, plus an undo history. |

[Explore the tools and their limits →](docs/guide.md)

<details>
<summary><b>Glass, Paper or Ink — light or dark</b></summary>

Choose a style, then edit its colours, sizes and fonts in a local file. Only Glass is see-through.

<img src="docs/images/styles.png" width="100%" alt="The same two-folder group in Glass, Paper and Ink, each in light and dark mode.">

[Styles and your settings →](docs/guide.md#settings-and-your-data)

</details>

## Is it for you?

**Yes, if** the same few folders belong to a job you return to: footage and music, source and build, scans and invoices. You want to bring them together and put them back with little effort.

**Look elsewhere if** you need tabs, a permanent folder tree, a whole-computer search index or a preview pane. FoldCall manages its own folder windows and temporary workspace groups.

### Why not just use…

| | What it does well | Why it is not this |
|---|---|---|
| **Tabs in File Explorer** | Many folders in one window | A tab does not know which folders belong to a job, and it does not take you back to where you were. |
| **Snap layouts, FancyZones** | Put any window into a zone | They place windows. Opening the right folders, and closing them again, is still your work. |
| **PowerToys Workspaces** | Start a whole desk of apps in their places | It sets up your day. FoldCall works smaller: a few folders that come and go many times a day, while your other programs stay where they are. |
| **QTTabBar, Groupy** | Tabs and groups inside Explorer | They work by reaching into Explorer, so a Windows update can [break them](https://github.com/indiff/qttabbar/issues/431) or make Explorer [hang](https://forums.stardock.com/486710/reply/3703647). FoldCall never touches Explorer. |

FoldCall opens its own windows, so nothing it does depends on how Explorer works this month.

## Guides and project

[User guide](docs/guide.md) · [Keyboard shortcuts](docs/guide.md#keyboard-shortcuts) · [Settings and portable mode](docs/guide.md#settings-and-your-data) · [Platform support](docs/guide.md#linux-and-macos)

Bug reports, translations and fixes are welcome. Please read [CONTRIBUTING.md](CONTRIBUTING.md) first: it says what FoldCall will and will not become, how to build and test it, and what a pull request needs. Everyone taking part follows the [Code of Conduct](CODE_OF_CONDUCT.md).

Found a security problem? Do not open an issue: see [SECURITY.md](SECURITY.md).

### Acknowledgements

- [Avalonia](https://avaloniaui.net), which draws every window of FoldCall.
- [File Locksmith](https://github.com/microsoft/PowerToys) of Microsoft PowerToys, from which FoldCall learned how to find the programs that hold a file (MIT, kept in `Interop/ItemUsers.cs`).

The licences of everything inside a package are listed in [packaging/licenses](packaging/licenses/README.txt).

### License

FoldCall is under the [MIT License](LICENSE).

## Build it yourself

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```bash
git clone https://github.com/lead21pc/FoldCall.git
cd FoldCall
dotnet run -c Release --project desktop/FoldCall.Desktop.csproj
```

[Building, testing and packaging →](docs/development.md)
