using MapleOverlay.Core.Calibration;

namespace MapleOverlay.Calibration.Wizard;

/// <summary>
/// The state of one calibration run, free of any UI: the screenshot, the steps, the box drawn for each,
/// and the final <see cref="CalibrationProfile"/>. The wizard window only draws and forwards clicks.
/// Never sends anything to the game; it works on an already captured screenshot.
/// </summary>
public sealed class CalibrationSession
{
    /// <summary>Smallest box side in pixels; anything smaller is a stray click, not a region or icon.</summary>
    public const int MinBoxSide = 4;

    private readonly CalibrationRequirements _requirements;
    private readonly CalibrationProfile? _existing;
    private readonly PixelRect?[] _boxes;
    private readonly bool[] _skipped;
    private readonly bool[] _elsewhere;
    private readonly bool[] _freeDraw;
    private readonly bool[] _fixed;
    private readonly TemplateImage?[] _sources;

    /// <param name="screenshot">The game's client area; its size becomes the profile's client size.</param>
    /// <param name="uiScale">The in-game UI size label the player picked (<c>default</c>, <c>default-filtered</c>, <c>ideal</c>).</param>
    /// <param name="existing">The saved profile for this resolution, if any. Whatever isn't asked again is kept.</param>
    /// <param name="onlyMissing">Ask only for what <paramref name="existing"/> lacks.</param>
    public CalibrationSession(
        TemplateImage screenshot,
        string uiScale,
        CalibrationRequirements requirements,
        CalibrationProfile? existing = null,
        bool onlyMissing = false)
    {
        ArgumentNullException.ThrowIfNull(screenshot);
        ArgumentNullException.ThrowIfNull(requirements);
        Screenshot = screenshot;
        Key = new ProfileKey(screenshot.Size, uiScale);
        if (existing is not null && existing.Key.ClientSize != screenshot.Size)
        {
            existing = null; // a profile for another resolution says nothing about this screenshot
        }
        _requirements = requirements;
        _existing = existing;
        Steps = CalibrationSteps.Build(requirements, existing, onlyMissing);
        _boxes = new PixelRect?[Steps.Count];
        _skipped = new bool[Steps.Count];
        _elsewhere = new bool[Steps.Count];
        _freeDraw = new bool[Steps.Count];
        _fixed = new bool[Steps.Count];
        _sources = new TemplateImage?[Steps.Count];
    }

    public TemplateImage Screenshot { get; private set; }

    /// <summary>
    /// Swaps in a new screenshot (a recapture or another PNG) without losing any drawn box, skip, or "from elsewhere" choice;
    /// icon templates are cropped from the new image when the profile is built. Only possible at the same client size,
    /// because boxes mean nothing at another one.
    /// </summary>
    /// <returns>True if the screenshot was replaced; false (nothing changed) if its size differs.</returns>
    public bool ReplaceScreenshot(TemplateImage screenshot)
    {
        ArgumentNullException.ThrowIfNull(screenshot);
        if (screenshot.Size != Screenshot.Size)
        {
            return false;
        }
        Screenshot = screenshot;
        return true;
    }

    /// <summary>
    /// The image step <paramref name="index"/> is drawn and cropped on: its own recorded frame if one was chosen
    /// (see <see cref="SetIconSource"/>), otherwise the shared screenshot.
    /// </summary>
    public TemplateImage ImageAt(int index) => _sources[index] ?? Screenshot;

    /// <summary>The image to show for the current step (the screenshot on the review screen).</summary>
    public TemplateImage CurrentImage => IsReview ? Screenshot : ImageAt(CurrentIndex);

    /// <summary>True if the current icon step takes its pixels from a recorded frame instead of the screenshot.</summary>
    public bool HasIconSource => !IsReview && _sources[CurrentIndex] is not null;

