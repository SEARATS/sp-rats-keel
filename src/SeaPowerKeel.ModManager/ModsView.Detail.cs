using System;
using System.Collections.Generic;
using System.Linq;
using Noesis;
using SeaPowerKeel.Contract;

namespace SeaPowerKeel.ModManager;

// The open row of a mod: what it is, what it needs, what changed, its Workshop page and its files.
internal sealed partial class ModsView
{
    private const int DetailHeight = 430, NotesInOverview = 4, PointsInOverview = 6, PicturesOnTop = 4;
    private static readonly string[] TabNames = { "Overview", "Change notes", "Workshop page", "Settings and files" };

    private readonly HashSet<int> openNotes = new() { 0 };
    private int tab;

    private Border Detail(ModEntry mod)
    {
        Grid head = ModsLook.Columns("*", "auto");
        head.Margin = new Thickness(0, 8, 0, 10);
        StackPanel tabs = ModsLook.Side();
        for (int i = 0; i < TabNames.Length; i++)
        {
            int chosen = i;
            tabs.Children.Add(look.Tab(TabNames[i], i == tab, () => { tab = chosen; DrawRows(); }));
        }
        ModsLook.Put(head, 0, tabs);
        int place = data.Mods.IndexOf(mod);
        StackPanel actions = ModsLook.Side();
        if (mod.SteamId != 0)
            actions.Children.Add(ModsLook.Button("Open in Steam", () => game.Open(SteamPage(mod.SteamId))));
        actions.Children.Add(ModsLook.Button("Open folder", () => game.Open(mod.Folder)));
        actions.Children.Add(ModsLook.Button("Top", () => MoveTo(mod, _ => 0), "To the top of the list"));
        actions.Children.Add(ModsLook.Button("Up", () => MoveTo(mod, _ => place - 1)));
        actions.Children.Add(ModsLook.Button("Down", () => MoveTo(mod, _ => place + 1)));
        actions.Children.Add(ModsLook.Button("Bottom", () => MoveTo(mod, mods => mods.Count), "To the end of the list"));
        ModsLook.Put(head, 1, actions);
        UIElement body = tab switch
        {
            1 => Scrolled(Notes(mod, int.MaxValue)),
            2 => WorkshopPage(mod),
            3 => Scrolled(Files(mod)),
            _ => Overview(mod),
        };
        return new Border { Child = ModsLook.Stack(head, body), Background = look.Panel, Padding = new Thickness(16, 0, 8, 14), Margin = new Thickness(0, 0, 0, 8) };
    }

    private static string SteamPage(ulong id) => $"steam://url/CommunityFilePage/{id}";

    private static ScrollViewer Scrolled(UIElement content) => new()
    {
        Content = content, MaxHeight = DetailHeight, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
    };

    private Grid Overview(ModEntry mod)
    {
        Grid all = ModsLook.Columns("5*", "28", "5*", "28", "4*", "28", "5*");
        Image picture = PictureOf(mod, 400, 225);
        picture.Width = picture.Height = float.NaN;         // as wide as its column
        picture.MaxHeight = 280;
        picture.Stretch = Stretch.Uniform;
        ModsLook.Put(all, 0, picture);
        StackPanel about = ModsLook.Stack(look.Heading("About"));
        IReadOnlyList<INoteLine> text = ModManagerPart.Host.ReadNotes((mod.Steam?.Description ?? "").Split('\n'));
        if (mod.Description.Length > 0)
        {
            TextBlock own = ModsLook.Text(ModManagerPart.Host.CleanNote(mod.Description.Replace("\\n", " ")), look.Bright, 16, wrap: true);
            own.Margin = new Thickness(0, 0, 0, 8);
            about.Children.Add(own);
        }
        foreach (INoteLine line in text.Where(l => l.Kind == NoteLineKind.Bullet && l.Level == 0).Take(PointsInOverview))
            about.Children.Add(look.Note(line));
        about.Children.Add(Numbers(mod));
        ModsLook.Put(all, 2, Scrolled(about));
        ModsLook.Put(all, 4, Scrolled(Links(mod)));
        ModsLook.Put(all, 6, Scrolled(Notes(mod, NotesInOverview)));
        return all;
    }

