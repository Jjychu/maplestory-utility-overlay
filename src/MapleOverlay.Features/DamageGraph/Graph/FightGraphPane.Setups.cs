using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace MapleOverlay.Features.DamageGraph.Graph;

/// <summary>The "Setups" menu: how the graph looks, saved under a name and used again.</summary>
internal sealed partial class FightGraphPane
{
    internal IReadOnlyList<Control> SetupMenu()
    {
        var menu = new List<Control>(_options.Setups.Select(s => Item(s.Name, () => UseSetup(s))));
        if (menu.Count == 0)
        {
            menu.Add(new MenuItem { Header = "No setup saved yet", IsEnabled = false });
        }
        menu.Add(new Separator());
        menu.Add(Item("Save this look as a setup", AskSetupName));
        if (_options.Setups.Count > 0)
        {
            menu.Add(Of("Replace with this look", s => _options.SaveSetup(s.Name, RowsOf)));
            menu.Add(Of("Delete", s => _options.DeleteSetup(s.Name)));
        }
        return menu;

        MenuItem Of(string text, Action<GraphSetup> does)
        {
            var each = new MenuItem { Header = text };
            foreach (var setup in _options.Setups)
            {
                each.Items.Add(Item(setup.Name, () =>
                {
                    does(setup);
                    _save(_options);
                }));
            }
            return each;
        }
    }

    private void UseSetup(GraphSetup setup)
    {
        _options.Use(setup, RowsOf);
        _options.GiveColors(_graph!.SkillIds);
        _save(_options);
        CatchUp();
        PlaceTimeline();
    }

    private void AskSetupName()
    {
        var box = new TextBox { MaxLength = 40 };
        AutomationProperties.SetName(box, "Name of the setup");
        var go = new Button { Content = "Save", Margin = new Thickness(0, 10, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
        go.SetResourceReference(StyleProperty, "Primary");
        go.Click += (_, _) => Save();
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                Save();
                e.Handled = true;
            }
        };
        var says = new TextBlock { Text = "A name you used before is replaced.", Margin = new Thickness(0, 6, 0, 0), TextWrapping = TextWrapping.Wrap };
        says.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Muted");
        _card.Open("setup", "Save this look as a setup", 280, new StackPanel { Margin = new Thickness(0, 0, 4, 0), Children = { box, says, go } }, new Point(Math.Max(0, ActualWidth - 300), 40));
        Dispatcher.BeginInvoke(box.Focus);

        void Save()
        {
            if (box.Text.Trim() is { Length: > 0 } name)
            {
                _options.SaveSetup(name, RowsOf);
                _save(_options);
                _card.Close();
            }
        }
    }
}