    /// <summary>
    /// Uses <paramref name="image"/> (a screenshot-sized image, e.g. a recorded frame composed over the screenshot) as the
    /// pixels for the current icon step; null goes back to the shared screenshot. Boxes are in client-area coordinates on
    /// both, so the drawn box stays valid and is saved as the template's <c>SourceRect</c>.
    /// </summary>
    /// <returns>False (nothing changed) if this isn't an icon step or the image is not the screenshot's size.</returns>
    public bool SetIconSource(TemplateImage? image)
    {
        if (!CanTakeIconFromElsewhere || (image is not null && image.Size != Screenshot.Size))
        {
            return false;
        }
        _sources[CurrentIndex] = image;
        return true;
    }

    /// <summary>
    /// Where a recording for the current icon step should look: its search regions that the player has already boxed
    /// (client-area rectangles). Empty when not on an icon step.
    /// </summary>
    public IReadOnlyList<PixelRect> RecordingRegions
    {
        get
        {
            if (!CanTakeIconFromElsewhere)
            {
                return [];
            }
            var known = KnownRegions;
            return [.. Steps[CurrentIndex].SearchRegionIds.Where(known.ContainsKey).Select(id => known[id])];
        }
    }

    /// <summary>Why recording can't start on the current step, or null if it can (an icon step whose search regions are boxed).</summary>
    public string? RecordingBlockedReason
    {
        get
        {
            if (!CanTakeIconFromElsewhere)
            {
                return "Recording is only available on an icon step.";
            }
            if (RecordingRegions.Count == 0)
            {
                var names = string.Join(" or ", Steps[CurrentIndex].SearchRegionIds.Select(DisplayNameOf));
                return $"Go back and box the {names} first; recording only keeps those regions.";
            }
            return null;
        }
    }

    public ProfileKey Key { get; }

    public IReadOnlyList<CalibrationStep> Steps { get; }

    /// <summary>Index of the current step; equals <c>Steps.Count</c> on the review screen after the last step.</summary>
    public int CurrentIndex { get; private set; }

    public bool IsReview => CurrentIndex >= Steps.Count;

    public CalibrationStep? CurrentStep => IsReview ? null : Steps[CurrentIndex];

    public PixelRect? BoxAt(int index) => _boxes[index];

    public bool IsSkipped(int index) => _skipped[index];

    /// <summary>True if the icon step at <paramref name="index"/> takes its box from anywhere on the screenshot (opt-in; off by default).</summary>
    public bool IsIconFromElsewhere(int index) => _elsewhere[index];

    /// <summary>True if the current step is an icon step, the only kind that can take its box from elsewhere.</summary>
    public bool CanTakeIconFromElsewhere => !IsReview && Steps[CurrentIndex].Kind == CalibrationStepKind.Icon;

    /// <summary>
    /// Opts the current icon step in or out of boxing the icon from outside its search regions (for example the Skills tab,
    /// when the icon is hard to catch on the buff bar). The search regions stay as they are; only the source of the pixels moves.
    /// Turning it off clears a box that is no longer allowed.
    /// </summary>
    public void SetIconFromElsewhere(bool value)
    {
        if (!CanTakeIconFromElsewhere)
        {
            return;
        }
        _elsewhere[CurrentIndex] = value;
        if (!value && _boxes[CurrentIndex] is { } box && ValidateFor(CurrentIndex, box) is not null)
        {
            _boxes[CurrentIndex] = null;
        }
    }

    /// <summary>The current step's box, if drawn.</summary>
    public PixelRect? CurrentBox => IsReview ? null : _boxes[CurrentIndex];

    /// <summary>The boxes drawn so far for region steps (and regions kept from the existing profile), by region id.</summary>
    public IReadOnlyDictionary<string, PixelRect> KnownRegions
    {
        get
        {
            var regions = new Dictionary<string, PixelRect>(StringComparer.Ordinal);
            if (_existing is not null)
            {
                foreach (var (id, rect) in _existing.Regions)
                {
                    regions[id] = rect;
                }
            }
            for (var i = 0; i < Steps.Count; i++)
            {
                if (Steps[i].Kind != CalibrationStepKind.Region)
                {
                    continue;
                }
                if (_boxes[i] is { } box)
                {
                    regions[Steps[i].Id] = box;
                }
                else if (_skipped[i])
                {
                    regions.Remove(Steps[i].Id);
                }
            }
            return regions;
        }
    }

