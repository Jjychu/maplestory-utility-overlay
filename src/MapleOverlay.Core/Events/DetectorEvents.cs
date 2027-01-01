namespace MapleOverlay.Core.Events;

/// <summary>A watched buff icon started showing in the buff bar or buff favorites region.</summary>
/// <param name="BuffId">Icon template id from calibration, e.g. <c>fatal</c>.</param>
public sealed record BuffAppeared(string BuffId, TimeSpan Timestamp) : IOverlayEvent;

/// <summary>A watched buff icon stopped showing in every buff region.</summary>
public sealed record BuffDisappeared(string BuffId, TimeSpan Timestamp) : IOverlayEvent;

/// <summary>
/// What a buff icon's match looked like when it appeared, when it was first missed, or once it had shown for a long
/// time, so a match on something else, or a real icon that is lost, can be looked at.
/// </summary>
/// <param name="Picture">The matched spot and a little round it.</param>
public sealed record BuffIconPictured(string BuffId, BuffPictureMoment Moment, TemplateImageData Picture, float Score, TimeSpan Timestamp) : IOverlayEvent;

public enum BuffPictureMoment { Appeared, Lost, HeldLong }

/// <summary>The remaining-time countdown on a buff icon was read.</summary>
public sealed record BuffTimerRead(string BuffId, TimeSpan Remaining, TimeSpan Timestamp) : IOverlayEvent;

/// <summary>
/// The count on a watched icon (<see cref="ChargeWatch"/>) changed, or was first read. A quickslot's count also comes,
/// changed or not, when it is read again after the bar was hidden or detection was paused. An icon without a
/// number counts as 0, also when something covers it.
/// </summary>
public sealed record ChargeCountRead(string Id, int Count, TimeSpan Timestamp) : IOverlayEvent;

/// <summary>
/// One use of a skill with charges (<see cref="ChargeWatch.CountUses"/>). Comes a moment after the use, once its count is
/// certain. Nothing alerts for it.
/// </summary>
/// <param name="Timestamp">When it was used, as near as was seen.</param>
public sealed record ChargeUsed(string Id, TimeSpan Timestamp) : IOverlayEvent;

/// <summary>Where a watched buff's icon is now on the buff bar (client pixels); sent when it is first seen and when it moves.</summary>
public sealed record ChargeIconSeen(string Id, ClientRect Box, TimeSpan Timestamp) : IOverlayEvent;

/// <summary>The cooldown number on a watched burst or mini burst button was read (the time left until it is ready).</summary>
public sealed record CooldownRead(string SkillId, TimeSpan Remaining, TimeSpan Timestamp) : IOverlayEvent;

/// <summary>
/// A watched burst or mini burst button shows only whole minutes (the game's "Default" display method, from one minute up).
/// Comes again and again while it does. Not a time: 1 is anything from 1:00 to 1:59.
/// </summary>
public sealed record CooldownMinutesRead(string SkillId, int Minutes, TimeSpan Timestamp) : IOverlayEvent;

/// <summary>
/// The cooldown number on a watched quickslot went up: the skill was used, whether or not it was seen ready before. Also
/// comes for uses that <see cref="SkillUsed"/> tells. Only raised while fights are recorded, for recording: nothing
/// alerts for it.
/// </summary>
/// <param name="LastSeen">When the lower number was last on the slot: the use was after that.</param>
/// <param name="Timestamp">When the higher number was first seen.</param>
public sealed record CooldownRestarted(string SkillId, TimeSpan LastSeen, TimeSpan Timestamp) : IOverlayEvent;

/// <summary>A watched quickslot skill showed its bright white "ready" flash.</summary>
/// <param name="SkillId">Icon template id of the quickslot skill.</param>
/// <param name="Skipped">The flash came without the cell having gone dark since the last one: the cooldown was skipped.</param>
/// <param name="Missed">
/// Seen ready, without a flash, when the quickslot bar came back after <see cref="QuickslotBarHidden"/>: every watched
/// skill that is up then alerts once, whether it came ready while the bar was gone or was ready already. Whether it was
/// a skip can't be told, so <paramref name="Skipped"/> is false.
/// </param>
public sealed record SkillReady(string SkillId, TimeSpan Timestamp, bool Skipped = false, bool Missed = false) : IOverlayEvent;

