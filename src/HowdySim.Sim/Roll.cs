namespace HowdySim.Sim;

/// <summary>
/// A list the world may change while it walks through it: somebody is born, a horse burns to death, a building is
/// ordered by the very person whose turn it is. An ordinary list stops the game when that happens. This one goes on
/// with the next number, and whoever was added on the way still gets a turn.
/// </summary>
public sealed class Roll<T> : List<T>
{
    public new Walk GetEnumerator() => new(this);
    public struct Walk(Roll<T> l)
    {
        int _i = -1;
        public bool MoveNext() => ++_i < l.Count;
        public readonly T Current => l[_i];
    }
}
