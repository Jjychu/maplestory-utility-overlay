# Expanded UI frames

Real GMS frames from the maintainer, used only as test fixtures for [briefs/expanded-ui.md](../../../docs/briefs/expanded-ui.md). They are never shipped.

- Each was saved with the app's "Save debug screenshot" (the clean frame, as the app captures it): the whole client area of a game window that was dragged bigger than the scene, a scene of one of the game's resolutions inside it, and the game's dark background (about RGB 18, 19, 21, with a 1 px lighter border at the window's edge) in the extra space.
- The scene's top edge is always at y = 0.
- Character names, guild tags, other players' name tags, the party widget and chat lines are blurred; the buff bars, quickslots and boss bar are left untouched. The extra space holds the chat log (blurred) and, in some frames, an inventory window.
- File names say `<scene size>-in-<window size>-left<scene's left edge in pixels>`.

| File | Window | Scene | Scene left | Extra space |
|------|--------|-------|------------|-------------|
| `1280x720-in-1628x720-left0.png` | 1628x720 | 1280x720 | 0 | right only (inventory) |
| `1280x720-in-1604x768-left102.png` | 1604x768 | 1280x720 | 102 | left, right and below (chat) |
| `1280x720-in-1896x1032-left102.png` | 1896x1032 | 1280x720 | 102 | left, right and below (chat) |
| `1920x1080-in-1920x1216-left0.png` | 1920x1216 | 1920x1080 | 0 | below only (chat) |
| `1920x1080-in-2348x1216-left96.png` | 2348x1216 | 1920x1080 | 96 | left, right and below |
| `1024x768-in-1296x988-left0.png` | 1296x988 | 1024x768 | 0 | right and below (chat) |
| `1024x768-in-1766x988-left470.png` | 1766x988 | 1024x768 | 470 | left, right and below (chat) |
| `1366x768-in-2108x988-left470.png` | 2108x988 | 1366x768 | 470 | left, right and below (chat) |

Not covered: a scene at the far right of the window with the extra space only on its left.
