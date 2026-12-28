**FoldCall v0.8.0.** Rename many files at once, and see every new name before anything changes.

## New

- **Rename several files at once.** Select two or more files and press `F2`, or choose *Rename* in the right-click menu of FoldCall or in Windows' own menu (`Shift` + right click). A preview shows each file with the name it will get.
- **Number them.** Write a pattern such as `HD##`: the files become HD01, HD02 and on, in the order the list shows them, as one sequence even across the folders of a search. Each `#` is a digit, and a number that needs more gets them, as HD100.
- **Find and replace.** Replace a piece of text in the names, exactly as written: capitals count, so `hd` can become `HD`.
- **The extension stays.** Only the name before it changes.
- **Nothing is put over another file.** The preview stops names that Windows would refuse or change, two files that would end with one name in one folder, and names that other items keep. Files that swap names, or pass them along, are renamed in a safe order.
- **When a file is in use.** The files that depend on it are put back as they were, the others are renamed all the same, and the message names the program that holds the file.
- **One `Ctrl+Z`** takes the whole batch back.

## Good to know

- Folders are not renamed in a batch. With a folder in the selection, FoldCall says so; `F2` on one folder or one file works as before.
- Fixed: a rename that only changes capitals no longer leaves the item under a temporary name when it fails half way.

## Install

Download the file for Windows below, unpack it, and start `FoldCall.exe`. Your settings and presets are kept. The app is not signed with a paid certificate, so Windows asks once whether you trust it: choose *More info*, then *Run anyway*.

FoldCall is made for Windows and tried out on Windows 10. A package for Linux is built automatically, but it is not tested by hand. There is no package for macOS.
