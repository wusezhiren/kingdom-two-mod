#if PRIVATE_BLOCK_DRILL
namespace KingdomThreeIslands.Core;

// This is a normalized snapshot, not an identity for either mirror. Both
// mirrors share PlayerCargoData, so ground mirrors are canonically sorted.
internal sealed record RaCargoProgress(RaCargoProgress.Place First, RaCargoProgress.Place Second,
    RaCargoProgress.Place Statue)
{
    internal enum Location : int { Ground = 1, Carried = 2, Delivered = 3 }
    internal enum Type : int { Mirror = 1, Statue = 2 }
    internal readonly record struct Place(Location Location, int Value) : IComparable<Place>
    {
        internal static Place Ground(float x) => new(Location.Ground, BitConverter.SingleToInt32Bits(x));
        internal static Place Carried(int player) => new(Location.Carried, player);
        internal static Place Delivered(int slot) => new(Location.Delivered, slot);
        private float X => BitConverter.Int32BitsToSingle(Value);
        internal bool Valid(bool statue) => Location switch
        {
            Location.Ground => float.IsFinite(X),
            Location.Carried => Value is 1 or 2,
            Location.Delivered => statue ? Value == 3 : Value is 1 or 2,
            _ => false
        };
        public int CompareTo(Place other) => Location != other.Location ? Location.CompareTo(other.Location) :
            Location == Location.Ground ? X.CompareTo(other.X) : Value.CompareTo(other.Value);
    }

    internal static RaCargoProgress FromObserved(int firstLocation, int firstValue, int secondLocation,
        int secondValue, int statueLocation, int statueValue) =>
        Ordered(new((Location)firstLocation, firstValue), new((Location)secondLocation, secondValue),
            new((Location)statueLocation, statueValue));

    internal static RaCargoProgress FromObserved(Place first, Place second, Place statue) =>
        Ordered(first, second, statue);

    private static RaCargoProgress Ordered(Place a, Place b, Place statue) =>
        a.CompareTo(b) <= 0 ? new(a, b, statue) : new(b, a, statue);

    internal bool Valid => First.Valid(false) && Second.Valid(false) && Statue.Valid(true) &&
        First.CompareTo(Second) < 0 && First.CompareTo(Statue) != 0 && Second.CompareTo(Statue) != 0;
    internal bool AllDelivered => Valid && First.Location == Location.Delivered &&
        Second.Location == Location.Delivered && Statue.Location == Location.Delivered;

    // Validate exactly one observed item transition. The before/after snapshots
    // contain no permanent mirror identity, only their sorted current positions.
    internal bool AllowsMove(RaCargoProgress? after, Type type, Place from, Place to)
    {
        if (!Valid || after?.Valid != true || (from.Location, to.Location) is not
            ((Location.Ground, Location.Carried) or
             (Location.Carried, Location.Ground or Location.Delivered))) return false;
        if (type == Type.Statue)
            return from == Statue && to.Valid(true) && after == (this with { Statue = to });
        if (type != Type.Mirror || from != First && from != Second || !to.Valid(false)) return false;
        return after == Ordered(from == First ? Second : First, to, Statue);
    }
}
#endif
