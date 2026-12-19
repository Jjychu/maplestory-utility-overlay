using System.Windows;
using System.Windows.Controls;

namespace MapleOverlay.Features.Common;

/// <summary>
/// Lays its children out in two columns that read top to bottom, then left to right. The split puts as many rows in the
/// first column as keeps the taller column shortest. A row marked <see cref="FullWidthProperty"/> spans both columns and
/// ends the block above it, so the rows after it start a new pair of columns; a row marked
/// <see cref="WithPreviousProperty"/> stays in the same column as the row before it. Collapsed children take no room, so
/// a row that appears or goes moves the split. The Compact style uses it to keep an alert's options on one screen.
/// </summary>
internal sealed class TwoColumnPanel : Panel
{
    private const double Gap = 24;

    /// <summary>A child that needs the whole width (a speed slider beside a style, say).</summary>
    public static readonly DependencyProperty FullWidthProperty =
        DependencyProperty.RegisterAttached("FullWidth", typeof(bool), typeof(TwoColumnPanel), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsParentMeasure));

    /// <summary>A child that belongs under the one before it (a checkbox that goes with a row).</summary>
    public static readonly DependencyProperty WithPreviousProperty =
        DependencyProperty.RegisterAttached("WithPrevious", typeof(bool), typeof(TwoColumnPanel), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsParentMeasure));

    public static bool GetFullWidth(DependencyObject element) => (bool)element.GetValue(FullWidthProperty);

    public static void SetFullWidth(DependencyObject element, bool value) => element.SetValue(FullWidthProperty, value);

    public static bool GetWithPrevious(DependencyObject element) => (bool)element.GetValue(WithPreviousProperty);

    public static void SetWithPrevious(DependencyObject element, bool value) => element.SetValue(WithPreviousProperty, value);

    /// <summary>A child that starts the second column of its block (the settings that go on the right).</summary>
    public static readonly DependencyProperty StartsRightProperty =
        DependencyProperty.RegisterAttached("StartsRight", typeof(bool), typeof(TwoColumnPanel), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsParentMeasure));

    public static bool GetStartsRight(DependencyObject element) => (bool)element.GetValue(StartsRightProperty);

    public static void SetStartsRight(DependencyObject element, bool value) => element.SetValue(StartsRightProperty, value);

    /// <summary>Moves a stack's rows into a two column panel inside it, so its own visibility and bindings stay as they were.</summary>
    public static TwoColumnPanel Split(StackPanel stack)
    {
        var two = new TwoColumnPanel();
        foreach (var row in stack.Children.Cast<UIElement>().ToList())
        {
            stack.Children.Remove(row);
            two.Children.Add(row);
        }
        stack.Children.Add(two);

        // A speed slider beside a style or motion is too cramped in half the width: the row wraps (the speed under the style)
        // and the slider gets a usable length.
        foreach (var row in two.Children.Cast<UIElement>().ToList())
        {
            var cramped = Sliders(row).Where(IsSpeedSlider).ToList();
            foreach (var slider in cramped)
            {
                slider.Width = 120;
                Wrap(row, slider, two);
            }
        }
        return two;
    }

    /// <summary>
    /// What an alert looks like goes on the left (pattern, motion, colour, strength, fade) and when it fires and for how long
    /// on the right (when, its length, the burst settings). Does nothing to a panel without those rows.
    /// </summary>
    public static void LookThenTiming(TwoColumnPanel two)
    {
        var rows = two.Children.Cast<UIElement>().ToList();
        UIElement? Find(Func<DependencyObject, bool> match) =>
            rows.FirstOrDefault(r => match(r) || Descendants(r).Any(match));
        var when = Find(d => d is FrameworkElement { Name: { } n } && n.EndsWith("WhenRow", StringComparison.Ordinal));
        var strength = Find(d => d is Slider { Name: { } n } && n.Contains("Intensity", StringComparison.Ordinal));
        var fade = Find(d => d is Slider { Name: { } n } && (n.Contains("StopFade", StringComparison.Ordinal) || n.Contains("FadeMilliseconds", StringComparison.Ordinal)));
        if (when is null)
        {
            return;
        }
        foreach (var row in rows)
        {
            SetStartsRight(row, false);
        }
        var at = two.Children.IndexOf(when);
        foreach (var look in new[] { strength, fade })
        {
            if (look is null || two.Children.IndexOf(look) < at)
            {
                continue;
            }
            two.Children.Remove(look);
            two.Children.Insert(at++, look);
        }
        SetStartsRight(when, true);
    }

    private const double LabelWidth = 74;

    /// <summary>
    /// Replaces the two column panel with two titled cards side by side: the rows before the one marked <see cref="SetStartsRight"/>
    /// in the left card, the rest in the right one. The labels share one width, and a glow preview (if the rows hold one)
    /// goes at the bottom of the left card.
    /// </summary>
    public static void ToCards(TwoColumnPanel two, string leftTitle, string rightTitle, bool previewUnderLeft = false)
    {
        if (two.Parent is not Panel holder)
        {
            return;
        }
        var all = two.Children.Cast<UIElement>().ToList();
        var below = all.Where(GetFullWidth).ToList(); // rows that get a card of their own under the two
        var rows = all.Except(below).ToList();
        var split = rows.FindIndex(GetStartsRight);
        if (split <= 0)
        {
            split = (rows.Count + 1) / 2;
        }
        var preview = Descendants(two).OfType<Border>().FirstOrDefault(b => b is { Width: 64, Height: 64, ClipToBounds: true });
        if (preview?.Parent is Panel previewHolder)
        {
            previewHolder.Children.Remove(preview);
        }
        else
        {
            preview = null;
        }
        two.Children.Clear();
        var left = Card(leftTitle, out var leftStack);
        var right = Card(rightTitle, out var rightStack);
        for (var i = 0; i < rows.Count; i++)
        {
            (i < split ? leftStack : rightStack).Children.Add(rows[i]);
            AlignLabels(rows[i]);
            WideSpeedRows(rows[i]);
        }
        // The rows that were marked full width go under the others in the right card, behind a thin line.
        if (below.Count > 0)
        {
            var line = new Border { Height = 1, Margin = new Thickness(0, 6, 0, 8) };
            line.SetResourceReference(Border.BackgroundProperty, "Theme.Line");
            rightStack.Children.Add(line);
            foreach (var row in below)
            {
                rightStack.Children.Add(row);
            }
        }
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5, GridUnitType.Star) }); // timing needs a little more room
        left.Margin = new Thickness(0, 0, 6, 0);
        right.Margin = new Thickness(6, 0, 0, 0);
        UIElement rightColumn = right;
        UIElement leftColumn = left;
        if (preview is not null && previewUnderLeft)
        {
            // Centred under the left card.
            preview.Margin = new Thickness(0, 8, 0, 0);
            preview.HorizontalAlignment = HorizontalAlignment.Center;
            leftColumn = new StackPanel { VerticalAlignment = VerticalAlignment.Top, Children = { left, preview } };
        }
        else if (preview is not null)
        {
            // The glow preview alone, centred under the right card, its bottom level with the bottom of the left card.
            preview.Margin = new Thickness(0, 8, 0, 0);
            preview.HorizontalAlignment = HorizontalAlignment.Center;
            preview.VerticalAlignment = VerticalAlignment.Bottom;
            var host = new Grid { VerticalAlignment = VerticalAlignment.Stretch };
            host.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            host.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            Grid.SetRow(preview, 1);
            host.Children.Add(right);
            host.Children.Add(preview);
            rightColumn = host;
        }
        Grid.SetColumn(rightColumn, 1);
        grid.Children.Add(leftColumn);
        grid.Children.Add(rightColumn);
        UIElement result = grid;
        var at = holder.Children.IndexOf(two);
        holder.Children.RemoveAt(at);
        holder.Children.Insert(at, result);
    }

    private static Border Card(string title, out StackPanel stack)
    {
        stack = new StackPanel();
        var heading = new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) };
        stack.Children.Insert(0, heading);
        var card = new Border { Child = stack, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 10, 10, 6), VerticalAlignment = VerticalAlignment.Top };
        card.SetResourceReference(Border.BorderBrushProperty, "Theme.Line");
        return card;
    }

    // A speed slider that wrapped under its style or motion becomes a row of its own: label, slider across the card, value.
    private static void WideSpeedRows(UIElement row)
    {
        foreach (var dock in Descendants(row).OfType<DockPanel>().Where(d => d.Children.OfType<Slider>().Any(IsSpeedSlider)))
        {
            dock.Width = 205;
            dock.Margin = new Thickness(0, 4, 0, 0);
            foreach (var slider in dock.Children.OfType<Slider>())
            {
                slider.Width = double.NaN;
            }
            if (dock.Children.OfType<TextBlock>().FirstOrDefault(t => DockPanel.GetDock(t) == Dock.Left) is { } label)
            {
                label.Width = LabelWidth;
                label.Margin = new Thickness(0);
            }
        }
    }

    // Every row's label takes the same width, so the controls line up in a column.
    private static void AlignLabels(UIElement row)
    {
        var first = row is TextBlock own ? own : Descendants(row).OfType<TextBlock>().FirstOrDefault();
        foreach (var node in new[] { row }.Concat(Descendants(row).OfType<UIElement>()))
        {
            switch (node)
            {
                case TextBlock { Width: >= 40 and <= 100 } label when ReferenceEquals(label, first):
                    label.Width = LabelWidth;
                    break;
                case TextBlock { Style: not null } hint when hint.Margin.Left >= 60 && hint.Margin.Left <= 100:
                    hint.Margin = new Thickness(LabelWidth, hint.Margin.Top, hint.Margin.Right, hint.Margin.Bottom);
                    break;
                case CheckBox { Margin.Left: >= 60 and <= 100 } box:
                    box.Margin = new Thickness(LabelWidth, box.Margin.Top, box.Margin.Right, box.Margin.Bottom);
                    break;
            }
        }
    }

    /// <summary>Of a stack's first two rows, the first goes on the left and the second on the right; the rest run underneath.</summary>
    public static void FirstTwoSideBySide(StackPanel stack)
    {
        var rows = stack.Children.Cast<UIElement>().ToList();
        if (rows.Count < 2)
        {
            return;
        }
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        stack.Children.Clear();
        if (rows[1] is FrameworkElement right)
        {
            right.Margin = new Thickness(12, right.Margin.Top, 0, right.Margin.Bottom);
        }
        Grid.SetColumn(rows[1], 1);
        grid.Children.Add(rows[0]);
        grid.Children.Add(rows[1]);
        stack.Children.Add(grid);
        foreach (var rest in rows.Skip(2))
        {
            stack.Children.Add(rest);
        }
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            yield return child;
            foreach (var deeper in Descendants(child))
            {
                yield return deeper;
            }
        }
    }

    private static bool IsSpeedSlider(Slider slider) =>
        (!double.IsNaN(slider.Width) && slider.Width <= 70) || slider.Name.Contains("Speed", StringComparison.Ordinal);

    // Turns the rows that hold a speed slider into wrapping rows.
    private static void Wrap(UIElement row, Slider slider, TwoColumnPanel two)
    {
        var immediate = LogicalTreeHelper.GetParent(slider);
        var chain = new List<DependencyObject>();
        for (var node = LogicalTreeHelper.GetParent(immediate); node is not null; node = LogicalTreeHelper.GetParent(node))
        {
            if (ReferenceEquals(node, two))
            {
                break; // never above the panel (the row may already have been replaced by an earlier slider)
            }
            chain.Add(node);
            if (ReferenceEquals(node, row))
            {
                break;
            }
        }
        foreach (var node in chain)
        {
            if (node is not Panel panel || panel.Parent is not Panel holder)
            {
                continue;
            }
            var wrappable = node switch
            {
                StackPanel { Orientation: Orientation.Horizontal, Style: null } => true,
                Grid or DockPanel => panel.Children.Count >= 3
                    && panel.Children.Cast<UIElement>().All(c => DockPanel.GetDock(c) != Dock.Right),
                _ => false,
            };
            if (!wrappable)
            {
                continue;
            }
            var wrapped = Replace(holder, panel);
            foreach (var box in wrapped.Children.OfType<ComboBox>())
            {
                box.MinWidth = 130; // the column that held its width is gone
            }
            if (wrapped.Children.OfType<TextBlock>().FirstOrDefault() is { } label && double.IsNaN(label.Width))
            {
                label.Width = 64;
            }
        }
    }

    private static WrapPanel Replace(Panel holder, Panel old)
    {
        var wrap = new WrapPanel
        {
            Margin = old.Margin,
            VerticalAlignment = old.VerticalAlignment,
            HorizontalAlignment = old.HorizontalAlignment,
            ToolTip = old.ToolTip,
        };
        DockPanel.SetDock(wrap, DockPanel.GetDock(old));
        foreach (UIElement child in old.Children.Cast<UIElement>().ToList())
        {
            old.Children.Remove(child);
            wrap.Children.Add(child);
        }
        var at = holder.Children.IndexOf(old);
        holder.Children.RemoveAt(at);
        holder.Children.Insert(at, wrap);
        return wrap;
    }

    private static IEnumerable<Slider> Sliders(DependencyObject parent)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(parent).OfType<DependencyObject>())
        {
            if (child is Slider slider)
            {
                yield return slider;
            }
            foreach (var deeper in Sliders(child))
            {
                yield return deeper;
            }
        }
    }

    // What measuring decided, for arranging: each shown child's place.
    private readonly List<(UIElement Child, bool Full, bool Right)> _plan = [];
    private double _columnWidth;

    protected override Size MeasureOverride(Size available)
    {
        var width = double.IsInfinity(available.Width) ? 600 : available.Width;
        _columnWidth = Math.Max(0, (width - Gap) / 2);
        _plan.Clear();
        double y = 0;
        var block = new List<UIElement>();

        void FlushBlock()
        {
            if (block.Count == 0)
            {
                return;
            }
            // The first column's last row may not be one that goes with the row after it.
            var heights = block.Select(c => c.DesiredSize.Height).ToArray();
            var total = heights.Sum();
            double best = double.MaxValue, before = 0;
            var split = 0;
            var forced = block.FindIndex(1, c => GetStartsRight(c));
            for (var k = 0; k <= block.Count && forced < 0; k++)
            {
                var allowed = k == 0 || k == block.Count || !GetWithPrevious(block[k]);
                var tallest = Math.Max(before, total - before);
                if (allowed && tallest <= best)
                {
                    best = tallest;
                    split = k;
                }
                if (k < block.Count)
                {
                    before += heights[k];
                }
            }
            if (forced >= 0)
            {
                split = forced;
                before = heights.Take(forced).Sum();
                best = Math.Max(before, total - before);
            }
            for (var i = 0; i < block.Count; i++)
            {
                _plan.Add((block[i], false, i >= split));
            }
            y += best;
            block.Clear();
        }

        foreach (UIElement child in InternalChildren)
        {
            var full = GetFullWidth(child);
            child.Measure(new Size(full ? width : _columnWidth, double.PositiveInfinity));
            if (child.Visibility == Visibility.Collapsed)
            {
                continue;
            }
            if (full)
            {
                FlushBlock();
                _plan.Add((child, true, false));
                y += child.DesiredSize.Height;
            }
            else
            {
                block.Add(child);
            }
        }
        FlushBlock();
        return new Size(width, y);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        // Blocks and full width rows stack in order; each block's two columns start at the same height.
        double y = 0, left = 0, right = 0;
        var inBlock = false;
        foreach (var (child, full, isRight) in _plan)
        {
            var height = child.DesiredSize.Height;
            if (full)
            {
                if (inBlock)
                {
                    y += Math.Max(left, right);
                    left = right = 0;
                    inBlock = false;
                }
                child.Arrange(new Rect(0, y, finalSize.Width, height));
                y += height;
                continue;
            }
            inBlock = true;
            if (isRight)
            {
                child.Arrange(new Rect(_columnWidth + Gap, y + right, _columnWidth, height));
                right += height;
            }
            else
            {
                child.Arrange(new Rect(0, y + left, _columnWidth, height));
                left += height;
            }
        }
        return finalSize;
    }
}
