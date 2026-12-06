using System;

namespace TSTerrainGenerator.Core
{
    /// <summary>
    /// Deterministic seedable 2D Perlin gradient noise with multi-octave fBm, Ridged multifractal,
    /// domain warping, and coordinate hashing. Free of Unity runtime dependencies for offline testing.
    /// </summary>
    public sealed class PerlinNoise2D
    {
        private readonly int[] _perm = new int[512];
        private readonly float[] _octaveOffsetsX;
        private readonly float[] _octaveOffsetsY;

        public int Seed { get; }

        public PerlinNoise2D(int seed)
        {
            Seed = seed;

            int[] p = new int[256];
            for (int i = 0; i < 256; i++)
                p[i] = i;

            // Fisher-Yates shuffle using deterministic LCG/xorshift mix from seed
            uint state = (uint)seed ^ 0x9E3779B9u;
            if (state == 0)
                state = 0x6D2B79F5u;

            for (int i = 255; i > 0; i--)
            {
                state = NextState(state);
                int swapIdx = (int)(state % (uint)(i + 1));
                int tmp = p[i];
                p[i] = p[swapIdx];
                p[swapIdx] = tmp;
            }

            for (int i = 0; i < 256; i++)
            {
                _perm[i] = p[i];
                _perm[i + 256] = p[i];
            }

            _octaveOffsetsX = new float[12];
            _octaveOffsetsY = new float[12];
            for (int i = 0; i < 12; i++)
            {
                state = NextState(state);
                _octaveOffsetsX[i] = ((state & 0xFFFF) / 65535f - 0.5f) * 2048f;
                state = NextState(state);
                _octaveOffsetsY[i] = ((state & 0xFFFF) / 65535f - 0.5f) * 2048f;
            }
        }

        private static uint NextState(uint s)
        {
            s ^= s << 13;
            s ^= s >> 17;
            s ^= s << 5;
            return s * 0x85EBCA6Bu + 0xC2B2AE35u;
        }

        /// <summary>
        /// Evaluates classic 2D Perlin gradient noise at (x, y) in range [-1, 1].
        /// </summary>
        public float Sample(float x, float y)
        {
            int xi = FastFloor(x);
            int yi = FastFloor(y);

            float xf = x - xi;
            float yf = y - yi;

            int X = xi & 255;
            int Y = yi & 255;

            float u = Fade(xf);
            float v = Fade(yf);

            int aa = _perm[_perm[X] + Y];
            int ab = _perm[_perm[X] + Y + 1];
            int ba = _perm[_perm[X + 1] + Y];
            int bb = _perm[_perm[X + 1] + Y + 1];

            float x1 = Lerp(Grad(aa, xf, yf), Grad(ba, xf - 1f, yf), u);
            float x2 = Lerp(Grad(ab, xf, yf - 1f), Grad(bb, xf - 1f, yf - 1f), u);

            // Classic 2D Perlin with 8-direction unit gradients has theoretical extrema ~ +/-0.7071;
            // scaling by 1.4142f normalizes the full dynamic range to [-1, 1].
            float val = Lerp(x1, x2, v) * 1.41421356f;
            return Clamp(val, -1f, 1f);
        }

        /// <summary>
        /// Evaluates 2D Perlin gradient noise mapped to [0, 1].
        /// </summary>
        public float Sample01(float x, float y)
        {
            return Sample(x, y) * 0.5f + 0.5f;
        }

        /// <summary>
        /// Evaluates multi-octave Fractal Brownian Motion (fBm) Perlin noise in [0, 1].
        /// </summary>
        public float SampleFbm01(
            float x,
            float y,
            float scale,
            int octaves,
            float persistence,
            float lacunarity)
        {
            float safeScale = Math.Max(1.0f, scale);
            int safeOctaves = Math.Clamp(octaves, 1, 8);
            float safePersistence = Clamp(persistence, 0.05f, 0.95f);
            float safeLacunarity = Clamp(lacunarity, 1.1f, 4.0f);

            float total = 0f;
            float amplitude = 1f;
            float frequency = 1f / safeScale;
            float maxAmplitude = 0f;

            for (int i = 0; i < safeOctaves; i++)
            {
                float sx = x * frequency + _octaveOffsetsX[i];
                float sy = y * frequency + _octaveOffsetsY[i];

                total += Sample(sx, sy) * amplitude;
                maxAmplitude += amplitude;

                amplitude *= safePersistence;
                frequency *= safeLacunarity;
            }

            if (maxAmplitude <= 1e-6f)
                return 0.5f;

            // Multi-octave sums rarely hit theoretical +/-maxAmplitude simultaneously;
            // mild contrast compensation keeps [0, 1] well-distributed across octaves.
            float normFactor = maxAmplitude * (safeOctaves > 1 ? 0.82f : 1.0f);
            float normalized = (total / normFactor) * 0.5f + 0.5f;
            return Clamp01(normalized);
        }

