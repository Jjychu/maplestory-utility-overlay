using System.Diagnostics;
using MapleOverlay.Calibration;
using MapleOverlay.Calibration.Wizard;
using MapleOverlay.Core;
using MapleOverlay.Core.Calibration;
using MapleOverlay.Core.Detection;
using MapleOverlay.Features.Fatal;
using MapleOverlay.Features.SkillNotifier;
using MapleOverlay.Vision.BattleAnalysis;
using MapleOverlay.Vision.BossBar;
using MapleOverlay.Vision.BuffBar;
using MapleOverlay.Vision.Charges;
using MapleOverlay.Vision.Quickslot;
using CalibrationRect = MapleOverlay.Calibration.PixelRect;

namespace MapleOverlay.App.Pipeline;

/// <summary>A calibrated region in client-area pixels, for the debug view.</summary>
internal sealed record RegionBox(string Id, int X, int Y, int Width, int Height);

/// <summary>The detectors built for one client size, and what the debug view needs to describe them.</summary>
/// <param name="Detectors">Empty when there is no usable calibration.</param>
/// <param name="Profile">The profile used, e.g. <c>1280x720_default</c>; null when none.</param>
/// <param name="Regions">The profile's calibrated regions.</param>
/// <param name="Message">Why there are no detectors, or a short description.</param>
internal sealed record DetectorLoad(
    IReadOnlyList<IDetector> Detectors, string? Profile, IReadOnlyList<RegionBox> Regions, string Message)
{
    public static DetectorLoad None(string message) => new([], null, [], message);
}

/// <summary>Builds the detectors for a client size. Replaced by a fake in tests.</summary>
internal interface IDetectorLoader
{
    DetectorLoad Load(PixelSize clientSize);
}

/// <summary>Which calibrated icons carry a countdown (<see cref="IBuffCountdownWatcher"/>).</summary>
/// <param name="Watched">Icons to read now: matched without the number's area, and the number is read.</param>
/// <param name="Owned">True for a countdown module's icons; those not in <paramref name="Watched"/> aren't searched.</param>
internal sealed record CountdownIcons(IReadOnlySet<string> Watched, Func<string, bool> Owned)
{
    public static CountdownIcons None { get; } = new(new HashSet<string>(), _ => false);
}

/// <summary>Turns a calibration profile into detectors.</summary>
internal static class DetectorFactory
{
    /// <summary>
    /// How the live app searches: a buff that isn't showing is looked for every sixth frame (2.5 times a second at the
    /// default 15 fps; the counts follow the read rate, see <see cref="ReadRate"/>), because a full search per absent buff is most of the app's CPU use; Fatal every frame,
    /// because its first sighting starts its 30 s timer. A buff that is showing is followed on every frame.
    /// </summary>
    internal static readonly BuffBarDetectorOptions LiveBuffBarOptions = new()
    {
        AbsentSearchEveryFrames = 6,
        AbsentSearchEveryFramesById = new Dictionary<string, int> { [FatalModule.FatalIconId] = 1 },
    };

    /// <summary>A Burst or Mini Burst buff icon, of any character.</summary>
    internal static bool IsBurstIcon(string id) =>
        id.StartsWith("skill-notifier-burst", StringComparison.Ordinal) || id.StartsWith("skill-notifier-miniburst", StringComparison.Ordinal);

    /// <summary>
    /// An icon of the old buff timers ("buff-1", ...): a calibration can still hold one, and no feature reads it.
    /// </summary>
    internal static bool IsLeftOver(string id) =>
        id.StartsWith("buff-", StringComparison.Ordinal) && int.TryParse(id.AsSpan("buff-".Length), out _);

