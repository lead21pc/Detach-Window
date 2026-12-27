**FoldCall v0.4.1.** Keys you can change, Vietnamese, and an exact `Ctrl+Z`.

## New

- **Change the keys.** **Settings → Change keys...** shows every key of FoldCall's windows in one table, with the keys of your presets and `Alt` with a pane's number. Click a key to press another one instead, right click to take it away, and ↺ puts back what it came with. A key that already does something is refused, and you are told why. A preset's key that FoldCall's windows use is pointed out before you take it.
- **Tiếng Việt.** FoldCall speaks Vietnamese when Windows does, and **Settings → Language** chooses English or Vietnamese from the next start. A translation is one small file beside your settings, `languages\vi.json`: **Settings → Edit the translation** opens it, and a new file such as `de.json` adds a language.

## Fixed

- **`Ctrl+Z` takes back only what the copy made.** If another program, such as a browser or an unzipper, wrote a file into the same folder while FoldCall copied there, `Ctrl+Z` could put that file in the Recycle Bin too. Now it knows each item the copy made, also when Windows gave it a new name like "a (2).txt".
- **A save that fails is told.** When the windows and settings cannot be saved, for example on a full or locked disk, every window says so, and again when saving works. On exit a message says that the changes since the last save are lost.

## Install

Download the file for Windows below, unpack it, and start `FoldCall.exe`. Your settings and presets are kept. The app is not signed with a paid certificate, so Windows asks once whether you trust it: choose *More info*, then *Run anyway*.

FoldCall is made for Windows and tried out on Windows 10. Packages for Linux and Mac are built automatically when they build, but they are not tested by hand.
