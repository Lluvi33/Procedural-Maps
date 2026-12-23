using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Taller de muebles: junta tablas con los cantos rebajados y piezas torneadas en una sola malla por material, con la veta a lo
/// largo de cada tabla (2026-12-23, el usuario: "el mobiliario está muy mal hecho"; antes eran cubos de Unity de color liso).
/// Se usa una vez por plantilla; las copias comparten la malla.
/// </summary>
public class FurnitureMesh
{
    class Data { public readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>(); public readonly List<Vector2> uv = new List<Vector2>(); public readonly List<int> t = new List<int>(); }

    readonly Dictionary<Material, Data> _parts = new Dictionary<Material, Data>();
    readonly List<Material> _order = new List<Material>();
    readonly Transform _root;
    int _count;

    public FurnitureMesh(Transform root) { _root = root; }

    Data Of(Material m)
    {
        if (!_parts.TryGetValue(m, out var d)) { _parts[m] = d = new Data(); _order.Add(m); }
        return d;
    }

    /// <summary>Tabla de cantos rebajados. 'solid' = choca.</summary>
    public FurnitureMesh Box(Vector3 center, Vector3 size, Material mat, bool solid = false, Vector3 euler = default, float bevel = 0.008f)
    {
        var d = Of(mat);
        var q = Quaternion.Euler(euler);
        var h = size * 0.5f;
        float b = Mathf.Min(bevel, Mathf.Min(h.x, Mathf.Min(h.y, h.z)) * 0.6f);
        int grain = size.x >= size.y && size.x >= size.z ? 0 : size.y >= size.z ? 1 : 2;
        _count++;
        var shift = new Vector2(_count * 0.37f % 1f * 3f, _count * 0.61f % 1f * 3f);   // cada tabla, otro trozo de madera

        void Face(Vector3 outward, params Vector3[] p)
        {
            var nrm = Unit(Vector3.Cross(p[1] - p[0], p[2] - p[0]));
            bool flip = Vector3.Dot(nrm, outward) < 0f;
            if (flip) nrm = -nrm;
            int across = grain == 0 ? (Mathf.Abs(outward.y) > Mathf.Abs(outward.z) ? 2 : 1) : grain == 1 ? (Mathf.Abs(outward.x) > Mathf.Abs(outward.z) ? 2 : 0) : (Mathf.Abs(outward.y) > Mathf.Abs(outward.x) ? 0 : 1);
            // La testa (corte de la tabla): las otras dos medidas; con la de la veta, la textura no tenía superficie.
            float og = Mathf.Abs(outward[grain]);
            int along = grain;
            if (og > Mathf.Abs(outward[(grain + 1) % 3]) && og > Mathf.Abs(outward[(grain + 2) % 3])) { along = (grain + 1) % 3; across = (grain + 2) % 3; }
            int i0 = d.v.Count;
            foreach (var x in p)
            {
                d.v.Add(center + q * x);
                d.n.Add(q * nrm);
                d.uv.Add(new Vector2(x[along], x[across]) + shift);
            }
            for (int i = 1; i < p.Length - 1; i++)
            {
                d.t.Add(i0);
                d.t.Add(i0 + (flip ? i + 1 : i));
                d.t.Add(i0 + (flip ? i : i + 1));
            }
        }

        Vector3 At(int a, float va, int u, float vu, int w, float vw) { var r = Vector3.zero; r[a] = va; r[u] = vu; r[w] = vw; return r; }
        for (int a = 0; a < 3; a++)
        {
            int u = (a + 1) % 3, w = (a + 2) % 3;
            float hu = h[u] - b, hw = h[w] - b;
            foreach (float s in Signs)
            {
                Face(At(a, s, u, 0f, w, 0f), At(a, s * h[a], u, -hu, w, -hw), At(a, s * h[a], u, hu, w, -hw), At(a, s * h[a], u, hu, w, hw), At(a, s * h[a], u, -hu, w, hw));
                // Canto entre esta cara y la de 'u'.
                foreach (float s2 in Signs)
                    Face(At(a, s, u, s2, w, 0f), At(a, s * h[a], u, s2 * hu, w, -hw), At(a, s * (h[a] - b), u, s2 * h[u], w, -hw),
                         At(a, s * (h[a] - b), u, s2 * h[u], w, hw), At(a, s * h[a], u, s2 * hu, w, hw));
            }
        }
        foreach (float x in Signs) foreach (float y in Signs) foreach (float z in Signs)
            Face(new Vector3(x, y, z), new Vector3(x * h.x, y * (h.y - b), z * (h.z - b)), new Vector3(x * (h.x - b), y * h.y, z * (h.z - b)), new Vector3(x * (h.x - b), y * (h.y - b), z * h.z));
        if (solid) Solid(center, size, euler);
        return this;
    }

