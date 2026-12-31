using System;

namespace DeepSpaceTransit;

// Inclusive station positions, not station IDs: a ring's two visits to its
// terminus have different meanings. The default always follows the whole line.
internal readonly struct ServiceSpan : IEquatable<ServiceSpan>
{
    internal readonly int First, Last;
    internal bool Full => Last == 0;

    private ServiceSpan(int first, int last) { First = first; Last = last; }

    internal static ServiceSpan Between(Itinerary line, int a, int b)
    {
        if (a > b) (a, b) = (b, a);
        if (a < 0 || a == b || b >= line.Path.Length) throw Ledger.Invalid();
        return a == 0 && b == line.Path.Length - 1 ? default : new ServiceSpan(a, b);
    }

    internal static ServiceSpan Read(Itinerary line, int first, int last)
    {
        var span = Between(line, first, last);
        if (span.Full || span.First != first) throw Ledger.Invalid();
        return span;
    }

    internal string Title(Itinerary line) => Full ? Tr("全程") :
        Network.Stations[line.Path[First]].Short + " — " + Network.Stations[line.Path[Last]].Short;

    internal string Description(Itinerary line) => Full ? Tr("全程运行") : Tr("区间往返 · ") + Title(line);

    internal Itinerary Service(Itinerary line)
    {
        if (Full) return line;
        if (Last >= line.Path.Length) throw Ledger.Invalid();
        var path = new int[Last - First + 1];
        Array.Copy(line.Path, First, path, 0, path.Length);
        int mask = (1 << (path.Length - 1)) - 2;
        return new Itinerary
        {
            Id = line.Id, Name = line.StoredName, Color = line.Color, Paused = line.Paused, Prices = line.Prices,
            Path = path, Express = (line.Express >> First) & mask, Limited = (line.Limited >> First) & mask
        };
    }

    // Do not silently move a turnaround or switch to the other arc of a ring.
    internal ServiceSpan Remap(Itinerary previous, Itinerary next)
    {
        if (Full) return this;
        int start = Array.IndexOf(next.Path, previous.Path[First]);
        int end = Array.LastIndexOf(next.Path, previous.Path[Last]);
        if (start < 0 || end <= start || (start == 0 && end == next.Path.Length - 1))
            throw new InvalidOperationException(Fmt($"线路变更会移除区间「{Title(previous)}」，请先更改往返区间或恢复全程。"));
        return Between(next, start, end);
    }

    public bool Equals(ServiceSpan other) => First == other.First && Last == other.Last;
    public override bool Equals(object obj) => obj is ServiceSpan other && Equals(other);
    public override int GetHashCode() => First * Itinerary.MaxStops + Last;
}