    /// <summary>
    /// The buff bar detector for <paramref name="profile"/>: the buff bar and optional favorites regions plus every
    /// template searched in them. Returns null if the profile has no buff bar region. Templates that list neither
    /// buff region (quickslot skills) are ignored by the detector itself. With <paramref name="character"/>, the other
    /// characters' burst buff icons are left out: one can look like a buff of this character's.
    /// </summary>
    public static BuffBarDetector? CreateBuffBar(
        CalibrationProfile profile, BuffBarDetectorOptions? options = null, CountdownIcons? countdowns = null, ReadRate? rate = null,
        DetectionRates? rates = null, CountdownIcons? counts = null, string? character = null)
    {
        ArgumentNullException.ThrowIfNull(profile);
        options ??= LiveBuffBarOptions with
        {
            Rate = rate,
            SearchEveryFramesAt15 = rates is null ? null : rates.SearchEveryFramesAt15,
            Pictured = IsBurstIcon,
        };
        if (!profile.TryGetRegion(KnownRegions.BuffBar, out var bar))
        {
            return null;
        }
        BuffSearchRegion? favorites = profile.TryGetRegion(KnownRegions.BuffFavorites, out var fav) ? ToRegion(fav) : null;
        countdowns ??= CountdownIcons.None;
        counts ??= CountdownIcons.None;
        var templates = profile.Templates
            .Where(t => !IsLeftOver(t.Id))
            .Where(t => character is null || !IsBurstIcon(t.Id)
                || t.Id == BurstSettings.IconIdFor(character, mini: false) || t.Id == BurstSettings.IconIdFor(character, mini: true))
            .Where(t => countdowns.Watched.Contains(t.Id) || !countdowns.Owned(t.Id))
            .Where(t => counts.Watched.Contains(t.Id) || !counts.Owned(t.Id))
            .Select(t => BuffIconTemplate.FromBgra(
                t.Id, t.SearchRegionIds, t.Image.Width, t.Image.Height, t.Image.Pixels.Span,
                hasCountdown: countdowns.Watched.Contains(t.Id), hasCount: counts.Watched.Contains(t.Id)));
        return new BuffBarDetector(
            profile.Key.ClientSize.Width, profile.Key.ClientSize.Height, ToRegion(bar), favorites, templates, options);
    }

    /// <summary>
    /// The quickslot ready-flash watch config for <paramref name="profile"/>: one cell per template searched in the
    /// quickslot region whose box (<c>SourceRect</c>) lies inside that region (templates boxed elsewhere, e.g. from the
    /// Skills window, don't mark a cell and are skipped). Thresholds come from <paramref name="thresholds"/>. Frames of
    /// another size than the profile's are ignored by the detector. Empty when the profile has no quickslot region.
    /// </summary>
    public static QuickslotWatchConfig QuickslotConfig(CalibrationProfile profile, QuickslotThresholds? thresholds = null)
    {
        ArgumentNullException.ThrowIfNull(profile);
        thresholds ??= QuickslotThresholds.Default;
        if (!profile.TryGetRegion(KnownRegions.Quickslots, out var region))
        {
            return QuickslotWatchConfig.Empty;
        }
        var cells = new List<WatchedQuickslotCell>();
        foreach (var template in profile.Templates)
        {
            if (!template.SearchRegionIds.Contains(KnownRegions.Quickslots))
            {
                continue;
            }
            if (!region.Contains(template.SourceRect) || !template.SourceRect.FitsInside(profile.Key.ClientSize))
            {
                Trace.TraceWarning($"Quickslot skill '{template.Id}' wasn't boxed inside the quickslots, so it isn't watched.");
                continue;
            }
            var box = new QuickslotBox(template.SourceRect.X, template.SourceRect.Y, template.SourceRect.Width, template.SourceRect.Height);
            var threshold = thresholds.For(profile.Key.FileName, template.Id);
            var effective = thresholds.ValidOverride ?? threshold ?? QuickslotWatchConfig.DefaultReadyThreshold;
            cells.Add(new WatchedQuickslotCell(template.Id, box, threshold, ReadyLevelOf(template, effective)));
        }
        return new QuickslotWatchConfig(
            cells,
            thresholds.ValidOverride,
            expectedFrameWidth: profile.Key.ClientSize.Width,
            expectedFrameHeight: profile.Key.ClientSize.Height,
            usedDropShare: thresholds.ValidUsedDropShare,
            usedFrames: thresholds.ValidUsedFrames);
    }

