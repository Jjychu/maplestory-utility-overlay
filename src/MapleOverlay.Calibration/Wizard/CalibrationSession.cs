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
    private readonly bool[] _kept; // the box, and an icon's picture, are the saved profile's
    private readonly TemplateImage?[] _sources;

    /// <param name="screenshot">The game's client area; its size becomes the profile's client size.</param>
    /// <param name="uiScale">The in-game UI size label the player picked (<c>default</c>, <c>default-filtered</c>, <c>ideal</c>).</param>
    /// <param name="existing">
    /// The saved profile for this resolution, if any. Its boxes are filled in and kept unless redrawn, and the run
    /// starts at the first thing it lacks.
    /// </param>
    public CalibrationSession(
        TemplateImage screenshot,
        string uiScale,
        CalibrationRequirements requirements,
        CalibrationProfile? existing = null)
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
        Steps = CalibrationSteps.Build(requirements);
        _boxes = new PixelRect?[Steps.Count];
        _skipped = new bool[Steps.Count];
        _kept = new bool[Steps.Count];
        _sources = new TemplateImage?[Steps.Count];
        if (existing is not null)
        {
            Prefill(existing);
        }
    }

    private void Prefill(CalibrationProfile existing)
    {
        for (var i = 0; i < Steps.Count; i++)
        {
            Revert(i);
        }
        var missing = Enumerable.Range(0, Steps.Count).FirstOrDefault(i => _boxes[i] is null && !Steps[i].IsOptional, -1);
        CurrentIndex = Math.Max(0, missing);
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
        if (!IsIconStep || (image is not null && image.Size != Screenshot.Size))
        {
            return false;
        }
        _sources[CurrentIndex] = image;
        if (image is not null)
        {
            _kept[CurrentIndex] = false; // the player wants the picture taken again
        }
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
            if (!IsIconStep)
            {
                return [];
            }
            if (Steps[CurrentIndex].Anywhere)
            {
                return [new PixelRect(0, 0, Screenshot.Width, Screenshot.Height)]; // a picture from anywhere: keep the whole screen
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
            if (!IsIconStep)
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

    /// <summary>True if step <paramref name="index"/> still has the saved profile's box.</summary>
    public bool IsKept(int index) => _kept[index];

    /// <summary>True if the current step is an icon step.</summary>
    public bool IsIconStep => !IsReview && Steps[CurrentIndex].Kind == CalibrationStepKind.Icon;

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
        return ValidateFor(CurrentIndex, box);
    }

    /// <summary>Sets the current step's box. Returns an error message, or null if it was accepted.</summary>
    public string? SetBox(PixelRect box)
    {
        var error = Validate(box);
        if (error is null)
        {
            _boxes[CurrentIndex] = box;
            _skipped[CurrentIndex] = false;
            _kept[CurrentIndex] = false;
        }
        return error;
    }

    /// <summary>
    /// True while keeping an icon's box square (default): icons are square, so the edge nudges and the typed size follow it.
    /// </summary>
    public bool KeepSquare { get; set; } = true;

    private bool Square => IsIconStep && KeepSquare;

    /// <summary>
    /// The size every icon is cropped at: that of the first icon box drawn in this run, else the saved profile's, else
    /// what the game's layout rules give for this client and UI size.
    /// </summary>
    public PixelSize IconSize
    {
        get
        {
            for (var i = 0; i < Steps.Count; i++)
            {
                if (Steps[i].Kind == CalibrationStepKind.Icon && !_kept[i] && _boxes[i] is { } box)
                {
                    return box.Size;
                }
            }
            return _existing is { IconSize.IsPositive: true } ? _existing.IconSize : ExpectedIconSize;
        }
    }

    /// <summary>
    /// An icon is as big as a quickslot cell, which the layout rules give for any client and UI size. At 1440 lines on
    /// Default the game draws it 61 px wide, one more than the rules give (measured in game).
    /// </summary>
    public PixelSize ExpectedIconSize
    {
        get
        {
            var side = Screenshot.Size.Height == 1440 && Key.UiScale == UiLayout.DefaultUi
                ? 61
                : (int)Math.Round(
                    UiLayout.CellSize * (UiLayout.Scale(Screenshot.Size, Key.UiScale) ?? 1), MidpointRounding.AwayFromZero);
            return new PixelSize(side, side);
        }
    }

    /// <summary>
    /// Places the current icon step's box centered on pixel (<paramref name="x"/>, <paramref name="y"/>) (a click), at the
    /// size it already has (else <see cref="IconSize"/>), pushed back inside the search region that holds that pixel
    /// (else the first boxed one), and always inside the screenshot.
    /// </summary>
    /// <returns>An error message, or null if the box was placed. Returns an error if the step is not an icon step.</returns>
    public string? PlaceIconBox(int x, int y)
    {
        if (!IsIconStep)
        {
            return "This step isn't an icon.";
        }
        var box = BoxPlacement.PlaceCentered(CurrentBox?.Size ?? IconSize, x, y, Screenshot.Size);
        return SetBox(ClampToSearchRegion(box, x, y));
    }

    /// <summary>Moves the current box as a whole, stopping at the screenshot edge (and an icon at its search region).</summary>
    public string? MoveBox(int dx, int dy)
    {
        if (IsReview || _boxes[CurrentIndex] is not { } box)
        {
            return null;
        }
        var next = BoxPlacement.Move(box, dx, dy, Screenshot.Size);
        if (IsIconStep)
        {
            next = ClampToSearchRegion(next, box.X + box.Width / 2, box.Y + box.Height / 2);
        }
        return next == box ? null : SetBox(next);
    }

    /// <summary>Nudges one edge of the current box; an icon's follows <see cref="KeepSquare"/>.</summary>
    public string? NudgeEdge(BoxEdge edge, int delta)
    {
        if (IsReview || _boxes[CurrentIndex] is not { } box)
        {
            return null;
        }
        var next = BoxPlacement.NudgeEdge(box, edge, delta, Screenshot.Size, Square);
        return next == box ? null : SetBox(next);
    }

    /// <summary>
    /// Types a size for the current box: keeps its top-left corner, and with <see cref="KeepSquare"/> on an icon the
    /// height follows the width. With no box yet, starts one at the top-left.
    /// </summary>
    public string? SetBoxSize(int width, int height)
    {
        if (IsReview)
        {
            return null;
        }
        var square = Square;
        var start = _boxes[CurrentIndex] ?? new PixelRect(0, 0, MinBoxSide, MinBoxSide);
        var next = BoxPlacement.Resize(start, width, height, Screenshot.Size, square);
        if (next == start && (width != start.Width || (!square && height != start.Height)))
        {
            return $"That size doesn't fit (at least {MinBoxSide}x{MinBoxSide} and inside the {Screenshot.Size} screenshot).";
        }
        return SetBox(next);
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

    /// <summary>Removes the current box. An optional one is then left out of the profile.</summary>
    public void ClearBox()
    {
        if (!IsReview)
        {
            _boxes[CurrentIndex] = null;
            _kept[CurrentIndex] = false;
            _skipped[CurrentIndex] = Steps[CurrentIndex].IsOptional;
        }
    }

    /// <summary>True if the current step differs from how it started: the saved profile's box, or none.</summary>
    public bool CanRevert => !IsReview && Changed(CurrentIndex);

    /// <summary>Puts the current step back as it started.</summary>
    public void RevertStep()
    {
        if (!IsReview)
        {
            Revert(CurrentIndex);
        }
    }

    /// <summary>Puts every step back as it started; the current step stays where it is.</summary>
    public void RevertAll()
    {
        for (var i = 0; i < Steps.Count; i++)
        {
            Revert(i);
        }
    }

    /// <summary>True if any step differs from how it started.</summary>
    public bool HasChanges => Enumerable.Range(0, Steps.Count).Any(Changed);

    private PixelRect? SavedBox(int index)
    {
        var step = Steps[index];
        return _existing is null ? null
            : step.Kind == CalibrationStepKind.Region ? _existing.TryGetRegion(step.Id, out var rect) ? rect : null
            : _existing.FindTemplate(step.Id)?.SourceRect;
    }

    // Left out of the saved profile, so it isn't asked for again.
    private bool SavedSkip(int index) => _existing is not null && SavedBox(index) is null && Steps[index].IsOptional;

    private bool Changed(int index) =>
        _sources[index] is not null || _boxes[index] != SavedBox(index) || _skipped[index] != SavedSkip(index)
        || _kept[index] != (SavedBox(index) is not null);

    private void Revert(int index)
    {
        _boxes[index] = SavedBox(index);
        _kept[index] = _boxes[index] is not null;
        _skipped[index] = SavedSkip(index);
        _sources[index] = null;
    }

    /// <summary>True if the current step has a box, or is optional (so it can be skipped).</summary>
    public bool CanAdvance => !IsReview && (_boxes[CurrentIndex] is not null || Steps[CurrentIndex].IsOptional);

    /// <summary>
    /// Goes to the next step still to be done, or the review screen when there is none. On an optional step without a
    /// box, that skips it.
    /// </summary>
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
        bool ToDo(int i) => _boxes[i] is null && !_skipped[i];
        var from = CurrentIndex;
        CurrentIndex = Enumerable.Range(from + 1, Steps.Count - from - 1).Concat(Enumerable.Range(0, from))
            .FirstOrDefault(ToDo, Steps.Count);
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

    /// <summary>Jumps to a step (from the checklist), or to the review screen at <c>Steps.Count</c>.</summary>
    public void GoTo(int index) => CurrentIndex = Math.Clamp(index, 0, Steps.Count);

    /// <summary>
    /// True if step <paramref name="index"/> has no box now but the saved calibration has one, which saving keeps
    /// (it was cleared and not redrawn).
    /// </summary>
    public bool KeepsSaved(int index) => _boxes[index] is null && !_skipped[index] && SavedBox(index) is not null;

    /// <summary>
    /// The required steps a save would still lack: no box now and none saved. They don't stop a save; the features that
    /// need them stay off until they are added.
    /// </summary>
    public IReadOnlyList<CalibrationStep> FindMissing() =>
        [.. Enumerable.Range(0, Steps.Count)
            .Where(i => !Steps[i].IsOptional && _boxes[i] is null && SavedBox(i) is null)
            .Select(i => Steps[i])];

    /// <summary>True if <see cref="BuildProfile"/> works and there is something to put in the profile.</summary>
    public bool CanSave => (_existing is not null || _boxes.Any(b => b is not null)) && FindProblems().Count == 0;

    /// <summary>Everything wrong with the boxes drawn so far; the profile can't be saved until this is empty.</summary>
    public IReadOnlyList<string> FindProblems()
    {
        var problems = new List<string>();
        for (var i = 0; i < Steps.Count; i++)
        {
            if (_boxes[i] is not { } box)
            {
                continue;
            }
            var error = _kept[i] ? null : ValidateFor(i, box); // a kept box was accepted when it was saved
            if (error is not null)
            {
                problems.Add($"{Steps[i].Title}: {error}");
            }
        }
        return problems;
    }

    /// <summary>
    /// Builds the profile: the new boxes and templates, plus whatever the existing profile has that this run didn't redo.
    /// It may be incomplete (see <see cref="FindMissing"/>).
    /// </summary>
    /// <exception cref="InvalidOperationException">Some boxes are invalid (see <see cref="FindProblems"/>).</exception>
    public CalibrationProfile BuildProfile()
    {
        var problems = FindProblems();
        if (problems.Count > 0)
        {
            throw new InvalidOperationException("Calibration has invalid boxes: " + string.Join(" ", problems));
        }

        var regions = new Dictionary<string, PixelRect>(KnownRegions, StringComparer.Ordinal);
        var iconSize = IconSize;
        var templates = new List<IconTemplate>();
        var redone = new HashSet<string>(StringComparer.Ordinal);

        for (var i = 0; i < Steps.Count; i++)
        {
            var step = Steps[i];
            if (step.Kind != CalibrationStepKind.Icon || _kept[i] || _boxes[i] is not { } box)
            {
                continue;
            }
            var name = _requirements.Icons.First(icon => icon.IconId == step.Id).DisplayName;
            var searchIn = step.SearchRegionIds.Where(regions.ContainsKey).ToArray();
            var crop = ImageAt(i).Crop(box);
            if (crop.Size != iconSize)
            {
                crop = crop.Resize(iconSize.Width, iconSize.Height); // every icon is matched at one size
            }
            templates.Add(new IconTemplate(step.Id, name, searchIn, box, crop));
            redone.Add(step.Id);
        }
        if (_existing is not null)
        {
            // Kept pictures, searched wherever their icon can be now that the regions may have changed.
            foreach (var kept in _existing.Templates.Where(t => !redone.Contains(t.Id)))
            {
                var keptIndex = Steps.ToList().FindIndex(step => step.Id == kept.Id);
                if (keptIndex >= 0 && _skipped[keptIndex])
                {
                    continue; // an optional picture cleared and skipped is left out
                }
                var keptStep = keptIndex >= 0 ? Steps[keptIndex] : null;
                var declared = keptStep?.SearchRegionIds ?? kept.SearchRegionIds;
                var searchIn = declared.Where(regions.ContainsKey).ToArray();
                if (searchIn.Length > 0 || keptStep?.Anywhere == true)
                {
                    templates.Add(new IconTemplate(kept.Id, kept.Name, searchIn, kept.SourceRect, kept.Image));
                }
            }
        }
        return new CalibrationProfile(Key, iconSize, regions, templates);
    }

    private string? ValidateFor(int index, PixelRect box)
    {
        if (box.Width < MinBoxSide || box.Height < MinBoxSide)
        {
            return $"The box is too small (at least {MinBoxSide}x{MinBoxSide} pixels).";
        }
        if (!box.FitsInside(Screenshot.Size))
        {
            return "The box must lie inside the screenshot.";
        }
        var step = Steps[index];
        if (step.Kind != CalibrationStepKind.Icon || step.Anywhere)
        {
            return null;
        }

        var regions = KnownRegions;
        var searched = step.SearchRegionIds.Where(regions.ContainsKey).ToArray();
        if (searched.Length == 0)
        {
            return "Box the region this icon is in first (go back to the earlier steps).";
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
