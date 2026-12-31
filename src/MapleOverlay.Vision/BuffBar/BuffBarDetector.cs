using MapleOverlay.Core;
using MapleOverlay.Core.Calibration;
using MapleOverlay.Core.Detection;
using MapleOverlay.Core.Events;
using MapleOverlay.Vision.Charges;

namespace MapleOverlay.Vision.BuffBar;

/// <summary>Where a buff template matched best in the last frame, for the debug view and logs.</summary>
/// <param name="RegionId"><see cref="KnownRegions.BuffBar"/> or <see cref="KnownRegions.BuffFavorites"/>.</param>
/// <param name="X">Top-left of the best match, in client-area pixels.</param>
/// <param name="Y">Top-left of the best match, in client-area pixels.</param>
/// <param name="Score">Match score, -1 to 1.</param>
/// <param name="Present">The debounced state after this frame.</param>
public sealed record BuffMatch(string BuffId, string RegionId, int X, int Y, int Width, int Height, float Score, bool Present);

/// <summary>
/// Finds buff icon templates in the buff bar and, if calibrated, the buff favorites region, and publishes
/// <see cref="BuffAppeared"/> / <see cref="BuffDisappeared"/>. A buff counts as present if it is found in
/// either region. For a template with a countdown it also reads the number on the icon and publishes
/// <see cref="BuffTimerRead"/> whenever it changes. Only the calibrated regions are read, in grayscale, with templates prepared once; the
/// search is coarse-to-fine and starts where the icon was last frame. A buff isn't reported gone while most of the
/// icons in its area vanished with it (<see cref="BuffCoverGuard"/>): the area is covered. One with a count is.
/// </summary>
/// <remarks>
/// <see cref="Process"/> must be called from one thread at a time (the capture thread). Frames whose size
/// isn't the calibrated client size are skipped without changing any state: the profile doesn't apply.
/// </remarks>
public sealed class BuffBarDetector : IDetector
{
    public const string DetectorId = "buff-bar";

    private static readonly CalibrationRequirements Requirements = new(
        [
            new RegionRequirement(KnownRegions.BuffBar, "Buff Bar"),
            new RegionRequirement(KnownRegions.BuffFavorites, "Buff Favorites", IsOptional: true),
        ],
        []);

    private readonly int _clientWidth;
    private readonly int _clientHeight;
    private readonly BuffBarDetectorOptions _options;
    private readonly Region[] _regions;
    private readonly Tracked[] _tracked;
    private readonly TemplateMatcher _matcher = new();
    private long _frameNumber;
    private TimeSpan? _cornerSeenAt;
    private IReadOnlyList<BuffMatch> _lastMatches = [];

    /// <summary>
    /// The score an icon with its number in the corner is recognised at, and kept at, by its top alone
    /// (<see cref="PreparedTemplate.CornerNumber"/>); the number has to be read too. Measured at 1440p: the right icon 0.93 and up.
    /// </summary>
    private const float CornerAppear = 0.85f;
    private const float CornerStay = 0.75f;

    /// <summary>
    /// Such an icon is looked for at every turn this long after a number was seen in a corner, else only at one turn in
    /// <see cref="CornerEvery"/>: most players have the number in the middle, and the search costs as much as the usual one.
    /// </summary>
    private static readonly TimeSpan CornerFor = TimeSpan.FromSeconds(60);
    private const int CornerEvery = 10;

