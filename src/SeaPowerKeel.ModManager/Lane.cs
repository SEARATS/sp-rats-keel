using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Threading.Tasks;

namespace SeaPowerKeel.ModManager;

/// <summary>Work done one after the other beside the game, with the results handed over on the game's thread (<see cref="Deliver"/>).</summary>
internal sealed class Lane
{
    private const int DeliverMs = 4;

    private static readonly ConcurrentQueue<Action> results = new();
    private readonly object gate = new();
    private Task last = Task.CompletedTask;

    /// <summary>Runs <paramref name="work"/> after what is waiting already, then one of the two others on the game's thread.</summary>
    public void Run<T>(Func<T> work, Action<T> then, Action<Exception> failed)
    {
        lock (gate)
            last = last.ContinueWith(_ =>
            {
                try
                {
                    T result = work();
                    results.Enqueue(() => then(result));
                }
                catch (Exception ex)
                {
                    results.Enqueue(() => failed(ex));
                }
            }, TaskScheduler.Default);
    }

    /// <summary>Hands over what is ready, a few milliseconds' worth a frame: turning a picture into a texture takes a while.</summary>
    public static void Deliver()
    {
        var watch = Stopwatch.StartNew();
        while (watch.ElapsedMilliseconds < DeliverMs && results.TryDequeue(out Action result))
            result();
    }
}
