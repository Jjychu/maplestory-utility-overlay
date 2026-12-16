# Glow variety addendum: two more screen patterns, five more quickslot styles

Handoff for the thread already building [glow-variety.md](glow-variety.md). Same approach, same rules; this adds to that brief and changes nothing in it. Append these as extra values after the ones already planned, so saved numbers keep their meaning.

- **Goal:** more variety in how a ready skill shows itself, picked from a second live preview (a browser canvas mock of a game screen; it is a guide to the look, not pixel-exact).
- **Approach:** one builder each, next to the existing ones: `ScreenBorder.cs` for the screen patterns, `GlowVisuals.cs` for the quickslot styles. Enum values go at the end of `ScreenGlowPattern` and `GlowStyle` (after `SparkleEdge` and `Sparkle`). Add them to the settings pickers and the `GlowStyles.All` list after the existing entries. Pure timing/geometry maths goes in testable helpers like `GlowMotion`.
- **Scope:**
  - **Screen glow patterns (2):** Scanline, Searchlights.
  - **Quickslot glow styles (5):** Radar sweep, Scan line, Neon flicker, Confetti burst, Glitch split.
  - **No new motions.** None of the previewed motions (Echo, Surge, Flutter, Beacon) were picked. Every new look must work with every existing motion, Fade on and off, and Hold.
  - **Not included (previewed, not picked):** screen Corner flares, Tide, Crackle, Prism edge; quickslot Flame. Add them to the brief's "not included" list.

## Looks

Sizes are relative to the glow margin / cell size so they scale with the game area like the existing styles. Times are at 100 % motion speed; the speed slider scales anything that repeats.

