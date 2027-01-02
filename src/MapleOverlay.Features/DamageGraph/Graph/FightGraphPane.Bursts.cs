using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using MapleOverlay.Features.Common;
using MapleOverlay.Features.DamageGraph.Stats;

namespace MapleOverlay.Features.DamageGraph.Graph;

/// <summary>The choice of what counts as a burst and a mini burst, for the character of the fight.</summary>
internal sealed partial class FightGraphPane
{
    private BurstRules Rules => _options.Bursts.GetValueOrDefault(RowsOf) ?? UsualRules;

    // By the bursts' own icons only where there are any. Without, its own time is the shorter one.
    private BurstRules UsualRules => BurstRules.ByButton(_options.BurstSeconds, _options.MiniBurstSeconds);

    private bool HasIcon(BurstKind kind) => _looks.HasBurstIcon(kind)
        || _graph?.Icons.Any(b => BurstRules.AnyCharacters(GraphKeys.Buff(b.Id)) == (kind == BurstKind.Burst ? BurstRules.BurstIcon : BurstRules.MiniBurstIcon)) == true;

    /// <summary>Opens the choice of what bursts start with and how long they last.</summary>
    internal void PickBursts(FrameworkElement? from) => OpenCard("bursts", "What Counts as a Burst", 340, from, MakeBurstChoice().View);

    // The controls of the choice, and what brings them up to date with the fight and the rules.
    private (StackPanel View, Action Fill) MakeBurstChoice()
    {
        var choice = new StackPanel();
        var refresh = new List<Action>();
        var filling = false;
        var usual = new Button { Content = "Back to the Usual", HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 0) };
        AddKind(BurstKind.Burst);
        AddKind(BurstKind.MiniBurst);
        choice.Children.Add(Small("A mini burst during a burst isn't shown. These count for all fights of this character, also in Stats."));
        usual.Click += (_, _) => Set(UsualRules);
        choice.Children.Add(usual);
        Fill();
        return (choice, Fill);

        void AddKind(BurstKind kind)
        {
            var name = GraphText.Name(kind);
            var start = StatsParts.Choice($"{name} Starts With");
            var seconds = new NumberBox { Label = $"{name} Lasts", Minimum = BurstRule.Shortest, Maximum = BurstRule.Longest, SmallChange = 1, Unit = " s" };
            AutomationProperties.SetName(seconds, $"{name} Lasts");
            var end = StatsParts.Choice($"{name} Ends");
            var found = Small("");
            var lasts = Line("Lasts", seconds);
            choice.Children.Add(new TextBlock { Text = name, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, choice.Children.Count == 0 ? 0 : 12, 0, 4) });
            var unseen = Small("");
            foreach (var part in new UIElement[] { Line("Starts With", start), Line("Ends", end), lasts, unseen, found })
            {
                choice.Children.Add(part);
            }

            start.SelectionChanged += (_, _) => Change(kind, r => r with { Start = (start.SelectedItem as StatsPick)?.Id });
            seconds.ValueChanged += (_, _) => Change(kind, r => r with { Seconds = seconds.Value });
            end.SelectionChanged += (_, _) => Change(kind, r => r with { EndsWith = (end.SelectedItem as StatsPick)?.Id, WhileUp = false });
            refresh.Add(() =>
            {
                var (rule, graph) = (Rules.Of(kind), _graph!);
                // Another fight may not have it: the choice stays.
                // The bursts' own icons first, also where this fight has none: they are the usual choice.
                List<string> icons = [kind == BurstKind.Burst ? BurstRules.BurstIcon : BurstRules.MiniBurstIcon, kind == BurstKind.Burst ? BurstRules.MiniBurstIcon : BurstRules.BurstIcon,
                    .. graph.Icons.Where(b => !BurstCooldowns.IsBurstBuff(b.Id)).Select(b => GraphKeys.Buff(b.Id))];
                var keys = graph.SkillIds.Select(GraphKeys.Skill).Concat(icons).ToList();
                if (rule.Start is { } chosen && !keys.Contains(chosen))
                {
                    keys.Add(chosen);
                }
                if (rule.End is { } ending && !icons.Contains(ending))
                {
                    icons.Add(ending);
                }
                Offer(start, new(null, $"The {name.ToLowerInvariant()} button", null), keys, n => n, rule.Start);
                Offer(end, new(null, "After a set time", null), icons, n => $"{n} disappears", rule.End);
                ((TextBlock)lasts.Children[0]).Text = rule.End is null ? "Lasts" : "Default";
                unseen.Visibility = rule.End is null ? Visibility.Collapsed : Visibility.Visible;
                unseen.Text = "Only counts where the icon wasn't seen disappearing.";
                seconds.Value = Rules.Length(kind);
                found.Text = graph.Bursts.Count(b => b.Kind == kind) switch
                {
                    0 => "None in this fight",
                    var count => $"{count} in this fight",
                };
            });
        }

        void Offer(ComboBox box, StatsPick none, IEnumerable<string> keys, Func<string, string> called, string? chosen)
        {
            List<StatsPick> picks = [none, .. keys.Select(k => new StatsPick(k, called(NameOf(k)), IconIn(k) is { } id ? _looks.Picture(id, _graph!.Fight) : null))];
            if (box.ItemsSource is not List<StatsPick> now || !now.SequenceEqual(picks))
            {
                box.ItemsSource = picks;
            }
            box.SelectedIndex = picks.FindIndex(p => p.Id == chosen);
        }

        string NameOf(string key) => key == BurstRules.BurstIcon ? "Burst Buff" : key == BurstRules.MiniBurstIcon ? "Mini Burst Buff" : _looks.Name(GraphKeys.IdOf(key), _graph!.Fight);

        // A burst's own icon has its picture under the character's id.
        string? IconIn(string key) => key == BurstRules.BurstIcon || key == BurstRules.MiniBurstIcon
            ? _graph!.Icons.FirstOrDefault(b => BurstRules.AnyCharacters(GraphKeys.Buff(b.Id)) == key)?.Id : GraphKeys.IdOf(key);

        void Change(BurstKind kind, Func<BurstRule, BurstRule> change)
        {
            if (!filling)
            {
                Set(Rules.With(kind, change(Rules.Of(kind))));
            }
        }

        void Set(BurstRules rules)
        {
            if (rules == UsualRules)
            {
                _options.Bursts.Remove(RowsOf);
            }
            else
            {
                _options.Bursts[RowsOf] = rules;
            }
            Changed();
            Fill();
        }

        void Fill()
        {
            filling = true;
            refresh.ForEach(r => r());
            usual.IsEnabled = Rules != UsualRules;
            filling = false;
        }

        static DockPanel Line(string text, FrameworkElement box)
        {
            var label = new TextBlock { Text = text, Width = 74, VerticalAlignment = VerticalAlignment.Center };
            if (box is ComboBox)
            {
                (box.Width, box.MinWidth) = (double.NaN, 0); // all the room there is, which beside the graph is little
            }
            else
            {
                box.HorizontalAlignment = HorizontalAlignment.Left;
            }
            return new DockPanel { Margin = new Thickness(0, 4, 0, 0), Children = { label, box } };
        }

        static TextBlock Small(string text)
        {
            var block = new TextBlock { Text = text, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
            block.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Muted");
            return block;
        }
    }
}