    /// <summary>Why <paramref name="box"/> can't be the current step's box, or null if it can.</summary>
    public string? Validate(PixelRect box)
    {
        if (IsReview)
        {
            return "There is no step to draw a box for.";
        }
        return ValidateFor(CurrentIndex, box, checkFixedSize: false);
    }

    /// <summary>Sets the current step's box. Returns an error message, or null if it was accepted.</summary>
    public string? SetBox(PixelRect box)
    {
        var error = Validate(box);
        if (error is null)
        {
            _boxes[CurrentIndex] = box;
            _skipped[CurrentIndex] = false;
            _fixed[CurrentIndex] = false;
        }
        return error;
    }

    /// <summary>
    /// True while keeping the icon-size box square (default). Icons are square, so the edge nudges, the typed size and the
    /// dragged box of the icon-size step follow it.
    /// </summary>
    public bool KeepSquare { get; set; } = true;

    /// <summary>
    /// The size every icon is cropped at: the icon-size step's box if the player has set one in this run, else the existing
    /// profile's icon size, else <c>default</c> (not positive: unknown).
    /// </summary>
    public PixelSize IconSize
    {
        get
        {
            for (var i = 0; i < Steps.Count; i++)
            {
                if (Steps[i].Kind == CalibrationStepKind.IconSize && _boxes[i] is { } box)
                {
                    return box.Size;
                }
            }
            return _existing?.IconSize ?? default;
        }
    }

    /// <summary>
    /// True if the current step takes a FIXED-SIZE box of exactly <see cref="IconSize"/> that the player places and nudges instead
    /// of drawing: an icon step with a known icon size, not set to "draw freely" and not boxed from elsewhere.
    /// </summary>
    public bool UsesFixedBox => CanTakeIconFromElsewhere && IconSize.IsPositive && !_freeDraw[CurrentIndex] && !_elsewhere[CurrentIndex];

    /// <summary>True if the current icon step is set to free drawing (the "Draw freely" toggle).</summary>
    public bool IsFreeDraw => !IsReview && _freeDraw[CurrentIndex];

    /// <summary>Turns "draw freely" on or off for the current icon step. Switching to a fixed box drops a box of another size.</summary>
    public void SetFreeDraw(bool value)
    {
        if (!CanTakeIconFromElsewhere)
        {
            return;
        }
        _freeDraw[CurrentIndex] = value;
        if (value)
        {
            _fixed[CurrentIndex] = false; // a kept box is now just a drawn one
        }
        if (!value && _boxes[CurrentIndex] is { } box && box.Size != IconSize)
        {
            _boxes[CurrentIndex] = null;
            _fixed[CurrentIndex] = false;
        }
    }

    /// <summary>
    /// Places the current step's fixed-size box centered on pixel (<paramref name="x"/>, <paramref name="y"/>) (a click), pushed back
    /// inside the search region that holds that pixel (else the first boxed one), and always inside the screenshot.
    /// </summary>
    /// <returns>An error message, or null if the box was placed. Does nothing (returns an error) if the step is not a fixed-box step.</returns>
    public string? PlaceFixedBox(int x, int y)
    {
        if (!UsesFixedBox)
        {
            return "This step doesn't use a fixed-size box.";
        }
        var box = BoxPlacement.PlaceCentered(IconSize, x, y, Screenshot.Size);
        return SetFixed(ClampToSearchRegion(box, x, y));
    }

    /// <summary>Moves the current fixed-size box by (dx, dy), stopping at the search region and the screenshot edge.</summary>
    public string? MoveFixedBox(int dx, int dy)
    {
        if (!UsesFixedBox || _boxes[CurrentIndex] is not { } box)
        {
            return null;
        }
        var moved = BoxPlacement.Move(box, dx, dy, Screenshot.Size);
        return SetFixed(ClampToSearchRegion(moved, box.X + box.Width / 2, box.Y + box.Height / 2));
    }