    /// <summary>
    /// The watch config for the cells a module asked for. A watch with a slot uses the grid's cell (and is left out
    /// when the bar has no such column); one without a slot, or with no grid for this size, uses the cell boxed in
    /// <paramref name="profile"/>, if any.
    /// </summary>
    public static QuickslotWatchConfig QuickslotConfig(
        ProfileKey key, CalibrationProfile? profile, QuickslotGrid? grid, IReadOnlyList<QuickslotWatch> watches,
        QuickslotThresholds? thresholds = null)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(watches);
        thresholds ??= QuickslotThresholds.Default;
        var boxed = profile is null
            ? []
            : QuickslotConfig(profile, thresholds).Cells.ToDictionary(c => c.SkillId, StringComparer.Ordinal);
        var cells = new List<WatchedQuickslotCell>();
        foreach (var watch in watches)
        {
            if (watch.Slot is { } slot && grid is not null)
            {
                if (slot.Row is < 0 or >= UiLayout.QuickslotRows || slot.Column < 0 || slot.Column >= grid.Columns)
                {
                    continue;
                }
                var rect = grid.Cell(slot.Row, slot.Column);
                if (!rect.FitsInside(key.ClientSize))
                {
                    continue;
                }
                var threshold = thresholds.For(key.FileName, watch.SkillId);
                var effective = thresholds.ValidOverride ?? threshold ?? QuickslotWatchConfig.DefaultReadyThreshold;
                double? LevelOf(TemplateImageData? icon) => icon is null
                    ? null
                    : QuickslotBrightness.ReadyLevelOfTemplate(
                        icon.Bgra.Span, icon.Width, icon.Height, effective);
                var level = LevelOf(watch.Icon);
                var looks = watch.Looks is { Count: > 1 } both
                    ? both.Select(l => new QuickslotLook(l.SkillId, l.Icon, LevelOf(l.Icon))).ToList()
                    : null;
                cells.Add(new WatchedQuickslotCell(
                    watch.SkillId, new QuickslotBox(rect.X, rect.Y, rect.Width, rect.Height), threshold, level, watch.ReadsCooldown, looks,
                    watch.RecordOnly));
            }
            else if (boxed.TryGetValue(watch.SkillId, out var cell))
            {
                cells.Add(cell with { ReadsCooldown = watch.ReadsCooldown, RecordOnly = watch.RecordOnly });
            }
        }
        return new QuickslotWatchConfig(
            cells,
            thresholds.ValidOverride,
            expectedFrameWidth: key.ClientSize.Width,
            expectedFrameHeight: key.ClientSize.Height,
            usedDropShare: thresholds.ValidUsedDropShare,
            usedFrames: thresholds.ValidUsedFrames,
            barCells: grid is null ? null : BarCells(grid, key.ClientSize));
    }

    /// <summary>
    /// The detector that tells whether the quickslot bar shows at all, for a game area: it looks at every cell of the
    /// bar when there is a grid, and with none always counts the bar as showing.
    /// </summary>
    public static QuickslotBarDetector CreateQuickslotBar(
        PixelSize client, QuickslotGrid? grid, QuickslotBarTracker tracker, ReadRate? rate = null)
    {
        ArgumentNullException.ThrowIfNull(tracker);
        return new QuickslotBarDetector(client.Width, client.Height, grid is null ? null : BarCells(grid, client), tracker, rate);
    }

    private static IEnumerable<QuickslotBox> BarCells(QuickslotGrid grid, PixelSize client)
    {
        for (var row = 0; row < UiLayout.QuickslotRows; row++)
        {
            for (var column = 0; column < grid.Columns; column++)
            {
                var rect = grid.Cell(row, column);
                if (rect.FitsInside(client))
                {
                    yield return new QuickslotBox(rect.X, rect.Y, rect.Width, rect.Height);
                }
            }
        }
    }

    /// <summary>The grid cells of the watched quickslot counts; a slot the bar doesn't have is left out.</summary>
    public static IEnumerable<(string Id, QuickslotBox Box, int? CountUses)> ChargeCells(
        QuickslotGrid grid, PixelSize client, IReadOnlyList<ChargeWatch> charges)
    {
        foreach (var charge in charges)
        {
            if (charge.Slot is { } slot && slot.Row is >= 0 and < UiLayout.QuickslotRows && slot.Column >= 0 && slot.Column < grid.Columns)
            {
                var rect = grid.Cell(slot.Row, slot.Column);
                if (rect.FitsInside(client))
                {
                    yield return (charge.Id, new QuickslotBox(rect.X, rect.Y, rect.Width, rect.Height), charge.CountUses);
                }
            }
        }
    }

    /// <summary>The quickslot ready-flash detector for <paramref name="profile"/>, or null when it watches no cell.</summary>
    public static QuickslotReadyFlashDetector? CreateQuickslot(CalibrationProfile profile, QuickslotThresholds? thresholds = null)
    {
        var config = QuickslotConfig(profile, thresholds);
        return config.Cells.Count == 0 ? null : new QuickslotReadyFlashDetector(new QuickslotWatchSource(config));
    }

    /// <summary>
    /// The cell's ready level measured on its calibration template (the cell boxed while ready), so the detector can
    /// see a use from the moment of the ready flash. Only when the template is exactly the cell's size (a freely drawn,
    /// resampled box isn't the cell pixel for pixel); null when it isn't or doesn't look like an icon at rest.
    /// </summary>
    internal static double? ReadyLevelOf(IconTemplate template, double readyThreshold)
    {
        if (template.Image.Width != template.SourceRect.Width || template.Image.Height != template.SourceRect.Height)
        {
            return null;
        }
        return QuickslotBrightness.ReadyLevelOfTemplate(
            template.Image.Pixels.Span, template.Image.Width, template.Image.Height, readyThreshold);
    }

    /// <summary>
    /// The boss HP bar detector for a game area: its strip follows the UI scale (1 where the size has no known scale), and
    /// the quickslot bar's cells, when there is a grid, tell it when the game's UI is hidden (a cutscene).
    /// </summary>
    public static BossHpBarDetector CreateBossBar(
        PixelSize client, string uiScale, QuickslotGrid? grid, BossFightTracker tracker, ReadRate? rate = null)
    {
        ArgumentNullException.ThrowIfNull(tracker);
        return new BossHpBarDetector(
            client.Width, client.Height, ScaleOf(client, uiScale), grid is null ? null : BarCells(grid, client), tracker, rate);
    }

    /// <summary>
    /// The boss bind detector, or null when the profile has no <see cref="BossBindDetector.IconId"/> icon (the player
    /// didn't box one) or it doesn't fit the search box. It must run right after <paramref name="boss"/>.
    /// </summary>
    public static BossBindDetector? CreateBossBind(
        CalibrationProfile profile, BossHpBarDetector boss, PixelSize client, string uiScale, ReadRate? rate = null,
        Func<double?>? endWaitFramesAt15 = null)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(boss);
        var icon = profile.Templates.FirstOrDefault(t => t.Id == BossBindDetector.IconId);
        if (icon is null)
        {
            return null;
        }
        var scale = ScaleOf(client, uiScale);
        var box = BossBindDetector.SearchBox(client.Width, client.Height, scale);
        if (icon.Image.Width > box.Width || icon.Image.Height > box.Height)
        {
            return null;
        }
        return new BossBindDetector(boss, client.Width, client.Height, scale, icon.Image.Width, icon.Image.Height, icon.Image.Pixels.Span, rate, endWaitFramesAt15);
    }

    /// <summary>The detector of the boss's HP %, or null at a UI scale it can't read. It must run right after <paramref name="boss"/>.</summary>
    public static BossHpDetector? CreateBossHp(BossHpBarDetector boss, PixelSize client, string uiScale)
    {
        var scale = ScaleOf(client, uiScale);
        return BossHpDetector.IsSupported(scale) ? new BossHpDetector(boss, client.Width, client.Height, scale) : null;
    }

    /// <summary>The detector of the Battle Analysis panel, or null at a UI scale it can't read.</summary>
    public static BattleAnalysisDetector? CreateBattleAnalysis(PixelSize client, string uiScale)
    {
        var scale = ScaleOf(client, uiScale);
        return BattleAnalysisDetector.IsSupported(scale) ? new BattleAnalysisDetector(client.Width, client.Height, scale) : null;
    }

    private static double ScaleOf(PixelSize client, string uiScale) =>
        UiLayout.Scale(client, uiScale) ?? Math.Max(1, client.Height / 720);

    private static BuffSearchRegion ToRegion(CalibrationRect rect) => new(rect.X, rect.Y, rect.Width, rect.Height);
}

