using MapleOverlay.Core;
using MapleOverlay.Features.Common;
using MapleOverlay.Features.DamageGraph;

namespace MapleOverlay.App.Tests.DamageGraph;

/// <summary>Made-up fights that look like real ones. Nothing in them was recorded.</summary>
internal static class InventedFights
{
    private const double Trillion = 1e12;

    /// <summary>1:52, one phase, nothing missing.</summary>
    public static SavedFight OnePhase() => new Plan(112, seed: 3)
    {
        Bursts = [(6, true), (68, false)],
        Uses = [("skill-notifier-1", 11), ("skill-notifier-2", 19), ("skill-notifier-4", 31), ("charge-3", 24)],
        Buffs = [("fatal", 0, 14), ("fatal", 38, 58), ("fatal", 83, 103), ("charge-1", 6, 36), ("summon-janus", 3, 63), ("summon-janus", 66, 112)],
        Binds = [(8, 18)],
    }.Save();

    /// <summary>4:46 in three phases with a cutscene between them, the panel covered once, and a burst of unknown kind.</summary>
    public static SavedFight ThreePhases() => new Plan(286, seed: 8)
    {
        Phases = [0, 84, 187],
        Hidden = [(72, 84), (174, 187)],
        PanelHidden = [(136, 145)],
        Bursts = [(5, true), (64, false), (126, true), (190, false), (248, true)],
        Unknown = 190,
        Uses = [("skill-notifier-1", 11), ("skill-notifier-2", 19), ("skill-notifier-4", 31), ("charge-3", 24), ("skill-notifier-33", 58)],
        Buffs = [("fatal", 0, 22), ("fatal", 60, 80), ("fatal", 122, 150), ("fatal", 201, 226), ("charge-1", 5, 35), ("charge-1", 126, 156), ("charge-1", 248, 278), ("summon-janus", 12, 72), ("summon-janus", 95, 155), ("summon-janus", 200, 260)],
        Binds = [(7, 17), (128, 138)],
    }.Save();

    /// <summary>2:00, two phases that share the HP bar, with the bar gone for 12 s between them.</summary>
    public static SavedFight SharedBar() => new Plan(120, seed: 6)
    {
        Hidden = [(58, 70)],
        Bursts = [(5, true), (72, true)],
        Uses = [("skill-notifier-1", 11), ("skill-notifier-2", 19), ("charge-3", 24)],
        Buffs = [("fatal", 0, 22), ("fatal", 74, 98)],
        Binds = [(7, 17)],
    }.Save();

    /// <summary>1:20, with 14 skills used within a few seconds of the burst.</summary>
    public static SavedFight BusyBurst()
    {
        string[] order = ["skill-notifier-1", "charge-3", "skill-notifier-2", "skill-notifier-4", "skill-notifier-33", "skill-notifier-1", "charge-3", "skill-notifier-5",
            "skill-notifier-2", "charge-3", "skill-notifier-6", "skill-notifier-1", "skill-notifier-4", "skill-notifier-2"];
        return new Plan(80, seed: 5)
        {
            Bursts = [(22, true)],
            Uses = [("skill-notifier-1", 12), ("skill-notifier-2", 21)],
            More = [.. order.Select((id, i) => (id, 23.1 + (i * 0.32)))],
            Buffs = [("fatal", 20, 45), ("charge-1", 22, 52)],
            Binds = [(24, 34)],
        }.Save();
    }

    /// <summary>Pictures for some of the skills; the others show their number.</summary>
    public static IReadOnlyDictionary<string, TemplateImageData> Pictures { get; } = new Dictionary<string, TemplateImageData>
    {
        ["skill-notifier-1"] = Picture(0x2E6BD6, 0xBFE3FF, (x, y) => Math.Abs(x) + Math.Abs(y) < 9),
        ["skill-notifier-2"] = Picture(0x8E1F2F, 0xFFC46B, (x, y) => Math.Abs(x - y) < 4),
        ["skill-notifier-4"] = Picture(0x3B1D66, 0xE59BFF, (x, y) => (x * x) + (y * y) is < 110 and > 40),
        ["charge-3"] = Picture(0x0F5B4C, 0xB8FFD9, (x, y) => y > -8 && Math.Abs(x) < (y + 9) / 2),
        ["fatal"] = Picture(0x5A0F0F, 0xFFE08A, (x, y) => Math.Abs(x) < 3 || Math.Abs(y) < 3),
        ["summon-janus"] = Picture(0x26304A, 0xF2F6FF, (x, y) => (x * x) + (y * y) < 80 && x > -2),
        ["boss-bind"] = Picture(0x51306B, 0xFFFFFF, (x, y) => Math.Abs(Math.Abs(x) - 6) < 2 || Math.Abs(y) < 2),
    };

    private static TemplateImageData Picture(int back, int front, Func<int, int, bool> shape)
    {
        var pixels = new byte[32 * 32 * 4];
        for (var i = 0; i < 32 * 32; i++)
        {
            var color = shape((i % 32) - 16, (i / 32) - 16) ? front : back;
            var light = 1.15 - (i / 32 / 80.0); // brighter at the top
            for (var channel = 0; channel < 3; channel++)
            {
                pixels[(i * 4) + channel] = (byte)Math.Min(255, ((color >> (8 * channel)) & 255) * light);
            }
            pixels[(i * 4) + 3] = 255;
        }
        return new TemplateImageData(32, 32, pixels);
    }

