# GlowBench (dev-only, not shipped, not in the solution)

Measures the CPU cost of a full-screen Orbit-style glow window presented two ways, and checks click-through and focus.
Run on Windows with a window beneath it to click through to, in Release:

    dotnet run --project tools/MapleOverlay.GlowBench -c Release -- --mode a --fps 30 --seconds 180

- `a`: as the app does today (`AllowsTransparency`, layered window).
- `b`: DWM recipe (no `AllowsTransparency`, `DwmExtendFrameIntoClientArea(-1)`, `WS_EX_LAYERED` kept with `SetLayeredWindowAttributes`).
- `c`: like `b` without `WS_EX_LAYERED`.

Results go to `glowbench-<mode>.log`: CPU per 5 s (percent of one core), the final average and median, the WPF render tier
(0 = software rendering, result won't generalise), and any mouse, key or activation message that reached the window.
Also check by eye: soft glow edges (no black or white fringe), no shadow or rounded corners, not in Alt+Tab, no flash on show.
