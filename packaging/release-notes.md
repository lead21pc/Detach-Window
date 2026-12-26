**Folders that come when you call, and go home when you're done.** Now for Windows, Linux and macOS.

![Three clicks join four folder windows into one. One click sends all four back.](https://raw.githubusercontent.com/lead21pc/Detach-Window/master/docs/images/bind.gif)

## New

- **Click to bind.** Press the link button on a title bar, then click the folders to join. Detach, and each returns to exactly where it was.
- **Buttons of your own.** Press record, arrange your folders, press record again. The arrangement is now a button: press it to call the folders, press it again in one of them to send them home.
- **Settings on the title bar.** Layout, hotkeys, look, and which buttons are shown.
- **See-through windows.** Blurred, clear or solid, with a slider.
- **Linux and macOS**, and a smaller download.

It also fixes a number of bugs of v0.1.0, among them cases where a failed copy or move could lose a file.

## Download

| Your computer | File | Then |
|---|---|---|
| Windows 10 or 11 | `win-x64.zip` | Unpack, start `FolderWorkspace.exe` |
| Mac with Intel | `osx-x64.zip` | Unpack, move the app to Applications |
| Linux with X11 or XWayland | `linux-x64.tar.gz` | Unpack, start `FolderWorkspace/FolderWorkspace` |

Nothing else to install. Macs need macOS 14 or newer.

A package for Macs with Apple silicon (M1 or newer) will follow. Until then you can [build it yourself](https://github.com/lead21pc/Detach-Window/blob/v0.2.0/docs/development.md) there.

**The first start asks for your trust**, because the app is not signed with a paid certificate:
- Windows: choose *More info*, then *Run anyway*.
- macOS: open it once, then go to *System Settings → Privacy & Security* and choose *Open Anyway*.

`SHA256SUMS.txt` lets you check that a download is complete and unchanged.

## Coming from v0.1.0

Your saved groups and hotkeys are kept. Quit the old version from its tray icon first, since only one can run at a time. If you go back to v0.1.0 later, it removes the buttons you recorded.

## Good to know

- Global hotkeys do not work in a native Wayland session. The app tells you so.
- `Win+E` is optional, off by default, and Windows only.
- Everyday use on Mac and Linux is still new. If something is odd, please [open an issue](https://github.com/lead21pc/Detach-Window/issues).
