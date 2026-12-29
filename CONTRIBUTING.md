# Contributing to FoldCall

Thank you for helping. Bug reports, translations and fixes are all welcome. This page says what FoldCall will and will not become, how to build and test it, and what a pull request needs.

Everyone taking part follows the [Code of Conduct](CODE_OF_CONDUCT.md). Security problems go through [SECURITY.md](SECURITY.md), never an issue.

## What FoldCall is, and is not

FoldCall is a small, local, single-user utility for Windows: folder windows of its own that join into a group with a click, come back with a key, and go home to their exact place.

It is not a file manager to live in, and it will not grow into one. Please do not propose, or send code for:

- tabs, a folder tree that stays beside the list, a preview pane, or a search index of the whole computer;
- reaching into Explorer or other programs, or controlling their windows;
- shell extensions, plugins, cloud sync, accounts or telemetry;
- changes to the Windows Registry.

If you are unsure whether an idea fits, open a feature request first and ask. That saves you writing code that cannot be taken.

**Windows only.** FoldCall is made and tested for Windows 10 and 11. The code also builds on Linux and macOS, and fixes for them are welcome as long as Windows stays exactly as it is, but no work is planned there and CI does not wait for them.

## Reporting a bug

[Open a bug report](https://github.com/lead21pc/FoldCall/issues/new?template=bug_report.yml). The form asks for what helps most:

- the version of FoldCall: the name of the file you downloaded, or *Properties → Details* of `FoldCall.exe`;
- your version of Windows;
- the steps that make it happen, what you expected, and what happened instead.

Please look through the [open issues](https://github.com/lead21pc/FoldCall/issues) first.

## Adding or fixing a translation

Every text the user reads is in English in the code, and a language is one file in [`languages`](languages), named after its code, such as `vi.json`. `Name` is the name of the language in itself, and `Texts` pairs each English text with what to show instead; `{0}`, `{1}` stand for values and must stay. Copy `vi.json` to start a new one. A text that is left out shows in English.

To try a translation without building, put the file in the `languages` folder beside `state.json` (see the README) and restart FoldCall. To add it for everyone, send a pull request with the file in [`languages`](languages).

## Building and testing

You need Windows 10 or 11 and the [.NET 10 SDK](https://dotnet.microsoft.com/download). The code is in three parts: `Core/` holds the rules without any UI, `Interop/` the calls into Windows, and `desktop/` the app, built with [Avalonia](https://avaloniaui.net).

```bash
# Run the app
dotnet run --project desktop/FoldCall.Desktop.csproj

# The rules alone, without a window: fast, run them always
dotnet run --project tests/FoldCall.Tests

# The windows, with the real mouse and keyboard. Do not touch the computer for about six minutes.
dotnet build tests/FoldCall.DesktopTests
dotnet run --no-build --project tests/FoldCall.DesktopTests -- --only "part of a test name"

# The built app driven from outside, with drags from Explorer. Use a terminal that is not run as administrator.
dotnet build desktop -c Release
dotnet run --project tests/FoldCall.UiTests -c Release -- --no-countdown
```

More, such as making a package, is in [docs/development.md](docs/development.md). CI runs the core tests on Windows and Linux, and the desktop and UI tests on Windows, for every pull request.

## Rules for the code

[AGENTS.md](AGENTS.md) holds every rule the code keeps. The ones a first change meets most often:

- **Texts.** Every text the user reads goes through `Texts.Tr("English text", values)` (or `{ui:Tr 'Text'}` in XAML), with `{0}` for values, never an interpolated `$"..."`. Add its Vietnamese to `languages/vi.json` in the same change: a core test fails for a text without one, and for one the app no longer uses.
- **Keys.** Keys inside FoldCall's windows go through `KeyTable`, never a fixed `Key` in a handler, and no key does two things.
- **Looks.** Colours, corners and font sizes come from the style as `DynamicResource`, not fixed values.
- **The UI thread.** Reading folders, copying, moving, deleting and watching never block it.
- **File work.** Copy, move, rename, new folder, delete and undo live in `Core/FileActions.cs` and get a core test.
- **What differs per system** goes into `desktop/Platform/` or `Interop/`, never into `Core/`.
- **No new dependencies** when Windows or .NET already does the job. Ask in an issue first.

## Commits

Commit messages follow [Conventional Commits](https://www.conventionalcommits.org):

```
fix: keep the selection when a folder refreshes

One paragraph on what changed and why, on a single line.
```

- The type is one of `feat`, `fix`, `test`, `docs`, `chore`, `refactor`, `ci`, `build` or `perf`.
- The description is lowercase, says what the change does ("add", "keep", "send"), and has no full stop at the end.

## Pull requests

1. For anything bigger than a small fix, open an issue first and agree on the idea.
2. Make one change per pull request, on a branch of your fork.
3. Run the core tests, and the desktop tests for anything you can see in a window.
4. Update the README when the change is something a user notices, and `languages/vi.json` when you add or change a text.
5. Fill in the pull request form. CI must pass on Windows.

By sending a pull request you agree that your work is published under the [MIT License](LICENSE), like the rest of FoldCall.
