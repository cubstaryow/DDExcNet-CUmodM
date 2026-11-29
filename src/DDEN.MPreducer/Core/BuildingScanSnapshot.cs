using System;

namespace DDEN.MPreducer.Core
{
    internal sealed class BuildingScanPart
    {
        internal string Name { get; }
        internal int LastCount { get; }
        internal double LastMs { get; }

        internal BuildingScanPart(string name, int lastCount, double lastMs)
        { Name = name; LastCount = lastCount; LastMs = lastMs; }
    }

    // Pure diagnostic data. Other includes every operation outside the three queries,
    // including registration; it is not an exclusive registration measurement.
    internal sealed class BuildingScanSnapshot
    {
        private readonly BuildingScanPart[] _parts;
        internal long Samples { get; }
        internal long Failures { get; }
        internal double LastTotalMs { get; }
        internal double LastFindMs { get; }
        internal double LastOtherMs { get; }
        internal double PeakTotalMs { get; }
        internal BuildingScanPart[] Parts => (BuildingScanPart[])_parts.Clone();
        internal static readonly BuildingScanSnapshot Empty = new BuildingScanSnapshot();

        internal BuildingScanSnapshot() : this(0, 0, 0, 0, 0, 0, new[]
        {
            new BuildingScanPart("CeilingTurret", 0, 0),
            new BuildingScanPart("BloodSuckerScript", 0, 0),
            new BuildingScanPart("BlueHeart", 0, 0)
        }) { }

        internal BuildingScanSnapshot(long samples, long failures, double total, double find,
            double other, double peak, BuildingScanPart[] parts)
        {
            if (parts == null || parts.Length != 3) throw new ArgumentException("Expected three building scan parts", nameof(parts));
            Samples = samples; Failures = failures; LastTotalMs = total; LastFindMs = find;
            LastOtherMs = other; PeakTotalMs = peak; _parts = (BuildingScanPart[])parts.Clone();
        }
    }
}
