# Detach-Window

## Purpose

Detach-Window is a single-user, local Windows utility.

It groups existing normal File Explorer windows temporarily and synchronizes their position, size, minimize/restore, and layout behavior.

It is not:
- a SaaS product
- a multi-user product
- a shell replacement
- a custom file manager
- a framework
- a reusable platform
- a plugin ecosystem

Do not design for those use cases unless explicitly requested.

## Technology constraints

- Windows only.
- Current application stack: C#, WPF, .NET 8, x64.
- Win32 interop is intentional where required to control existing Explorer windows.
- Do not migrate UI framework or runtime without explicit approval.
- Avoid adding dependencies when the platform APIs already provide the required functionality.

## Behavioral invariants

### Original state

When windows are attached, capture each existing Explorer window's complete original RECT.

OriginalRects is an immutable snapshot for that attach session.

Runtime movement, resize, anchor promotion, minimize/restore, layout changes, or synchronization must never overwrite the original snapshot.

### Attach & Modular Add/Remove

- Two or more existing Explorer windows form a temporary group.
- Initial grouped window sizes divide the active monitor's work area evenly according to the selected layout (`Auto Grid`, `Horizontal`, `Vertical`), similar to FancyZones.
- The initial zone size is an initialization size, not a permanent size lock.
- While a group is active, additional open Explorer windows can be added to the group (capturing each new window's own original snapshot without altering existing members' original snapshots).
- Individual member windows can be detached selectively (`Detach Selected`): each detached window returns to its exact pre-attach placement while remaining members keep their current slot size (or dissolve and restore the last window if fewer than 2 remain).

### Anchor

- One member is the anchor.
- Moving the anchor moves the group according to the selected layout.
- Resizing the anchor changes the current group window size.
- Satellites must resize with the anchor.

### Detach

When detaching:
- stop synchronization first;
- restore each surviving original HWND to its exact pre-attach RECT;
- ignore windows that no longer exist;
- do not apply an old RECT to a newly opened HWND;
- only clear group state after restoration has been attempted.

### Anchor loss

If the current anchor closes:
- promote a surviving member when possible;
- preserve the original attach-session snapshot;
- promoted state must not redefine OriginalRects.

### Event synchronization

WinEvent callbacks must not create recursive synchronization loops.

Internal programmatic moves/resizes must be distinguishable from user-driven changes.

### Failures

Critical Win32 operations must not silently fail when failure would invalidate group state.

Do not add enterprise logging infrastructure. Provide minimal actionable diagnostics suitable for a local utility.

## Change policy

- Fix demonstrated behavior before refactoring architecture.
- Do not add unrequested features.
- Do not introduce placeholders or speculative TODO infrastructure.
- Do not refactor solely because a class or file is large.
- Architectural extraction is allowed only when required to establish an invariant, isolate a bug, or make verification practical.
- Preserve unrelated working behavior.

## Generated files

Generated IDE/build/cache output must not be treated as source.

Expected ignored paths include:
- .vs/
- bin/
- obj/
- __pycache__/

Treat publish/ as generated output unless the repository explicitly documents otherwise.

## Verification priority

For group behavior, verify at least:

1. Attach divides the active monitor's work area evenly according to the selected layout.
2. Moving anchor moves satellites.
3. Resizing anchor resizes satellites.
4. Width-only resize works.
5. Height-only resize works.
6. Combined resize works.
7. Detach (individual or full) restores each surviving window's original RECT/placement.
8. Detaching one module and attaching another preserves remaining slot geometry and all original snapshots.
9. Closing a satellite does not crash; fewer than 2 surviving windows dissolves and restores the last window.
10. Closing the anchor and promoting another member does not destroy original restoration state.
11. Minimize and restore remain group-consistent.