    private WrapPanel Numbers(ModEntry mod)
    {
        var numbers = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
        void add(string value, string name)
        {
            if (value.Length == 0)
                return;
            StackPanel one = ModsLook.Stack(ModsLook.Text(value, look.Bright, 18), ModsLook.Text(name, look.Dim, 13));
            one.Margin = new Thickness(0, 0, 26, 4);
            numbers.Children.Add(one);
        }
        add(mod.Version, "version");
        add(mod.Updated is { } day ? ChangeNote.DayText(day) : "", "updated");
        add(SizeOf(mod), "size");
        add(mod.Steam?.Subscribers.ToString("N0", System.Globalization.CultureInfo.InvariantCulture) ?? "", "subscribers");
        add(mod.Steam?.Favourites.ToString("N0", System.Globalization.CultureInfo.InvariantCulture) ?? "", "favourites");
        return numbers;
    }

    // What it needs, who needs it, and with whom it shares files.
    private StackPanel Links(ModEntry mod)
    {
        StackPanel all = ModsLook.Stack(look.Heading("Needs"));
        foreach (Need need in mod.Needs)
            all.Children.Add(NeedRow(mod, need));
        if (mod.Needs.Count == 0)
            all.Children.Add(ModsLook.Text("No other mod", look.Normal));
        TextBlock by = look.Heading("Needed by");
        by.Margin = new Thickness(0, 14, 0, 6);
        all.Children.Add(by);
        List<ModEntry> others = ModOrder.NeededBy(data.Mods, mod);
        all.Children.Add(ModsLook.Text(others.Count == 0 ? "No mod that is on" : string.Join(", ", others.Select(m => m.Name)), look.Normal, 14, wrap: true));
        TextBlock same = look.Heading("Same files as");
        same.Margin = new Thickness(0, 14, 0, 6);
        all.Children.Add(same);
        List<SameFiles> pairs = data.Same.Where(s => s.Upper == mod || s.Lower == mod).ToList();
        foreach (SameFiles pair in pairs)
        {
            ModEntry other = pair.Upper == mod ? pair.Lower : pair.Upper;
            TextBlock line = ModsLook.Text($"{other.Name}: {pair.Count} file{(pair.Count == 1 ? "" : "s")}, the game uses {(pair.Upper == mod ? "this mod's" : "the other's")}, it is higher up", look.Warning, 14, wrap: true);
            line.ToolTip = "Such as " + pair.Example;
            all.Children.Add(line);
        }
        if (pairs.Count == 0)
            all.Children.Add(ModsLook.Text(mod.On ? "No mod that is on" : "Known once the mod is on", look.Normal));
        return all;
    }

    private Grid NeedRow(ModEntry mod, Need need)
    {
        Grid row = ModsLook.Columns("54", "*", "auto");
        row.Height = 38;
        ModEntry other = ModOrder.Find(data.Mods, need, mod);
        if (other != null)
            ModsLook.Put(row, 0, PictureOf(other, 44, 26));
        TextBlock name = ModsLook.Put(row, other == null ? 0 : 1, ModsLook.Text(NameOf(need, mod), look.Bright, 15));
        name.ToolTip = name.Text;
        // No picture yet: the name takes its place.
        if (other == null)
            Grid.SetColumnSpan(name, 2);
        UIElement state;
        if (other == null || other.On && other.TooOldFor(need))
            state = NotThere(new Issue { Kind = other == null ? IssueKind.Missing : IssueKind.TooOld, Mod = mod, Need = need, Other = other });
        else if (!other.On)
            state = ModsLook.Button("Switch on", () => Switch(other, true));
        else if (mod.On && data.Mods.IndexOf(other) > data.Mods.IndexOf(mod))
            state = ModsLook.Button("Move above", () => MoveTo(other, mods => mods.IndexOf(mod)), "It has to be above this mod in the list");
        else
            state = ModsLook.Text("on", look.Good);
        ModsLook.Put(row, 2, state);
        return row;
    }