    /// <summary>Nudges one edge of the current (free or icon-size) box; follows <see cref="KeepSquare"/> on the icon-size step.</summary>
    public string? NudgeEdge(BoxEdge edge, int delta)
    {
        if (IsReview || UsesFixedBox || _boxes[CurrentIndex] is not { } box)
        {
            return null;
        }
        var next = BoxPlacement.NudgeEdge(box, edge, delta, Screenshot.Size, KeepSquare && Steps[CurrentIndex].Kind == CalibrationStepKind.IconSize);
        return next == box ? null : SetBox(next);
    }

    /// <summary>Moves the current (free or icon-size) box as a whole, stopping at the screenshot edge.</summary>
    public string? MoveBox(int dx, int dy)
    {
        if (IsReview || UsesFixedBox || _boxes[CurrentIndex] is not { } box)
        {
            return null;
        }
        var next = BoxPlacement.Move(box, dx, dy, Screenshot.Size);
        return next == box ? null : SetBox(next);
    }

    /// <summary>
    /// Types a size for the current box (icon-size step or a free-drawn box): keeps its top-left corner, and with
    /// <see cref="KeepSquare"/> on the icon-size step the height follows the width. With no box yet, starts one at the top-left.
    /// </summary>
    public string? SetBoxSize(int width, int height)
    {
        if (IsReview || UsesFixedBox)
        {
            return null;
        }
        var square = KeepSquare && Steps[CurrentIndex].Kind == CalibrationStepKind.IconSize;
        var start = _boxes[CurrentIndex] ?? new PixelRect(0, 0, MinBoxSide, MinBoxSide);
        var next = BoxPlacement.Resize(start, width, height, Screenshot.Size, square);
        if (next == start && (width != start.Width || (!square && height != start.Height)))
        {
            return $"That size doesn't fit (at least {MinBoxSide}x{MinBoxSide} and inside the {Screenshot.Size} screenshot).";
        }
        return SetBox(next);
    }

    private string? SetFixed(PixelRect box)
    {
        var error = ValidateFor(CurrentIndex, box);
        if (error is null)
        {
            _boxes[CurrentIndex] = box;
            _skipped[CurrentIndex] = false;
            _fixed[CurrentIndex] = true;
        }
        return error;
    }

    private PixelRect ClampToSearchRegion(PixelRect box, int x, int y)
    {
        var regions = KnownRegions;
        var searched = Steps[CurrentIndex].SearchRegionIds.Where(regions.ContainsKey).Select(id => regions[id]).ToArray();
        if (searched.Length == 0)
        {
            return box;
        }
        var area = searched.FirstOrDefault(r => x >= r.X && x < r.Right && y >= r.Y && y < r.Bottom);
        if (!area.IsPositive)
        {
            area = searched[0];
        }
        if (area.Width < box.Width || area.Height < box.Height)
        {
            return box; // doesn't fit: validation says so
        }
        return box with
        {
            X = Math.Clamp(box.X, area.X, area.Right - box.Width),
            Y = Math.Clamp(box.Y, area.Y, area.Bottom - box.Height),
        };
    }

    public void ClearBox()
    {
        if (!IsReview)
        {
            _boxes[CurrentIndex] = null;
            _fixed[CurrentIndex] = false;
            _skipped[CurrentIndex] = false;
        }
    }

    /// <summary>True if the current step has a box, or is optional (so it can be skipped).</summary>
    public bool CanAdvance => !IsReview && (_boxes[CurrentIndex] is not null || Steps[CurrentIndex].IsOptional);

    /// <summary>Goes to the next step (or the review screen). On an optional step without a box, that skips it.</summary>
    public bool Next()
    {
        if (!CanAdvance)
        {
            return false;
        }
        if (_boxes[CurrentIndex] is null)
        {
            _skipped[CurrentIndex] = true;
        }
        CurrentIndex++;
        return true;
    }

    public bool Back()
    {
        if (CurrentIndex == 0)
        {
            return false;
        }
        CurrentIndex--;
        return true;
    }

