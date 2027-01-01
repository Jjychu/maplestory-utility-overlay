using MapleOverlay.Core;

namespace MapleOverlay.Features.DamageGraph;

// What is switched on, for the Home page.
public sealed partial class DamageGraphModule : IActiveAlertSource
{
    public IReadOnlyList<ActiveAlert> ActiveAlerts
    {
        get
        {
            var alerts = new List<ActiveAlert>();
            void Add(bool on, string name)
            {
                if (on)
                {
                    alerts.Add(new ActiveAlert(name, AlertKinds.Banner));
                }
            }
            Add(BannerAtStart, "Logging Started");
            Add(BannerWhenSaved, "Log Saved");
            Add(RemindAfterSeconds > 0, "Still Logging");
            Add(RemindAfterTransition, "Restart Battle Analysis");
            Add(BannerWhenHpCovered, "Boss HP % Covered");
            return alerts;
        }
    }
}
