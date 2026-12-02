namespace ProcGen
{
    /// <summary>
    /// PCG32 (O'Neill). Mismo resultado en todas las plataformas: úsalo SIEMPRE en la generación,
    /// nunca UnityEngine.Random ni System.Random.
    /// </summary>
    public sealed class PcgRandom
    {
        const ulong Multiplier = 6364136223846793005UL;
        const ulong Increment = 1442695040888963407UL; // debe ser impar
        ulong _state;

        public PcgRandom(ulong seed)
        {
            _state = 0;
            NextUInt();
            unchecked { _state += seed; }
            NextUInt();
        }

        /// <summary>Semilla derivada (p. ej. reintentos) a partir de la semilla de partida.</summary>
        public static ulong Mix(int seed, int stream)
        {
            unchecked
            {
                ulong z = (ulong)(uint)seed + 0x9E3779B97F4A7C15UL * (ulong)(stream + 1);
                z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
                z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
                return z ^ (z >> 31);
            }
        }

        public uint NextUInt()
        {
            unchecked
            {
                ulong old = _state;
                _state = old * Multiplier + Increment;
                uint xorshifted = (uint)(((old >> 18) ^ old) >> 27);
                int rot = (int)(old >> 59);
                return (xorshifted >> rot) | (xorshifted << ((-rot) & 31));
            }
        }

        /// <summary>Entero en [0, maxExclusive) sin sesgo.</summary>
        public int Range(int maxExclusive)
        {
            if (maxExclusive <= 1) return 0;
            uint bound = (uint)maxExclusive;
            uint threshold = unchecked(0u - bound) % bound;
            while (true)
            {
                uint r = NextUInt();
                if (r >= threshold) return (int)(r % bound);
            }
        }

        public int Range(int min, int maxExclusive) => min + Range(maxExclusive - min);
    }
}
