# Manual test checklist: the same alert options on all three pages

Not yet run in game. Brief: [../briefs/unify-alert-options.md](../briefs/unify-alert-options.md). Record pass / fail / notes for each line.

## Screen glow controls match

- [ ] Open Boss Bind, a summon's Screen glow tab and a skill's Screen glow section. Each shows Pattern, Motion, Colour, Strength, Max duration and Fade, with the same words.
- [ ] Motion Pulse, Heartbeat, Swell and snap or Wander shows a Speed slider beside it; Ramp up shows a Time slider; Steady shows neither (all three pages).
- [ ] Boss Bind: turn Screen glow on, pick Vignette, Heartbeat, strength 40 %, max duration 4 s, Test: the screen glow looks like that and lasts about 4 s.
- [ ] Summon: the same, with Test on the summon.
- [ ] Changing a value on one page changes nothing on the others.

## "Lasts" is gone

- [ ] A skill's Screen glow section and the Screen Glow (Skills) defaults card have no "Lasts", "Set time", "Until used" or "At most"; they have one "Max duration".
- [ ] A skill's Glow section and the Alerts page's glow card have no "Lasts", "Set time", "Until used" or "At most"; the length slider is "Max duration".
- [ ] A skill's glow stays until you use the skill, or the max duration if you don't. Using the skill ends it.
- [ ] A skill's screen glow stays until you use the skill, or the max duration if you don't. Using the skill ends it.
- [ ] A skill's early-warning screen glow still has its own Length.

- [ ] A summon's Glow tab has "When" and one "Max duration" (no "Lasts", "At most" or "Length"). The glow stays until you recast (Each warning) or use the skill (Off CD), or stops after the max duration.

- [ ] A summon's Glow tab also has Speed, Strength and Fade sliders; changing them changes how that summon's slot glows.

## Saved settings

- [ ] A summon set to Until recast with At most 12 s shows Max duration 12 s after updating; one set to Set time 30 s shows 30 s.
- [ ] Before updating, set one skill's glow to Until used with At most 20 s: after updating its Max duration shows 20 s.
- [ ] Before updating, set one skill's screen glow to Until used with At most 20 s, and another to Set time 2 s. After updating: the first shows Max duration 20 s, the second 2 s.
- [ ] A summon with a screen glow set before updating shows the same pattern, motion, colour, strength, length and fade, with Speed 100 % and Time 3.0 s.
- [ ] Boss Bind keeps its colour and on/off switches; the other options start at Edges, Steady, 70 %, 2 s, 500 ms.
- [ ] Close and reopen the app: every value above is kept.
