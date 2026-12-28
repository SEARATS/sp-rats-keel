using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Noesis;
using UnityEngine;

namespace SeaPowerKeel.ModManager;

/// <summary>
/// Puts Keel's page (<see cref="ModsView"/>) into the game's Mods menu. The game's page stays loaded under it, only hidden: its dialogs,
/// commands and list are the ones used, and it comes back at once when the player switches Keel's page off or this one fails.
/// Noesis is touched here only after the game's UI is up, like Keel's Options tab.
/// </summary>
internal static class ModsMenuPage
{
    // The parts of the game's page (SeapowerUI.MenuPage). Not "Overlay": the game's dialogs open there.
    private static readonly string[] GameParts = { "WholeLeftPane", "LeftPane", "Header", "ShortLeftPane", "RightPane", "ButtonPane", "BottomPane" };

    // Things arrive one by one in the first seconds; drawing for each would make the page flicker.
    private const float DrawPause = 0.3f;

    // The click itself comes after the mouse is up.
    private const float AfterClick = 0.1f;

    private static ModsView page;
    private static GameMods game;
    private static object menuPage, shownIn;
    private static float nextDraw;
    private static int newsSeen;
    private static bool sortWhenShown;

    /// <summary>Hooks the game's menu; throws when this build has another one.</summary>
    internal static void Install()
    {
        Type view = AccessTools.TypeByName("SeapowerUI.ModMenuView");
        ConstructorInfo made = view == null ? null : AccessTools.Constructor(view, Type.EmptyTypes);
        if (made == null)
            throw new MissingMemberException("the game's Mods menu is not in this build");
        new Harmony("dev.sewerlabs.seapowerkeel.modspage").Patch(made, postfix: new HarmonyMethod(typeof(ModsMenuPage), nameof(ViewCreated)));
    }

    private static void ViewCreated(object __instance)
    {
        if (__instance is not UserControl view)
            return;
        view.Loaded += (_, _) => Attach(view);
        // The game can make a second menu before the first one is gone.
        view.Unloaded += (_, _) =>
        {
            if (ReferenceEquals(view, shownIn))
                Detach();
        };
    }

    private static void Attach(UserControl view)
    {
        Detach();
        if (!ModManagerPart.UsePage.Value)
            return;
        try
        {
            shownIn = view;
            menuPage = view.Content;
            if (menuPage?.GetType().Name != "MenuPage")
                throw new MissingMemberException("the game's page is built in another way");
            game = new GameMods(view, view.DataContext, ModManagerPart.Host.Profiles.AtStart(ProfileNames(view.DataContext)), UseGameMenu);
            page = new ModsView(game, view);
            Part("BackgroundPane").SetValue(menuPage, page.Root);
            ShowGameParts(false);
            if (sortWhenShown)
                page.ShowSort();
            ModManagerPart.Host.Log.Info("Mods menu: Keel's page is shown.");
        }
        catch (Exception ex)
        {
            ModManagerPart.Host.Log.Warn($"Mods menu: the game's own page is shown, Keel's could not be drawn: {ex}");
            Detach();
        }
        finally
        {
            sortWhenShown = false;
        }
    }

    internal static void OpenSort()
    {
        sortWhenShown = true;
        ModManagerPart.Host.Game.OpenModsMenu();
    }

    private static IEnumerable<string> ProfileNames(object menu) => Traverse.Create(menu).Property("ProfileNames").GetValue() as IEnumerable<string> ?? Array.Empty<string>();

    // Every frame, from Keel: hands over what was loaded and draws again when something changed.
    internal static void Tick()
    {
        if (page == null)
            return;
        try
        {
            Lane.Deliver();
            if (page.Busy)
                nextDraw = Time.unscaledTime + AfterClick;
            if (Time.unscaledTime < nextDraw || !page.Stale && !game.Changed && newsSeen == ModManagerPart.Host.Workshop.News && !game.RequiredItemsArrived())
                return;
            nextDraw = Time.unscaledTime + DrawPause;
            newsSeen = ModManagerPart.Host.Workshop.News;
            game.PlaceArrived();
            page.Refresh();
            game.Changed = false;
        }
        catch (Exception ex)
        {
            ModManagerPart.Host.Log.Warn($"Mods menu: Keel's page failed, the game's own is back: {ex}");
            Detach();
        }
    }

    private static void UseGameMenu()
    {
        ModManagerPart.UsePage.Value = false;
        Detach();
        ModManagerPart.Host.Log.Info("Mods menu: switched to the game's own page.");
    }

    private static void Detach()
    {
        if (menuPage != null)
        {
            Part("BackgroundPane")?.SetValue(menuPage, null);
            ShowGameParts(true);
        }
        game?.Dispose();
        page = null;
        game = null;
        menuPage = shownIn = null;
    }

    private static void ShowGameParts(bool show)
    {
        foreach (string name in GameParts)
            if (Part(name)?.GetValue(menuPage) is UIElement part)
                part.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
    }

    private static PropertyInfo Part(string name) => menuPage.GetType().GetProperty(name);
}
