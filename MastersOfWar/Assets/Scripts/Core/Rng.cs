namespace MastersOfWar.Core
{
    /// <summary>
    /// Deterministic SplitMix64 pseudo-random number generator.
    /// Produces the exact same sequence bit-for-bit in both Unity (Mono/IL2CPP) and .NET 10,
    /// ensuring 100% reproducible simulations when using the same seed.
    /// </summary>
    public sealed class Rng
    {
        private ulong state;

        public Rng(ulong seed)
        {
            state = seed;
        }

        public ulong NextUlong()
        {
            state += 0x9E3779B97F4A7C15UL;
            ulong z = state;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }

        /// <summary>
        /// Returns a deterministic integer in the range [0, maxExclusive).
        /// </summary>
        public int NextInt(int maxExclusive) => (int)(NextUlong() % (ulong)maxExclusive);

        /// <summary>
        /// Returns a deterministic boolean (useful for choosing horizontal vs. vertical ship placement).
        /// </summary>
        public bool NextBool() => (NextUlong() & 1UL) == 1UL;
    }
}