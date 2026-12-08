using System.Numerics;
using Engine.Graphics;
using Silk.NET.OpenGL;

namespace Game;

/// Низкополигональный реквизит. Геометрия строится РОВНО под коллайдер:
/// габарит XZ = radius, Y = [0, height]. Силуэт и hitbox совпадают by construction.
internal static class PropFactory
{
    private static readonly Dictionary<string, Mesh> _cache = new();

    public static Mesh Create(GL gl, string kind, float radius, float height, int seed, Mesh crate)
    {
        kind = (kind ?? "rock").Trim().ToLowerInvariant();
        if (kind == "crate") return crate;

        string key = $"{kind}|{radius:F3}|{height:F3}|{seed}";
        if (_cache.TryGetValue(key, out var m)) return m;

        m = kind switch
        {
            "stump" => Stump(gl, radius, height, seed),
            "bush" => Bush(gl, radius, height, seed),
            _ => Rock(gl, radius, height, seed),
        };
        _cache[key] = m;
        return m;
    }

    public static void DisposeAll()
    {
        foreach (var m in _cache.Values) m.Dispose();
        _cache.Clear();
    }

    // ---------- камень ----------

    private static Mesh Rock(GL gl, float R, float H, int seed)
    {
        const int seg = 7, rings = 5;
        var p = new Vector3[rings + 1, seg];

        for (int r = 0; r <= rings; r++)
        {
            float t = r / (float)rings;
            float ringR = R * MathF.Sin(MathF.PI * (0.18f + 0.72f * t));
            for (int s = 0; s < seg; s++)
            {
                float a = (s + 0.35f * Rand(seed, r, s, 1)) / seg * MathF.Tau;
                float j = 0.76f + 0.24f * Rand(seed, r, s, 2);
                float y = t * H + (r > 0 && r < rings ? (Rand(seed, r, s, 3) - 0.5f) * H * 0.10f : 0f);
                p[r, s] = Fit(new Vector3(MathF.Cos(a) * ringR * j, y, MathF.Sin(a) * ringR * j), R, H);
            }
        }

        var tris = new List<(Vector3, Vector3, Vector3, Vector3)>();
        var rock = new Vector3(0.30f, 0.32f, 0.37f);

        for (int r = 0; r < rings; r++)
            for (int s = 0; s < seg; s++)
            {
                int s2 = (s + 1) % seg;
                var a = p[r, s]; var b = p[r, s2]; var c = p[r + 1, s2]; var d = p[r + 1, s];
                var col = rock * (0.86f + 0.28f * Rand(seed, r, s, 4));
                tris.Add((a, d, c, col));   // порядок даёт нормаль НАРУЖУ
                tris.Add((a, c, b, col));
            }

        var bottom = new Vector3(0, 0, 0);
        var top = new Vector3(0, H, 0);
        for (int s = 0; s < seg; s++)
        {
            int s2 = (s + 1) % seg;
            tris.Add((bottom, p[0, s], p[0, s2], rock * 0.55f));
            tris.Add((top, p[rings, s2], p[rings, s], rock * 1.05f));
        }
        return Faceted(gl, tris, new Vector3(0.26f, 0.36f, 0.20f), 0.45f);   // мох на верхних гранях
    }

    // ---------- пень ----------

    private static Mesh Stump(GL gl, float R, float H, int seed)
    {
        const int seg = 9;
        var lo = new Vector3[seg];
        var hi = new Vector3[seg];
        for (int s = 0; s < seg; s++)
        {
            float a = s / (float)seg * MathF.Tau;
            float j = 0.90f + 0.10f * Rand(seed, 1, s, 1);
            lo[s] = Fit(new Vector3(MathF.Cos(a) * R * j, 0, MathF.Sin(a) * R * j), R, H);
            hi[s] = Fit(new Vector3(MathF.Cos(a) * R * 0.82f * j, H, MathF.Sin(a) * R * 0.82f * j), R, H);
        }

        var tris = new List<(Vector3, Vector3, Vector3, Vector3)>();
        var bark = new Vector3(0.28f, 0.20f, 0.14f);
        for (int s = 0; s < seg; s++)
        {
            int s2 = (s + 1) % seg;
            var col = bark * (0.82f + 0.36f * Rand(seed, 2, s, 1));
            tris.Add((lo[s], hi[s], hi[s2], col));
            tris.Add((lo[s], hi[s2], lo[s2], col));
        }

        // срез с годовыми кольцами
        var center = new Vector3(0, H, 0);
        var cut = new Vector3(0.56f, 0.44f, 0.29f);
        float[] f = { 0.34f, 0.66f, 1f };
        var ringCol = new[] { cut * 1.06f, cut * 0.84f, cut * 0.96f };

        for (int s = 0; s < seg; s++)
        {
            int s2 = (s + 1) % seg;
            tris.Add((center, Vector3.Lerp(center, hi[s2], f[0]), Vector3.Lerp(center, hi[s], f[0]), ringCol[0]));
            for (int k = 0; k < f.Length - 1; k++)
            {
                var i1 = Vector3.Lerp(center, hi[s], f[k]);
                var i2 = Vector3.Lerp(center, hi[s2], f[k]);
                var o1 = Vector3.Lerp(center, hi[s], f[k + 1]);
                var o2 = Vector3.Lerp(center, hi[s2], f[k + 1]);
                tris.Add((i1, o2, o1, ringCol[k + 1]));
                tris.Add((i1, i2, o2, ringCol[k + 1]));
            }
        }
        return Faceted(gl, tris, new Vector3(0.34f, 0.40f, 0.22f), 0.18f);
    }

