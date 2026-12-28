# Security

## Supported versions

Only the [latest release](https://github.com/lead21pc/FoldCall/releases/latest) gets security fixes. Please check that a problem is still there in it before reporting.

## Reporting a vulnerability

Do not open a public issue. Report it privately through GitHub instead: [Report a vulnerability](https://github.com/lead21pc/FoldCall/security/advisories/new) (the *Security* tab of the repository). Only the maintainer sees it.

Please include:

- the version of FoldCall and of Windows;
- what an attacker can do, and what they need first, such as a file they put somewhere or a program already running as the same user;
- the steps to show it.

You will get an answer in the report. Once a fix is released, the advisory is published, with credit to you if you want it.

## What FoldCall does that matters here

FoldCall runs on your own computer, for you alone, and sends nothing over the network. The places where it reads what others may have written are:

- the folders it lists and the files it copies, moves, renames and deletes;
- `state.json`, and the files in `styles` and `languages` beside it;
- the named pipe through which a second start hands its folder to the running FoldCall;
- the handle table of the system, which it only reads to name the programs that hold a file, never closing a handle or stopping a program;
- the Open and Save dialogs of other programs, where it only types a folder into the name box when you click or press a preset's key.
