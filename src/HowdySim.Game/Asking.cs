using HowdySim.Sim;

namespace HowdySim.Game;

/// <summary>
/// How the pages act. Everything a player does goes through <c>W.By</c>. Alone and on the host it is done at once, and what a page does
/// then happens in the same picture. On a guest the host does it, and the page hears of it a moment later.
/// </summary>
public sealed partial class App
{
    /// <summary>Says what came of it, or takes the last note off the screen when there is nothing to say.</summary>
    void Say(Ask<string> a, float secs = 5) => a.Then(s => Say(s, secs));
    void Remark(Ask<string> a) => a.Then(s => Remark(s));
    /// <summary>For actions that answer with a reason when they could not be done: says the reason, or goes on.</summary>
    void Try(Ask<string> a, Action fine = null, float secs = 5) => a.Then(no => { if (no != null) Say(no, secs); else fine?.Invoke(); });

    readonly List<(Func<bool> look, float till)> _awaited = new();
    /// <summary>Goes on with something that has just come into the world. On a guest it may take a moment longer than the answer until it can be seen.</summary>
    void When<T>(Func<T> look, Action<T> then) where T : class { if (look() is { } v) then(v); else if (W.Courier != null) _awaited.Add((() => { if (look() is not { } q) return false; then(q); return true; }, Ink.T + 6)); }

    /// <summary>Once a picture while the game is played. Does nothing alone or on the host.</summary>
    void Attend()
    {
        if (W.Courier == null) { _awaited.Clear(); return; } W.By.Press(); for (var i = _awaited.Count - 1; i >= 0; i--) { var a = _awaited[i]; if (Ink.T > a.till) _awaited.RemoveAt(i); else if (a.look()) _awaited.Remove(a); }
    }
}
