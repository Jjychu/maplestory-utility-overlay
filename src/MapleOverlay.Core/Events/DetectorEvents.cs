namespace MapleOverlay.Core.Events;

/// <summary>A watched buff icon started showing in the buff bar or buff favorites region.</summary>
/// <param name="BuffId">Icon template id from calibration, e.g. <c>fatal</c>.</param>
public sealed record BuffAppeared(string BuffId, TimeSpan Timestamp) : IOverlayEvent;

/// <summary>A watched buff icon stopped showing in every buff region.</summary>
public sealed record BuffDisappeared(string BuffId, TimeSpan Timestamp) : IOverlayEvent;

/// <summary>The remaining-time countdown on a buff icon was read.</summary>
public sealed record BuffTimerRead(string BuffId, TimeSpan Remaining, TimeSpan Timestamp) : IOverlayEvent;

/// <summary>The cooldown number on a watched burst or mini burst button was read (the time left until it is ready).</summary>
public sealed record CooldownRead(string SkillId, TimeSpan Remaining, TimeSpan Timestamp) : IOverlayEvent;

/// <summary>A watched quickslot skill showed its bright white "ready" flash.</summary>
/// <param name="SkillId">Icon template id of the quickslot skill.</param>
/// <param name="Skipped">The flash came without the cell having gone dark since the last one: the cooldown was skipped.</param>
public sealed record SkillReady(string SkillId, TimeSpan Timestamp, bool Skipped = false) : IOverlayEvent;

/// <summary>
/// A watched quickslot skill that was ready (after its <see cref="SkillReady"/>) was used: its cell went markedly
/// dark (the cooldown overlay) and stayed dark for a few frames.
/// </summary>
/// <param name="SkillId">Icon template id of the quickslot skill, the same id as in <see cref="SkillReady"/>.</param>
public sealed record SkillUsed(string SkillId, TimeSpan Timestamp) : IOverlayEvent;

/// <summary>
/// Detection stopped or started over: switched off, the game was minimized or closed, or the detectors were rebuilt
/// (new client size, new calibration). What the detectors knew about the screen is gone; e.g. a skill seen ready
/// before may be used without a <see cref="SkillUsed"/> ever coming, so anything waiting for one should stop.
/// </summary>
/// <param name="Timestamp">The last frame's timestamp before the pause (zero if no frame was seen).</param>
public sealed record DetectionPaused(TimeSpan Timestamp, bool Resumes = false) : IOverlayEvent;

/// <summary>The boss HP bar appeared.</summary>
public sealed record BossFightStarted(TimeSpan Timestamp) : IOverlayEvent;

/// <summary>The boss HP bar went away (after debounce).</summary>
public sealed record BossFightEnded(TimeSpan Timestamp) : IOverlayEvent;
