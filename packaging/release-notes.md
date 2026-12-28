**FoldCall v0.6.0.** Check two folders against each other before you send them, see how much you chose, and give one pane the whole window for a moment.

## New

- **Compare two folders.** In a group, `Ctrl+Shift+D` or the right-click menu compares a pane with another. What only one side has is selected on that side, so `Alt+Shift+2` copies it over. Files of the same name with another size or date are named in the status line.
- **How much you chose.** The status line adds up the size of the chosen files, such as *2 selected, 10.0 MB*. Chosen folders are not counted, and the status says so.
- **One pane for a moment.** `F11` lets a pane fill its group window, and `F11` again shows all panes as they were. The other folders stay open and up to date meanwhile.
- **Where a preset's dialogs go.** For a preset of several folders, the settings let you choose which one an Open or Save dialog goes to on its key or its button under the dialog, such as *Export*. Until you choose, it is the first folder, as before.

## Good to know

- Comparing goes by name, size and date, and two seconds apart counts as the same date. Two files it does not name may still differ inside: it never reads them, and it never copies anything by itself.
- It compares what the panes list, so a filter such as `*.pdf` narrows it down. Search results and This PC cannot be compared.
- `Ctrl+Shift+D` and `F11` can be changed in **Settings → Change keys...**.

## Install

Download the file for Windows below, unpack it, and start `FoldCall.exe`. Your settings and presets are kept. The app is not signed with a paid certificate, so Windows asks once whether you trust it: choose *More info*, then *Run anyway*.

FoldCall is made for Windows and tried out on Windows 10. Packages for Linux and Mac are built automatically when they build, but they are not tested by hand.