        /// <summary>
        /// Evaluates Ridged Multifractal Perlin noise in [0, 1] for sharp mountain crests and ridges.
        /// </summary>
        public float SampleRidged01(
            float x,
            float y,
            float scale,
            int octaves,
            float persistence,
            float lacunarity)
        {
            float safeScale = Math.Max(1.0f, scale);
            int safeOctaves = Math.Clamp(octaves, 1, 8);
            float safePersistence = Clamp(persistence, 0.05f, 0.95f);
            float safeLacunarity = Clamp(lacunarity, 1.1f, 4.0f);

            float total = 0f;
            float amplitude = 1f;
            float frequency = 1f / safeScale;
            float weight = 1f;
            float maxAmplitude = 0f;

            for (int i = 0; i < safeOctaves; i++)
            {
                float sx = x * frequency + _octaveOffsetsX[i + 2];
                float sy = y * frequency + _octaveOffsetsY[i + 2];

                float signal = 1f - Math.Abs(Sample(sx, sy));
                signal *= signal;
                signal *= weight;
                weight = Clamp01(signal * 1.6f);

                total += signal * amplitude;
                maxAmplitude += amplitude;

                amplitude *= safePersistence;
                frequency *= safeLacunarity;
            }

            if (maxAmplitude <= 1e-6f)
                return 0f;

            return Clamp01(total / (maxAmplitude * 0.85f));
        }

        /// <summary>
        /// Evaluates domain-warped fBm Perlin noise in [0, 1], adding natural organic curvature to hills and biome borders.
        /// </summary>
        public float SampleWarpedFbm01(
            float x,
            float y,
            float scale,
            int octaves,
            float persistence,
            float lacunarity,
            float warpStrength)
        {
            if (warpStrength <= 0.001f)
                return SampleFbm01(x, y, scale, octaves, persistence, lacunarity);

            float warpRadius = warpStrength * Math.Max(2f, scale * 0.45f);
            float wx = Sample(
                x / Math.Max(2f, scale * 0.85f) + _octaveOffsetsX[8],
                y / Math.Max(2f, scale * 0.85f) + _octaveOffsetsY[8]) * warpRadius;
            float wy = Sample(
                x / Math.Max(2f, scale * 0.85f) + _octaveOffsetsX[9],
                y / Math.Max(2f, scale * 0.85f) + _octaveOffsetsY[9]) * warpRadius;

            return SampleFbm01(x + wx, y + wy, scale, octaves, persistence, lacunarity);
        }

        /// <summary>
        /// Deterministic spatial hash in [0, 1) for a 2D integer cell and salt.
        /// </summary>
        public static float Hash01(int seed, int gx, int gz, int salt = 0)
        {
            uint h = (uint)seed;
            h ^= (uint)gx * 0x1F123BB5u;
            h = (h << 13) | (h >> 19);
            h ^= (uint)gz * 0x05491333u;
            h ^= (uint)salt * 0x9E3779B9u;
            h ^= h >> 16;
            h *= 0x85EBCA6Bu;
            h ^= h >> 13;
            h *= 0xC2B2AE35u;
            h ^= h >> 16;
            return (h & 0x00FFFFFFu) / 16777216f;
        }

        /// <summary>
        /// Deterministic 90-degree tile rotation code in TaleSpire's 15-degree step encoding (0, 6, 12, 18).
        /// </summary>
        public static byte HashRotation90Code(int seed, int gx, int gz, int salt = 0)
        {
            uint h = (uint)(Hash01(seed, gx, gz, salt) * 4f);
            switch (h & 3u)
            {
                case 1: return 6;   // 90 deg
                case 2: return 12;  // 180 deg
                case 3: return 18;  // 270 deg
                default: return 0;  // 0 deg
            }
        }

        private static int FastFloor(float f)
        {
            int xi = (int)f;
            return f < xi ? xi - 1 : xi;
        }

        private static float Fade(float t)
        {
            // Quintic curve 6t^5 - 15t^4 + 10t^3
            return t * t * t * (t * (t * 6f - 15f) + 10f);
        }

        private static float Lerp(float a, float b, float t)
        {
            return a + t * (b - a);
        }

        private static float Grad(int hash, float x, float y)
        {
            // 8 directional gradients on the unit circle
            switch (hash & 7)
            {
                case 0: return x + y;
                case 1: return -x + y;
                case 2: return x - y;
                case 3: return -x - y;
                case 4: return x;
                case 5: return -x;
                case 6: return y;
                default: return -y;
            }
        }

        public static float Clamp(float v, float min, float max)
        {
            if (float.IsNaN(v) || v < min) return min;
            if (v > max) return max;
            return v;
        }

        public static float Clamp01(float v)
        {
            if (float.IsNaN(v) || v < 0f) return 0f;
            if (v > 1f) return 1f;
            return v;
        }

        public static float SmoothStep(float edge0, float edge1, float x)
        {
            if (Math.Abs(edge1 - edge0) < 1e-6f)
                return x >= edge1 ? 1f : 0f;
            float t = Clamp01((x - edge0) / (edge1 - edge0));
            return t * t * (3f - 2f * t);
        }
    }
}
