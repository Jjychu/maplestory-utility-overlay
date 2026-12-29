using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using MapleOverlay.Features.Common;
using MapleOverlay.Features.DamageGraph.Stats;

namespace MapleOverlay.Features.DamageGraph.Graph;

/// <summary>The choice of what counts as a burst and a mini burst, for the character of the fight.</summary>
internal sealed partial class FightGraphPane
{
    private BurstRules Rules => _options.Bursts.GetValueOrDefault(RowsOf) ?? BurstRules.Usual;

    /// <summary>Opens the choice of what bursts start with and how long they last.</summary>
    internal void PickBursts(FrameworkElement? from)
    {
        var choice = new StackPanel();
        var refresh = new List<Action>();
        var filling = false;
        var usual = new Button { Content = "Back to the usual", HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 0) };
        AddKind(BurstKind.Burst);
        AddKind(BurstKind.MiniBurst);
        choice.Children.Add(Small("A mini burst during a burst isn't shown. These count for all fights of this character, also in Stats."));
        usual.Click += (_, _) => Set(BurstRules.Usual);
        choice.Children.Add(usual);
        Fill();
        OpenCard("bursts", "What counts as a burst", 340, from, choice);

        void AddKind(BurstKind kind)
        {
            var name = GraphText.Name(kind);
            var start = StatsParts.Choice($"{name} starts with");
            var seconds = new NumberBox { Label = $"{name} lasts", Minimum = BurstRule.Shortest, Maximum = BurstRule.Longest, SmallChange = 1, Unit = " s" };
            AutomationProperties.SetName(seconds, $"{name} lasts");
            var whileUp = new CheckBox { Content = "As long as it is up", Margin = new Thickness(0, 6, 0, 0) };
            AutomationProperties.SetName(whileUp, $"{name}: as long as it is up");
            var found = Small("");
            var lasts = Line("Lasts", seconds);
            choice.Children.Add(new TextBlock { Text = name, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, choice.Children.Count == 0 ? 0 : 12, 0, 4) });
            foreach (var part in new UIElement[] { Line("Starts with", start), whileUp, lasts, found })
            {
                choice.Children.Add(part);
            }

            start.SelectionChanged += (_, _) => Change(kind, r => r with { Start = (start.SelectedItem as StatsPick)?.Id });
            seconds.ValueChanged += (_, _) => Change(kind, r => r with { Seconds = seconds.Value });
            whileUp.Click += (_, _) => Change(kind, r => r with { WhileUp = whileUp.IsChecked == true });
            refresh.Add(() =>
            {
                var (rule, graph) = (Rules.Of(kind), _graph!);
                // Another fight may not have it: the choice stays.
                var keys = graph.SkillIds.Select(GraphKeys.Skill).Concat(graph.Bars.Select(b => GraphKeys.Buff(b.Id))).ToList();
                if (rule.Start is { } chosen && !keys.Contains(chosen))
                {
                    keys.Add(chosen);
                }
                List<StatsPick> picks = [new(null, $"The {name.ToLowerInvariant()} button", null), .. keys.Select(k => new StatsPick(k, _looks.Name(GraphKeys.IdOf(k), graph.Fight), GraphKeys.IdOf(k) is { } id ? _looks.Picture(id) : null))];
                if (start.ItemsSource is not List<StatsPick> now || !now.SequenceEqual(picks))
                {
                    start.ItemsSource = picks;
                }
                start.SelectedIndex = picks.FindIndex(p => p.Id == rule.Start);
                seconds.Value = Rules.Length(kind);
                whileUp.IsChecked = rule.WhileUp;
                whileUp.Visibility = rule.Start is { } key && !GraphKeys.IsSkill(key) ? Visibility.Visible : Visibility.Collapsed;
                lasts.Visibility = rule.FollowsBuff ? Visibility.Collapsed : Visibility.Visible;
                found.Text = graph.Bursts.Count(b => b.Kind == kind) switch
                {
                    0 => "None in this fight",
                    var count => $"{count} in this fight",
                };
            });
        }

        void Change(BurstKind kind, Func<BurstRule, BurstRule> change)
        {
            if (!filling)
            {
                Set(Rules.With(kind, change(Rules.Of(kind))));
            }
        }

        void Set(BurstRules rules)
        {
            if (rules == BurstRules.Usual)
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
            usual.IsEnabled = Rules != BurstRules.Usual;
            filling = false;
        }

        static DockPanel Line(string text, FrameworkElement box)
        {
            var label = new TextBlock { Text = text, Width = 90, VerticalAlignment = VerticalAlignment.Center };
            box.HorizontalAlignment = HorizontalAlignment.Left;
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
