namespace MapleOverlay.Core;

/// <summary>
/// Implemented by a module that needs the Battle Analysis panel and the boss's HP % read
/// (<see cref="Events.BattleAnalysisRead"/>, <see cref="Events.BossHpRead"/>). The App builds those detectors only while
/// such a module is switched on.
/// </summary>
public interface IFightReadingsWatcher
{
}