    // Missing or too old: how far its download is, or the button for it, and its page to look at first.
    private StackPanel NotThere(Issue issue)
    {
        IWorkshopDownload get = ModManagerPart.Host.Workshop.Download(issue.Need.WorkshopId);
        string said = get == null ? issue.Kind == IssueKind.TooOld ? $"{issue.Other.VersionOf(issue.Need)}, too old" : issue.CanGet ? "" : "not installed"
            : get.Problem != null ? "" : get.Running ? get.Text : "after a restart";
        TextBlock text = ModsLook.Text(said, get == null ? look.ProblemText : look.Warning);
        text.Margin = new Thickness(0, 0, 8, 0);
        text.ToolTip = get?.Problem ?? issue.Text;
        StackPanel all = ModsLook.Side(text);
        if (GetButton(issue) is { } button)
            all.Children.Add(button);
        if (issue.CanGet)
            all.Children.Add(ModsLook.Button("Page", () => game.Open(SteamPage(issue.Need.WorkshopId)), "Opens its Workshop page in Steam"));
        return all;
    }

    // Null while it is on its way or here.
    private Button GetButton(Issue issue)
    {
        if (!issue.CanGet || issue.IsComing)
            return null;
        IWorkshopDownload get = ModManagerPart.Host.Workshop.Download(issue.Need.WorkshopId);
        void click()
        {
            Remember();
            game.Get(issue);
            Refresh();
        }
        return ModsLook.Button(get?.Problem != null ? "Try again" : issue.Kind == IssueKind.TooOld ? "Update" : "Get it", click,
            $"Gets {issue.Name} from the Steam Workshop and switches it on");
    }

    private StackPanel Notes(ModEntry mod, int most)
    {
        StackPanel all = ModsLook.Stack(look.Heading("Change notes"));
        List<ChangeNote> notes = ModsData.Notes(mod);
        for (int i = 0; i < Math.Min(notes.Count, most); i++)
        {
            int index = i;
            ChangeNote note = notes[i];
            bool isOpen = openNotes.Contains(i) && note.Lines.Count > 0;
            Grid row = ModsLook.Columns("86", "*", "20");
            row.Background = look.Clear;
            row.Margin = new Thickness(0, 3, 10, 3);
            ModsLook.Put(row, 0, ModsLook.Text(note.Day, look.Dim)).VerticalAlignment = VerticalAlignment.Top;
            ModsLook.Put(row, 1, ModsLook.Text(note.Title, isOpen ? look.Bright : look.Normal, 14, wrap: true));
            if (note.Lines.Count > 0)
            {
                ModsLook.Put(row, 2, ModsLook.Text(isOpen ? "-" : "+", look.Bright, 16)).VerticalAlignment = VerticalAlignment.Top;
                row.MouseLeftButtonUp += (_, _) =>
                {
                    if (!openNotes.Remove(index))
                        openNotes.Add(index);
                    DrawRows();
                };
            }
            all.Children.Add(row);
            if (!isOpen)
                continue;
            StackPanel lines = ModsLook.Stack(note.Lines.Select(l => (UIElement)look.Note(l)).ToArray());
            lines.Margin = new Thickness(86, 0, 10, 6);
            all.Children.Add(lines);
        }
        if (notes.Count == 0)
            all.Children.Add(ModsLook.Text(game.SteamInfo && mod.Steam is { Notes: null } ? "Loading from Steam ..." : "The author wrote none.", look.Dim));
        else if (notes.Count > most)
        {
            Button more = ModsLook.Button($"All {notes.Count}", () => { tab = 1; DrawRows(); });
            more.HorizontalAlignment = HorizontalAlignment.Left;
            more.Margin = new Thickness(0, 8, 0, 0);
            all.Children.Add(more);
        }
        return all;
    }

