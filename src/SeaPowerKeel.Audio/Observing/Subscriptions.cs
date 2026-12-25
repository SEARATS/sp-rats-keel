using System;
using System.Collections.Generic;
using System.Linq;

namespace SeaPowerKeel.Audio.Observing;

/// <summary>
/// What mods registered under name patterns (<see cref="PointNames"/>): handlers for news (<see cref="Observers{T}"/>) and rules
/// that decide something about a sound (<see cref="Rules{TSound, T}"/>). A delegate that throws is counted and logged once; the others
/// and the game go on.
/// </summary>
internal interface ISubscriptions
{
    int Count { get; }
    IEnumerable<string> Patterns { get; }
    bool Wants(string name);
    bool WantsBranch(string name);
    IEnumerable<string> Describe();
    void Wire(Action<string> wanted, Action removed);
}

internal abstract class Subscriptions<TDelegate> : ISubscriptions where TDelegate : Delegate
{
    private readonly List<Subscription> all = new();
    private readonly Dictionary<string, Subscription[]> byName = new(StringComparer.Ordinal);   // the hot path: one lookup per sound
    private readonly Action<string> warn;

    /// <summary>Called with each new pattern, so the game parts it needs are hooked only now (costs only what is used).</summary>
    public Action<string> Wanted;

    protected Subscriptions(Action<string> warn) => this.warn = warn;

    public int Count => all.Count;

    /// <summary>Every pattern registered so far (at start, so hooks for those added before are placed too).</summary>
    public IEnumerable<string> Patterns => all.Select(s => s.Pattern).ToArray();

    public IDisposable Add(string pattern, TDelegate handler, string owner)
    {
        if (handler == null)
            throw new ArgumentNullException(nameof(handler));
        var s = new Subscription(this, pattern, handler, owner);
        all.Add(s);
        byName.Clear();
        Wanted?.Invoke(pattern);
        return s;
    }

    /// <summary>True when anything waits for this name: hooks ask first and skip their work when nothing does.</summary>
    public bool Wants(string name) => name != null && Matching(name).Length > 0;

    /// <summary>True when any pattern shares a branch with this name (a hook group serving it is needed).</summary>
    public bool WantsBranch(string name) => all.Any(s => PointNames.Related(s.Pattern, name));

    /// <summary>One line per registration for the report: who, what, how many errors.</summary>
    public IEnumerable<string> Describe() =>
        all.Select(s => s.Errors == 0 ? $"{s.Owner}: {s.Pattern}" : $"{s.Owner}: {s.Pattern} ({s.Errors} errors)");

    /// <summary>Runs <paramref name="call"/> for each registration matching the name, in the order they came, until it returns true.</summary>
    protected void Each(string name, Func<TDelegate, bool> call)
    {
        foreach (Subscription s in Matching(name))
        {
            if (s.Closed)
                continue;
            try
            {
                if (call(s.Handler))
                    return;
            }
            catch (Exception ex)
            {
                if (s.Errors++ == 0)
                    warn?.Invoke($"{s.Owner}: its handler for {s.Pattern} threw on {name} ({ex.GetType().Name}: {ex.Message}); further errors are only counted.");
            }
        }
    }

    private Subscription[] Matching(string name)
    {
        if (!byName.TryGetValue(name, out Subscription[] hit))
        {
            hit = all.Where(s => PointNames.Matches(s.Pattern, name)).ToArray();
            byName[name] = hit;
        }
        return hit;
    }

    private void Remove(Subscription s)
    {
        all.Remove(s);
        byName.Clear();
        Removed?.Invoke();
    }

    /// <summary>Called when a registration ends, so what it changed in the game can be put back.</summary>
    public Action Removed;

    public void Wire(Action<string> wanted, Action removed)
    {
        Wanted = wanted;
        Removed = removed;
    }

    private sealed class Subscription(Subscriptions<TDelegate> list, string pattern, TDelegate handler, string owner) : IDisposable
    {
        public readonly string Pattern = pattern;
        public readonly TDelegate Handler = handler;
        public readonly string Owner = owner;
        public int Errors;
        public bool Closed;

        public void Dispose()
        {
            if (Closed)
                return;
            Closed = true;
            list.Remove(this);
        }
    }
}

/// <summary>The handlers mods registered for one kind of news (sound events, game events, state changes).</summary>
internal sealed class Observers<T>(Action<string> warn) : Subscriptions<Action<T>>(warn)
{
    public void Raise(string name, T news) => Each(name, h =>
    {
        h(news);
        return false;
    });
}

/// <summary>
/// Rules mods registered for one verb (Replace, Mute, Shape, Layer, Take over): each looks at a sound and answers, or answers
/// nothing (null, false) to leave it to the next one. The first answer wins: mods registered earlier come first.
/// </summary>
internal sealed class Rules<TSound, T>(Action<string> warn) : Subscriptions<Func<TSound, T>>(warn)
{
    public T First(string name, TSound sound)
    {
        T found = default;
        Each(name, rule =>
        {
            T answer = rule(sound);
            if (EqualityComparer<T>.Default.Equals(answer, default))
                return false;
            found = answer;
            return true;
        });
        return found;
    }
}
