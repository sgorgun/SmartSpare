namespace SmartSpare.Simulation;

/// <summary>What a stream is drawn for, so that no two purposes share random numbers.</summary>
internal enum StreamPurpose : ulong
{
    Part = 1,
    Series = 2,
    Demand = 3,
    Opening = 4,
    PartStop = 5,
}

/// <summary>
/// A seeded random stream of its own (SplitMix64), one per seed, purpose, hub and part: a change in one series never redraws
/// another, and the numbers do not depend on the .NET version as those of <see cref="Random"/> may.
/// </summary>
internal sealed class RandomStream
{
    private ulong state;

    public RandomStream(int seed, StreamPurpose purpose, int hub, long part)
    {
        state = Mix((ulong)seed);
        state = Mix(state ^ (ulong)purpose);
        state = Mix(state ^ (ulong)hub);
        state = Mix(state ^ (ulong)part);
    }

    /// <summary>A number in [0, 1) with 53 random bits.</summary>
    public double Next()
    {
        state += 0x9E3779B97F4A7C15UL;
        return (Scramble(state) >> 11) * (1.0 / (1UL << 53));
    }

    /// <summary>A whole number from 0 to <paramref name="count"/> − 1.</summary>
    public int Next(int count) => (int)Math.Floor(Next() * count);

    /// <summary>An exponential draw with mean 1.</summary>
    public double NextExponential() => -Math.Log(1 - Next());

    private static ulong Mix(ulong value) => Scramble(value + 0x9E3779B97F4A7C15UL);

    private static ulong Scramble(ulong z)
    {
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }
}
