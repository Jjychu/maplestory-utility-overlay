using System.Text.RegularExpressions;
using MapleOverlay.Core;

namespace MapleOverlay.App.Modules;

/// <summary>
/// Holds the registered feature modules in registration order and drives their lifecycle.
/// </summary>
internal sealed partial class ModuleRegistry
{
    private readonly List<IFeatureModule> _modules = [];
    private readonly HashSet<IFeatureModule> _initialized = [];
    private readonly HashSet<IFeatureModule> _running = [];

    public IReadOnlyList<IFeatureModule> Modules => _modules;

    /// <summary>Adds a module. Ids must be valid and unique (they key the settings file).</summary>
    public void Register(IFeatureModule module)
    {
        ArgumentNullException.ThrowIfNull(module);
        if (module.Id is null || !ValidId().IsMatch(module.Id))
        {
            throw new ArgumentException(
                $"Module id '{module.Id}' is invalid: use lowercase letters, digits and single hyphens.", nameof(module));
        }
        if (Find(module.Id) is not null)
        {
            throw new InvalidOperationException($"A module with id '{module.Id}' is already registered.");
        }
        _modules.Add(module);
    }

    public IFeatureModule? Find(string id) => _modules.FirstOrDefault(m => m.Id == id);

    /// <summary>Initializes (once) and starts every module that isn't running, in registration order.</summary>
    public void StartAll(Func<IFeatureModule, IModuleContext> contextFor)
    {
        ArgumentNullException.ThrowIfNull(contextFor);
        foreach (var module in _modules)
        {
            Start(module, contextFor);
        }
    }

    public bool IsRunning(IFeatureModule module) => _running.Contains(module);

    /// <summary>Initializes (once) and starts one registered module, unless it is already running.</summary>
    public void Start(IFeatureModule module, Func<IFeatureModule, IModuleContext> contextFor)
    {
        ArgumentNullException.ThrowIfNull(contextFor);
        EnsureRegistered(module);
        if (_running.Contains(module))
        {
            return;
        }
        Initialize(module, contextFor);
        module.Start();
        _running.Add(module);
    }

    /// <summary>Initializes one registered module without starting it; does nothing the second time.</summary>
    public void Initialize(IFeatureModule module, Func<IFeatureModule, IModuleContext> contextFor)
    {
        ArgumentNullException.ThrowIfNull(contextFor);
        EnsureRegistered(module);
        if (_initialized.Add(module))
        {
            module.Initialize(contextFor(module));
        }
    }

    /// <summary>Stops one module if it is running.</summary>
    public void Stop(IFeatureModule module)
    {
        EnsureRegistered(module);
        if (_running.Remove(module))
        {
            module.Stop();
        }
    }

    private void EnsureRegistered(IFeatureModule module)
    {
        ArgumentNullException.ThrowIfNull(module);
        if (!_modules.Contains(module))
        {
            throw new InvalidOperationException($"Module '{module.Id}' is not registered.");
        }
    }

    /// <summary>Stops running modules in reverse registration order.</summary>
    public void StopAll()
    {
        for (var i = _modules.Count - 1; i >= 0; i--)
        {
            var module = _modules[i];
            if (_running.Remove(module))
            {
                module.Stop();
            }
        }
    }

    [GeneratedRegex("^[a-z0-9]+(-[a-z0-9]+)*$")]
    private static partial Regex ValidId();
}