    static readonly float[] Signs = { -1f, 1f };

    /// <summary>
    /// Longitud 1 sin el mínimo de <c>Vector3.normalized</c>, que da cero por debajo de 0,00001: los cantos de 1-3 mm (tiradores, papeles,
    /// lamas) se quedaban sin normal, la luz salía inválida (NaN) y el bloom lo convertía en un destello (2026-12-23).
    /// </summary>
    static Vector3 Unit(Vector3 v)
    {
        float m = Mathf.Max(Mathf.Abs(v.x), Mathf.Max(Mathf.Abs(v.y), Mathf.Abs(v.z)));
        if (m <= 0f) return Vector3.up;
        v = v / m;
        return v / Mathf.Sqrt(v.x * v.x + v.y * v.y + v.z * v.z);
    }

    /// <summary>Solo el choque.</summary>
    public FurnitureMesh Solid(Vector3 center, Vector3 size, Vector3 euler = default)
    {
        var at = _root;
        if (euler != default)
        {
            at = new GameObject("Solid").transform;
            at.SetParent(_root, false);
            at.localPosition = center;
            at.localRotation = Quaternion.Euler(euler);
            center = Vector3.zero;
        }
        var c = at.gameObject.AddComponent<BoxCollider>();
        c.center = center;
        c.size = size;
        return this;
    }

    /// <summary>Pieza torneada: perfil (radio, altura) de abajo arriba. 'squash' aplasta en x/z (sacos).</summary>
    public FurnitureMesh Turned(Vector3 at, Material mat, int sides, Vector3 euler, Vector2 squash, params (float r, float y)[] profile)
    {
        var d = Of(mat);
        var q = Quaternion.Euler(euler);
        _count++;
        float shift = _count * 0.37f % 1f * 3f;
        for (int k = 0; k < profile.Length - 1; k++)
        {
            var (r0, y0) = profile[k];
            var (r1, y1) = profile[k + 1];
            int i0 = d.v.Count;
            bool lid = Mathf.Abs(y1 - y0) < Mathf.Abs(r1 - r0);   // tapa: la textura, desde arriba
            for (int s = 0; s <= sides; s++)
            {
                float a = s * Mathf.PI * 2f / sides, c = Mathf.Cos(a), z = Mathf.Sin(a);
                var nrm = Unit(new Vector3(c * (y1 - y0) / squash.x, r0 - r1, z * (y1 - y0) / squash.y));
                foreach (var (r, y) in new[] { (r0, y0), (r1, y1) })
                {
                    d.v.Add(at + q * new Vector3(c * r * squash.x, y, z * r * squash.y));
                    d.n.Add(q * nrm);
                    d.uv.Add(lid ? new Vector2(c * r + shift, z * r) : new Vector2(y + shift, a * Mathf.Max(r0, r1)));
                }
            }
            for (int s = 0; s < sides; s++)
            {
                int i = i0 + s * 2;
                if (r0 > 0f) { d.t.Add(i); d.t.Add(i + 1); d.t.Add(i + 2); }   // en la punta, un solo triángulo
                if (r1 > 0f) { d.t.Add(i + 1); d.t.Add(i + 3); d.t.Add(i + 2); }
            }
        }
        return this;
    }

