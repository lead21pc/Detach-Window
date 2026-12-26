# Avalonia spike

A small trial of the title bar, the transparent look and click-to-bind on Windows, macOS and Linux.
It uses the unchanged rules in `Core/`. It is not a replacement for the WinUI app.

```bash
dotnet run --project spike/avalonia/Spike.csproj -- <folder> <folder> <folder>
```

`-- --selftest out` runs the checks and takes screenshots. It uses the mouse for a few seconds; add `--no-mouse` to avoid that.
`--blur` blurs the background instead of showing it sharply.

## Findings (Avalonia 12.2.2)

| | Windows 10 and 11 | macOS 26 | Linux X11 / XWayland | Linux native Wayland |
|---|---|---|---|---|
| App-drawn title bar | yes | yes | yes, with an option marked experimental | yes |
| Clear background | yes | yes, after hiding a system view | yes, solid when the desktop has no compositor | reported, not seen |
| Click to bind, with a real mouse | yes | yes | yes (X11) | not tested |
| Windows return to the same pixel | yes | yes | yes | no, apps cannot read or set a position |

- Judge transparency by screenshots. Avalonia reported a blurred background on the Windows runner while the window was plain grey.
- The theme paints a title bar behind ours. Override `TitleBarBackgroundBrush`.
- Blur works on a real Windows 10 PC. The Windows and macOS runners, which are virtual machines, do not show it properly.
- Not tried: blur on a real Mac or Windows 11 PC, how smooth dragging is with blur, screen scaling other than 100 %, several monitors, file drag and drop, global hotkeys, tray icon.