    private Grid WorkshopPage(ModEntry mod)
    {
        Grid all = ModsLook.Columns("3*", "28", "2*");
        StackPanel page = ModsLook.Stack();
        List<string> pictures = mod.Steam?.Screenshots ?? new List<string>();
        page.Children.Add(PictureRow(pictures.Take(PicturesOnTop)));
        if (mod.Steam == null)
            page.Children.Add(ModsLook.Text(mod.SteamId == 0 ? "A local mod: it has no Workshop page here."
                : game.SteamInfo ? data.SteamProblem ?? "Loading from Steam ..." : "Steam pages are switched off under Options > Keel.", look.Dim, 14, wrap: true));
        else
            foreach (INoteLine line in ModManagerPart.Host.ReadNotes(mod.Steam.Description.Split('\n')))
                page.Children.Add(look.Note(line, 15));
        // One row above the text, the others below it: seven pictures would push the text out of sight.
        for (int i = PicturesOnTop; i < pictures.Count; i += PicturesOnTop)
            page.Children.Add(PictureRow(pictures.Skip(i).Take(PicturesOnTop)));
        page.Margin = new Thickness(0, 0, 14, 0);
        ModsLook.Put(all, 0, Scrolled(page));
        ModsLook.Put(all, 2, Scrolled(Notes(mod, int.MaxValue)));
        return all;
    }

    private Grid PictureRow(IEnumerable<string> sources)
    {
        Grid row = ModsLook.Columns(Enumerable.Repeat("*", PicturesOnTop).ToArray());
        int column = 0;
        foreach (string source in sources)
        {
            var image = new Image { Stretch = Stretch.Uniform, Margin = new Thickness(0, 0, 8, 8), VerticalAlignment = VerticalAlignment.Top };
            game.Picture(source, 472, 266, picture => image.Source = picture);
            ModsLook.Put(row, column++, image);
        }
        return row;
    }

    private StackPanel Files(ModEntry mod)
    {
        StackPanel all = ModsLook.Stack(look.Heading("Folder"), ModsLook.Text(mod.Folder, look.Normal, 14, wrap: true));
        if (mod.Facts != null)
            all.Children.Add(ModsLook.Text($"{mod.Facts.FileCount:N0} files, {SizeOf(mod)}", look.Dim));
        TextBlock code = look.Heading("Code");
        code.Margin = new Thickness(0, 14, 0, 6);
        all.Children.Add(code);
        foreach (ModCode plugin in mod.Code)
        {
            Grid row = ModsLook.Columns("2*", "2*", "1*", "auto");
            row.Margin = new Thickness(0, 2, 10, 2);
            ModsLook.Put(row, 0, ModsLook.Text($"{plugin.Name} {plugin.Version}", look.Bright, 15));
            ModsLook.Put(row, 1, ModsLook.Text(plugin.File, look.Dim));
            ModsLook.Put(row, 2, ModsLook.Text(plugin.StatusText, plugin.IsProblem ? look.ProblemText : look.Good));
            if (plugin.ConfigFile.Length > 0)
                ModsLook.Put(row, 3, ModsLook.Button("Open settings file", () => game.Open(plugin.ConfigFile), plugin.ConfigFile));
            all.Children.Add(row);
            if (plugin.Reason.Length > 0)
                all.Children.Add(ModsLook.Text(plugin.Reason, look.ProblemText, 14, wrap: true));
        }
        if (mod.Code.Count == 0)
            foreach (string dll in mod.Facts?.Dlls ?? new List<string>())
                all.Children.Add(ModsLook.Text(dll, look.Dim));
        if (mod.Code.Count == 0 && !(mod.Facts?.Dlls.Count > 0))
            all.Children.Add(ModsLook.Text("None: this mod brings only game files.", look.Normal));
        else
            all.Children.Add(ModsLook.Text("Many code mods also have their own tab or section in the game's Options menu.", look.Dim, 13, wrap: true));
        return all;
    }
}