    /// <summary>Everything wrong with the boxes drawn so far; the profile can be saved when this is empty.</summary>
    public IReadOnlyList<string> FindProblems()
    {
        var problems = new List<string>();
        for (var i = 0; i < Steps.Count; i++)
        {
            if (_boxes[i] is not { } box)
            {
                if (!Steps[i].IsOptional)
                {
                    problems.Add($"{Steps[i].Title}: no box drawn.");
                }
                continue;
            }
            var error = ValidateFor(i, box);
            if (error is not null)
            {
                problems.Add($"{Steps[i].Title}: {error}");
            }
        }
        return problems;
    }

    /// <summary>
    /// Builds the profile: the new boxes and templates, plus whatever the existing profile has that this run didn't redo.
    /// </summary>
    /// <exception cref="InvalidOperationException">Some boxes are missing or invalid (see <see cref="FindProblems"/>).</exception>
    public CalibrationProfile BuildProfile()
    {
        var problems = FindProblems();
        if (problems.Count > 0)
        {
            throw new InvalidOperationException("Calibration is not complete: " + string.Join(" ", problems));
        }

        var regions = new Dictionary<string, PixelRect>(KnownRegions, StringComparer.Ordinal);
        var iconSize = _existing?.IconSize ?? default;
        var templates = new List<IconTemplate>();
        var redone = new HashSet<string>(StringComparer.Ordinal);

        for (var i = 0; i < Steps.Count; i++)
        {
            var step = Steps[i];
            if (_boxes[i] is not { } box)
            {
                continue;
            }
            switch (step.Kind)
            {
                case CalibrationStepKind.IconSize:
                    iconSize = box.Size;
                    break;
                case CalibrationStepKind.Icon:
                    var name = _requirements.Icons.First(icon => icon.IconId == step.Id).DisplayName;
                    var searchIn = step.SearchRegionIds.Where(regions.ContainsKey).ToArray();
                    var crop = ImageAt(i).Crop(box);
                    if (_elsewhere[i] && iconSize.Width > 0 && iconSize.Height > 0 && crop.Size != iconSize)
                    {
                        // A skill-window icon is rarely the buff icon's size; match the detector's icon size.
                        crop = crop.Resize(iconSize.Width, iconSize.Height);
                    }
                    templates.Add(new IconTemplate(step.Id, name, searchIn, box, crop));
                    redone.Add(step.Id);
                    break;
            }
        }
        if (_existing is not null)
        {
            templates.AddRange(_existing.Templates.Where(t => !redone.Contains(t.Id)));
        }
        return new CalibrationProfile(Key, iconSize, regions, templates);
    }

    private string? ValidateFor(int index, PixelRect box, bool checkFixedSize = true)
    {
        if (box.Width < MinBoxSide || box.Height < MinBoxSide)
        {
            return $"The box is too small (at least {MinBoxSide}x{MinBoxSide} pixels).";
        }
        if (!box.FitsInside(Screenshot.Size))
        {
            return "The box must lie inside the screenshot.";
        }
        if (checkFixedSize && _fixed[index] && box.Size != IconSize)
        {
            return $"The box is {box.Size}, but the icon size is now {IconSize}: place it again.";
        }
        var step = Steps[index];
        if (step.Kind != CalibrationStepKind.Icon)
        {
            return null;
        }

        var regions = KnownRegions;
        var searched = step.SearchRegionIds.Where(regions.ContainsKey).ToArray();
        if (searched.Length == 0)
        {
            return "Box the region this icon is in first (go back to the earlier steps).";
        }
        if (_elsewhere[index])
        {
            return null; // opted in: the pixels may come from anywhere on the screenshot
        }
        if (!searched.Any(id => regions[id].Contains(box)))
        {
            return "The icon must lie inside " + string.Join(" or ", searched.Select(DisplayNameOf)) + ".";
        }
        return null;
    }

    private string DisplayNameOf(string regionId) =>
        _requirements.Regions.FirstOrDefault(r => r.RegionId == regionId)?.DisplayName ?? regionId;
}
