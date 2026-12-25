namespace HowdySim.Narration;

/// <summary>
/// How long somebody is willing to wait for Claude. Once it is over nothing that still comes in is written into the world,
/// because by then somebody is walking about in it.
/// </summary>
public sealed class Patience
{
    readonly TaskCompletionSource _lost = new(TaskCreationOptions.RunContinuationsAsynchronously); readonly object _gate = new();
    public bool Over { get; private set; } public Task Lost => _lost.Task;
    public void End() { lock (_gate) Over = true; _lost.TrySetResult(); }
    /// <summary>Does this if there is still time for it.</summary>
    public static void Do(Patience p, Action a) { if (p == null) { a(); return; } lock (p._gate) if (!p.Over) a(); }
}
