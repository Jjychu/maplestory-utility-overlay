# Expanded UI support

_Agreed 2026-12-15. In progress: the game area type and the capture side are built (see the Decisions table, 2026-12-16)._

- **Goal:** the app works when the game window is dragged bigger than the game scene ("expanded UI"). Detection, calibration, alerts and layout treat the scene as the game, not the whole client area.
- **Approach:**
  - **Game area.** A saved rectangle in client pixels: its top edge is always 0 (the scene touches the top of the window), its left edge can be anywhere, and its size is one of the game's resolutions, taken from the same list as the General page's silenced sizes.
  - **Drawing it.** The calibration wizard gets a first step where the player draws a box over the scene. The box snaps to the nearest resolution in that list with the aspect ratio kept. Left and Right arrows move its left edge; a modifier plus an arrow steps the size to the next resolution; Up and Down do nothing (the top edge is fixed). A label shows the resolution it snapped to.
  - **One value for everything.** Every place that reads the window size reads the game area instead: capture, the overlay's placement and clipping, the layout rules and the computed quickslot cells, banner and widget placement and anchoring, the screen glow, the calibration profile lookup and the calibration question. With no game area saved it equals the whole client area, so players who don't use expanded UI see no change.
  - **Recalibration.** Each new window size is treated as needing a calibration, as any new resolution is today. Moving the scene's left edge changes the window size in practice, so it is handled the same way; nothing is saved per character, and the app does not watch for the scene moving.
  - **Stay inside the game.** Banners, widgets and glows are kept inside the game area; the extra space is not used.
  - **Resizing.** The calibration question waits until the window size stops changing instead of coming up while the player is still dragging it.
- **Scope:**
  - In: the game area box, its wizard step and snapping, the arrow-key adjustment, routing every size reader through the game area, waiting for the resize to settle, tests with a window bigger than the scene, spec and decisions.
  - Out: automatic detection of the scene (the extra space is a flat dark colour, so it looks possible later), using the extra space for widgets, anything per character.
- **Likely files:** the capture window tracker and frame cropping; `MapleOverlay.Calibration` (profile model with the game area, the wizard's new step, the profile lookup key); the overlay window placement and `App/Alerts` (`BannerService`, `FlashService`, `ScreenBorder`); `App/Pipeline` (controller, quickslot cell maths, the calibration prompt and the resize wait); the layout rules and edit-layout code; `docs/spec.md`; `docs/decisions.md`.
- **Test material:** eight blurred frames in `tests/fixtures/expanded-ui/` (see its README), taken with the app's "Save debug screenshot": scenes of 1280x720, 1920x1080, 1024x768 and 1366x768 in windows from 1296x988 to 2348x1216, with the scene's left edge at 0, 96, 102 and 470, and the extra space on the right, below, or both.
- **Acceptance criteria:**
  - With a window bigger than the scene, detection, the quickslot cells, banners, widgets and the screen glow line up with the scene, checked against the fixtures.
  - The calibration question names the scene's resolution (not the window's) and does not appear while the window is still being dragged.
  - The drawn box snaps to a listed resolution and the arrow keys adjust it as above.
  - A window with no extra space behaves exactly as today.
  - Every place that reads the window size has a test with a window bigger than the scene.
  - A scene pushed to the far right of the window (extra space only on its left) is checked in game; none of the fixtures shows it.
- **Open questions:**
  - None open from the planning thread. To confirm when building: which modifier steps the size, and where the game-area step sits in the wizard's list.