    // ---------- куст ----------

    private static Mesh Bush(GL gl, float R, float H, int seed)
    {
        var tris = new List<(Vector3, Vector3, Vector3, Vector3)>();
        const int blobs = 4;
        for (int b = 0; b < blobs; b++)
        {
            float ang = (b + 0.4f * Rand(seed, b, 0, 1)) / blobs * MathF.Tau;
            float dist = R * 0.34f * Rand(seed, b, 0, 2);
            var c = new Vector3(MathF.Cos(ang) * dist, H * (0.34f + 0.14f * Rand(seed, b, 0, 3)), MathF.Sin(ang) * dist);
            float br = R * (0.52f + 0.20f * Rand(seed, b, 0, 4));
            float bh = H * (0.34f + 0.16f * Rand(seed, b, 0, 5));
            Blob(tris, c, br, bh, R, H, seed, b);
        }
        return Faceted(gl, tris, new Vector3(0.42f, 0.72f, 0.24f), 0.55f);
    }

    private static void Blob(List<(Vector3, Vector3, Vector3, Vector3)> tris,
                             Vector3 c, float rxz, float ry, float R, float H, int seed, int id)
    {
        const int seg = 6, rings = 4;
        var p = new Vector3[rings + 1, seg];
        for (int r = 0; r <= rings; r++)
        {
            float phi = r / (float)rings * MathF.PI;
            float y = c.Y + MathF.Cos(phi) * ry;
            float rr = rxz * MathF.Sin(phi);
            for (int s = 0; s < seg; s++)
            {
                float a = (s + 0.3f * Rand(seed, id, r, s)) / seg * MathF.Tau;
                float j = 0.80f + 0.20f * Rand(seed, id + 7, r, s);
                p[r, s] = Fit(new Vector3(c.X + MathF.Cos(a) * rr * j, y, c.Z + MathF.Sin(a) * rr * j), R, H);
            }
        }

        var leaf = new Vector3(0.13f, 0.26f, 0.12f);
        for (int r = 0; r < rings; r++)
            for (int s = 0; s < seg; s++)
            {
                int s2 = (s + 1) % seg;
                var a = p[r, s]; var b = p[r, s2]; var cc = p[r + 1, s2]; var d = p[r + 1, s];
                var col = leaf * (0.80f + 0.45f * Rand(seed, id + 13, r, s));
                tris.Add((a, d, cc, col));
                tris.Add((a, cc, b, col));
            }
    }

    // ---------- общее ----------

    /// Вписываем вершину в цилиндр коллайдера — силуэт не выходит за hitbox.
    private static Vector3 Fit(Vector3 p, float R, float H)
    {
        var xz = new Vector2(p.X, p.Z);
        float l = xz.Length();
        if (l > R && l > 1e-6f) { xz *= R / l; p.X = xz.X; p.Z = xz.Y; }
        p.Y = Math.Clamp(p.Y, 0f, H);
        return p;
    }

    private static Mesh Faceted(GL gl, List<(Vector3 a, Vector3 b, Vector3 c, Vector3 col)> tris,
                                Vector3 topTint, float topAmount)
    {
        var v = new List<Vertex>(tris.Count * 3);
        var idx = new List<ushort>(tris.Count * 3);
        foreach (var t in tris)
        {
            var n = Vector3.Cross(t.b - t.a, t.c - t.a);
            n = n.LengthSquared() > 1e-12f ? Vector3.Normalize(n) : Vector3.UnitY;
            float up = MathF.Max(0f, n.Y);
            var col = Vector3.Lerp(t.col, topTint, topAmount * up * up);

            ushort s = (ushort)v.Count;
            v.Add(new Vertex { Position = t.a, Normal = n, Color = col, UV = Vector2.Zero });
            v.Add(new Vertex { Position = t.b, Normal = n, Color = col, UV = Vector2.Zero });
            v.Add(new Vertex { Position = t.c, Normal = n, Color = col, UV = Vector2.Zero });
            idx.Add(s); idx.Add((ushort)(s + 1)); idx.Add((ushort)(s + 2));
        }
        return new Mesh(gl, v.ToArray(), idx.ToArray());
    }

    private static float Rand(int seed, int a, int b, int c)
    {
        unchecked
        {
            uint h = (uint)seed * 73856093u ^ (uint)a * 19349663u ^ (uint)b * 83492791u ^ (uint)c * 2654435761u;
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return (h & 0xFFFFu) / 65535f;
        }
    }
}