### Screen glow: Scanline
- A faint edge wash (about 30 % of the Edges pattern's strength, about 30 px deep) sits under everything.
- A bright horizontal band travels top to bottom across the full width: about 76 px tall at the 300 px-tall preview (about 25 % of screen height), a soft gradient from clear at the top to its brightest at the leading (bottom) edge, which has a crisp bright line.
- One pass takes roughly 2.3 s, including a short off-screen gap before it restarts (it travels from just above the top to just below the bottom, about 125 % of the screen height per pass).
- Colour is the chosen glow colour; the leading edge may go toward white. Strength from the chosen intensity and the motion.
- Cheap to draw (one gradient band plus the wash).

### Screen glow: Searchlights
- Two beams start near the bottom corners (about 30 px in from each side, at the bottom edge) and fan upward as narrow cones (half-angle about 10 degrees, length about 1.25 x screen height), brightest at the base and fading to nothing at the tip.
- Each beam sweeps side to side on its own slow sine (about 1.3 rad/s, the two out of phase by about 1.8 rad), swinging roughly 0.45 rad either side of straight up, so they cross and part.
- A very faint edge wash (about 18 % strength, about 20 px) under them.
- The beams are always inside the screen; nothing is drawn outside it. Check the beam gradients are cheap (two radial gradients, two triangles); if not, drop to a single linear gradient per beam.

### Quickslot glow: Radar sweep
- A faint ring (about 35 % strength) round the cell, plus a rotating wedge clipped to the cell's rounded square, centred on the cell centre.
- The wedge is a conic gradient: clear for the first third, then a tail that brightens to a crisp leading edge (about 80 % strength) at the front, then clear. About 0.8 turns a second, clockwise.
- Stays inside the cell (clipped), so no spill onto neighbours.

### Quickslot glow: Scan line
- A faint ring (about 40 %) round the cell.
- A bright thin line (white-leaning, 2 px at the cell size in the preview) moves from the cell's top to its bottom with a trail behind it fading up over about 40 % of the cell height, clipped to the cell.
- About 0.9 cell heights a second, with a short gap off the cell before it restarts (about 1.3 cell heights per pass).

### Quickslot glow: Neon flicker
- A bright ring with a strong halo (blur about 45 % of the cell size) and a thin white inner line (about 60 %).
- Like a faulty neon sign: mostly steady, with brief drop-outs to about 15 % of strength (ring, halo and inner line together). Drop-outs come from a fast flicker (about 43 rad/s) gated by a slow one (about 5 rad/s), plus a rare long one (about 3 % of the time). The pattern is irregular but should be deterministic from time (no stored random state), so previews and tests can fix it.
- Stays within the glow margin.

### Quickslot glow: Confetti burst
- A bright ring that eases down in strength over each burst, with small squares flying outward from the cell centre.
- 16 particles per burst; each has its own angle (evenly spread plus a small jitter), speed and size (about 5-10 % of the cell), mostly the glow colour with about one in three white. They travel from about half a cell out to about 1.1-1.5 cells out and fade as they go.
- One burst every ~1.2 s (0.85 bursts a second at 100 %).
- Particles are drawn with a fixed per-index seed (deterministic). They must stay inside the glow margin: clamp the travel to the margin so they never spread far onto neighbouring cells; at the preview scale they overshoot, so scale the distance to the margin when building it.

### Quickslot glow: Glitch split
- Two offset outlines of the cell, one red-pink and one cyan, drawn additively on either side of the ring (about 2.5 % of the cell width apart), over a normal ring at about 70 % strength.
- A fast flicker (about 37 rad/s, on roughly 20 % of the time) makes the offset jump to about 7.5 % of the cell width and adds a thin horizontal tear bar in the glow colour at a random row (rows change about 30 times a second while it's on).
- The two ghost colours are fixed (red-pink and cyan), not the chosen colour; the ring and the tear bar use the chosen colour. Note this in the picker label or tooltip so people aren't surprised.
- Offsets must not exceed the glow margin.

## Likely files
Same as the main brief, plus these places for the new values: `Core/Alerts/IAlertServices.cs` (`ScreenGlowPattern`), `Core/Alerts/GlowStyle.cs` (`GlowStyle` and `GlowStyles.All`), `App/Alerts/ScreenBorder.cs`, `App/Alerts/GlowVisuals.cs`, `App/Alerts/AlertWindow.cs` and `FlashService.cs` (dispatch and margin sizing), the settings pickers and previews, matching tests, and `docs/spec.md` / `docs/decisions.md`.

## Acceptance criteria
- Each new value shows in its picker, previews with Test, and saves and loads; an old settings file still loads with the same looks; unknown values still fall back as the existing lenient converters do.
- Every new look works with every motion, Fade on and off, and Hold; it ends cleanly, and cancelling fades it out like the existing looks.
- Quickslot styles stay inside the glow margin and never spread far onto neighbouring cells; they scale with the window size or game area like the existing styles.
- Click-through and no focus stealing, as before; detection unaffected.
- CPU: measure Scanline and Searchlights in a Release build against the existing orbit (about 6 % of a core at 20 frames a second); each stays within that frame-rate budget or is simplified first. Check the quickslot styles do not raise CPU noticeably with several cells lit.
- Pure helpers get unit tests: scan band position and wrap, searchlight angle, radar wedge angle, neon drop-out gating (deterministic), confetti particle positions and margin clamp, glitch offset gating; including speed scaling where the look repeats.
- Docs: add a dated row to the Decisions table in `docs/decisions.md` and update the Planned line in Status; update `docs/spec.md` for the new pickers.

## Open questions
- Searchlights and Scanline on a very small or very wide game area: should the band height and beam length follow the screen height or the game area? Suggested: the game area, same as the existing patterns.
- Glitch split's fixed red and cyan: acceptable, or should the ghosts be hue-shifted from the chosen colour? Suggested: fixed, because the effect reads as a glitch only with that colour pair.

## Settled
- Scanline and Searchlights follow the game area, like the existing patterns. Glitch split keeps its fixed red and cyan ghosts (named in its picker label).
- Update 2026-12-16: Searchlights and Glitch split were removed after trying them. Quickslot Embers came back (sparks only, no ring, bigger sparks).
- Update 2026-12-16: the quickslot Embers style was removed again; the Embers screen glow stays.
