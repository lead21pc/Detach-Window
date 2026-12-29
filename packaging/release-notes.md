**FoldCall v0.8.1.** Fixes for the Save dialog of other programs, your saved settings, renaming one item and the Vietnamese texts.

## Fixed

- **A Save dialog sent to a folder that is gone.** The key of a preset, or its button on the strip under the dialog, made the Save As dialog of another program save a file named after that folder in the folder above it, and close. Now the dialog stays as it was, with the name you typed, and the strip says that the folder is not there any more.
- **Settings that could not be read at the start.** When another program held `state.json` while FoldCall started, your windows, presets and keys did not load, and the next save wrote the empty settings over them. Now the file is kept as it is, nothing is saved over it, and FoldCall asks you to start it again.
- **`F2` and `Enter` without a change** no longer add a step that the next `Ctrl+Z` takes back without doing anything.
- **Names that Windows would change.** Renaming one item to a name that ends in a dot or a space, or to a name that Windows keeps for itself such as `CON`, is refused with the reason, as the batch rename already did.
- **Vietnamese.** *New Folder* and *Go to Folder...* in the right-click menu, *New Folder Window* in the tray menu, the type of a file and the kinds of drives are now translated.

## Good to know

- A name with a space at its end is now refused instead of being cut. Spaces at the start of a name are still dropped.

## Install

Download the file for Windows below, unpack it, and start `FoldCall.exe`. Your settings and presets are kept. The app is not signed with a paid certificate, so Windows asks once whether you trust it: choose *More info*, then *Run anyway*.

FoldCall is made for Windows and tried out on Windows 10. A package for Linux is built automatically, but it is not tested by hand. There is no package for macOS.
