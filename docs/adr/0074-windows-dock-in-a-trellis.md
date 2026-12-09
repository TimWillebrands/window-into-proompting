# Windows dock in a trellis

> Status: accepted. The working guide is the `partytown-ui` skill; the behaviour is modelled on
> [TrellisWM](https://trelliswm.app/), a fractal window manager for the Mac.

The Desktop only overlapped windows, with Aero-style snapping to the left half, the right half or maximised. With a
World, a Board, Messenger conversations and Places open together, people spent their time shuffling overlapping
windows, and snapping gave at most two side by side.

## Decision

1. **Docked windows share the screen in a tree of splits and never overlap.** Dropping a window on the edge of the
   screen docks it beside everything in view; on the edge of a docked window, the newcomer shares that window's
   place. The tree nests as deep as you like. Dragging the gap between two docked windows resizes those two only.
2. **The Desktop is one place in the trellis.** It is a leaf like any window, where windows float, overlap and resize
   as they did on XP. New windows open there, so nothing moves until someone docks a window. It can be hidden; its
   neighbours take its room.
3. **A camera frames one node of the tree.** The root is everything. Framing a window (double-click its title bar,
   Maximise, `Ctrl+Alt+Enter`) gives it the whole screen; stepping out, in, to a neighbour, back and forward, and nine
   saved views move the camera. A window too small to use at the current zoom is drawn as a Luna tile; a group too
   small becomes one tile lined with its splits. Focusing a window that is out of view moves the camera out just far
   enough to show it.
4. **Tabs.** Pausing over the middle of a window while dragging another makes them tabs of one frame, docked or
   floating. A tab drags out on its own; the title bar drags the whole group.
5. **Minimise keeps the place.** A minimised docked window gives its room to its neighbours and comes back to the same
   spot; so does the camera, which framed it.
6. **One motion.** Every layout change (dock, close, minimise a neighbour, a camera move) glides each window from its
   old place to its new one with `--ui-dur-move`, a crossfade under Reduce Motion.
7. **The state stays pure and serialisable.** `windowReducer` owns the tree (`dock`), floating tab groups (`groups`),
   the camera (`view`, `back`, `ahead`, `views`) and `desktopHidden`; the app persists it with the rest of the
   desktop in the URL. Geometry is pure functions in `WindowManager/dock.ts`.

## Consequences

- `snap` stays as an action: left and right dock beside the view, top maximises.
- Shortcuts are `Ctrl+Alt` (TrellisWM's `⌃⌥`), which macOS VoiceOver also uses; they are ignored with AltGr and can
  be turned off with `shortcuts={false}`. Docking by keyboard goes through the title bar's and taskbar button's menus,
  and seams resize with the arrow keys.
- A program sees `useWindowMinimised()` whenever its window is not on screen: minimised, a background tab, a tile or
  out of view.
- Not taken from TrellisWM: per-app opt-out, "split with a new window" (`⌃⌥N`) and trackpad pinch without a modifier.
