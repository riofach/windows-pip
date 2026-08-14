---
title: Window PIP Mirror - Plan
type: feat
date: 2026-08-14
topic: window-pip-mirror
artifact_contract: ce-unified-plan/v1
artifact_readiness: implementation-ready
product_contract_source: ce-brainstorm
execution: code
deepened: 2026-08-14
---

# Window PIP Mirror - Plan

## Goal Capsule

- **Objective:** A background Windows utility that mirrors one chosen window into a small always-on-top, click-through frame, so a maximized editor can stay maximized while something else stays glanceable.
- **Product authority:** The Product Contract owns behavior; the Planning Contract owns mechanism. Where they disagree, the requirement wins on what the tool does and the technical decision wins on how it does it.
- **Product Contract preservation:** Restructured, no scope change. Three corrections, each resolving a defect rather than changing intent: R9's second clause claimed hotkeys become the only way to act on a small frame, which no hotkey in the plan supports — restated to what the design actually does. AE6 claimed the frame keeps its size across a source swap, which cannot hold with R5 when the new source has a different aspect ratio — restated to keep position and width, with the governing rule now owned by KTD11. The third Success Criterion was unfalsifiable as written and is now stated as something the U6 test can measure. No requirement, flow, scope boundary, or acceptance example changed meaning.
- **Execution profile:** Solo personal project. No CI, no remote, no release channel. Local commits only.
- **Stop conditions:** Stop and re-plan if U1 shows the compositor will not render a mirror into a bare Win32 window carrying the shipping style set — that invalidates the mechanism the whole plan rests on. Do not work around it by switching to frame capture without re-deciding.
- **Tail ownership:** The implementer commits locally per unit. No PR and no CI gate exist for this repo.

---

## Product Contract

### Summary

A tray-resident tool that mirrors a single open window into a small always-on-top frame the user can resize down to a screen corner and see through. Summoned by global hotkey through a keyboard-driven picker, view-only, with the mirror produced by the OS compositor rather than captured frame-by-frame.

### Problem Frame

The pain is narrow and specific: work happens in a maximized editor, and anything worth watching or monitoring is behind it. Maximizing one window is the whole point of the setup, so the alternative — tiling two windows — trades away the thing that makes the editor usable.

WindowTop solves this today, and it is the direct reference for what "solved" looks like. Its free tier covers always-on-top and a basic mirror; the frame *resize* that makes a corner-sized PIP possible sits behind a one-time paid license. That paywall is what started this.

Two facts complicate the motivation and are recorded here so a future reader does not have to rediscover them. First, both sources named during the brainstorm are already covered without any new software: mpv has its own always-on-top, autofit, and geometry options, and Chrome ships native picture-in-picture that is always-on-top by default. Second, this is a learning project by the author's own framing — the value is working knowledge of Windows compositor and window-management APIs, plus a tool that generalizes to windows with neither of those affordances.

So the unmet need is not "watch mpv while coding". It is "do this for a window that has no always-on-top of its own" — a desktop music client, a terminal, a log viewer, a PDF. That is the capability this tool adds, and it is the bar success is measured against.

### Key Decisions

