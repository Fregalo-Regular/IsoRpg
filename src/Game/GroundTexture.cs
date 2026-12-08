using System.Numerics;

namespace Game;

/// Бесшовный камень: обёрнутый value-noise, трещины, гравий, мох во впадинах.
/// Используется, пока рядом не лежит assets/textures/ground.png.
internal static class GroundTexture
{
    public static byte[] Make(int size)
    {
        var data = new byte[size * size * 4];
        var cool = new Vector3(0.245f, 0.272f, 0.322f);
        var warm = new Vector3(0.415f, 0.392f, 0.345f);
        var moss = new Vector3(0.185f, 0.285f, 0.155f);

        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = x / (float)size, v = y / (float)size;

                float n = Noise(u, v, 4, 11) * 0.55f + Noise(u, v, 8, 23) * 0.27f
                        + Noise(u, v, 16, 37) * 0.12f + Noise(u, v, 32, 51) * 0.06f;

                float vein = MathF.Abs(Noise(u, v, 6, 71) - 0.5f);
                float crack = 1f - Smooth(0f, 0.045f, vein);
                float pebble = Smooth(0.72f, 0.95f, Noise(u, v, 64, 97));
                float wet = Smooth(0.55f, 0.20f, n) * Smooth(0.35f, 0.65f, Noise(u, v, 5, 131));

                var col = Vector3.Lerp(cool, warm, n);
                col *= 0.88f + 0.30f * pebble;
                col = Vector3.Lerp(col, moss, wet * 0.6f);
                col *= 1f - 0.5f * crack;

                // мягкий шов по краю тайла: сетка читается, но не рябит
                float edge = MathF.Min(MathF.Min(x, size - 1 - x), MathF.Min(y, size - 1 - y)) / (size * 0.02f);
                col *= 0.80f + 0.20f * MathF.Min(1f, edge);

                int i = (y * size + x) * 4;
                data[i + 0] = B(col.X); data[i + 1] = B(col.Y); data[i + 2] = B(col.Z); data[i + 3] = 255;
            }
        return data;
    }

    private static byte B(float v) => (byte)(Math.Clamp(v, 0f, 1f) * 255f);

    private static float Smooth(float a, float b, float x)
    {
        float t = Math.Clamp((x - a) / (b - a), 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    private static float Hash(int x, int y, int seed)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041);
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return (h & 0xFFFFFFu) / 16777215f;
        }
    }

    /// Шум с периодом period по обеим осям — тайлится без шва.
    private static float Noise(float u, float v, int period, int seed)
    {
        float fx = u * period, fy = v * period;
        int x0 = (int)MathF.Floor(fx), y0 = (int)MathF.Floor(fy);
        float tx = fx - x0, ty = fy - y0;
        tx = tx * tx * (3f - 2f * tx);
        ty = ty * ty * (3f - 2f * ty);

        int W(int a) => ((a % period) + period) % period;
        float a = Hash(W(x0), W(y0), seed), b = Hash(W(x0 + 1), W(y0), seed);
        float c = Hash(W(x0), W(y0 + 1), seed), d = Hash(W(x0 + 1), W(y0 + 1), seed);
        return (a * (1 - tx) + b * tx) * (1 - ty) + (c * (1 - tx) + d * tx) * ty;
    }
}