    public FurnitureMesh Turned(Vector3 at, Material mat, int sides, params (float r, float y)[] profile) => Turned(at, mat, sides, default, Vector2.one, profile);

    /// <summary>Pata torneada de mesa, de 'height' de alto.</summary>
    public FurnitureMesh Leg(Vector3 foot, float height, float r, Material mat)
    {
        Box(foot + Vector3.up * (height - 0.07f), new Vector3(r * 2.1f, 0.14f, r * 2.1f), mat);
        return Turned(foot, mat, 10, (0f, 0f), (r * 0.7f, 0f), (r * 0.85f, 0.03f), (r * 0.55f, 0.07f), (r * 0.7f, height * 0.3f), (r, height * 0.6f),
                      (r * 0.6f, height - 0.2f), (r * 0.95f, height - 0.16f), (r * 0.95f, height - 0.13f));
    }

    /// <summary>Tirador de argolla en una cara que mira a +Z.</summary>
    public FurnitureMesh Ring(Vector3 at, Material iron)
    {
        Box(at, new Vector3(0.05f, 0.05f, 0.008f), iron, false, new Vector3(0f, 0f, 45f), 0.002f);
        for (int i = 0; i < 8; i++)
        {
            float a = (i + 0.5f) * 45f * Mathf.Deg2Rad;
            Box(at + new Vector3(Mathf.Sin(a) * 0.03f, -0.032f + Mathf.Cos(a) * 0.03f, 0.014f), new Vector3(0.026f, 0.009f, 0.009f), iron, false, new Vector3(0f, 0f, -a * Mathf.Rad2Deg), 0.002f);
        }
        return this;
    }

