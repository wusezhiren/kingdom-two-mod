#if PRIVATE_BLOCK_DRILL
namespace KingdomThreeIslands.Core;

// A single native call borrows an existing matching entry or adds a temporary
// one. A conflict must never overwrite or remove somebody else's binding.
internal sealed class ArtifactTemplateBinding<T>(string key, T source, Func<string, T?> lookup,
    Action<string, T> add, Func<string, bool> remove, Func<T, T, bool> same) : IDisposable where T : class
{
    private bool started, owned;
    internal bool Added => owned;

    internal void Begin()
    {
        if (started || string.IsNullOrWhiteSpace(key) || source is null) throw new InvalidOperationException();
        started = true;
        var previous = lookup(key);
        if (previous != null)
        {
            if (!same(previous, source)) throw new InvalidDataException();
            return;
        }
        add(key, source);
        owned = true;
    }

    public void Dispose()
    {
        if (!owned) return;
        owned = false;
        if (lookup(key) is not { } found || !same(found, source) || !remove(key) || lookup(key) != null)
            throw new InvalidDataException();
    }
}
#endif
