# WindowPip

Mirrors one Windows window into a small always-on-top frame you can click straight
through, so a maximised editor can stay maximised while something else stays glanceable.

The bar it is built against: **a window that has neither its own always-on-top option
nor native picture-in-picture.** mpv and Chrome already solve this for themselves, so
they are deliberately not the target.

This is a personal learning project. The value is in the compositor and window-management
work, not in being a product — see [Not goals](#not-goals).

## Status

Working and usable. All seven implementation units are built and 141 unit tests pass.

| Unit | What it does | State |
|---|---|---|
| U2 | Tray presence, global hotkeys, single instance, config | Done |
| U3 | Borderless topmost non-activating frame | Done |
| U4 | The mirror itself | Done, confirmed by eye |
| U5 | Keyboard-driven window picker | Done |
| U6 | Click-through, grab modifier, hover indicator | Done |
| U7 | Persistence, display identity, DPI scaling | Done |

Not finished: the manual acceptance pass (AE1–AE6 in the plan). Multi-monitor and
mixed-DPI behaviour is implemented and unit-tested but has never been observed on real
hardware — it was built on a single 1920×1080 display at 96 DPI.

## Requirements

- Windows 10 1809 (17763) or later, x64
- Desktop composition active — the mirror *is* a compositor feature and has no fallback
- .NET 10 SDK to build. A self-contained publish needs no runtime installed to run.

## Build and run

```powershell
dotnet build WindowPip.slnx
dotnet test  WindowPip.slnx
dotnet run --project src/WindowPip/WindowPip.csproj
```

A single portable executable, no .NET runtime needed on the target machine:

```powershell
dotnet publish src/WindowPip/WindowPip.csproj -c Release -r win-x64 `
  --self-contained true `
  -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -o publish
```

Do not add `PublishTrimmed`. WPF resolves types by reflection and trimming breaks it at
runtime rather than at build time, which is the worst place to find out.

The app starts with no window. Look for its tray icon.

## Using it

| Action | Key |
|---|---|
| Open the window picker | `Ctrl` + `Alt` + `P` |
| Detach the mirror | `Ctrl` + `Alt` + `O` |
| Move the frame | Hold `Alt`, drag anywhere on it |
| Resize the frame | Hold `Alt`, drag an edge or corner |
| Resize from anywhere | Hold `Alt`, drag with the **right** button |
| Detach or quit | Right-click the tray icon |

Windows 11 tends to file new tray icons under the overflow chevron rather than showing
them on the taskbar, so look behind the `^` if you cannot see it.

In the picker: type to filter, arrows to move, `Enter` to mirror, `Escape` to cancel.
Windows that cannot be mirrored are listed with the reason rather than hidden, and the
arrow keys step over them.

Without `Alt` held, clicks pass through the frame to whatever is underneath. The frame
never takes focus, so glancing at it does not interrupt what you are typing into.

The right-button resize exists because edge zones collapse once the frame is shrunk into
a screen corner, which is exactly when it is most useful.

## Configuration

`%APPDATA%\WindowPip\config.json`, written on first save.

| Key | Default | Meaning |
|---|---|---|
| `summonHotkey` | `Ctrl+Alt+P` | Opens the picker |
| `detachHotkey` | `Ctrl+Alt+O` | Drops the mirror |
| `grabModifier` | `Alt` | Held to make the frame interactive |
| `controlThresholdWidth` | `200` | Below this width, the hover indicator is suppressed |
| `minFrameWidth` | `96` | Smallest width a drag can reach |

Widths are logical pixels, so they mean the same apparent size at any display scale.
An unparseable value falls back to its default rather than disabling the feature.

## Known limitations

- **Hardware-DRM video renders black.** This is the platform's designed behaviour for
  protected content, not a defect. Working around output protection is explicitly not
  what this tool is for.
- **Always-on-top does not hold over exclusive fullscreen.** PowerToys has the same open
  limitation.
- **A minimised source shows a frozen image**, because the compositor keeps the last
  surface. The tray tooltip says so — that is why the state is reported rather than left
  to look live.
- One mirror at a time, no cropping, no zoom.

## How it works

The mirror is a **DWM thumbnail**, not a frame capture. The compositor draws the source
into the frame's rectangle itself, which is why the image keeps updating even when the
source is completely covered — the normal condition here — and why the app does no work
proportional to the source's frame rate.

The consequence is that the app can never draw *above* the mirror, so the hover indicator
is a second window owned by the frame rather than something painted into it.

Sensing, deciding and acting are kept apart: a cursor poller only emits samples, a pure
level-triggered state machine decides, and one controller is the only thing that touches
window state. Every rule with real branching — pointer state, grab zones, window
filtering, frame geometry, config — is a pure function with tests. The Win32 surface is
verified by running it.

Interop is generated by [CsWin32](https://github.com/microsoft/CsWin32) from
`NativeMethods.txt` rather than hand-written `DllImport`s.

## Not goals

Interactive picture-in-picture or any input forwarding to the source. Mutating the source
window in any way. Cropping to a region. More than one simultaneous mirror. Any attempt to
make DRM-protected video mirror. Distribution to other people — no installer, no store
listing, no update channel.

## Documentation

`docs/plans/2026-08-14-001-feat-window-pip-mirror-plan.md` is the unified plan:
requirements, key technical decisions with their rejected alternatives, the implementation
units, and the findings that only came out of building it. It is long; scan the headings
first.