/// <summary>
/// Loads the saved calibration profile for the client size and the player's UI size (at 1280x720 any UI size
/// label counts, see <see cref="ProfileResolver"/>) and builds the detectors. The buff bar detector needs a
/// profile; the quickslot detector's cells come from the watching module's slots on the computed grid, so it works
/// at a size that was never calibrated. With nothing to detect it returns no detectors, and the recalibration
/// prompt asks the player to calibrate. Thresholds come from <see cref="QuickslotThresholds"/> in the store's
/// folder, read on every load.
/// </summary>
/// <param name="bar">The confirmed quickslot bar, or null.</param>
/// <param name="watches">The cells to watch; null watches every cell boxed in the profile.</param>
/// <param name="weakMatch">
/// Called (on the capture thread) with an icon's id when an icon scaled from another size's calibration is recognised only
/// barely (<see cref="ScaledMatchWatcher"/>). Null doesn't watch.
/// </param>
/// <param name="bossFight">
/// The app's boss fight state: with it, a <see cref="BossHpBarDetector"/> is added whenever anything else is detected
/// (it needs no calibration, but nothing uses a fight without the other detectors). Null adds none.
/// </param>
/// <param name="fightReadings">
/// Whether a module that is on wants the boss's HP % and the Battle Analysis panel read (<see cref="IFightReadingsWatcher"/>).
/// Neither needs calibration, so they and the boss bar detector are then there even with nothing else to detect. Asked on
/// every load; null never reads them.
/// </param>
/// <param name="quickslotBar">
/// The app's quickslot bar state: with it, a <see cref="QuickslotBarDetector"/> runs first whenever anything else is
/// detected, raises the bar's hidden / shown events and holds the quickslot detectors while the bar is gone. Null adds
/// none (the bar always counts as showing).
/// </param>
/// <param name="character">The id of the character whose burst icons are looked for; null looks for every one.</param>
/// <param name="usesIcons">False leaves the saved calibration out: no buffs and no bind are looked for.</param>
/// <param name="ownIcons">Icons to use in place of the saved calibration (those boxed in a video); only for its own client size.</param>
internal sealed class ProfileDetectorLoader(
    CalibrationProfileStore store, Func<string> uiScale,
    Func<QuickslotBarSetup?>? bar = null, Func<IReadOnlyList<QuickslotWatch>>? watches = null,
    Func<PixelSize, string>? uiScaleFor = null, Func<CountdownIcons>? countdowns = null,
    BossFightTracker? bossFight = null, Action<string>? weakMatch = null, QuickslotBarTracker? quickslotBar = null,
    DetectionRates? rates = null, Func<IReadOnlyList<ChargeWatch>>? charges = null,
    Func<string, bool>? ownsChargeIcon = null, Func<bool>? fightReadings = null, bool usesIcons = true, Func<string?>? character = null,
    CalibrationProfile? ownIcons = null) : IDetectorLoader
{
    public DetectorLoad Load(PixelSize clientSize)
    {
        try
        {
            var requested = new ProfileKey(clientSize, uiScaleFor?.Invoke(clientSize) ?? uiScale());
            // Icons calibrated at another size count here, scaled to this one.
            var completed = ownIcons is not null ? (ownIcons.Key.ClientSize == clientSize ? new CompletedProfile(ownIcons, []) : null)
                : usesIcons ? ProfileResolver.FindCompleted(store, requested) : null;
            var profile = completed?.Profile;
            var regions = (profile?.Regions ?? new Dictionary<string, CalibrationRect>())
                .Select(r => new RegionBox(r.Key, r.Value.X, r.Value.Y, r.Value.Width, r.Value.Height))
                .ToList();
            var detectors = new List<IDetector>();
            var charged = charges?.Invoke() ?? [];
            var buffCounts = new CountdownIcons(
                charged.Where(c => c.Slot is null).Select(c => c.Id).ToHashSet(StringComparer.Ordinal),
                ownsChargeIcon ?? (_ => false));
            if (profile is not null && DetectorFactory.CreateBuffBar(profile, countdowns: countdowns?.Invoke(), rate: rates?.For(DetectorFamily.BuffBar), rates: rates, counts: buffCounts, character: character?.Invoke()) is { } buffBar)
            {
                detectors.Add(buffBar);
                if (weakMatch is not null && completed!.Scaled.Count > 0)
                {
                    detectors.Add(new ScaledMatchWatcher(buffBar, completed.Scaled.Select(i => i.IconId), weakMatch));
                }
            }

            var thresholds = QuickslotThresholds.Load(store.RootDirectory);
            var barGrid = QuickslotGrids.For(clientSize, requested.UiScale, bar?.Invoke(), profile);
            var barDetector = quickslotBar is null ? null : DetectorFactory.CreateQuickslotBar(clientSize, barGrid, quickslotBar, rates?.For(DetectorFamily.Quickslots));
            QuickslotWatchConfig config;
            if (watches is null)
            {
                config = profile is null ? QuickslotWatchConfig.Empty : DetectorFactory.QuickslotConfig(profile, thresholds);
            }
            else
            {
                var grid = barGrid;
                var asked = watches();
                var key = profile?.Key ?? requested;
                config = DetectorFactory.QuickslotConfig(key, profile, grid, [.. asked.Where(w => !w.NoFlash)], thresholds);
                // Burst and mini burst give no white flash: their own detector reads the cooldown number and strip.
                var cooldown = DetectorFactory.QuickslotConfig(key, profile, grid, [.. asked.Where(w => w.NoFlash)], thresholds);
                if (cooldown.Cells.Count > 0)
                {
                    detectors.Add(new CooldownReadyDetector(new QuickslotWatchSource(cooldown), barDetector, rates?.For(DetectorFamily.Quickslots)));
                }
                if (grid is not null && config.Cells.Count > 0)
                {
                    var box = grid.Bounds;
                    regions.Add(new RegionBox("quickslot cells", box.X, box.Y, box.Width, box.Height));
                }
            }
            if (config.Cells.Count > 0)
            {
                detectors.Add(new QuickslotReadyFlashDetector(new QuickslotWatchSource(config), barDetector, bossFight, rates?.For(DetectorFamily.Quickslots)));
                if (fightReadings?.Invoke() == true)
                {
                    detectors.Add(new CooldownRestartDetector(config, barDetector, rates?.For(DetectorFamily.Quickslots)));
                }
            }

            var chargeCells = barGrid is null ? [] : DetectorFactory.ChargeCells(barGrid, clientSize, charged).ToList();
            if (chargeCells.Count > 0)
            {
                detectors.Add(new ChargeSlotDetector(clientSize.Width, clientSize.Height, chargeCells, barDetector));
            }

            var othersCount = detectors.Count;
            var battleAnalysis = fightReadings?.Invoke() == true ? DetectorFactory.CreateBattleAnalysis(clientSize, requested.UiScale) : null;
            var readsFights = battleAnalysis is not null; // both readers take the same scales
            if (bossFight is not null && (othersCount > 0 || readsFights))
            {
                var boss = DetectorFactory.CreateBossBar(clientSize, requested.UiScale, barGrid, bossFight, rates?.For(DetectorFamily.BossBar));
                detectors.Add(boss);
                var area = boss.SearchArea;
                regions.Add(new RegionBox("boss bar search", area.X, area.Y, area.Width, area.Height));
                if (readsFights && DetectorFactory.CreateBossHp(boss, clientSize, requested.UiScale) is { } hp)
                {
                    detectors.Add(hp);
                }
                // The bind icon is looked for under the bar the boss detector just saw, so it runs after it on the same frame.
                if (profile is not null && DetectorFactory.CreateBossBind(profile, boss, clientSize, requested.UiScale, rates?.For(DetectorFamily.BossBar), rates is null ? null : rates.BindEndWaitFramesAt15) is { } bind)
                {
                    detectors.Add(bind);
                    if (weakMatch is not null && completed!.Scaled.Any(i => i.IconId == BossBindDetector.IconId))
                    {
                        // After the bind detector, whose matches it reads; the bind icon is the one scaled icon looked for under the boss bar.
                        detectors.Add(new ScaledMatchWatcher(bind, [BossBindDetector.IconId], weakMatch));
                    }
                    regions.Add(new RegionBox("boss bind search", bind.Box.X, bind.Box.Y, bind.Box.Width, bind.Box.Height));
                }
            }

            if (battleAnalysis is not null)
            {
                detectors.Add(battleAnalysis);
            }

            if (barDetector is not null && detectors.Count > 0)
            {
                // First, so the others ask about a frame it has already looked at (they would work it out themselves otherwise).
                detectors.Insert(0, barDetector);
            }

            var used = profile?.Key.FileName;
            if (detectors.Count > 0)
            {
                var message = profile is not null ? "Calibration loaded"
                    : othersCount > 0 ? "Watching the quickslots (no calibration)"
                    : "Reading boss fights only (no calibration)";
                return new DetectorLoad(detectors, used, regions, message);
            }
            return profile is null
                ? DetectorLoad.None($"No usable calibration for {clientSize}")
                : new DetectorLoad([], used, regions, "The calibration has no buff bar region or quickslot skills");
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // A bad profile must never crash the app; the player is asked to recalibrate.
            Trace.TraceError($"Couldn't load the calibration for {clientSize}: {ex}");
            return DetectorLoad.None($"Couldn't load the calibration for {clientSize}");
        }
    }
}
