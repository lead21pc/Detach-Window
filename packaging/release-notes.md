**FoldCall v0.5.1.** When Windows will not rename something because it is in use, FoldCall says who has it.

## New

- **Who holds it.** When a file or folder cannot be renamed because a program has it open, the error names that program and its process number, such as `cmd.exe (1592): thang`. For a folder it also says what the program holds inside, so a terminal standing in a subfolder or a document open deep down is found too, although Windows itself only says *access denied*.
- **Also on Ctrl+Z.** Taking back a rename that is now refused names the program in the same way.

## Good to know

- It only looks. Nothing is closed or stopped: save your work in that program, close it, and rename again.
- Programs of another user, or running as administrator, cannot be seen and are left out. A program that is named is where to look first, not always the only cause.
- When nobody is found, for example when the folder really is protected, the message of Windows stays as it was.
- The way it reads which program holds what comes from File Locksmith of Microsoft PowerToys, under its MIT licence. PowerToys does not need to be installed.

## Install

Download the file for Windows below, unpack it, and start `FoldCall.exe`. Your settings and presets are kept. The app is not signed with a paid certificate, so Windows asks once whether you trust it: choose *More info*, then *Run anyway*.

FoldCall is made for Windows and tried out on Windows 10. Packages for Linux and Mac are built automatically when they build, but they are not tested by hand.