    /// <summary>Crea la malla (una por material).</summary>
    public void Build()
    {
        foreach (var m in _order)
        {
            var d = _parts[m];
            var mesh = new Mesh { name = _root.name + "_" + m.name };
            if (d.v.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(d.v);
            mesh.SetNormals(d.n);
            mesh.SetUVs(0, d.uv);
            mesh.SetTriangles(d.t, 0);
            mesh.RecalculateBounds();
            mesh.SetTangents(Tangents(d));
            var go = new GameObject(m.name);
            go.transform.SetParent(_root, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = m;
        }
    }

    /// <summary>Tangentes para el relieve, siempre válidas (las piezas diminutas también).</summary>
    static List<Vector4> Tangents(Data d)
    {
        int n = d.v.Count;
        var tu = new Vector3[n];
        var tv = new Vector3[n];
        for (int i = 0; i < d.t.Count; i += 3)
        {
            int a = d.t[i], b = d.t[i + 1], c = d.t[i + 2];
            Vector3 e1 = d.v[b] - d.v[a], e2 = d.v[c] - d.v[a];
            Vector2 u1 = d.uv[b] - d.uv[a], u2 = d.uv[c] - d.uv[a];
            float sign = u1.x * u2.y - u2.x * u1.y < 0f ? -1f : 1f;
            Vector3 du = (e1 * u2.y - e2 * u1.y) * sign, dv = (e2 * u1.x - e1 * u2.x) * sign;
            foreach (int k in new[] { a, b, c }) { tu[k] += du; tv[k] += dv; }
        }
        var list = new List<Vector4>(n);
        for (int i = 0; i < n; i++)
        {
            var nrm = d.n[i];
            var t = tu[i] - nrm * Vector3.Dot(nrm, tu[i]);
            if (t.x == 0f && t.y == 0f && t.z == 0f) t = Vector3.Cross(nrm, Mathf.Abs(nrm.y) < 0.9f ? Vector3.up : Vector3.right);
            t = Unit(t);
            t = Unit(t - nrm * Vector3.Dot(nrm, t));
            list.Add(new Vector4(t.x, t.y, t.z, Vector3.Dot(Vector3.Cross(nrm, t), tv[i]) < 0f ? -1f : 1f));
        }
        return list;
    }

    // ------------------------------------------------------------------ materiales

    static Texture2D _wood, _woodNormal, _weave, _weaveNormal;

    /// <summary>Copia de 'src' con veta de madera (o trama de tela). El nombre dice de qué es (<see cref="Matter"/>).</summary>
    public static Material Textured(Material src, string name, Color c, bool cloth = false)
    {
        if (src == null) return null;
        if (_wood == null) { Make(false, out _wood, out _woodNormal); Make(true, out _weave, out _weaveNormal); }
        var m = RoomArea.Tint(src, c);
        m.name = name;
        if (m.HasProperty("_BaseMap")) { m.SetTexture("_BaseMap", cloth ? _weave : _wood); m.SetTextureScale("_BaseMap", cloth ? new Vector2(3f, 3f) : new Vector2(0.8f, 1.6f)); }
        if (m.HasProperty("_BumpMap")) { m.SetTexture("_BumpMap", cloth ? _weaveNormal : _woodNormal); m.EnableKeyword("_NORMALMAP"); }
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", cloth ? 0.02f : 0.22f);
        return m;
    }

    /// <summary>Liso (barro, cera, hierro).</summary>
    public static Material Plain(Material src, string name, Color c, float smooth, float glow = 0f)
    {
        if (src == null) return null;
        var m = RoomArea.Tint(src, c, glow);
        m.name = name;
        if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", null);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
        if (m.HasProperty("_Metallic") && name.Contains("Iron")) m.SetFloat("_Metallic", 0.55f);
        return m;
    }

    static void Make(bool cloth, out Texture2D color, out Texture2D normal)
    {
        const int n = 256;
        var h = new float[n, n];
        var col = new Color[n * n];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float u = x / (float)n, v = y / (float)n, value;
                if (cloth)
                {
                    float w = Mathf.Sin(u * Mathf.PI * 128f) * Mathf.Sin(v * Mathf.PI * 128f);
                    h[x, y] = w * 0.25f + 0.5f * Mathf.PerlinNoise(u * 9f, v * 9f);
                    value = 0.78f + 0.1f * w + 0.22f * (Mathf.PerlinNoise(u * 6f + 5f, v * 6f) - 0.5f);
                }
                else
                {
                    // Veta larga y ondulada, poros finos y juntas más oscuras.
                    float bend = Mathf.PerlinNoise(u * 2.2f, v * 3f) * 0.35f;
                    float rings = Mathf.Sin((v + bend) * 58f) * 0.5f + 0.5f;
                    float pores = Mathf.PerlinNoise(u * 7f + 3f, v * 95f);
                    float broad = Mathf.PerlinNoise(u * 1.5f + 9f, v * 7f);
                    h[x, y] = pores * 0.7f + rings * 0.3f;
                    value = 0.55f + 0.16f * rings + 0.24f * pores + 0.3f * (broad - 0.3f);
                }
                value = Mathf.Clamp01(value);
                col[y * n + x] = new Color(value, value * 0.985f, value * 0.96f, 1f);
            }
        color = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = cloth ? "FurnitureCloth" : "FurnitureWood", wrapMode = TextureWrapMode.Mirror, anisoLevel = 4 };
        color.SetPixels(col);
        color.Apply(true, true);
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = h[Mathf.Min(n - 1, x + 1), y] - h[Mathf.Max(0, x - 1), y], dy = h[x, Mathf.Min(n - 1, y + 1)] - h[x, Mathf.Max(0, y - 1)];
                var nrm = new Vector3(-dx * 1.6f, -dy * 1.6f, 1f).normalized;
                col[y * n + x] = new Color(nrm.x * 0.5f + 0.5f, nrm.y * 0.5f + 0.5f, nrm.z * 0.5f + 0.5f, 1f);
            }
        normal = new Texture2D(n, n, TextureFormat.RGBA32, true, true) { name = color.name + "_N", wrapMode = TextureWrapMode.Mirror, anisoLevel = 4 };
        normal.SetPixels(col);
        normal.Apply(true, true);
    }
}