    /// <param name="clientWidth">Client-area width the regions were calibrated at.</param>
    /// <param name="clientHeight">Client-area height the regions were calibrated at.</param>
    /// <param name="buffBar">The main buff bar region.</param>
    /// <param name="buffFavorites">The buff favorites region, or null if the player didn't calibrate it.</param>
    /// <param name="templates">
    /// Icon templates. Those that list neither buff region (e.g. quickslot skills) are ignored, as are
    /// regions a template is too big to fit in.
    /// </param>
    public BuffBarDetector(
        int clientWidth,
        int clientHeight,
        BuffSearchRegion buffBar,
        BuffSearchRegion? buffFavorites,
        IEnumerable<BuffIconTemplate> templates,
        BuffBarDetectorOptions? options = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(clientWidth);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(clientHeight);
        ArgumentNullException.ThrowIfNull(templates);
        _options = options ?? new BuffBarDetectorOptions();
        _options.Validate();
        _clientWidth = clientWidth;
        _clientHeight = clientHeight;

        var regions = new List<Region> { CreateRegion(KnownRegions.BuffBar, buffBar) };
        if (buffFavorites is { } favorites)
        {
            regions.Add(CreateRegion(KnownRegions.BuffFavorites, favorites));
        }
        _regions = [.. regions];

        var tracked = new List<Tracked>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var template in templates)
        {
            ArgumentNullException.ThrowIfNull(template, nameof(templates));
            if (!ids.Add(template.Id))
            {
                throw new ArgumentException($"Template '{template.Id}' is listed twice.", nameof(templates));
            }
            var searchIn = _regions
                .Where(r => template.SearchRegionIds.Contains(r.Id) && template.Width <= r.Rect.Width && template.Height <= r.Rect.Height)
                .ToArray();
            if (searchIn.Length > 0)
            {
                tracked.Add(new Tracked(template.Id, new PreparedTemplate(template), searchIn)
                {
                    Countdown = template.HasCountdown && template.CountdownLayout == CountdownLayout.Centered ? new IconNumberReader(onSkill: false) : null,
                    OwnCountdown = template.HasCountdown && template.CountdownLayout != CountdownLayout.Centered ? new CountdownReader() : null,
                    Count = template.HasCount ? new ChargeConfirmer(template.Id) : null,
                });
            }
        }
        _tracked = [.. tracked];
    }

    public string Id => DetectorId;

    /// <summary>The buff bar (required) and buff favorites (optional) regions. Icons are declared by the modules that watch them.</summary>
    public CalibrationRequirements CalibrationRequirements => Requirements;

    /// <summary>
    /// The buff bar and favorites regions. A countdown is read from rows of the icon but up to two (1x) pixels to either
    /// side of it (<see cref="CountdownReader"/>), so the regions grow sideways by that much for the largest countdown
    /// icon; the template search and the cover guard stay inside the regions.
    /// </summary>
    public IReadOnlyList<ClientRect>? RegionsOfInterest
    {
        get
        {
            var side = 0;
            foreach (var tracked in _tracked)
            {
                if (tracked.ReadsCountdown)
                {
                    side = Math.Max(side, CountdownReader.SideReach(tracked.Template.Width));
                }
            }
            return [.. _regions.Select(r => new ClientRect(r.Rect.X - side, r.Rect.Y, r.Rect.Width + 2 * side, r.Rect.Height))];
        }
    }

    /// <summary>Ids of the templates the detector searches for.</summary>
    public IReadOnlyList<string> BuffIds => [.. _tracked.Select(t => t.Id)];

    /// <summary>Best match per searched template from the last processed frame. Safe to read from any thread.</summary>
    public IReadOnlyList<BuffMatch> LastMatches => Volatile.Read(ref _lastMatches);

    public void Process(CapturedFrame frame, IEventPublisher events)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(events);
        if (frame.Width != _clientWidth || frame.Height != _clientHeight)
        {
            return;
        }

        _frameNumber++;
        var pixels = frame.Pixels.Span;
        var matches = new BuffMatch[_tracked.Length];
        for (var i = 0; i < _tracked.Length; i++)
        {
            var tracked = _tracked[i];
            var threshold = tracked.Present ? _options.StayThreshold : _options.AppearThreshold;
            BuffMatch? best = null;
            var found = false;

            // First where the icon was last frame (cheap; usually it hasn't moved), then a full search.
            // Present if found in either region, so stop at the first hit.
            foreach (var region in tracked.SearchIn)
            {
                if (tracked.LastPosition.TryGetValue(region.Id, out var last))
                {
                    var score = TemplateMatcher.ScoreInFrame(
                        pixels, frame.Stride, region.Rect.X + last.X, region.Rect.Y + last.Y, tracked.Template);
                    found = Consider(tracked, region, new MatchResult(last.X, last.Y, score), threshold, ref best);
                    if (found)
                    {
                        break;
                    }
                }
            }
            if (!found && tracked.CornerAt is { } corner)
            {
                found = ConsiderCorner(tracked, corner.Region, new MatchResult(corner.X, corner.Y, TemplateMatcher.ScoreInFrame(
                    pixels, frame.Stride, corner.Region.Rect.X + corner.X, corner.Region.Rect.Y + corner.Y, tracked.Template.CornerNumber!)), frame, ref best);
            }
            if (!found && (!tracked.Present || tracked.Held) && tracked.LastPosition.Count == 0
                && (_frameNumber - 1 + i) % _options.AbsentSearchEveryFramesFor(tracked.Id) != 0)
            {
                // Not showing (or held under a cover), and not this buff's turn to be looked for: nothing changes this
                // frame. A cover over the bar used to search for every held buff, and count the icons, on every frame.
                matches[i] = _lastMatches.Count == _tracked.Length ? _lastMatches[i] : NoMatch(tracked);
                LookForCount(tracked, null, frame, events);
                continue;
            }
            if (!found)
            {
                foreach (var region in tracked.SearchIn)
                {
                    region.Load(pixels, frame.Stride, _frameNumber, tracked.Template.Factor);
                    GrayImage? half = null;
                    if (tracked.Template.Half is not null)
                    {
                        region.Load(pixels, frame.Stride, _frameNumber, 2);
                        half = region.Coarse(2);
                    }
                    var result = _matcher.Find(tracked.Template, region.Full, region.Coarse(tracked.Template.Factor), threshold, half);
                    found = Consider(tracked, region, result, threshold, ref best);
                    if (found)
                    {
                        break;
                    }
                }
                if (!found && tracked.Template.CornerNumber is { } byTop
                    && (tracked.CornerSearches++ % CornerEvery == 0 || (_cornerSeenAt is { } seen && (frame.Timestamp - seen).Duration() <= CornerFor)))
                {
                    foreach (var region in tracked.SearchIn)
                    {
                        var result = _matcher.Find(
                            byTop, region.Full, region.Coarse(byTop.Factor), CornerAppear, byTop.Half is null ? null : region.Coarse(2));
                        found = ConsiderCorner(tracked, region, result, frame, ref best);
                        if (found)
                        {
                            break;
                        }
                    }
                }
            }

            if (found)
            {
                tracked.Region = tracked.SearchIn.First(r => r.Id == best!.RegionId);
            }
            // A count has to follow at once when its buff goes, so it doesn't wait to see whether the area is covered.
            if (!found && tracked.Present && tracked.Count is null && Covered(tracked.Region!, tracked.Template.Width, pixels, frame))
            {
                tracked.Misses = 0; // hidden, not gone
                tracked.Held = true;
            }
            else
            {
                tracked.Held = false;
                var was = tracked.Present;
                if (was && !found && tracked.Misses == 0 && tracked.Last is { } last)
                {
                    var score = TemplateMatcher.ScoreInFrame(pixels, frame.Stride, last.X, last.Y, tracked.Template);
                    Picture(tracked, BuffPictureMoment.Lost, last, score, frame, events);
                }
                Update(tracked, found, frame.Timestamp, events);
                if (!was && tracked.Present)
                {
                    Picture(tracked, BuffPictureMoment.Appeared, best!, best!.Score, frame, events);
                }
            }
            if (found)
            {
                tracked.Last = best;
            }
            if (found && tracked.Present && !tracked.ToldHeldLong && frame.Timestamp - tracked.AppearedAt >= HeldLongAfter)
            {
                tracked.ToldHeldLong = true;
                Picture(tracked, BuffPictureMoment.HeldLong, best!, best!.Score, frame, events);
            }
            ReadCountdown(tracked, found ? best : null, pixels, frame, events);
            LookForCount(tracked, found ? best : null, frame, events);
            matches[i] = (best ?? NoMatch(tracked)) with { Present = tracked.Present };
        }
        Volatile.Write(ref _lastMatches, matches);

        // Remember how many icons each area holds while things are visible, to compare with when one goes missing.
        foreach (var tracked in _tracked)
        {
            if (tracked.Present && tracked.Misses == 0)
            {
                tracked.Region!.Guard.Sample(
                    pixels, frame.Stride, tracked.Region.Rect, tracked.Template.Width, frame.Timestamp);
            }
        }
    }

    private void Picture(Tracked tracked, BuffPictureMoment moment, BuffMatch match, float score, CapturedFrame frame, IEventPublisher events)
    {
        if (_options.Pictured?.Invoke(tracked.Id) != true)
        {
            return;
        }
        var region = tracked.SearchIn.First(r => r.Id == match.RegionId);
        events.Publish(new BuffIconPictured(tracked.Id, moment, Around(match, region, frame.Pixels.Span, frame.Stride), score, frame.Timestamp));
    }

    /// <summary>How long an icon shows before its <see cref="BuffPictureMoment.HeldLong"/> picture: longer than any burst.</summary>
    internal static readonly TimeSpan HeldLongAfter = TimeSpan.FromSeconds(90);

    // The match with half an icon round it, as far as its region goes: only the regions are sure to hold the game's picture.
    private static TemplateImageData Around(BuffMatch match, Region region, ReadOnlySpan<byte> pixels, int stride)
    {
        var (margin, area) = (match.Width / 2, region.Rect);
        var (left, top) = (Math.Max(area.X, match.X - margin), Math.Max(area.Y, match.Y - margin));
        var width = Math.Min(area.X + area.Width, match.X + match.Width + margin) - left;
        var height = Math.Min(area.Y + area.Height, match.Y + match.Height + margin) - top;
        var copy = new byte[width * height * 4];
        for (var row = 0; row < height; row++)
        {
            pixels.Slice((top + row) * stride + left * 4, width * 4).CopyTo(copy.AsSpan(row * width * 4));
        }
        return new TemplateImageData(width, height, copy);
    }

    /// <summary>A buff that is gone counts as zero; one not yet sure either way keeps its count.</summary>
    private static void LookForCount(Tracked tracked, BuffMatch? match, CapturedFrame frame, IEventPublisher events)
    {
        if (tracked.Count is null)
        {
            return;
        }
        if ((match is null) == tracked.Present)
        {
            tracked.Count.Hold();
            return;
        }
        if (match is not null)
        {
            var box = new ClientRect(match.X, match.Y, match.Width, match.Height);
            if (box != tracked.CountAt)
            {
                tracked.CountAt = box;
                events.Publish(new ChargeIconSeen(tracked.Id, box, frame.Timestamp));
            }
        }
        var sure = false;
        var read = match is null ? null : ChargeCountReader.Read(frame, match.X, match.Y, match.Width, out sure);
        tracked.Count.Look(read, sure, frame.Timestamp, events);
    }

    private static BuffMatch NoMatch(Tracked tracked) =>
        new(tracked.Id, tracked.SearchIn[0].Id, -1, -1, 0, 0, float.NegativeInfinity, false);

    private static bool Covered(Region region, int iconSize, ReadOnlySpan<byte> pixels, CapturedFrame frame) =>
        region.Guard.Check(pixels, frame.Stride, region.Rect, iconSize, frame.Timestamp);

    /// <summary>Keeps the best match for the debug view; returns true (and remembers the place) if it passes.</summary>
    private static bool Consider(Tracked tracked, Region region, MatchResult result, float threshold, ref BuffMatch? best)
    {
        if (result.X < 0)
        {
            return false;
        }
        if (best is null || result.Score > best.Score)
        {
            best = new BuffMatch(
                tracked.Id, region.Id, region.Rect.X + result.X, region.Rect.Y + result.Y,
                tracked.Template.Width, tracked.Template.Height, result.Score, false);
        }
        if (result.Score >= threshold)
        {
            tracked.LastPosition[region.Id] = (result.X, result.Y);
            return true;
        }
        tracked.LastPosition.Remove(region.Id);
        return false;
    }

    /// <summary>Whether the icon is there by its top alone, with a number in its corner (<see cref="PreparedTemplate.CornerNumber"/>).</summary>
    private bool ConsiderCorner(Tracked tracked, Region region, MatchResult result, CapturedFrame frame, ref BuffMatch? best)
    {
        tracked.CornerAt = null;
        if (result.X < 0 || result.Score < (tracked.Present ? CornerStay : CornerAppear)
            || !tracked.Countdown!.Read(frame, region.Rect.X + result.X, region.Rect.Y + result.Y, tracked.Template.Width).InCorner)
        {
            return false;
        }
        tracked.CornerAt = (region, result.X, result.Y);
        _cornerSeenAt = frame.Timestamp;
        best = new BuffMatch(
            tracked.Id, region.Id, region.Rect.X + result.X, region.Rect.Y + result.Y,
            tracked.Template.Width, tracked.Template.Height, result.Score, false);
        return true;
    }

    private void Update(Tracked tracked, bool found, TimeSpan timestamp, IEventPublisher events)
    {
        if (found)
        {
            tracked.Misses = 0;
            if (tracked.Present)
            {
                return;
            }
            if (tracked.Hits++ == 0)
            {
                tracked.FirstHit = timestamp;
            }
            if (tracked.Hits >= _options.FramesToAppear)
            {
                tracked.Present = true;
                tracked.Hits = 0;
                (tracked.AppearedAt, tracked.ToldHeldLong) = (tracked.FirstHit, false);
                events.Publish(new BuffAppeared(tracked.Id, tracked.FirstHit));
            }
        }
        else
        {
            tracked.Hits = 0;
            if (!tracked.Present)
            {
                return;
            }
            if (tracked.Misses++ == 0)
            {
                tracked.FirstMiss = timestamp;
            }
            if (tracked.Misses >= _options.FramesToDisappearNow)
            {
                tracked.Present = false;
                tracked.Misses = 0;
                events.Publish(new BuffDisappeared(tracked.Id, tracked.FirstMiss));
                tracked.Count?.Gone(timestamp, events);
            }
        }
    }

    /// <summary>
    /// Publishes the icon's countdown once the same value has been read on enough consecutive frames, so
    /// one misread frame raises nothing.
    /// </summary>
    private void ReadCountdown(
        Tracked tracked, BuffMatch? match, ReadOnlySpan<byte> pixels, CapturedFrame frame, IEventPublisher events)
    {
        if (!tracked.ReadsCountdown)
        {
            return;
        }
        if (!tracked.Present)
        {
            tracked.Published = null;
        }

        var read = match is null || !tracked.Present
            ? null
            : tracked.Countdown is { } any ? ReadAny(any, match, frame)
            : tracked.OwnCountdown!.Read(
                pixels, frame.Stride, frame.Width, frame.Height, match.X, match.Y, match.Width, tracked.Template.CountdownLayout, frame.Luma.Span);
        if (read is null)
        {
            tracked.Candidate = null;
            return;
        }

        if (read != tracked.Candidate)
        {
            tracked.Candidate = read;
            tracked.CandidateFrames = 0;
            tracked.CandidateSince = frame.Timestamp;
        }
        if (++tracked.CandidateFrames >= _options.FramesToConfirmCountdown && read != tracked.Published)
        {
            tracked.Published = read;
            events.Publish(new BuffTimerRead(tracked.Id, read.Value, tracked.CandidateSince));
        }
    }

    /// <summary>The time on a buff, however it shows. White minutes, as on a long consumable's buff, are no time: null.</summary>
    private TimeSpan? ReadAny(IconNumberReader reader, BuffMatch match, CapturedFrame frame)
    {
        var number = reader.Read(frame, match.X, match.Y, match.Width);
        if (number is { InCorner: true, Time: not null })
        {
            _cornerSeenAt = frame.Timestamp;
        }
        return number.Time;
    }

    private Region CreateRegion(string id, BuffSearchRegion rect)
    {
        if (!rect.FitsInside(_clientWidth, _clientHeight))
        {
            throw new ArgumentOutOfRangeException(
                id, rect, $"Region '{id}' must have a positive size and lie inside the {_clientWidth}x{_clientHeight} client area.");
        }
        return new Region(id, rect);
    }

    /// <summary>One search region's grayscale buffers, refilled at most once per frame.</summary>
    private sealed class Region(string id, BuffSearchRegion rect)
    {
        private readonly Dictionary<int, (GrayImage Image, long Frame)> _coarse = [];
        private long _loadedFrame = -1;

        public string Id { get; } = id;

        public BuffSearchRegion Rect { get; } = rect;

        public BuffCoverGuard Guard { get; } = new();

        public GrayImage Full { get; } = new(rect.Width, rect.Height);

        public void Load(ReadOnlySpan<byte> pixels, int stride, long frameNumber, int factor)
        {
            if (_loadedFrame != frameNumber)
            {
                Full.LoadFrom(pixels, stride, Rect);
                _loadedFrame = frameNumber;
            }
            if (factor > 1)
            {
                if (!_coarse.TryGetValue(factor, out var coarse))
                {
                    coarse = (new GrayImage(Rect.Width / factor, Rect.Height / factor), -1);
                }
                if (coarse.Frame != frameNumber && coarse.Image.Width > 0 && coarse.Image.Height > 0)
                {
                    coarse.Image.DownsampleFrom(Full, factor);
                    coarse.Frame = frameNumber;
                }
                _coarse[factor] = coarse;
            }
        }

        public GrayImage? Coarse(int factor) =>
            factor > 1 && _coarse.TryGetValue(factor, out var coarse) && coarse.Image.Width > 0 && coarse.Image.Height > 0
                ? coarse.Image
                : null;
    }

    /// <summary>Debounce state of one buff.</summary>
    private sealed class Tracked(string id, PreparedTemplate template, Region[] searchIn)
    {
        public string Id { get; } = id;

        public PreparedTemplate Template { get; } = template;

        public Region[] SearchIn { get; } = searchIn;

        /// <summary>Where the icon last matched in each region (region pixels); tried first next frame.</summary>
        public Dictionary<string, (int X, int Y)> LastPosition { get; } = new(StringComparer.Ordinal);

        /// <summary>The area the icon was last found in.</summary>
        public Region? Region { get; set; }

        public bool Present { get; set; }

        /// <summary>Showing, but its area was covered when it was last looked for, so it is kept rather than counted gone.</summary>
        public bool Held { get; set; }

        /// <summary>Where the icon was found by its top alone on the last frame; tried again there first.</summary>
        public (Region Region, int X, int Y)? CornerAt { get; set; }

        /// <summary>How often the icon was searched for without being found the usual way.</summary>
        public int CornerSearches { get; set; }

        public int Hits { get; set; }

        public int Misses { get; set; }

        public TimeSpan FirstHit { get; set; }

        public TimeSpan FirstMiss { get; set; }

        /// <summary>When the icon that is showing was first seen.</summary>
        public TimeSpan AppearedAt { get; set; }

        public bool ToldHeldLong { get; set; }

        /// <summary>The latest match that was found, in frame pixels.</summary>
        public BuffMatch? Last { get; set; }

        /// <summary>Set only for a buff with a countdown.</summary>
        public IconNumberReader? Countdown { get; init; }

        /// <summary>Set only for an icon whose number has a look of its own (a bind).</summary>
        public CountdownReader? OwnCountdown { get; init; }

        public bool ReadsCountdown => Countdown is not null || OwnCountdown is not null;

        /// <summary>Set only for a template with a count in its corner.</summary>
        public ChargeConfirmer? Count { get; init; }

        /// <summary>The value read on the latest frames, not yet necessarily published.</summary>
        public TimeSpan? Candidate { get; set; }

        public int CandidateFrames { get; set; }

        public TimeSpan CandidateSince { get; set; }

        public TimeSpan? Published { get; set; }

        /// <summary>Where the icon was last reported, for a buff whose count is read.</summary>
        public ClientRect? CountAt { get; set; }
    }
}
