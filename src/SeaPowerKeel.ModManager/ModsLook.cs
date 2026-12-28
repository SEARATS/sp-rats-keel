using System;
using System.Collections.Generic;
using Noesis;
using SeaPowerKeel.Contract;

namespace SeaPowerKeel.ModManager;

/// <summary>The pieces of Keel's Mods menu in the game's own colours and control styles.</summary>
internal sealed class ModsLook
{
    public readonly Brush Page, Panel, Row, OpenRow, Line, Bright, Normal, Dim, Red, Good, Warning, Clear, Shade;

    public ModsLook(FrameworkElement view)
    {
        Brush Of(string key, byte r, byte g, byte b) => view.TryFindResource(key) as Brush ?? Paint(r, g, b);
        Page = Of("Brush.Window.BackgroundDark", 36, 38, 41);
        Bright = Of("Brush.Foreground.Highlight", 240, 240, 240);
        Red = Of("Brush.Glyph.SeaPowerRed", 192, 74, 60);
        Normal = Paint(200, 203, 206);
        Dim = Paint(160, 165, 170);
        Panel = Paint(28, 30, 32);
        Row = Paint(36, 38, 41);
        // Never near 57, 61, 64: the game draws an empty check box and its buttons in that grey, and they vanish on it.
        OpenRow = Panel;
        Line = Paint(55, 59, 63);
        Good = Paint(150, 200, 145);
        Warning = Paint(225, 185, 115);
        Clear = Paint(0, 0, 0, 0);
        Shade = Paint(0, 0, 0, 170);
    }

    private static Brush Paint(byte r, byte g, byte b, byte a = 255) => new SolidColorBrush(Color.FromArgb(a, r, g, b));

    public Brush Of(Tone? tone) => tone switch
    {
        Tone.Good => Good,
        Tone.Warning => Warning,
        Tone.Problem => ProblemText,
        _ => Dim,
    };

    // The game's red is too dark for small text on the dark page.
    public readonly Brush ProblemText = Paint(239, 140, 125);

    public static TextBlock Text(string text, Brush colour, int size = 14, bool wrap = false) => new()
    {
        Text = text, Foreground = colour, FontSize = size, VerticalAlignment = VerticalAlignment.Center,
        TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap,
        TextTrimming = wrap ? TextTrimming.None : TextTrimming.CharacterEllipsis,
    };

    public TextBlock Heading(string text) => new() { Text = text, Foreground = Dim, FontSize = 14, Margin = new Thickness(0, 0, 0, 6) };

    public static Button Button(string text, Action click, string tip = null)
    {
        var button = new Button { Content = text, Padding = new Thickness(14, 5, 14, 5), Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        if (tip != null)
            button.ToolTip = tip;
        button.Click += (_, _) => click();
        return button;
    }

    /// <summary>A button with a line under it while it is the chosen one.</summary>
    public Border Tab(string text, bool chosen, Action click)
    {
        Button button = Button(text, click);
        button.Margin = new Thickness(0);
        return new Border
        {
            Child = button, BorderBrush = chosen ? Red : Clear, BorderThickness = new Thickness(0, 0, 0, 2),
            Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center,
        };
    }

    public static ComboBox Choice(IEnumerable<string> values, int selected, Action<int> choose, int width)
    {
        var box = new ComboBox { Width = width, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
        foreach (string value in values)
            box.Items.Add(value);
        box.SelectedIndex = selected;
        // The box also reports the line it starts with, once it is on the page: only another line is a choice.
        int chosen = selected;
        box.SelectionChanged += (_, _) =>
        {
            if (box.SelectedIndex < 0 || box.SelectedIndex == chosen)
                return;
            chosen = box.SelectedIndex;
            choose(chosen);
        };
        return box;
    }

    /// <summary>A line to type in, framed as the game frames its own.</summary>
    public Border Input(TextBox box, int width) => new()
    {
        Child = box, Width = width, BorderBrush = Dim, BorderThickness = new Thickness(1), VerticalAlignment = VerticalAlignment.Center,
        HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 8, 4),
    };

    /// <summary>A grid with one row and these columns: a number is a width, "auto" fits, "2*" takes a share.</summary>
    public static Grid Columns(params string[] widths)
    {
        var grid = new Grid();
        foreach (string w in widths)
            grid.ColumnDefinitions.Add(new ColumnDefinition
            {
                Width = w == "auto" ? new GridLength(1, GridUnitType.Auto)
                    : w.EndsWith("*") ? new GridLength(w.Length == 1 ? 1 : int.Parse(w.TrimEnd('*')), GridUnitType.Star)
                    : new GridLength(int.Parse(w)),
            });
        return grid;
    }

    public static T Put<T>(Grid grid, int column, T item) where T : UIElement
    {
        Grid.SetColumn(item, column);
        grid.Children.Add(item);
        return item;
    }

    public static StackPanel Side(params UIElement[] items) => Fill(new StackPanel { Orientation = Orientation.Horizontal }, items);

    public static StackPanel Stack(params UIElement[] items) => Fill(new StackPanel(), items);

    private static StackPanel Fill(StackPanel panel, UIElement[] items)
    {
        foreach (UIElement item in items)
            panel.Children.Add(item);
        return panel;
    }

    /// <summary>One line of an author's text with its place in it.</summary>
    public FrameworkElement Note(INoteLine line, int size = 14)
    {
        if (line.Kind is NoteLineKind.Version or NoteLineKind.Heading)
            return new TextBlock { Text = line.Text, Foreground = Bright, FontSize = size + 2, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 4) };
        TextBlock text = Text(line.Text, Normal, size, wrap: true);
        if (line.Kind != NoteLineKind.Bullet)
        {
            text.Margin = new Thickness(0, 1, 0, 3);
            return text;
        }
        return Bullet(text, line.Level);
    }

    public FrameworkElement Bullet(TextBlock text, int level = 0)
    {
        Grid row = Columns("14", "*");
        row.Margin = new Thickness(14 * level, 1, 0, 2);
        Put(row, 0, new Border { Width = 5, Height = 5, Background = Dim, VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(1, 8, 0, 0) });
        Put(row, 1, text);
        return row;
    }
}
