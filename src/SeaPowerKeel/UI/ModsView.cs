using System;
using System.Collections.Generic;
using System.Linq;
using Noesis;
using SeaPowerKeel.ModsMenu;

namespace SeaPowerKeel.UI;

/// <summary>
/// Keel's page for the game's Mods menu: search and filters, a list whose rows open, profiles, and repairs that are shown before they
/// happen. Built from plain controls, so the game draws it in its own style. It knows the game only through <see cref="IModsGame"/>.
/// </summary>
internal sealed partial class ModsView
{
    // Grip, tick, picture, name, state, needs, version, updated, size, open.
    private static readonly string[] ListColumns = { "20", "30", "64", "5*", "4*", "4*", "80", "90", "80", "40" };

    private readonly IModsGame game;
    private readonly ModsData data;
    private readonly ModsLook look;
    private readonly WrapPanel top = new() { Margin = new Thickness(24, 14, 24, 6) }, filters = new();
    private readonly StackPanel profileRow = ModsLook.Side();
    private readonly StackPanel rows = new();
    private readonly ScrollViewer scroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
    private readonly Grid bottom = ModsLook.Columns("auto", "*", "auto");
    private readonly Grid cardLayer = new() { Visibility = Visibility.Collapsed };
    private readonly TextBox search = new() { Padding = new Thickness(6, 4, 6, 4), FontSize = 14 };

    private ModFilter filter;
    private string open;                                // the folder of the mod whose row is open
    private (List<string> order, HashSet<string> on)? undo;
    private bool pressed;
    private string said;                                // what the last click on a profile did, in the bottom line

    public Grid Root { get; } = new() { Margin = new Thickness(60, 50, 60, 50) };