- **Mirror via the OS compositor, not frame capture.** (session-settled: user-directed — chosen over a frame-capture render path: near-zero runtime cost and no per-frame work in this app's process, at the cost of any pixel-level effects.) The render path is confined behind one interface so a capture-based path can be added later without a rewrite; KTD1 states the interface and the invariant that makes the claim real, and records where the seam stops helping. Governs R1, R2.
- **View-only; no input forwarding.** (session-settled: user-directed — chosen over an interactive PIP: the stated use is looking, and input forwarding is the fragile part, trusted even by WindowTop only for an allowlist of applications.) Governs R3.
- **Summon through a keyboard-driven picker, not a tray menu.** (session-settled: user-directed — chosen over a tray-menu list and a settings-window list: two steps and no mouse, matching how the author already works.) Governs R10, R11.
- **No persistent chrome on the frame; controls appear on hover and disappear below a size threshold.** (session-settled: user-approved — chosen over a permanent title bar: the frame must shrink very small, and a title bar would cost roughly a fifth of its height while remaining unclickable under click-through anyway.) Governs R7, R9.
- **Resize without crop in v1.** (session-settled: user-directed — chosen over shipping arbitrary region crop, the WindowTop Pro feature that prompted the project.) Governs R5, R6.
- **One mirror at a time.** (session-settled: user-directed — chosen over simultaneous mirrors, which would change the state model from the start.) Governs R4.
- **Leave the source window in place rather than hiding it.** WindowTop hides the original; here the maximized editor already occludes it, and leaving it alone keeps it reachable by normal window switching.
- **Click-through is the default state, not an option.** A view-only frame parked over the editor would otherwise swallow clicks in that corner and obstruct the work it exists to support. Governs R8.

The compositor-versus-capture choice is the load-bearing one, and the reason it survives the author's actual setup is occlusion:

```mermaid
flowchart TB
  APP["Source window"]
  SURF["Per-window surface in the OS compositor"]
  OVL["Protected overlay plane, hardware DRM only"]
  SCREEN["Composed screen image"]
  PIP["PIP frame"]

  APP --> SURF
  APP -. "DRM video only" .-> OVL
  SURF --> SCREEN
  OVL -. "never enters composition" .-> SCREEN
  SURF -- "chosen: reads the surface, survives occlusion" --> PIP
  SCREEN -- "rejected: reads the screen, breaks under occlusion" --> PIP
```

A screen-region mirror was considered and rejected on exactly this structure. It would sidestep the annoyance of picking the right window handle for applications that own several, but it needs the source visible on screen — and the source being completely hidden behind a maximized editor is the normal condition here, not an edge case.

### Key Flows

- F1. Attach a mirror
  - **Trigger:** User presses the summon hotkey while working in another application.
  - **Steps:** Picker opens listing open top-level windows; user types to filter; user selects with the keyboard; frame appears at its remembered size and position, mirroring the chosen window.
  - **Outcome:** Frame is live, above other windows, and passing pointer input through.
  - **Covered by:** R1, R10, R11, R15
- F2. Adjust the frame
  - **Trigger:** User holds the grab modifier over the frame.
  - **Steps:** Controls become active; user resizes or drags; on release the frame returns to click-through and the new size and position are remembered.
  - **Outcome:** Frame sits where and at the size the user wants, including small enough to clear working content.
  - **Covered by:** R5, R6, R7, R8, R15, R17
- F3. Source becomes unavailable
  - **Trigger:** User minimizes or closes the source window.
  - **Steps:** On minimize the frame stays but the image stops updating and says so; on close the frame detaches and disappears.
  - **Outcome:** The user is never left reading a stale image believing it is live.
  - **Covered by:** R2, R16, R18
- F4. Detach
  - **Trigger:** User presses the detach hotkey.
  - **Steps:** Frame disappears; the app returns to tray-only.
  - **Outcome:** No frame, no residual effect on the source window.
  - **Covered by:** R12, R13

```mermaid
flowchart TB
  IDLE["Idle: tray only, no frame"]
  LIVE["Mirroring: frame visible, click-through"]
  GRAB["Grabbed: modifier held, controls active"]
  STALE["Attached but not updating: source minimized"]

  IDLE -- "summon hotkey, pick a window" --> LIVE
  LIVE -- "hold grab modifier" --> GRAB
  GRAB -- "release modifier" --> LIVE
  LIVE -- "source minimized" --> STALE
  STALE -- "source restored" --> LIVE
  LIVE -- "detach hotkey" --> IDLE
  LIVE -- "source closes" --> IDLE
  STALE -- "source closes" --> IDLE
```

### Requirements

**Mirror**

- R1. The frame shows a live mirror of one chosen top-level window, produced by the OS compositor rather than captured frame-by-frame into this app's process.
- R2. The mirror keeps updating while the source window is completely occluded by another window.
- R3. The mirror is display-only and forwards no mouse or keyboard input to the source.
- R4. Exactly one source is mirrored at a time; attaching a new source replaces the current one.

**Frame behavior**

- R5. The user can resize the frame freely, and the frame preserves the source's aspect ratio without cropping any part of it.
- R6. The frame can be resized small enough to sit in a screen corner without covering working content, unconstrained by the minimum size that standard window chrome would impose.
- R7. The frame shows no persistent chrome; its controls appear only while the pointer is over it.
- R8. The frame stays above other windows and passes pointer input through to whatever is beneath it, except while the grab modifier is held.
- R9. Below a size threshold the hover controls are suppressed while the grab modifier keeps working, so the frame stays adjustable at any size.

**Summoning and control**

- R10. A global hotkey opens a picker listing currently open top-level windows, filterable by typing and operable by keyboard alone.
- R11. The picker marks windows that cannot be mirrored rather than offering them and failing — minimized windows, and windows whose display affinity would make the mirror render blank.
- R12. A global hotkey detaches the current mirror without opening the picker.

**Background presence and persistence**

- R13. The app runs with no main window, presenting only a tray entry, and its hotkeys work regardless of which application has focus.
- R14. The tray entry reports the current source and mirror state, since the frame itself carries no label.
- R15. The frame's size and screen position survive restarting the app.
- R16. When the source window closes, the frame detaches and disappears rather than holding a stale image.
- R17. The frame can be placed on any connected monitor and keeps its intended physical size when moved between monitors with different display scaling.
- R18. When the source window is minimized, the frame stays in place and shows that its image has stopped updating.

### Acceptance Examples

- AE1. Source visibility changes
  - **Covers R2, R11, R18.** Given a live mirror whose source is then completely covered by the maximized editor, when the user looks at the frame, then the image is still updating. Given a source window that is already minimized, when the user opens the picker, then that window is listed as unavailable and cannot be selected. Given a live mirror whose source is then minimized, when the user looks at the frame, then the frame holds the last frame it received and shows that the image has stopped updating.
- AE2. Protected video
  - **Covers R1.** Given a source window playing hardware-DRM-protected video, when it is mirrored, then the frame shows black while the source's audio continues normally. This is the documented outcome, not a defect to fix.
- AE3. Frame shrunk below the control threshold
  - **Covers R7, R9.** Given a frame resized below the threshold, when the pointer moves over it, then no controls appear and the frame remains fully visible mirror area. When the user then holds the grab modifier, the frame is still adjustable.
- AE4. Clicking through the frame
  - **Covers R8.** Given a live frame over the editor, when the user clicks inside the frame's bounds without the modifier, then the click reaches the editor. When the user holds the modifier and clicks, then the frame receives it.
- AE5. Source closes
  - **Covers R16.** Given a live mirror, when the source application exits, then the frame disappears and the app returns to tray-only.
- AE6. Attaching while already attached
  - **Covers R4.** Given a live mirror of window A, when the user picks window B, then the frame mirrors B and A is no longer mirrored, with the frame keeping its position and width. Height follows B's aspect ratio per KTD11.

### Success Criteria

- The tool mirrors a window that has neither its own always-on-top option nor native picture-in-picture. This is the only capability the existing free alternatives do not already cover, so it is the bar.
- Glancing at the frame never moves focus away from the editor.
- The app does no work proportional to the source's frame rate, and no measurable CPU while the pointer is away from the frame. U6's idle test is the measurement.

### Scope Boundaries

**Deferred for later**

- Arbitrary region crop within the source window.
- More than one simultaneous mirror.
- A settings window. In v1, configuration lives in the picker and a config file.
- A frame-capture render path and what it would unlock: per-window dark mode, zoom, and recording.

**Outside this product's identity**

- Interactive picture-in-picture and any input forwarding to the source.
- Any attempt to make DRM-protected video mirror. The black frame is the platform's designed behavior, and working around output protection is not what this tool is for.
- Resizing, repositioning, or otherwise mutating the real source window. That path would make DRM content and interaction work, and it was rejected: it mutates another process's window and demands correct restoration even after a crash.
- The undocumented shared-thumbnail-visual entry point in the compositor library, which would hand back a composition visual and allow drawing above the mirror. It is an ordinal export with no contract. Recorded here as a considered rejection so it is not rediscovered later as a shortcut.
- Distribution to other people: installer, store listing, licensing, update channel.

### Dependencies / Assumptions

- Assumes desktop composition is active. The mirror is a compositor feature and has no fallback when composition is unavailable.
- Assumes protected-content behavior follows the *source application's* negotiated protection level and is not something this app can influence. Untested prediction: a Netflix stream that mirrors successfully in Chrome, which typically negotiates software-level protection, will render black in Edge, which uses hardware protection. Verify this before writing any DRM-specific handling; nothing in the requirements depends on the outcome.
- Assumes always-on-top does not hold over applications in exclusive fullscreen. PowerToys has the same unresolved limitation, so a corner-case failure there is expected rather than a defect.
- A minimized source does not blank the mirror. The compositor keeps the window's last known surface, so the frame will show a convincing frozen image — which is exactly the hazard R18 and F3 exist to defuse, and why the indicator is a requirement rather than a nicety.
- The two sources named during the brainstorm are already covered without this tool — mpv through its own always-on-top and geometry options, Chrome through native picture-in-picture. The requirements deliberately do not optimize for either.
- CsWin32 is at 0.x, but that reflects the moving Win32 metadata rather than beta quality, and it is a build-time source generator: the worst case is reading the generated C# and hand-writing one signature. The dependency risk is closed, not latent.
- OnTopReplica is a readable reference implementation of the same mechanism, but it is licensed MS-RL, which is file-level reciprocal. Reading it to learn is unrestricted; copying its source files into this project would bind those files to MS-RL. Write original code.

### Outstanding Questions

**Resolve Before Planning**

None.

**Deferred to implementation — both now answered**

- ~~The exact pixel value of the size threshold below which hover controls are suppressed.~~ **Answered in U6: 200 logical pixels of frame width**, as `AppConfig.DefaultControlThresholdWidth`, and it stays a config value so it can be retuned without a rebuild. Logical rather than device pixels, so the threshold means the same apparent size on every display. Still wants tuning against a real frame in daily use; the number is a starting point, not a measurement.
- ~~Whether a source cloaked but not minimized — a suspended store app — should read as unavailable or as not-updating.~~ **Answered in U4: not-updating.** A suspended store app still has a window and can come back, so calling it gone would tear down a mirror that is about to become valid again; but it is genuinely not producing frames while cloaked, so calling it live would leave the user looking at a frozen image believing it current, which is the exact hazard R18 exists to defuse. The rule lives in `SourceState.Classify`. Note this is the *watcher's* answer for an already-attached source; the picker's is separate and stricter, because a cloaked window is excluded from the list outright (KTD6).

### Sources / Research

- [DWM Thumbnail Overview](https://learn.microsoft.com/en-us/windows/win32/dwm/thumbnail-ovw), [DwmRegisterThumbnail](https://learn.microsoft.com/en-us/windows/win32/api/dwmapi/nf-dwmapi-dwmregisterthumbnail), and [DWM_THUMBNAIL_PROPERTIES](https://learn.microsoft.com/en-us/windows/win32/api/dwmapi/ns-dwmapi-dwm_thumbnail_properties) — the mirroring mechanism, the requirement that the destination be top-level and owned by the calling process, and the fields the frame drives. The compositor maintains the source's aspect ratio inside the destination rectangle on its own.
- [Window Features](https://learn.microsoft.com/en-us/windows/win32/winmsg/window-features) and [WM_WINDOWPOSCHANGING](https://learn.microsoft.com/en-us/windows/win32/winmsg/wm-windowposchanging) — a window receives the minimum/maximum-size message only when it has a caption or a sizing border, which is what lets a bare popup shrink without limit.
- [LowLevelMouseProc](https://learn.microsoft.com/en-us/windows/win32/winmsg/lowlevelmouseproc) — the timeout that silently removes a low-level mouse hook with no way for the application to detect it, and Microsoft's own recommendation to monitor raw input instead.
- [SetWindowDisplayAffinity](https://learn.microsoft.com/en-za/windows/win32/api/winuser/nf-winuser-setwindowdisplayaffinity) and its getter — how a window opts out of being mirrored, and why such a window registers successfully and then renders blank.
- [DWMWA_CLOAKED](https://learn.microsoft.com/en-us/windows/win32/api/dwmapi/ne-dwmapi-dwmwindowattribute) — distinguishes an app-cloaked window from one the shell cloaked because it lives on another virtual desktop.
- Microsoft's `IsWindowValidForCapture` sample in [Windows.UI.Composition-Win32-Samples](https://github.com/microsoft/Windows.UI.Composition-Win32-Samples) — the canonical "can this be captured" check. Raymond Chen's *Which windows appear in the Alt+Tab list?* — the canonical "is this user-facing" walk, including the owner and last-active-popup rules and the app-window override.
- [WindowTop PiP and Crop](https://windowtop.info/features/pip-picture-in-picture-crop/) and [WindowTop FAQ](https://windowtop.info/faq-frequently-asked-questions/) — the reference product. Confirms its PiP is a live thumbnail preview, that interaction is an allowlisted best-effort feature, and that crop and resize are the paid tier.
- [OnTopReplica](https://github.com/LorenzCK/OnTopReplica) — open-source implementation of the same mechanism (MS-RL). Its click-through return timer starts on demand and stops when the pointer leaves; the lifecycle is the transferable lesson, not the interval.
- [PowerToys Always On Top](https://learn.microsoft.com/en-us/windows/powertoys/always-on-top) and [PowerToys issue 27088](https://github.com/microsoft/PowerToys/issues/27088) — the free baseline, and the open fullscreen limitation this tool inherits.
- [mpv reference manual](https://mpv.io/manual/stable/) — the options that already cover the mpv case without this tool.
- [.NET releases and support](https://learn.microsoft.com/en-us/dotnet/core/releases-and-support) — .NET 10 is LTS through November 2028; .NET 9 leaves support in November 2026.
- [CsWin32 getting started](https://microsoft.github.io/CsWin32/docs/getting-started.html) and [Microsoft.Windows.CsWin32](https://www.nuget.org/packages/Microsoft.Windows.CsWin32) — the interop generator, its input file, and its unsafe-code requirement.
- [WPF Interoperation: Airspace and Window Regions](https://learn.microsoft.com/en-us/previous-versions/dotnet/netframework-3.0/aa970688(v=vs.85)) — why WPF content and Win32 content cannot share pixels in one window.

---

## Planning Contract

### Key Technical Decisions

- KTD1. **.NET 10 targeting `net10.0-windows`, with WPF enabled for the picker only and the frame built as a bare Win32 window.** (session-settled: user-directed — chosen over WinForms throughout, Rust with windows-rs, and pure C++ Win32: .NET gives config, JSON, and a presentable picker cheaply while the frame stays raw Win32 where the learning is.) .NET 9 leaves support in November 2026, so LTS is the only sensible target. The render seam this decision promises is `Attach(source) / SetDestination(rect) / SourceSize / Detach()`, and the invariant that makes it real is that **the frame window never paints its own client area — the render path owns those pixels**. Conflict call-out: the two render paths are not shape-compatible. A capture path needs a device, a swapchain, and a present loop, and it changes what "no frame-rate work" means. The seam confines the change to one file and one invariant; it does not eliminate the rework. Governs R1, R2.
- KTD2. **WPF and Win32 content never share a window.** Any pixel in a window belongs to one render technology, so a WPF-hosted mirror would fight the compositor for the same pixels. Keeping the picker and the frame as separate top-level windows sidesteps the conflict rather than mitigating it.
- KTD3. **Interop generated by CsWin32 from `NativeMethods.txt`, not hand-written `DllImport` declarations.** Generated signatures and handle types remove a class of marshalling bugs while still calling the real API, which is the point of the exercise. Four project settings follow from this and belong in the first commit, not in a later debugging session: `AllowUnsafeBlocks` because generated code uses pointers; `PlatformTarget` fixed to x64 because the pointer-width window-style accessors this plan needs in U5 and U6 are not generated for an architecture-neutral build; package references kept available during markup compilation, without which the WPF inner build drops the generator and fails with a namespace error that names nothing useful; and overflow checking left off, because it makes an invalid-handle sentinel throw.
- KTD4. **Hover and grab state come from polling the cursor on demand, not from a low-level mouse hook and not continuously.** A click-through window receives no pointer messages at all, so the decision must be made from outside it. The hook alternative is rejected on a documented hazard, not on weight: a low-level mouse hook that exceeds the system timeout is removed silently, with no way for the application to detect it, which in a garbage-collected process is a hang-once-lose-forever failure. Raw input was considered — it is Microsoft's own recommended alternative to the hook — and rejected here because it converts idle cost into per-movement cost across the whole desktop, which is the wrong trade for a window that is mostly ignored. Polling runs in two tiers: a slow ~250 ms tick while the pointer is away from the frame, and a coalescable ~100 ms tick once it is inside or within a margin. **Amended in U6 against what this decision originally said, which was "no timer at all" for the far tier.** That is not buildable: with nothing running, nothing would ever notice the pointer *arriving*, and this decision has already rejected both event-driven ways of being told. A win-event hook on the cursor was checked during U6 as a third option — out-of-context events are queued rather than synchronous, so it escapes the silent-removal hazard that rules out the low-level hook — but it still fires desktop-wide on every mouse movement, which is the same objection that ruled out raw input. The far tier is therefore four `GetCursorPos` calls a second, which is below what a CPU meter can display; genuinely zero timers is reachable only when nothing is attached, so the poller starts on attach and stops on detach. Two invariants: all window mutation happens on the UI thread, and click-through is restored only when the modifier is released **and** no mouse button is down, so releasing the modifier mid-drag does not drop the frame out from under the pointer. Governs R7, R8, R9.
- KTD5. **Hover controls live in a second top-level window owned by the frame, and stay hidden unless the pointer is on the frame.** The compositor draws the mirror above anything the host window paints — established by documentation and by three independent practitioner accounts, so U1 confirms rather than decides it. Ownership rather than mere topmost-ness is the load-bearing detail: an owned window is kept above its owner by the window manager, which removes the z-order fight between two topmost peers entirely. Keeping it hidden while idle is what stops it from swallowing the click-through that R8 requires. Governs R7, R9.
- KTD6. **The picker filters by cloak state and display affinity, not visibility alone.** Visibility alone returns phantom store-app windows the user never opened, so the list must also ask the compositor whether each window is cloaked. Separately, a window that has opted out of capture registers a thumbnail *successfully* and then renders blank — the silent failure R11 exists to prevent, and distinct from the DRM case in AE2. Governs R11.
- KTD7. **Per-monitor DPI awareness v2 is declared in the application manifest, and frame geometry is stored in logical units alongside a hardware-derived display identity.** Storing device pixels would move and resize the frame whenever it lands on a differently-scaled display. The identity must come from the display's own hardware identifier, never from a device name like `\\.\DISPLAY1` or a screen index — those are positions in an enumeration and reshuffle on exactly the dock and replug events R17 exists to survive. Governs R15, R17.
- KTD8. **Tray presence is built directly on the shell notification API rather than a tray package.** Consistent with the learning goal, and it avoids a dependency for a small amount of interop. Two sharp edges are known in advance: the structure carries its own size field that must be set, and the tooltip is a fixed-length buffer, so R14's status text is a truncating copy rather than a string assignment. Governs R13, R14.
- KTD9. **The frame is a bare popup with no sizing border, and resizing is driven by the app while the grab modifier is held.** The three candidate approaches were: a bare popup relying on hit-test codes to enter the system sizing loop, which is unreliable without a non-client area; a popup with a sizing border and a suppressed non-client area, which works but re-imposes the minimum tracking size and therefore fights R6; and app-driven resize, which keeps the frame free of any minimum at every point. The third wins because the interaction is already synthesized behind a held modifier, so the system sizing loop buys nothing. Consequence: the frame never receives the minimum-size message, so **no handler for it is written** — one would be unreachable code.

  **How a drag is classified, settled in U6** (this decision committed to app-driven resize without saying how the app tells "move" from "resize", and `FrameInteractionController` could not be written without it): the primary button reads the zone under it — a 10 px edge and corner band, move everywhere else — and the secondary button always resizes from the nearest corner regardless of where it is pressed. Two gestures because one does not cover both ends of the size range: edge zones are the familiar window-manager behaviour and give the user something to aim at, but they collapse on a frame shrunk into a screen corner, which is exactly the size AE3 exists to protect. The edge band is additionally capped at a third of the shorter axis so a move region always survives. The cursor changes shape under the modifier, so the zones are visible rather than guessed at. Governs R5, R6.
- KTD10. **Pointer state is two axes, not four states, and the machine is level-triggered.** The states are outside, inside, and grabbed; whether controls render is derived from being inside and above the size threshold, not modelled as its own state. The machine takes a full sample of current conditions and returns the next state, never an edge. This is what makes "the frame can never stay grabbable" a provable invariant instead of an observation, and it self-heals when a modifier release is missed because the user alt-tabbed away mid-grab. Governs R7, R8, R9.
- KTD11. **On a source swap or a source resize, the frame keeps its position and width and re-derives its height from the new aspect ratio.** R5 and the old wording of AE6 could not both hold when the new source has a different shape, and R5 wins as the requirement. Width is preferred over height because the frame lives in a screen corner where horizontal room is the scarcer resource. The compositor letterboxes inside the destination rectangle on its own, so a mismatch shows as bars rather than a stretch — a useful signal that the frame geometry is wrong. Governs R4, R5, and AE6.

### High-Level Technical Design

Sensing, deciding, and acting are separate, and no component reaches into another's window state:

```mermaid
flowchart TB
  TRAY["Tray host: app lifetime, tray icon, hotkey registration"]
  PICK["Picker window, WPF: filter and choose a source"]
  ENUM["Window enumerator: probe each candidate window"]
  FILT["Window list filter: pure, decides shown and available"]
  CTRL["Mirror controller: attach, detach, own mirror state"]
  WATCH["Source watcher: slow tick, classifies source state"]
  MIRROR["Thumbnail mirror: the render seam"]
  FRAME["Frame window, Win32: borderless, topmost, click-through"]
  OVER["Overlay window, Win32: owned by the frame, hidden when idle"]
  POLL["Cursor poller: emits samples only"]
  MACH["Pointer state machine: pure"]
  INTER["Frame interaction controller: decides and commands"]
  CFG["Config store"]
  SRC["Source window, another process"]

  TRAY --> PICK
  TRAY --> CTRL
  PICK --> ENUM
  ENUM --> FILT
  PICK --> CTRL
  CTRL --> MIRROR
  CTRL --> WATCH
  CTRL --> CFG
  WATCH -- "probes" --> SRC
  MIRROR -- "registers against" --> SRC
  SRC -- "composited by DWM into the frame" --> FRAME
  MIRROR --> FRAME
  CTRL -- "state changed event" --> TRAY
  POLL --> MACH
  MACH --> INTER
  INTER -- "sets input transparency" --> FRAME
  INTER -- "shows, hides, positions" --> OVER
  FRAME -- "geometry changed event" --> INTER
```

Two timers, deliberately at different rates. Source liveness is a slow concern and hover is a fast one; fusing them would force the fast rate onto both:

```mermaid
flowchart TB
  A["Pointer away from frame: no cursor timer running"]
  B["Pointer inside or within margin: ~100 ms coalescable tick"]
  C["Source watcher: ~500 ms tick, runs whenever a mirror is attached"]

  A -- "sample shows pointer arrived" --> B
  B -- "sample shows pointer left" --> A
  C -- "independent of pointer state" --> C
```

The pointer machine itself, as two axes rather than four states:

```mermaid
flowchart TB
  OUT["Outside"]
  IN["Inside"]
  GR["Grabbed"]

  OUT -- "in bounds" --> IN
  IN -- "not in bounds" --> OUT
  IN -- "modifier down" --> GR
  GR -- "modifier up and no button down, pointer in bounds" --> IN
  GR -- "modifier up and no button down, pointer out of bounds" --> OUT
```

Controls render when the state is `Inside` **or `Grabbed`** and the frame is at or above the size threshold. That is a derived value, not a state. (This line previously said `Inside` alone while U6's scenarios said both, and both is right: during a drag the indicator is the only feedback that the frame is the thing being moved.)

### Sequencing

U1 gates U6 only — it decides how the overlay is built, and nothing about U3. Removing the false gate on U3 matters: a gate standing in front of the first genuinely useful build is the gate that gets waved through under time pressure, and this one now stands in front of a later, less urgent unit. U2 gives the app a place to live and can run in parallel with U1. U3 and U4 together produce the milestone worth reaching before anything else — a mirror the user can see and resize. U5 replaces the temporary source selection U4 uses for testing. U6 and U7 harden what already works.

---

## Output Structure

```text
src/WindowPip/
  WindowPip.csproj
  NativeMethods.txt
  app.manifest
  App.xaml
  App.xaml.cs
  Host/
    TrayHost.cs
    HotkeyRegistrar.cs
    SingleInstanceGuard.cs
    MessageOnlyWindow.cs
  Mirror/
    FrameWindow.cs
    ThumbnailMirror.cs
    MirrorController.cs
    SourceWatcher.cs
    SourceState.cs
    FrameGeometry.cs
    TrayStatusText.cs
  Interaction/
    CursorPoller.cs
    PointerStateMachine.cs
    FrameInteractionController.cs
  Overlay/
    OverlayWindow.cs
  Picker/
    PickerWindow.xaml
    PickerWindow.xaml.cs
    WindowEnumerator.cs
    WindowListFilter.cs
  Config/
    AppConfig.cs
    ConfigStore.cs
tests/WindowPip.Tests/
  WindowPip.Tests.csproj
  WindowListFilterTests.cs
  FrameGeometryTests.cs
  ConfigStoreTests.cs
  PointerStateMachineTests.cs
  SourceStateTests.cs
  TrayStatusTextTests.cs
```

This is the expected shape, not a constraint. Per-unit file lists remain authoritative.

---

## Implementation Units

### U1. Spike the shipping frame style

- **Goal:** Confirm by experiment that the compositor renders a mirror into a window carrying the exact style set this app will ship, and that an owned overlay reliably sits above it.
- **Requirements:** Unblocks R7, R9. Validates KTD5, KTD9. Checks the Goal Capsule stop condition.
- **Dependencies:** None.
- **Files:** `spike/MirrorSpike/` (throwaway; no test project)
- **Approach:**
  1. Create a popup window with no caption and no sizing border, topmost, layered, input-transparent, and non-activating — the shipping style set, not a plain window. Register a thumbnail against a running mpv or Explorer window.
  2. Create a second borderless, non-activating popup **owned by** the first, and confirm its content stays above the mirror without any topmost juggling.
  3. Check that the destination rectangle behaves as expected under per-monitor scaling — whether it wants physical or logical client pixels.
  4. Check the source-client-area-only property against a maximized source.
- **Execution note:** Half a day, not more. The overlay question is already settled by documentation; this unit exists to catch the style combination failing, which is the expensive surprise. Commit the spike and its deletion as two separate commits so the deletion is a deliberate act rather than a cleanup someone forgets.
- **Test scenarios:** `Test expectation: none -- throwaway spike, deleted at the end of the unit.`
- **Verification:** The implementer has seen a mirror render inside the shipping style set with an owned overlay above it, and has written down the destination-rectangle scaling answer. If the mirror does not render, this is the Goal Capsule stop condition — halt and re-plan.

### U2. Project skeleton, tray presence, and global hotkeys

- **Goal:** A single-instance app with no main window, a tray entry, and two working global hotkeys that fire regardless of focus.
- **Requirements:** R13, partially R10 and R12 (the hotkeys, not what they open).
- **Dependencies:** None. Runs in parallel with U1.
- **Files:** `src/WindowPip/WindowPip.csproj`, `src/WindowPip/NativeMethods.txt`, `src/WindowPip/app.manifest`, `src/WindowPip/App.xaml`, `src/WindowPip/App.xaml.cs`, `src/WindowPip/Host/TrayHost.cs`, `src/WindowPip/Host/HotkeyRegistrar.cs`, `src/WindowPip/Host/SingleInstanceGuard.cs`, `src/WindowPip/Host/MessageOnlyWindow.cs`, `src/WindowPip/Config/AppConfig.cs`, `src/WindowPip/Config/ConfigStore.cs`, `tests/WindowPip.Tests/WindowPip.Tests.csproj`, `tests/WindowPip.Tests/ConfigStoreTests.cs`
- **Approach:**
  1. Create the project with the four settings KTD3 names — unsafe blocks, x64, package references during markup compilation, no overflow checking — plus WPF enabled and no startup window.
  2. Declare per-monitor DPI awareness v2 in the manifest (KTD7).
  3. Take a named-mutex single-instance guard **before** registering anything. Without it a second launch produces two tray icons and a hotkey-conflict message that accuses the first instance.
  4. Receive the hotkey message through a message-only window, since the app has no main window to receive it.
  5. Register both hotkeys with the no-repeat flag, so holding the combination does not open the picker repeatedly. Surface a clear message naming the combination when one is already owned elsewhere.
  6. Split config into a pure serializable record and a thin file layer so its tests never touch disk. Write a schema version from the first save.
- **Patterns to follow:** None exist yet — this unit establishes them. Keep every generated-interop call behind a small named wrapper so later units never touch generated types directly.
- **Test scenarios:**
  - Config round-trips: a record with non-default hotkey specs and geometry serializes and deserializes equal.
  - Missing config yields defaults rather than throwing.
  - An unparseable hotkey spec falls back to that hotkey's default and leaves the rest of the config intact.
  - An unknown schema version loads what it recognizes rather than discarding the file.
  - Manual: both hotkeys fire while a maximized editor has focus.
  - Manual: holding a hotkey down fires it once, not repeatedly.
  - Manual: launching a second copy exits quietly, leaving one tray icon and no conflict message.
  - Manual: a hotkey already owned by another application produces a message naming which combination failed.
- **Verification:** The app starts with no window, shows one tray entry, survives a second launch attempt, and both hotkeys respond from another application's focus.

### U3. The mirror frame window

- **Goal:** A borderless, always-on-top, non-activating window that can be dragged and resized under app control, preserves an aspect ratio, and shrinks well below the size Windows normally allows.
- **Requirements:** R5, R6, R8 (topmost and non-activating only; click-through arrives in U6).
- **Dependencies:** U2.
- **Files:** `src/WindowPip/Mirror/FrameWindow.cs`, `src/WindowPip/Mirror/FrameGeometry.cs`, `src/WindowPip/Config/ConfigStore.cs`, `src/WindowPip/NativeMethods.txt`, `tests/WindowPip.Tests/FrameGeometryTests.cs`
- **Approach:**
  1. Create the window as a popup with no caption and no sizing border, topmost, and non-activating. Non-activating is what keeps the "glancing never moves focus" criterion true, and it is a style, not a behavior to code around.
  2. Write no minimum-size handler. Per KTD9 the message never arrives for this style, so a handler would be unreachable code and the Definition of Done forbids shipping it.
  3. Drive drag and resize from the app rather than the system sizing loop, exposing them as methods the interaction controller calls in U6.
  4. Raise a geometry-changed event rather than reaching out to anything. The frame does not know the overlay exists.
  5. Keep all aspect-ratio and clamping arithmetic in `FrameGeometry` as pure functions. Note that the compositor already letterboxes inside the destination rectangle, so this arithmetic decides the frame's outer shape, not the image's fit.
  6. Read the size floor and control threshold from config rather than constants.
- **Execution note:** Mostly window-style work. Prefer running the app and looking at the frame over building test scaffolding around the window itself.
- **Test scenarios:**
  - A landscape source resized to a taller-than-wide request returns a size matching the source's ratio.
  - A portrait source produces a portrait frame, confirming the ratio comes from the source rather than an assumption.
  - A request below the configured floor returns the floor, never zero or negative.
  - A request larger than the source is allowed and still preserves the ratio.
  - Applying KTD11 to a new source ratio keeps width and changes height.
  - Manual: the frame drags to a screen corner and resizes to roughly a sixth of its starting width without snapping back.
  - Manual: clicking the frame does not take focus from the editor.
- **Verification:** The frame sits above a maximized editor, resizes smoothly to corner size keeping its shape, and never steals focus.

### U4. Attach, detach, and watch the source

- **Goal:** The frame shows a live mirror of a chosen window and reacts correctly when that window is occluded, minimized, or closed.
- **Requirements:** R1, R2, R3, R4, R14, R16, R18. Realizes F3.
- **Dependencies:** U3.
- **Files:** `src/WindowPip/Mirror/ThumbnailMirror.cs`, `src/WindowPip/Mirror/MirrorController.cs`, `src/WindowPip/Mirror/SourceWatcher.cs`, `src/WindowPip/Mirror/SourceState.cs`, `src/WindowPip/Mirror/TrayStatusText.cs`, `src/WindowPip/Host/TrayHost.cs`, `src/WindowPip/NativeMethods.txt`, `tests/WindowPip.Tests/SourceStateTests.cs`, `tests/WindowPip.Tests/TrayStatusTextTests.cs`
- **Approach:**
  1. Implement the KTD1 seam in `ThumbnailMirror` with exactly the four members KTD1 names, and hold the invariant that the frame paints nothing.
  2. Drive the destination rectangle from the frame's client area, using the scaling answer U1 recorded.
  3. Use the source-client-area-only property so the source's title bar and border never appear.
  4. Have `MirrorController` own the one-at-a-time rule, unregistering the previous source before registering the next, and apply KTD11 on the swap.
  5. Give `SourceWatcher` its own slow tick, independent of anything in U6. It probes the source and hands a plain record to `SourceState.Classify`.
  6. Emit state changes as events only on transition, so the controller never re-registers a thumbnail on a tick where nothing changed. The tray subscribes to those events rather than being pushed to.
- **Execution note:** Write `SourceState.Classify` and `TrayStatusText` before the Win32 plumbing. They are pure, they are what AE1 actually asserts, and they are quick.
- **Test scenarios:**
  - A probe reporting alive and not iconic classifies as live.
  - A probe reporting iconic classifies as not-updating.
  - A probe reporting the handle is no longer a window classifies as gone.
  - A probe reporting cloaked but not iconic classifies per the decision recorded in Outstanding Questions.
  - Two identical consecutive probes emit one state, not two — the no-re-register guarantee.
  - Tray status text for a source with a very long title truncates to the shell's buffer length without corrupting the string.
  - Tray status text differs between live and not-updating for the same source.
  - Manual, covers the occlusion case in AE1: mirror mpv, maximize the editor over it, confirm the frame keeps updating.
  - Manual, covers the minimize case in AE1: minimize the source and confirm the frame **holds the last frame it received** — not a blank frame — while the indicator says it stopped updating. Restore and confirm it resumes.
  - Manual, covers AE5: close the source and confirm the frame disappears and the tray returns to idle.
  - Manual, covers AE6: attach a source with a different aspect ratio and confirm the frame keeps its position and width while the height changes.
  - Manual, covers AE2: play DRM-protected video in Edge and confirm the frame is black with audio continuing. Record the result against the untested prediction in Dependencies.
  - Manual, covers R3: click and type at the frame and confirm nothing reaches the source.
- **Verification:** A mirror of a real window survives occlusion, freezes honestly on minimize, and cleans up on close.

### U5. The window picker

- **Goal:** A hotkey-summoned, keyboard-only picker that lists user-facing windows, marks the ones that cannot be mirrored, and filters as the user types.
- **Requirements:** R10, R11. Realizes F1.
- **Dependencies:** U2, U4.
- **Files:** `src/WindowPip/Picker/PickerWindow.xaml`, `src/WindowPip/Picker/PickerWindow.xaml.cs`, `src/WindowPip/Picker/WindowEnumerator.cs`, `src/WindowPip/Picker/WindowListFilter.cs`, `src/WindowPip/NativeMethods.txt`, `tests/WindowPip.Tests/WindowListFilterTests.cs`
- **Approach:**
  1. `WindowEnumerator` walks top-level windows and produces plain records carrying everything the filter needs so the filter never calls back into Win32: handle, title, executable name, root-ancestor handle, owner handle, last-active-popup handle, visible, iconic, cloak value, tool-window flag, app-window flag, display affinity, and the window rectangle.
  2. `WindowListFilter` turns those records into what the picker shows. It is pure and it is the main testable seam in the app (KTD6). Order the checks cheapest-and-most-eliminating first.
  3. Follow the documented user-facing rules rather than an intuition: a tool window is excluded *unless* it also carries the app-window flag; an owned window is excluded *unless* it carries the app-window flag or is the last active popup of its chain, in which case it stands in for its owner.
  4. Annotate rather than exclude for the two unavailable cases: iconic, and a display affinity that would render the mirror blank.
  5. The picker takes focus on open, filters on each keystroke, moves selection with the arrow keys, commits with Enter, and on Escape dismisses and returns focus where it came from.
  6. Unavailable entries render visibly unselectable rather than hidden, so the user learns why a window is missing.
- **Execution note:** Write `WindowListFilter` test-first. It is the one piece with real branching and the part that would otherwise be debugged through the UI.
- **Test scenarios:**
  - A cloaked window is excluded even when it reports itself visible.
  - A tool window is excluded.
  - A tool window that also carries the app-window flag is **included**.
  - An owned window is excluded.
  - An owned window carrying the app-window flag is **included**.
  - An owned window that is the last active popup of its chain is included in place of its owner, and its owner does not also appear.
  - A window whose root ancestor is not itself is excluded.
  - A window with an empty title is excluded.
  - A window with a zero-width or zero-height rectangle is excluded.
  - A window belonging to a known shell-internal executable is excluded.
  - A minimized window is included but flagged unavailable, covering the picker half of AE1.
  - A window whose display affinity excludes it from capture is included but flagged unavailable — the case R11 exists for and the one that would otherwise register successfully and render blank.
  - Two windows of the same process with distinct titles both appear.
  - Filter text matches on title and executable name, case-insensitively.
  - Filter text matching nothing yields an empty list rather than the unfiltered list.
  - Manual: the picker opens on the hotkey over a topmost frame and is visible, is fully drivable without the mouse, and on Escape returns focus to the editor without attaching.
- **Verification:** The picker opens over a maximized editor, filters to a target in a few keystrokes, and attaches on Enter.

### U6. Click-through, the grab modifier, and hover controls

- **Goal:** The frame stops swallowing clicks, reveals controls on hover, hides them when small, and becomes grabbable while a modifier is held.
- **Requirements:** R7, R8, R9. Realizes F2.
- **Dependencies:** U1, U3, U4.
- **Files:** `src/WindowPip/Interaction/CursorPoller.cs`, `src/WindowPip/Interaction/PointerStateMachine.cs`, `src/WindowPip/Interaction/FrameInteractionController.cs`, `src/WindowPip/Overlay/OverlayWindow.cs`, `src/WindowPip/Mirror/FrameWindow.cs`, `src/WindowPip/Config/ConfigStore.cs`, `src/WindowPip/NativeMethods.txt`, `tests/WindowPip.Tests/PointerStateMachineTests.cs`
- **Approach:**
  1. Make the frame input-transparent by default (KTD4). **Not layered** — U3 established the bit cannot be kept on this window and nothing needs it; see the findings below.
  2. `CursorPoller` only emits samples — cursor position, modifier state, mouse-button state — on the two-tier schedule KTD4 sets, using a coalescable timer and dropping to a slow tick while the pointer is away. It runs no timer at all only while nothing is attached.
  3. `PointerStateMachine` is pure and level-triggered per KTD10, with hysteresis on both the bounds edge and the size threshold so a pointer resting on the boundary does not chatter.
  4. `FrameInteractionController` is the only component that commands: it sets the frame's input transparency and shows, hides, and positions the overlay in response to the frame's geometry-changed event. Nothing else touches the frame's style bits.
  5. Create the overlay as a non-activating popup **owned by** the frame (KTD5), and keep it hidden except in the inside and grabbed states.
- **Test scenarios:**
  - Outside plus in-bounds sample yields inside.
  - Inside plus out-of-bounds sample yields outside.
  - Inside plus modifier-down yields grabbed.
  - Grabbed plus modifier-up **with a button still down** stays grabbed — the mid-drag case.
  - Grabbed plus modifier-up with no button down and the pointer still in bounds yields inside, not outside.
  - Grabbed plus modifier-up with no button down and the pointer out of bounds yields outside.
  - Outside plus modifier-down does not grab.
  - Grabbed ignores in-bounds changes while a button is down, so a drag that leaves the frame does not drop the grab.
  - Repeated identical samples converge and stay converged — the level-triggered invariant. **Restated in U6.** It previously read "any state fed a repeated identical sample returns the same state", which cannot hold alongside the "outside plus modifier-down does not grab" scenario above it: refusing to grab on arrival is precisely what makes `Outside → Inside → Grabbed` take two samples. Convergence is the property that actually rules out a stuck or oscillating machine, and it permits the deliberate two-step guard.
  - Controls-shown is true only when inside or grabbed, and at or above the threshold.
  - A pointer oscillating across the bounds edge within the hysteresis margin does not change state.
  - Manual, covers AE4: click inside the frame without the modifier and confirm the click lands in the editor beneath; hold the modifier and confirm the frame takes it.
  - Manual, covers AE3: shrink below the threshold, confirm hover shows nothing, then confirm the grab modifier still adjusts the frame.
  - Manual: hover above the threshold shows controls and moving away hides them.
  - Manual: release the modifier mid-drag and confirm the frame stays under the pointer until the button is released.
  - Manual, the Success Criteria measurement: leave the frame live with the pointer elsewhere for several minutes and confirm no measurable CPU.
- **Verification:** The frame can be worked around and worked through, never traps an unintended click, and never stays stuck in a grabbable state.

### U7. Persistence, monitor placement, and scaling

- **Goal:** The frame reappears where and how the user left it, including on a second monitor with different scaling.
- **Requirements:** R15, R17.
- **Dependencies:** U3, U6.
- **Files:** `src/WindowPip/Config/ConfigStore.cs`, `src/WindowPip/Config/AppConfig.cs`, `src/WindowPip/Mirror/FrameGeometry.cs`, `src/WindowPip/Mirror/FrameWindow.cs`, `tests/WindowPip.Tests/FrameGeometryTests.cs`, `tests/WindowPip.Tests/ConfigStoreTests.cs`
- **Approach:**
  1. Persist geometry as logical units plus the hardware-derived display identity KTD7 requires, never device pixels and never a device name or screen index.
  2. Handle the DPI-change message on the frame by taking the suggested rectangle as given. **Clarified in U7**: "rescaling to" invited computing it, and the system has already done that computation correctly, including at fractional scale factors. Taking it whole is also what retired `FrameGeometry.Rescale`, whose only two callers-in-waiting both turned out to have a better source of the answer.
  3. On startup, restore onto the recorded display when it is still attached, and fall back to the primary display when it is not.
- **Test scenarios:**
  - Geometry saved at one scale factor and restored at another yields the same physical size.
  - A saved display identity that matches no attached display falls back to the primary display with the frame fully on screen.
  - A saved position that would place the frame entirely off screen is clamped back into visible bounds.
  - A saved position partially off screen is clamped so the frame is fully visible. **Note the difference from U6**, which was not spelled out and needed two functions rather than one: a live drag only has to stop the frame being lost entirely, because the user is holding it on purpose, while a restore has to bring it back wholly on screen, because nobody is holding it and a half-off frame reads as the tool having lost track of itself. `ClampIntoBounds` serves the first, `ContainInBounds` the second.
  - Geometry restored onto a display whose scale differs from the one the app started on keeps its physical size. **Added in U7.** The scale must be read from the display being restored *to*, not from the frame, which at startup has not moved yet and reports the primary display's scale. Restoring a frame left on a 150% display would otherwise bring it back two-thirds the size, and the bug is invisible on a single-display machine.
  - Config written by U2's schema version still loads after this unit adds fields.
  - Manual: drag the frame between two monitors with different scaling and confirm it neither grows nor shrinks on screen.
  - Manual: restart the app and confirm the frame returns to the same corner at the same size.
  - Manual: undock or replug a display and confirm the frame lands somewhere visible rather than off screen.
- **Verification:** Position and size survive a restart and a monitor change without drift.

---

## Implementation Findings

Learned by building and by reading live windows, not by planning. Recorded here so
the document stops disagreeing with the code. Where one of these amends a decision,
the amendment is also written into that decision.

**Interop and build (U2–U4)**

- **`PlatformTarget x64` is load-bearing**, exactly as KTD3 predicted: `GetWindowLongPtr` and `SetWindowLongPtr` are not generated for an architecture-neutral build.
- **CsWin32 generates `internal` types**, so every wrapper that touches one is `internal` too and the app grants `InternalsVisibleTo` to the test assembly. This is the pattern, not a workaround.
- **`EmitCompilerGeneratedFiles` is on** so the real generated signatures can be read rather than guessed. It has paid for itself twice: it settled the thumbnail handle type in one step, and it is how U6 learned that CsWin32 offers both a `SafeHandle` and a raw `HCURSOR` overload of `LoadCursor` — the safe one would call `DestroyCursor` on a *shared system* cursor.
- **The DWM thumbnail handle is a bare `nint`**, not a typed `HTHUMBNAIL`.
- **The solution file is `WindowPip.slnx`** (the .NET 10 XML format), not `.sln`.

**Window styles (U3, U6)**

- **`WS_EX_LAYERED` is absent from the frame and must stay absent.** `HwndSource` resets the extended style while WPF brings its render target up, so the bit is gone whether passed at creation or forced afterwards. Nothing in v1 needs it: click-through comes from `WS_EX_TRANSPARENT`, which does not require layering. `SetLayeredWindowAttributes` was therefore failing silently and has been removed, along with its `NativeMethods.txt` entry. If whole-window opacity is ever wanted, the bit must be re-established *after* WPF finishes initialising. Full reasoning lives at the style-set comment in `src/WindowPip/Mirror/FrameWindow.cs`.
- **The overlay is the instructive contrast**: it *does* carry `WS_EX_LAYERED`, because WPF's `AllowsTransparency` sets and manages that bit itself. The difference is ownership of the pixels — the frame must not have any, the overlay must.
- **A style change does not take effect until `SetWindowPos` is called.** `SetWindowLongPtr`'s own remarks say certain window data is cached. Both the frame's input-transparency toggle and the overlay's style application follow with a `SWP_FRAMECHANGED` call. The click-through requirement rests entirely on this one toggle, so it does not get to depend on whether the cache happened to be cold.

**Units (U4, U6)**

- **Frame geometry is device pixels at runtime and logical units only when persisted.** `SetWindowPos` and `GetCursorPos` both speak device pixels; `FrameGeometryConfig` stores logical ones so the frame survives a move to a differently-scaled display (KTD7). Every configured length — minimum width, control threshold, edge-zone thickness — is logical and must be multiplied by the frame's scale before meeting a runtime rectangle. **This class of bug is invisible on a 100% display**, which is why it is written down rather than left to be caught by running the app.

**Verification technique**

- Enumerating the app's own top-level windows and reading their extended styles, rects, owners and z-order is how the `WS_EX_LAYERED` finding was caught in U3 and how U6's click-through and overlay behaviour were confirmed without a human at the screen. It does not replace the manual pass, but it settles every question of the form "is the bit actually set".

---

## Verification Contract

| Gate | Command | Applies to |
|---|---|---|
| Build | `dotnet build src/WindowPip/WindowPip.csproj -c Release` | U2 onward |
| Unit tests | `dotnet test WindowPip.slnx` | U2, U3, U4, U5, U6, U7 |
| Manual acceptance pass | Run the Release build against mpv, Chrome, and a maximized editor, and walk AE1 through AE6 | Before declaring the plan done |

The Win32 surface is verified by running the app, not by an automated harness. Building one that could drive real window creation, occlusion, and DPI changes would cost more than the tool itself. The automated gates cover the pure logic, which is where the plan's own risk assessment puts the likely bugs: the pointer state machine, source-state classification, window list filtering, frame geometry, tray status text, and config round-tripping.

This repo has no CI and no remote. The gates above run locally.

---

## Definition of Done

**Global**

- All seven units are complete and their verification statements hold.
- AE1 through AE6 have each been walked against a Release build, with AE2's result recorded against the untested DRM prediction in Dependencies.
- ~~U1's spike directory is deleted in its own commit.~~ **Void: no spike was ever written.** U1's two questions were answered by building U3 and U4 directly — the compositor does render into a bare popup carrying the shipping style set (confirmed by eye against a live mirror), and whether the app can paint above the mirror was settled by documentation before any code was written: it cannot, which is why the overlay is a separate owned window (KTD5). There is no `spike/` directory to delete.
- The two items under Outstanding Questions have been answered in the document, not just in someone's head: the size threshold default, and the cloaked-but-not-minimized classification.
- No unreachable code shipped — in particular no minimum-size handler, which KTD9 establishes can never be called for this window style.
- No abandoned experimental code remains from approaches that did not work out. Shipping them as commented-out blocks or unused files is not done.
- No source file copied from OnTopReplica or any other MS-RL project is present.
- The app starts with no window, lives in the tray, and mirrors a window that has no always-on-top of its own — the Success Criteria bar.

**Per unit**

Each unit is done when its listed test scenarios pass, its unit tests are green, and its Verification statement is true of a running build.
