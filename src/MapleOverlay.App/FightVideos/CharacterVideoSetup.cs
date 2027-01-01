using System.Text.Json;
using MapleOverlay.App.Characters;
using MapleOverlay.App.Modules;
using MapleOverlay.App.Quickslots;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Core.Events;
using MapleOverlay.Core.Settings;
using MapleOverlay.Core.Threading;
using MapleOverlay.Features.DamageGraph;

namespace MapleOverlay.App.FightVideos;

/// <summary>
/// What is recorded in play for one of the player's characters, active or not. It asks a second set of the feature modules,
/// set up for that character from copies of their settings and never started: they alert for nothing and save nothing.
/// </summary>
internal static class CharacterVideoSetup
{
    /// <param name="isOn">Whether a feature is switched on; the Damage Graph's own list always counts.</param>
    public static FightVideoSetup Of(ISettingsStore settings, CharacterStore characters, Character character, Func<string, bool> isOn)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(characters);
        ArgumentNullException.ThrowIfNull(character);
        var registry = new ModuleRegistry();
        ModuleRegistrations.RegisterAll(registry);
        var watches = new ModuleWatches(registry.Modules, id => id == DamageGraphModule.ModuleId || isOn(id));
        var events = new EventBus(Nowhere.Instance);
        var clock = new SystemClock();
        foreach (var module in registry.Modules)
        {
            registry.Initialize(module, m => new ModuleContext(
                events, clock, new SettingsCopy(settings.Module(m.Id)), SilentAlerts.Instance, NoTemplateImages.Instance,
                character: new FixedCharacter(character.Id, character.Name, new SettingsCopy(characters.SectionFor(character.Id, m.Id))),
                otherFeatures: () => watches.Features(m.Id)));
        }
        watches.ShareIcons();
        var graph = registry.Modules.OfType<DamageGraphModule>().Single();
        // Taken now, on the thread the modules are made on: the video is read on another.
        var countdowns = watches.Countdowns();
        var bar = new CharacterBarSection(
            settings.Global(QuickslotBarSettings.SectionKey), () => characters.SectionFor(character.Id, QuickslotBarSettings.SectionKey));
        return new FightVideoSetup
        {
            Bar = bar.Get<QuickslotBarSettings>().Setup(),
            Quickslots = watches.Quickslots(), Charges = watches.Charges(), Countdowns = countdowns, OwnsCharge = watches.OwnsCharge,
            Features = graph.FeaturesInFights, Skills = graph.AllSkills, Buffs = graph.Buffs, Character = character.Id, UsesIcons = true,
        };
    }

    /// <summary>A section's values as they are now; what is set stays here.</summary>
    internal sealed class SettingsCopy : ISettingsSection
    {
        private byte[] _json;

        public SettingsCopy(ISettingsSection source)
        {
            ArgumentNullException.ThrowIfNull(source);
            Key = source.Key;
            _json = JsonSerializer.SerializeToUtf8Bytes(source.Get<Dictionary<string, JsonElement>>(), SettingsJson.Options);
        }

        public string Key { get; }

        public T Get<T>() where T : class, new()
        {
            try
            {
                return JsonSerializer.Deserialize<T>(_json, SettingsJson.Options) ?? new T();
            }
            catch (JsonException)
            {
                return new T();
            }
        }

        public void Set<T>(T value) where T : class => _json = JsonSerializer.SerializeToUtf8Bytes(value, SettingsJson.Options);
    }

    private sealed class FixedCharacter(string id, string name, ISettingsSection settings) : ICharacterData
    {
        public string Id => id;

        public string Name => name;

        public ISettingsSection Settings => settings;

        public event EventHandler? Changed
        {
            add { }
            remove { }
        }
    }

    private sealed class NoTemplateImages : ITemplateImages
    {
        public static readonly NoTemplateImages Instance = new();

        public TemplateImageData? Get(string templateId) => null;

        public bool IsCalibratedAnywhere(string templateId) => true; // not known here: settings stay as they are

        public event EventHandler? Changed
        {
            add { }
            remove { }
        }
    }

    private sealed class Nowhere : IUiDispatcher
    {
        public static readonly Nowhere Instance = new();

        public void Post(Action action)
        {
        }
    }

    private sealed class SilentAlerts : IAlertServices, IBannerService, IFlashService, ISoundService
    {
        public static readonly SilentAlerts Instance = new();

        public IBannerService Banner => this;

        IFlashService IAlertServices.Flash => this;

        public ISoundService Sound => this;

        public void Show(string text, TemplateImageData? icon, string? key)
        {
        }

        public void Flash(ClientRect target, AlertColor color, GlowStyle? style, string? skillId = null, TimeSpan? length = null, GlowTuning? tuning = null)
        {
        }

        public void Cancel(string skillId)
        {
        }

        public void FlashBorder(AlertColor color, double intensity, TimeSpan length)
        {
        }

        public void CancelBorder()
        {
        }

        public void Play(string? file = null, double volume = SoundDefaults.Volume)
        {
        }
    }
}