    private sealed class Plan(double seconds, int seed)
    {
        public double[] Phases { get; init; } = [0];

        /// <summary>Neither number is read, and no damage is done.</summary>
        public (double From, double To)[] Hidden { get; init; } = [];

        /// <summary>Only the damage isn't read.</summary>
        public (double From, double To)[] PanelHidden { get; init; } = [];

        public (double At, bool Big)[] Bursts { get; init; } = [];

        public double? Unknown { get; init; }

        /// <summary>Each skill and about how often it is used.</summary>
        public (string Id, double Every)[] Uses { get; init; } = [];

        public (string Id, double At)[] More { get; init; } = [];

        public (string Id, double From, double To)[] Buffs { get; init; } = [];

        public (double From, double To)[] Binds { get; init; } = [];

        public SavedFight Save()
        {
            var random = new Random(seed);
            bool In((double From, double To)[] times, double at) => times.Any(t => at > t.From && at < t.To);

            // Damage in steps of a quarter second.
            var total = new List<double> { 0 };
            var wave = 1.0;
            for (var at = 0.25; at <= seconds; at += 0.25)
            {
                wave += ((1 - wave) * 0.15) + ((random.NextDouble() - 0.5) * 0.35);
                var burst = Bursts.Where(b => at >= b.At && at < b.At + (b.Big ? 30 : 20))
                    .Select(b => b.Big ? 5.5 * Math.Exp(-(at - b.At) / 16) : 3 * Math.Exp(-(at - b.At) / 12)).DefaultIfEmpty(0).Max();
                total.Add(total[^1] + (In(Hidden, at) ? 0 : 0.25 * Math.Max(0.1, wave + burst) * 2.1 * Trillion));
            }
            double TotalAt(double at) => total[(int)Math.Clamp(at * 4, 0, total.Count - 1)];

            var damage = new List<DamageReading>();
            for (var at = 0.4; at < seconds; at += 0.96 + (random.NextDouble() * 0.1))
            {
                if (!In(Hidden, at) && !In(PanelHidden, at))
                {
                    damage.Add(new DamageReading(Math.Round(at, 3), (long)TotalAt(at) / 1000 * 1000));
                }
            }
            damage.Add(new DamageReading(seconds, (long)total[^1]));

            var hp = new List<HpReading>();
            for (var i = 0; i < Phases.Length; i++)
            {
                var (from, to) = (Phases[i], i + 1 < Phases.Length ? Phases[i + 1] : seconds);
                var (first, all) = (TotalAt(from), TotalAt(to) - TotalAt(from));
                for (var at = from + 0.1; at < to; at += 0.5)
                {
                    if (!In(Hidden, at))
                    {
                        hp.Add(new HpReading(Math.Round(at, 3), Math.Round(100 * (1 - ((TotalAt(at) - first) / all)), 1)));
                    }
                }
            }
            hp.Add(new HpReading(seconds, 0));

            var marks = More.Select(m => new FightMark(Math.Round(m.At, 3), FightMarkTypes.SkillUsed, m.Id)).ToList();
            foreach (var (at, big) in Bursts)
            {
                marks.Add(new FightMark(at, FightMarkTypes.SkillUsed, big ? BurstCooldowns.BurstId : BurstCooldowns.MiniBurstId));
                if (at == Unknown)
                {
                    marks.Add(new FightMark(at + 0.3, FightMarkTypes.SkillUsed, big ? BurstCooldowns.MiniBurstId : BurstCooldowns.BurstId));
                }
            }
            foreach (var (id, every) in Uses)
            {
                for (var at = 1 + (random.NextDouble() * 8); at < seconds; at += every * (0.9 + (random.NextDouble() * 0.4)))
                {
                    if (!In(Hidden, at))
                    {
                        marks.Add(new FightMark(Math.Round(at, 3), FightMarkTypes.SkillUsed, id));
                    }
                }
            }
            foreach (var (id, from, to) in Buffs)
            {
                if (from > 0)
                {
                    marks.Add(new FightMark(from, FightMarkTypes.BuffAppeared, id));
                }
                if (to < seconds)
                {
                    marks.Add(new FightMark(to, FightMarkTypes.BuffDisappeared, id));
                }
            }
            foreach (var (from, to) in Binds)
            {
                marks.Add(new FightMark(from, FightMarkTypes.BindAppeared, null));
                marks.Add(new FightMark(to, FightMarkTypes.BindEnded, null));
            }
            return new SavedFight
            {
                Kind = FightKind.Boss, StartedUtc = new DateTimeOffset(2026, 1, 2, 12, 0, 0, TimeSpan.Zero), Seconds = seconds,
                Damage = damage, BossHp = hp, Marks = [.. marks.OrderBy(m => m.Seconds)],
            };
        }
    }
}
