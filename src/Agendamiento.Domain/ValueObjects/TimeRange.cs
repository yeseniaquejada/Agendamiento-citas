namespace Agendamiento.Domain.ValueObjects;

/// <summary>Half-open interval [Start, End).</summary>
public readonly record struct TimeRange
{
    public TimeRange(DateTimeOffset start, DateTimeOffset end)
    {
        if (end <= start)
        {
            throw new ArgumentException("End must be after Start.", nameof(end));
        }

        Start = start;
        End = end;
    }

    public DateTimeOffset Start { get; }

    public DateTimeOffset End { get; }

    public TimeSpan Duration => End - Start;

    /// <summary>Classic interval overlap: A.Start &lt; B.End and A.End &gt; B.Start. Touching ranges do not overlap.</summary>
    public bool Overlaps(TimeRange other) => Start < other.End && End > other.Start;

    public bool Contains(TimeRange other) => Start <= other.Start && other.End <= End;

    public override string ToString() => $"[{Start:O}, {End:O})";
}
