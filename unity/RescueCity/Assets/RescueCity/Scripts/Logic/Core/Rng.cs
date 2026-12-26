namespace RescueCity.Core
{
    /// <summary>Seeded PRNG (mulberry32), bit-identical to the browser prototype so cities match.</summary>
    public sealed class Rng
    {
        private uint _s;

        public Rng(int seed)
        {
            _s = unchecked((uint)seed);
            if (_s == 0) _s = 1;
        }

        public double Next()
        {
            unchecked
            {
                _s += 0x6D2B79F5;
                uint t = _s;
                t = (t ^ (t >> 15)) * (t | 1);
                t ^= t + (t ^ (t >> 7)) * (t | 61);
                return (t ^ (t >> 14)) / 4294967296.0;
            }
        }

        public float Range(float min, float max) => (float)(min + (max - min) * Next());

        /// <summary>Integer in [min, max] inclusive.</summary>
        public int Int(int min, int max) => (int)System.Math.Floor(min + (max + 1 - min) * Next());

        public bool Chance(double p) => Next() < p;

        public T Pick<T>(System.Collections.Generic.IReadOnlyList<T> list) => list[(int)System.Math.Floor(Next() * list.Count)];

        public void Shuffle<T>(System.Collections.Generic.IList<T> list)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = (int)System.Math.Floor(Next() * (i + 1));
                (list[i], list[j]) = (list[j], list[i]);
            }
        }
    }
}
