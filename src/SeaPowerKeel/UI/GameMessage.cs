using System.Collections;
using System.Reflection;
using System;
using System.Linq;
using HarmonyLib;
using SeaPowerKeel.Checks;

namespace SeaPowerKeel.UI;

/// <summary>
/// One of the game's own message boxes, opened by Keel (the same box as the game's version question: drawn by the game, "MESSAGE · Keel"
/// in its top bar). Opened on the game's current window host, as the game opens its own, and watched until it is gone: a button
/// sets <see cref="Answer"/>, the top bar's X closes it without one. Everything is looked up by name, so a build without it shows
/// nothing and <see cref="Open"/> returns null.
/// </summary>
internal sealed class GameMessage
{
    /// <summary>The button clicked: 0 the right one, 1 the middle one, 2 the left one; -1 while open or when closed with X.</summary>
    public int Answer { get; private set; } = -1;

    private object box, host;

    /// <summary>True while the box is on screen.</summary>
    public bool IsOpen => host != null && Declared(host, "Windows") is IList windows && windows.Contains(box);

    public void SetText(string text) => Traverse.Create(box).Property("Message").SetValue(text);

    /// <summary>A message box of the game or of a mod is open where Keel's would come: two would cover each other.</summary>
    public static bool AnotherIsOpen()
    {
        try
        {
            object host = Traverse.Create(Reflected.Singleton("SeapowerUI.WindowHostManager")).Property("CurrentHost").GetValue();
            return host != null && Declared(host, "Windows") is IList windows && windows.Cast<object>().Any(w => w.GetType().Name == "MessageBoxViewModel");
        }
        catch (Exception) { return false; }
    }

    /// <summary>
    /// Opens a warning box with up to three buttons (right to left: <paramref name="labels"/>[0], [1], [2]). Null when the game cannot
    /// show one now (no window host yet, or a build without the box): the caller then says it in the report only.
    /// </summary>
    public static GameMessage Open(string text, params string[] labels)
    {
        try
        {
            Type boxType = AccessTools.TypeByName("SeapowerUI.ViewModels.MessageBoxViewModel");
            Type commandType = AccessTools.TypeByName("SeaPower.DelegateCommand");
            Type typeEnum = AccessTools.TypeByName("SeapowerUI.ViewModels.MessageBoxType");
            object host = Traverse.Create(Reflected.Singleton("SeapowerUI.WindowHostManager")).Property("CurrentHost").GetValue();
            object view = host == null ? null : Declared(host, "AssociatedObject");
            object open = Traverse.Create(AccessTools.TypeByName("SeapowerUI.WindowHostCommands")).Property("OpenWindowCommand").GetValue();
            if (boxType == null || commandType == null || view == null || open == null)
                return null;
            var message = new GameMessage { box = Activator.CreateInstance(boxType, true), host = host };
            Traverse t = Traverse.Create(message.box);
            if (typeEnum != null)
                t.Property("MessageBoxType").SetValue(Enum.Parse(typeEnum, "Warning"));
            t.Property("Header").SetValue(CompatDialog.Branded(null));
            t.Property("Message").SetValue(text);
            string[] slots = { "Acknowledge", "Middle", "Cancel" };
            for (int i = 0; i < Math.Min(labels.Length, slots.Length); i++)
            {
                int answer = i;
                Action<object> click = _ => message.Close(answer);
                t.Property(slots[i] + "Command").SetValue(Activator.CreateInstance(commandType, click));
                t.Property(slots[i] + "CommandLabel").SetValue(labels[i]);
            }
            ExecuteOn(open, message.box, view);
            return message.IsOpen ? message : null;
        }
        catch (Exception ex)
        {
            Keel.Log.LogWarning($"Keel could not open a game message box: {ex.Message}");
            return null;
        }
    }

    // A property read from the most derived type that declares it: the game's WindowHost is a Behavior<T>, and AssociatedObject is
    // declared on both Behavior and Behavior<T>, so a plain lookup by name is ambiguous (seen in the VM 2026-11-30).
    private static object Declared(object obj, string name)
    {
        for (Type t = obj?.GetType(); t != null; t = t.BaseType)
        {
            PropertyInfo p = t.GetProperty(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly);
            if (p != null)
                return p.GetValue(obj);
        }
        return null;
    }

    // The game's routed command, run with the host's view as its target (Execute(object parameter, UIElement target)).
    private static void ExecuteOn(object command, object parameter, object target)
    {
        foreach (MethodInfo m in command.GetType().GetMethods())
            if (m.Name == "Execute" && m.GetParameters().Length == 2)
            {
                m.Invoke(command, new[] { parameter, target });
                return;
            }
    }

    /// <summary>Closes it without an answer.</summary>
    public void Close() => Close(-1);

    private void Close(int answer)
    {
        Answer = answer;
        try
        {
            object close = Traverse.Create(AccessTools.TypeByName("SeapowerUI.WindowHostCommands")).Property("CloseWindowCommand").GetValue();
            object view = Declared(host, "AssociatedObject");
            ExecuteOn(close, box, view);
            if (IsOpen && Declared(host, "Windows") is IList windows)
                windows.Remove(box);
        }
        catch (Exception ex)
        {
            Keel.Log.LogWarning($"Keel could not close its game message box: {ex.Message}");
        }
    }
}