/// <summary>
/// A watched quickslot skill was found already up, without a flash, where its state wasn't known: watching just started
/// (the app started, the skill was added, the detectors were rebuilt) or the cell had been off the frame. It is ready,
/// but it didn't just become ready, so nothing alerts for it; a module that tracks which skills are up counts it, and a
/// later use is seen as usual (<see cref="SkillUsed"/>). Never raised for a cell that was seen cooling or ready.
/// </summary>
/// <param name="SkillId">Icon template id of the quickslot skill, the same id as in <see cref="SkillReady"/>.</param>
public sealed record SkillSeenReady(string SkillId, TimeSpan Timestamp) : IOverlayEvent;

/// <summary>
/// A boss fight started and every watched quickslot cell was looked at, once the bar showed uncovered: which skills are
/// up (no cooldown number, no dark strip, not dimmed, for a few frames), whatever was seen of them before. Raised once
/// per fight, when every cell is judged or after a short while with what was judged by then.
/// </summary>
/// <param name="Up">Skill ids found up (the look a two-look cell shows).</param>
/// <param name="NotUp">Skill ids found cooling, or not judged in time.</param>
public sealed record SkillsUpAtFightStart(TimeSpan Timestamp, IReadOnlyList<string> Up, IReadOnlyList<string> NotUp) : IOverlayEvent;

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

/// <summary>The bind debuff's icon showed under the boss HP bar: the player bound the boss.</summary>
public sealed record BossBindAppeared(TimeSpan Timestamp) : IOverlayEvent;

/// <summary>The countdown number on the bind icon was read (the time the bind has left).</summary>
public sealed record BossBindTimerRead(TimeSpan Remaining, TimeSpan Timestamp) : IOverlayEvent;

/// <summary>The bind icon stopped showing: the bind ended (or was removed).</summary>
/// <param name="BarLost">The boss HP bar went away while the bind showed (a phase change, a cutscene), so it is not known that the bind ran out.</param>
public sealed record BossBindEnded(TimeSpan Timestamp, bool BarLost = false) : IOverlayEvent;

/// <summary>
/// The game's quickslot bar stopped showing: the login screen, character select, the cash shop, a cutscene or anything
/// else that hides the game's HUD. Until <see cref="QuickslotBarShown"/> no <see cref="SkillReady"/>,
/// <see cref="SkillUsed"/> or <see cref="CooldownRead"/> comes. Raised once per change and kept across rebuilt detectors
/// (a resize on the way to character select doesn't raise it twice or forget it). Without a quickslot bar set up the
/// bar always counts as showing.
/// </summary>
public sealed record QuickslotBarHidden(TimeSpan Timestamp) : IOverlayEvent;

/// <summary>The quickslot bar is showing again after <see cref="QuickslotBarHidden"/>.</summary>
public sealed record QuickslotBarShown(TimeSpan Timestamp) : IOverlayEvent;

/// <summary>
/// The game's Battle Analysis panel was read. Raised when the total or the duration changes, and at least once a second
/// while the panel can be read, so a longer silence means it could not be (covered, closed, a cutscene).
/// </summary>
/// <param name="TotalDamage">The whole total in damage points (the panel's <c>k</c> is worked in: 1,234k is 1,234,000).</param>
/// <param name="Duration">The panel's own timer. It goes back to zero when the player resets the analysis.</param>
public sealed record BattleAnalysisRead(long TotalDamage, TimeSpan Duration, TimeSpan Timestamp) : IOverlayEvent;

/// <summary>
/// The HP % under the boss's portrait was read. Raised when it changes, and at least once a second while it can be read,
/// so a longer silence means it could not be.
/// </summary>
/// <param name="Percent">0 to 100, in steps of 0.1.</param>
public sealed record BossHpRead(double Percent, TimeSpan Timestamp) : IOverlayEvent;

/// <summary>
/// A boss fight's HP bar is on the screen, but the HP % under the portrait can't be read: something covers it, or it is
/// fading. Raised about once a second while that lasts, so a single one means little.
/// </summary>
public sealed record BossHpUnreadable(TimeSpan Timestamp) : IOverlayEvent;
