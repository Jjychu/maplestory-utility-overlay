using System.Diagnostics;
using System.IO;
using System.Text.Json;
using MapleOverlay.Calibration;
using MapleOverlay.Core;
using MapleOverlay.Core.Settings;
using MapleOverlay.Features.DamageGraph;

namespace MapleOverlay.App.FightVideos;

/// <summary>
/// Remembers the last <see cref="OwnVideoSetup"/> for each size of the game, in a folder of its own beside the calibrations:
/// nothing that runs in play reads it.
/// </summary>
internal sealed class OwnVideoSetupStore(string folder)
{
    public static string DefaultFolder => Path.Combine(Path.GetDirectoryName(CalibrationProfileStore.DefaultRootDirectory)!, "video-setups");

    private string FileFor(PixelSize size) => Path.Combine(folder, $"{size.Width}x{size.Height}.json");

    /// <summary>The setup for a size; null if there is none or it can't be read.</summary>
    public OwnVideoSetup? Load(PixelSize size)
    {
        try
        {
            return File.Exists(FileFor(size)) ? JsonSerializer.Deserialize<Saved>(File.ReadAllBytes(FileFor(size)), SettingsJson.Options)?.ToSetup(size) : null;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Trace.TraceWarning($"Couldn't read the video setup for {size}: {ex}");
            return null;
        }
    }

    /// <summary>Keeps it for the next video; a failure only means that it is set up again.</summary>
    public void Save(OwnVideoSetup setup)
    {
        ArgumentNullException.ThrowIfNull(setup);
        if (setup.Size is not { } size)
        {
            return;
        }
        try
        {
            Directory.CreateDirectory(folder);
            var draft = FileFor(size) + ".tmp";
            File.WriteAllBytes(draft, JsonSerializer.SerializeToUtf8Bytes(Saved.From(setup), SettingsJson.Options));
            File.Move(draft, FileFor(size), overwrite: true);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Trace.TraceWarning($"Couldn't save the video setup for {size}: {ex}");
        }
    }

    internal sealed class Saved
    {
        public string UiScale { get; set; } = "";

        public Bar? Quickslots { get; set; }

        public Bar? Found { get; set; }

        public List<Skill> Skills { get; set; } = [];

        public List<Icon> Buffs { get; set; } = [];

        public Icon? Bind { get; set; }

        public int[]? BuffArea { get; set; }

        public int[]? Favorites { get; set; }

        public static Saved From(OwnVideoSetup s) => new()
        {
            UiScale = s.UiScale, Quickslots = Bar.From(s.Bar), Found = Bar.From(s.Found), BuffArea = Ints(s.BuffArea), Favorites = Ints(s.Favorites),
            Skills = [.. s.Skills.Select(k => new Skill { Id = k.Id, Name = k.Name, Row = k.Slot.Row, Column = k.Slot.Column, HasCharges = k.HasCharges, MostCharges = k.MostCharges, Picture = Pixels(k.Picture) })],
            Buffs = [.. s.Buffs.Select(Icon.From)], Bind = s.Bind is null ? null : Icon.From(s.Bind),
        };

        public OwnVideoSetup? ToSetup(PixelSize size)
        {
            if (UiScale is not (UiLayout.DefaultUi or UiLayout.IdealUi))
            {
                return null;
            }
            return new OwnVideoSetup
            {
                UiScale = UiScale, Size = size, Bar = Quickslots?.To(), Found = Found?.To(), BuffArea = Rect(BuffArea, size), Favorites = Rect(Favorites, size),
                Skills = [.. from k in Skills where k.Id.Length > 0 && Image(k.Picture) is not null
                             select new VideoSkill(k.Id, k.Name, new QuickslotSlot(k.Row, k.Column), Image(k.Picture)!, k.HasCharges, Math.Clamp(k.MostCharges, 1, RecordedSkill.ChargesLimit))],
                Buffs = [.. Buffs.Where(b => b.Id.Length > 0).DistinctBy(b => b.Id).Select(b => b.To(size))], Bind = Bind?.To(size),
            };
        }
    }

    internal sealed class Bar
    {
        public bool Left { get; set; }

        public int Columns { get; set; }

        public static Bar? From(QuickslotBarSetup? bar) => bar is null ? null : new Bar { Left = bar.Alignment == QuickslotAlignment.Left, Columns = bar.Columns };

        public QuickslotBarSetup? To() => Columns is >= 1 and <= UiLayout.MaxQuickslotColumns ? new(Left ? QuickslotAlignment.Left : QuickslotAlignment.Right, Columns) : null;
    }

    internal sealed class Skill
    {
        public string Id { get; set; } = "";

        public string Name { get; set; } = "";

        public int Row { get; set; }

        public int Column { get; set; }

        public bool HasCharges { get; set; }

        public int MostCharges { get; set; }

        public RecordedPicture? Picture { get; set; }
    }

    internal sealed class Icon
    {
        public string Id { get; set; } = "";

        public string Name { get; set; } = "";

        public int[]? Box { get; set; }

        public RecordedPicture? Picture { get; set; }

        public static Icon From(VideoIcon icon) => new() { Id = icon.Id, Name = icon.Name, Box = Ints(icon.Box), Picture = Pixels(icon.Picture) };

        public VideoIcon To(PixelSize size) => new(Id, Name, Rect(Box, size), Image(Picture));
    }

    private static int[]? Ints(PixelRect? rect) => rect is { } r ? [r.X, r.Y, r.Width, r.Height] : null;

    private static PixelRect? Rect(int[]? of, PixelSize size) => of is [var x, var y, var width, var height] && new PixelRect(x, y, width, height) is var rect && rect.FitsInside(size) ? rect : null;

    private static RecordedPicture? Pixels(TemplateImage? image) => image is null ? null : new() { Width = image.Width, Height = image.Height, Bgra = image.Pixels.ToArray() };

    private static TemplateImage? Image(RecordedPicture? picture) => picture?.ToImage() is { } image ? new TemplateImage(image.Width, image.Height, image.Bgra.ToArray()) : null;
}
