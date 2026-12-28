using System;
using System.Collections.Generic;
using System.Linq;
using Noesis;

namespace SeaPowerKeel.ModManager;

// The questions the page asks on top of itself, and moving a mod by its grip.
internal sealed partial class ModsView
{
    private const int CardWidth = 760, MostLines = 12;

    // A card in the middle of the page. Every button closes it first; the X only closes.
    private void ShowCard(string title, UIElement content, params (string label, Action click)[] buttons)
    {
        Grid head = ModsLook.Columns("*", "auto");
        ModsLook.Put(head, 0, ModsLook.Text($"{ModManagerPart.Host.Mods.Keel.Name.ToUpperInvariant()} · {title}", look.Bright, 18));
        Button close = ModsLook.Button("×", CloseCard, "Close");
        close.Margin = new Thickness(0);
        ModsLook.Put(head, 1, close);
        StackPanel actions = ModsLook.Side();
        actions.HorizontalAlignment = HorizontalAlignment.Right;
        foreach ((string label, Action click) in buttons)
            actions.Children.Add(ModsLook.Button(label, () => { CloseCard(); click?.Invoke(); }));
        var body = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, MaxHeight = 560, Margin = new Thickness(0, 14, 0, 18), Content = content };
        cardLayer.Children.Clear();
        cardLayer.Children.Add(new Border
        {
            Child = ModsLook.Stack(head, body, actions), Width = CardWidth, Background = look.Page, BorderBrush = look.Dim, BorderThickness = new Thickness(1),
            Padding = new Thickness(24, 16, 24, 20), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        });
        cardLayer.Visibility = Visibility.Visible;
    }

    private void CloseCard()
    {
        cardLayer.Visibility = Visibility.Collapsed;
        cardLayer.Children.Clear();
    }

    private StackPanel Listing(IEnumerable<string> lines)
    {
        List<string> all = lines.ToList();
        StackPanel list = ModsLook.Stack(all.Take(MostLines).Select(l => (UIElement)look.Bullet(ModsLook.Text(l, look.Normal, 15, wrap: true))).ToArray());
        if (all.Count > MostLines)
            list.Children.Add(ModsLook.Text($"and {all.Count - MostLines} more", look.Dim));
        list.Margin = new Thickness(0, 4, 0, 10);
        return list;
    }

    // A heading with its lines, nothing when there are none.
    private void Part(StackPanel text, string heading, IEnumerable<string> lines)
    {
        if (!lines.Any())
            return;
        text.Children.Add(look.Heading(heading));
        text.Children.Add(Listing(lines));
    }

    /// <summary>The Sort card, for the button next to Keel's load order warning.</summary>
    public void ShowSort() => ShowPlan("SORT", ModOrder.Sort(data.Mods));

    /// <summary>What a sort or repair would do, in words; nothing changes before the player says so.</summary>
    private void ShowPlan(string title, ModPlan plan)
    {
        StackPanel text = ModsLook.Stack();
        Part(text, "Switch on", plan.TurnOn.Select(t => $"{t.mod.Name}, needed by {t.neededBy.Name}"));
        Part(text, "Move up", plan.MoveUp.Select(m => $"{m.mod.Name}, from place {data.Mods.IndexOf(m.mod) + 1} to {plan.Order.IndexOf(m.mod) + 1}, {(m.needed ? "needed by" : "loads before")} {m.other.Name}"));
        Part(text, "Get from the Steam Workshop and switch on", Needed(plan.Missing.Where(i => i.CanGet && !i.IsComing)));
        Part(text, "Not installed, and the mod does not name a Workshop page", Needed(plan.Missing.Where(i => !i.CanGet)));
        Part(text, "Look at these: both bring the same files, and after the move the other one's are used", Reversed(plan).Select(s =>
            $"{s.Upper.Name} and {s.Lower.Name}, {s.Count} file{(s.Count == 1 ? "" : "s")} such as {s.Example}"));
        if (plan.ChangesNothing)
        {
            if (plan.Missing.Count == 0)
                text.Children.Add(ModsLook.Text("Every mod is above the mods that need it or load after it already.", look.Normal, 15, wrap: true));
            ShowCard(title, text, ("OK", null));
            return;
        }
        text.Children.Add(ModsLook.Text("All other mods keep their order. Undo puts ticks and order back" + (plan.Missing.Exists(i => i.CanGet && !i.IsComing) ? "; what came from the Workshop stays subscribed." : "."), look.Dim, 14, wrap: true));
        ShowCard(title, text, ("Do it", () => Apply(plan)), ("Cancel", null));
    }

    // One line per needed mod, however many need it.
    private static IEnumerable<string> Needed(IEnumerable<Issue> issues) => issues.GroupBy(i => i.Name).Select(g =>
        $"{g.Key}{(g.First().Kind == IssueKind.TooOld ? $" {g.First().Need.Range}" : "")}, needed by {string.Join(", ", g.Select(i => i.Mod.Name).Distinct())}");

    // Pairs with files in common whose order the plan turns round: the author may have wanted the old one.
    private IEnumerable<SameFiles> Reversed(ModPlan plan) => data.Same.Where(s => plan.Order.IndexOf(s.Upper) > plan.Order.IndexOf(s.Lower));

    private void Apply(ModPlan plan)
    {
        Remember();
        foreach ((ModEntry mod, _) in plan.TurnOn)
            game.SetOn(mod, true);
        game.SetOrder(plan.Order);
        foreach (Issue issue in plan.Missing.Where(i => i.CanGet && !i.IsComing).GroupBy(i => i.Need.WorkshopId).Select(g => g.First()))
            game.Get(issue);
        Refresh();
    }

    private ModEntry dragged;
    private (ModEntry mod, bool below)? dropAt;

    private Border Grip(ModEntry mod)
    {
        Grid dots = ModsLook.Columns("5", "5");
        dots.VerticalAlignment = VerticalAlignment.Center;
        for (int column = 0; column < 2; column++)
        {
            StackPanel three = ModsLook.Stack();
            for (int i = 0; i < 3; i++)
                three.Children.Add(new Border { Width = 3, Height = 3, Background = look.Dim, Margin = new Thickness(0, 1, 0, 1), HorizontalAlignment = HorizontalAlignment.Left });
            ModsLook.Put(dots, column, three);
        }
        var grip = new Border { Child = dots, Background = look.Clear, ToolTip = "Drag to move; the open row has buttons for it too" };
        grip.MouseLeftButtonDown += (_, e) =>
        {
            dragged = mod;
            dropAt = null;
            grip.CaptureMouse();
            e.Handled = true;
        };
        grip.MouseMove += (_, e) =>
        {
            if (dragged == mod)
                DragOver(box => (float)e.GetPosition(box).Y, (float)e.GetPosition(scroll).Y);
        };
        grip.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            grip.ReleaseMouseCapture();
        };
        // Also when another window takes the mouse away in the middle.
        grip.LostMouseCapture += (_, _) => Drop();
        return grip;
    }

    private void DragOver(Func<UIElement, float> yIn, float yInList)
    {
        if (yInList < 20)
            scroll.LineUp();
        else if (yInList > scroll.ActualHeight - 20)
            scroll.LineDown();
        dropAt = null;
        foreach (Border box in rows.Children.OfType<Border>())
        {
            float y = yIn(box);
            bool here = y >= 0 && y < box.ActualHeight && box.Tag != dragged;
            bool below = y >= box.ActualHeight / 2;
            box.BorderBrush = here ? look.Red : look.Line;
            box.BorderThickness = !here ? new Thickness(0, 1, 0, 1) : below ? new Thickness(0, 1, 0, 3) : new Thickness(0, 3, 0, 1);
            if (here)
                dropAt = ((ModEntry)box.Tag, below);
        }
    }

    private void Drop()
    {
        ModEntry mod = dragged;
        dragged = null;
        if (mod == null)
            return;
        if (dropAt is { } at)
            MoveTo(mod, mods => mods.IndexOf(at.mod) + (at.below ? 1 : 0));
        else
            DrawRows();
    }

    private void MoveTo(ModEntry mod, Func<List<ModEntry>, int> place)
    {
        Remember();
        List<ModEntry> mods = data.Mods.Where(m => m != mod).ToList();
        mods.Insert(Math.Max(0, Math.Min(mods.Count, place(mods))), mod);
        game.SetOrder(mods);
        Refresh();
    }
}