    public ModsView(IModsGame game, FrameworkElement view)
    {
        this.game = game;
        look = new ModsLook(view);
        data = new ModsData(game);
        Root.Background = look.Page;
        Root.PreviewMouseLeftButtonDown += (_, _) => pressed = true;
        Root.PreviewMouseLeftButtonUp += (_, _) => pressed = false;
        // Released outside the window or over the game's dialog: no "up" arrives here.
        Root.MouseLeave += (_, _) => pressed = false;
        foreach (GridUnitType height in new[] { GridUnitType.Auto, GridUnitType.Auto, GridUnitType.Star, GridUnitType.Auto })
            Root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, height) });
        search.Background = look.Panel;
        search.Foreground = look.Bright;
        search.ToolTip = "Name, description or Workshop id";
        search.TextChanged += (_, _) => DrawRows();
        TextBlock title = ModsLook.Text("MOD MANAGER", look.Bright, 28);
        title.Margin = new Thickness(0, 0, 24, 0);
        // The search box stays when the rest is drawn again: a new one would lose the cursor.
        UIElement[] head = { title, ModsLook.Text("Search ", look.Dim), look.Input(search, 260), filters, profileRow };
        foreach (UIElement part in head)
            top.Children.Add(part);
        scroll.Content = rows;
        rows.Margin = new Thickness(0, 0, 14, 0);
        scroll.Margin = new Thickness(24, 0, 10, 0);
        AddLine(0, top);
        AddLine(1, ColumnTitles());
        AddLine(2, scroll);
        AddLine(3, bottom);
        Grid.SetRowSpan(cardLayer, 4);
        cardLayer.Background = look.Shade;
        Root.Children.Add(cardLayer);
        Refresh();
    }

    private void AddLine(int row, FrameworkElement part)
    {
        Grid.SetRow(part, row);
        Root.Children.Add(part);
    }

    /// <summary>Something arrived in the background since the last drawing.</summary>
    public bool Stale => data.Stale;

    /// <summary>
    /// The player is in the middle of a click, a drag or an open list. Drawing builds the rows anew, and a button that is gone when the mouse
    /// is released never gets its click.
    /// </summary>
    public bool Busy => pressed || dragged != null || profileRow.Children.OfType<ComboBox>().Any(box => box.IsDropDownOpen);

    /// <summary>Reads the game's list again and draws the page.</summary>
    public void Refresh()
    {
        data.Stale = false;
        data.Refresh();
        DrawTop();
        DrawRows();
        DrawBottom();
    }

    private void DrawTop()
    {
        filters.Children.Clear();
        filters.VerticalAlignment = VerticalAlignment.Center;
        foreach (ModFilter f in Enum.GetValues(typeof(ModFilter)))
            filters.Children.Add(look.Tab($"{f} {data.Mods.Count(m => data.Fits(m, f))}", f == filter, () => { filter = f; Refresh(); }));
        DrawProfiles();
    }

    private void DrawProfiles()
    {
        List<string> profiles = game.Profiles;
        TextBlock label = ModsLook.Text("Profile ", look.Dim);
        label.Margin = new Thickness(18, 0, 0, 0);
        profileRow.Children.Clear();
        profileRow.Children.Add(label);
        // Empty boxes looked broken: without a profile there is one button that makes the first.
        if (profiles.Count == 0)
        {
            profileRow.Children.Add(ModsLook.Button("Save this list as a profile ...", AskSave, "Keeps the ticks and the order of now under a name, to load again later or at every start"));
            return;
        }
        int current = profiles.IndexOf(game.Profile);
        // The first line stands for "none loaded yet"; an empty box says nothing.
        List<string> lines = current < 0 ? profiles.Prepend("Choose ...").ToList() : profiles;
        ComboBox choice = ModsLook.Choice(lines, Math.Max(current, 0), i =>
        {
            if (profiles.Contains(lines[i]))
                Load(lines[i]);
        }, 170);
        choice.ToolTip = "Loads the ticks and the order of a profile";
        // Choosing the same line again does nothing in a box, so going back to the profile as saved needs a button.
        Button again = ModsLook.Button("Load", () => Load(profiles[current]), "Loads the chosen profile again, as it was saved");
        again.IsEnabled = current >= 0;
        ComboBox start = ModsLook.Choice(game.Start.Choices, game.Start.Selected, game.Start.Choose, 200);
        Button rename = ModsLook.Button("Rename ...", AskRename);
        rename.IsEnabled = current >= 0;
        UIElement[] parts = { choice, again, ModsLook.Button("Save ...", AskSave), rename, DeleteButton(), ModsLook.Text("At game start ", look.Dim), start };
        foreach (UIElement part in parts)
            profileRow.Children.Add(part);
    }

    private void Load(string profile)
    {
        ProfileChange change = data.Change(profile);
        if (change.ChangesNothing)
            LoadNow(profile, change);
        else
            ShowChange(profile, change);
        // Not drawn here: this runs inside the open list's own event, and the game crashes when that list is taken off the page before it has closed.
        data.Stale = true;
    }

    private void LoadNow(string profile, ProfileChange change)
    {
        Remember();
        game.LoadProfile(profile);
        said = $"Profile \"{profile}\" loaded{(change.NotInstalled.Count > 0 ? $", {change.NotInstalled.Count} of its mods not installed" : "")}. Accept makes the game use it.";
        data.Stale = true;
    }

    private void ShowChange(string profile, ProfileChange change)
    {
        StackPanel text = ModsLook.Stack();
        Part(text, "Switch on", change.SwitchOn.Select(m => m.Name));
        Part(text, "Switch off", change.SwitchOff.Select(m => m.Name).Concat(change.Unknown.Select(m => $"{m.Name}, not in the profile")));
        Part(text, "In the profile, but not installed", change.NotInstalled.Select(ModsData.NameOf));
        text.Children.Add(ModsLook.Text((change.OtherOrder ? "The mods also get the order of the profile. " : "") + "Accept then makes the game use the list, Undo puts ticks and order back.", look.Dim, 14, wrap: true));
        ShowCard($"LOAD PROFILE {profile}", text, ("Load", () => LoadNow(profile, change)), ("Cancel", null));
    }

    private Button DeleteButton()
    {
        string name = game.Profile;
        void remove()
        {
            game.DeleteProfile(name);
            said = $"Profile \"{name}\" deleted.";
            Refresh();
        }
        void ask() => ShowCard("DELETE PROFILE", ModsLook.Text($"Delete the profile \"{name}\"? The mods stay as they are.", look.Normal, 15, wrap: true), ("Delete", remove), ("Cancel", null));
        Button delete = ModsLook.Button("Delete", ask);
        delete.IsEnabled = game.Profiles.Contains(name);
        return delete;
    }

    private void AskSave() => AskName("SAVE PROFILE", "Name of the profile. One with the same name is replaced.", game.Profile.Length > 0 ? game.Profile : "My mods", "Save", profile =>
    {
        game.SaveProfile(profile);
        said = game.Profiles.Contains(profile) ? $"Profile \"{profile}\" saved." : $"The game could not save the profile \"{profile}\".";
    });

    private void AskRename()
    {
        string old = game.Profile;
        AskName("RENAME PROFILE", $"New name of the profile \"{old}\".", old, "Rename", name =>
        {
            if (name == old)
                return;
            if (game.Profiles.Contains(name))
            {
                said = $"There is a profile \"{name}\" already, nothing was renamed.";
                return;
            }
            string problem = game.RenameProfile(old, name);
            said = problem == null ? $"Profile \"{old}\" is now \"{name}\"." : $"The profile \"{old}\" could not be renamed: {problem}";
        });
    }

    // Asks for a name; an empty line means the proposed one.
    private void AskName(string title, string text, string proposed, string button, Action<string> use)
    {
        var name = new TextBox { Text = proposed, Padding = new Thickness(6, 4, 6, 4), FontSize = 15, Background = look.Panel, Foreground = look.Bright };
        void done()
        {
            string typed = name.Text.Trim();
            use(typed.Length > 0 ? typed : proposed);
            Refresh();
        }
        StackPanel question = ModsLook.Stack(ModsLook.Text(text, look.Normal, 15, wrap: true), look.Input(name, 420));
        ShowCard(title, question, (button, done), ("Cancel", null));
    }

    private Grid ColumnTitles()
    {
        Grid titles = ModsLook.Columns(ListColumns);
        titles.Margin = new Thickness(30, 6, 30, 6);       // in line with the rows: their list's margin and their own frame
        string[] names = { "", "", "", "Mod", "State", "Needs", "Version", "Updated", "Size", "" };
        for (int i = 0; i < names.Length; i++)
            ModsLook.Put(titles, i, ModsLook.Text(names[i], look.Dim, 13));
        return titles;
    }

    private void DrawRows()
    {
        rows.Children.Clear();
        List<ModEntry> shown = data.Shown(filter, search.Text).ToList();
        foreach (ModEntry mod in shown)
            rows.Children.Add(RowOf(mod));
        if (shown.Count == 0)
        {
            TextBlock none = ModsLook.Text(data.Mods.Count == 0 ? "No mods installed." : "No mod fits.", look.Dim, 16);
            none.Margin = new Thickness(8, 20, 0, 0);
            rows.Children.Add(none);
        }
    }

    private Border RowOf(ModEntry mod)
    {
        bool isOpen = mod.Folder == open;
        Grid line = ModsLook.Columns(ListColumns);
        line.Height = 42;
        line.Background = look.Clear;
        ModsLook.Put(line, 0, Grip(mod));
        var tick = new CheckBox { IsChecked = mod.On, VerticalAlignment = VerticalAlignment.Center, ToolTip = mod.On ? "Switch off" : "Switch on" };
        tick.Click += (_, _) => Switch(mod, tick.IsChecked == true);
        // The game draws an empty box in a grey close to the page: the frame keeps it findable.
        ModsLook.Put(line, 1, new Border { Child = tick, Width = 22, Height = 22, BorderBrush = look.Dim, BorderThickness = new Thickness(1), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center });
        ModsLook.Put(line, 2, PictureOf(mod, 56, 32, mod.On ? 1f : 0.5f));
        StackPanel name = ModsLook.Side(ModsLook.Text(mod.Name, mod.On ? look.Bright : look.Dim, 16));
        if (ModsData.WasUpdated(mod))
            name.Children.Add(Badge("updated"));
        if (mod.SteamId == 0)
            name.Children.Add(Badge("local"));
        ModsLook.Put(line, 3, name);
        (Reporting.Tone? tone, string state) = data.State(mod);
        Grid says = ModsLook.Columns("*", "auto");
        TextBlock text = ModsLook.Put(says, 0, ModsLook.Text(state, look.Of(tone)));
        text.ToolTip = state;
        text.Margin = new Thickness(0, 0, 8, 0);
        if (data.FirstIssue(mod) is { } issue && GetButton(issue) is { } get)
            ModsLook.Put(says, 1, get);
        ModsLook.Put(line, 4, says);
        ModsLook.Put(line, 5, ModsLook.Text(string.Join(", ", mod.Needs.Select(n => NameOf(n, mod))), look.Dim)).Margin = new Thickness(0, 0, 12, 0);
        ModsLook.Put(line, 6, ModsLook.Text(mod.Version, look.Normal));
        ModsLook.Put(line, 7, ModsLook.Text(mod.Updated is { } day ? ChangeNote.DayText(day) : "", look.Normal));
        ModsLook.Put(line, 8, ModsLook.Text(SizeOf(mod), look.Normal));
        Button more = ModsLook.Button(isOpen ? "-" : "+", () => Toggle(mod), isOpen ? "Close" : "Pictures, change notes, Workshop page, what it needs");
        more.Margin = new Thickness(0);
        ModsLook.Put(line, 9, more);
        line.MouseLeftButtonUp += (_, _) => Toggle(mod);
        StackPanel all = ModsLook.Stack(line);
        if (isOpen)
            all.Children.Add(Detail(mod));
        return new Border { Child = all, Tag = mod, Background = isOpen ? look.OpenRow : look.Row, BorderBrush = look.Line, BorderThickness = new Thickness(0, 1, 0, 1), Padding = new Thickness(6, 0, 6, 0) };
    }

    private Border Badge(string text) => new()
    {
        Child = ModsLook.Text(text, look.Dim, 12), BorderBrush = look.Dim, BorderThickness = new Thickness(1), Padding = new Thickness(6, 0, 6, 1),
        Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
    };

    private Image PictureOf(ModEntry mod, int width, int height, float opacity = 1f)
    {
        var image = new Image { Width = width, Height = height, Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Opacity = opacity };
        if (width < 100)
            image.VerticalAlignment = VerticalAlignment.Center;
        string source = mod.Facts?.Picture ?? mod.Steam?.PreviewUrl;
        if (!string.IsNullOrEmpty(source))
            game.Picture(source, width, height, picture => image.Source = picture);
        return image;
    }

    private string NameOf(Need need, ModEntry mod) => ModOrder.Find(data.Mods, need, mod)?.Name ?? (need.Name.Length > 0 ? need.Name : $"item {need.WorkshopId}");

    private static string SizeOf(ModEntry mod)
    {
        long bytes = mod.Facts?.Bytes ?? mod.Steam?.Bytes ?? 0;
        float mb = bytes / 1048576f;
        return bytes == 0 ? "" : mb >= 1000 ? $"{mb / 1024:0.0} GB" : mb >= 10 ? $"{mb:0} MB" : $"{Math.Max(mb, 0.1f):0.0} MB";
    }

    private void Toggle(ModEntry mod)
    {
        open = open == mod.Folder ? null : mod.Folder;
        openNotes.Clear();
        openNotes.Add(0);
        if (open != null)
            data.LoadPage(mod);
        DrawRows();
    }

    // A mod others need is not switched off without a word.
    private void Switch(ModEntry mod, bool on)
    {
        List<ModEntry> need = on ? new List<ModEntry>() : ModOrder.NeededBy(data.Mods, mod);
        void set(IEnumerable<ModEntry> mods)
        {
            Remember();
            foreach (ModEntry m in mods)
                game.SetOn(m, on);
            Refresh();
        }
        if (need.Count == 0)
        {
            set(new[] { mod });
            return;
        }
        DrawRows();         // the box is ticked again until the answer
        ShowCard("SWITCH OFF", ModsLook.Stack(
                ModsLook.Text($"{mod.Name} is needed by {(need.Count == 1 ? "a mod that is on" : $"{need.Count} mods that are on")}:", look.Normal, 15, wrap: true),
                Listing(need.Select(m => m.Name))),
            ("Switch all off", () => set(need.Prepend(mod))), ("Only this one", () => set(new[] { mod })), ("Cancel", null));
    }

    private void DrawBottom()
    {
        bottom.Children.Clear();
        bottom.Margin = new Thickness(24, 10, 24, 14);
        ModsLook.Put(bottom, 0, ModsLook.Side(
            ModsLook.Button("Back", () => game.Do(GameAction.Back)),
            ModsLook.Button("Create Mod", () => game.Do(GameAction.CreateMod)),
            ModsLook.Button("Modding Tools", () => game.Do(GameAction.ModdingTools)),
            ModsLook.Button("Normal menu", AskGameMenu, "Shows the game's own Mods menu instead of this page")));
        if ((said ?? data.SteamProblem) is { } line)
            ModsLook.Put(bottom, 1, ModsLook.Text(line, said != null ? look.Good : look.Dim, 14)).Margin = new Thickness(12, 0, 12, 0);
        StackPanel right = ModsLook.Side();
        int problems = data.Issues.Where(i => !i.IsComing && i.Kind != IssueKind.Order).Select(i => i.Mod).Distinct().Count();
        if (problems > 0)
        {
            TextBlock count = ModsLook.Text(problems == 1 ? "1 mod needs a look  " : $"{problems} mods need a look  ", look.ProblemText);
            right.Children.Add(count);
            right.Children.Add(ModsLook.Button("Fix all ...", () => ShowPlan("FIX ALL", ModOrder.Fix(data.Mods)), "Shows first what it would get, switch on and move"));
        }
        if (undo != null)
            right.Children.Add(ModsLook.Button("Undo", Undo, "Puts the ticks and the order back to before the last change"));
        right.Children.Add(ModsLook.Button("Sort ...", ShowSort, "Puts mods above the ones that need them or load after them; shows first what would move"));
        Button sync = ModsLook.Button("Sync", () => game.Do(GameAction.Sync), "The game subscribes to and downloads what your mods need");
        sync.IsEnabled = game.SyncReady;
        right.Children.Add(sync);
        Button accept = ModsLook.Button("Accept", () => game.Do(GameAction.Accept), "Saves the list; the game then asks to reload or restart");
        accept.Padding = new Thickness(34, 7, 34, 7);
        accept.Margin = new Thickness(0);
        right.Children.Add(accept);
        ModsLook.Put(bottom, 2, right);
    }

    private void AskGameMenu() => ShowCard("NORMAL MENU",
        ModsLook.Text("The game's own Mods menu comes back, now and at every start. You can switch this page on again under Options > Keel.", look.Normal, 15, wrap: true),
        ("Use the normal menu", game.UseGameMenu), ("Cancel", null));

    private void Remember()
    {
        said = null;
        undo = (data.Mods.Select(m => m.Folder).ToList(), new HashSet<string>(data.Mods.Where(m => m.On).Select(m => m.Folder)));
    }

    private void Undo()
    {
        (List<string> order, HashSet<string> on) = undo.Value;
        undo = null;
        game.SetOrder(data.Mods.OrderBy(m => order.IndexOf(m.Folder) is >= 0 and int i ? i : int.MaxValue).ToList());
        foreach (ModEntry mod in data.Mods.Where(m => m.On != on.Contains(m.Folder)))
            game.SetOn(mod, on.Contains(mod.Folder));
        Refresh();
    }
}
