using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Dibuja los iconos de la interfaz por código (no hay imágenes en el proyecto): formas con borde oscuro, degradado y brillo sobre un
/// cuadro de -1 a 1 (y hacia arriba). Solo cuentas, sin nada de Unity en marcha: se puede probar por fuera. Quien quiera poner
/// dibujos de verdad: <see cref="ItemIcons.Overrides"/>.
/// </summary>
public class IconPainter
{
    public readonly int N;
    public readonly Color[] Px;
    static readonly Color Ink = new Color(0.07f, 0.05f, 0.05f);

    public IconPainter(int n) { N = n; Px = new Color[n * n]; }

    static Color C(float r, float g, float b, float a = 1f) => new Color(r, g, b, a);
    static Vector2 V(float x, float y) => new Vector2(x, y);

    /// <summary>Pinta lo que tiene distancia ≤ 0, de 'top' (arriba) a 'bottom' (abajo de la caja y0-y1), con borde de 'line'.</summary>
    void Shape(Func<Vector2, float> d, Color top, Color bottom, float y0 = -1f, float y1 = 1f, float line = 0.06f)
    {
        float aa = 2.2f / N;
        for (int j = 0; j < N; j++)
            for (int i = 0; i < N; i++)
            {
                var p = V((i + 0.5f) / N * 2f - 1f, (j + 0.5f) / N * 2f - 1f);
                float k = d(p);
                if (k > line + aa) continue;
                int q = j * N + i;
                if (line > 0f) Over(q, Ink, Mathf.Clamp01((line - k) / aa + 0.5f));
                Over(q, Color.Lerp(bottom, top, Mathf.Clamp01((p.y - y0) / Mathf.Max(1e-4f, y1 - y0))), Mathf.Clamp01(0.5f - k / aa));
            }
    }

    void Flat(Func<Vector2, float> d, Color c) => Shape(d, c, c, -1f, 1f, 0f);

    void Glow(Vector2 at, float r, Color c)
    {
        for (int j = 0; j < N; j++)
            for (int i = 0; i < N; i++)
            {
                float k = 1f - (V((i + 0.5f) / N * 2f - 1f, (j + 0.5f) / N * 2f - 1f) - at).magnitude / r;
                if (k > 0f) Over(j * N + i, c, c.a * k * k);
            }
    }

    void Over(int q, Color c, float a)
    {
        a *= c.a >= 1f || a <= 0f ? 1f : c.a;
        if (a <= 0f) return;
        var b = Px[q];
        float o = a + b.a * (1f - a);
        Px[q] = new Color((c.r * a + b.r * b.a * (1f - a)) / o, (c.g * a + b.g * b.a * (1f - a)) / o, (c.b * a + b.b * b.a * (1f - a)) / o, o);
    }

    // ------------------------------------------------------------------ formas

    static Func<Vector2, float> Circle(float x, float y, float r) => p => (p - V(x, y)).magnitude - r;
    static Func<Vector2, float> Oval(float x, float y, float rx, float ry) => p =>
    {
        var q = V((p.x - x) / rx, (p.y - y) / ry);
        return (q.magnitude - 1f) * Mathf.Min(rx, ry);
    };
    static Func<Vector2, float> Seg(float x0, float y0, float x1, float y1, float r) => p =>
    {
        Vector2 a = V(x0, y0), b = V(x1, y1) - a, q = p - a;
        return (q - b * Mathf.Clamp01(Vector2.Dot(q, b) / Mathf.Max(1e-6f, b.sqrMagnitude))).magnitude - r;
    };
    static Func<Vector2, float> Poly(params float[] xy) => p =>
    {
        int n = xy.Length / 2;
        float d = float.MaxValue;
        bool inside = false;
        for (int i = 0, j = n - 1; i < n; j = i++)
        {
            Vector2 a = V(xy[i * 2], xy[i * 2 + 1]), b = V(xy[j * 2], xy[j * 2 + 1]), e = b - a, w = p - a;
            d = Mathf.Min(d, (w - e * Mathf.Clamp01(Vector2.Dot(w, e) / Mathf.Max(1e-6f, e.sqrMagnitude))).sqrMagnitude);
            if (a.y > p.y != b.y > p.y && p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x) inside = !inside;
        }
        return (inside ? -1f : 1f) * Mathf.Sqrt(d);
    };
    static Func<Vector2, float> Any(params Func<Vector2, float>[] f) => p => { float d = float.MaxValue; foreach (var g in f) d = Mathf.Min(d, g(p)); return d; };
    static Func<Vector2, float> Both(Func<Vector2, float> a, Func<Vector2, float> b) => p => Mathf.Max(a(p), b(p));
    static Func<Vector2, float> Less(Func<Vector2, float> a, Func<Vector2, float> b) => p => Mathf.Max(a(p), -b(p));
    static Func<Vector2, float> Ring(float x, float y, float r, float w) => p => Mathf.Abs((p - V(x, y)).magnitude - r) - w;

    // ------------------------------------------------------------------ dibujos

    /// <summary>Dibuja el icono 'id'. False si no hay dibujo para él (sale una caja).</summary>
    public bool Draw(string id)
    {
        switch (id)
        {
            case "gold": Gold(); return true;
            case "gem": Gem(); return true;
            case "potion": Potion(); return true;
            case "crown": Crown(); return true;
            case "sword": Sword(); return true;
            case "staff": Staff(); return true;
            case "key": KeyIcon(); return true;
            case "coin": Coin(0f, 0f, 0.8f); return true;
            case "weight": Weight(); return true;
            case "bag": Sack(false); return true;
            case "torch_lit": Torch(2); return true;
            case "torch_ember": Torch(1); return true;
            case "torch_out": Torch(0); return true;
            case "hand": Fist(); return true;
            default: Crate(); return false;
        }
    }

    void Coin(float x, float y, float r)
    {
        Shape(Circle(x, y, r), C(1f, 0.86f, 0.4f), C(0.85f, 0.52f, 0.12f), y - r, y + r);
        Flat(Ring(x, y, r * 0.74f, r * 0.06f), C(0.62f, 0.36f, 0.08f));
        Flat(Poly(x, y + r * 0.42f, x + r * 0.3f, y, x, y - r * 0.42f, x - r * 0.3f, y), C(0.66f, 0.39f, 0.08f));
        Flat(Seg(x - r * 0.5f, y + r * 0.62f, x - r * 0.2f, y + r * 0.78f, r * 0.05f), C(1f, 0.98f, 0.8f, 0.9f));
    }

    void Sack(bool full)
    {
        Color a = C(0.68f, 0.47f, 0.28f), b = C(0.36f, 0.22f, 0.12f);
        Shape(Poly(-0.34f, 0.86f, -0.12f, 0.74f, 0.05f, 0.9f, 0.2f, 0.74f, 0.4f, 0.84f, 0.2f, 0.42f, -0.2f, 0.42f), a, b, 0.2f, 0.9f);
        Shape(Any(Oval(0f, -0.24f, 0.76f, 0.62f), Poly(-0.2f, 0.45f, 0.2f, 0.45f, 0.5f, 0f, -0.5f, 0f)), a, b, -0.86f, 0.45f);
        Shape(Seg(-0.24f, 0.4f, 0.24f, 0.4f, 0.075f), C(0.95f, 0.75f, 0.35f), C(0.7f, 0.45f, 0.15f), 0.3f, 0.5f, 0.045f);
        Flat(Seg(-0.5f, -0.06f, -0.34f, 0.12f, 0.045f), C(1f, 0.85f, 0.65f, 0.5f));
        if (full) return;
        Flat(Seg(0.3f, -0.62f, 0.52f, -0.4f, 0.03f), C(0.2f, 0.12f, 0.07f, 0.6f));
        Flat(Seg(-0.1f, 0.2f, -0.16f, -0.05f, 0.025f), C(0.2f, 0.12f, 0.07f, 0.5f));
    }

    void Gold()
    {
        Sack(true);
        Coin(-0.42f, -0.62f, 0.27f);
        Coin(0.5f, -0.6f, 0.3f);
        Coin(0.05f, -0.68f, 0.28f);
    }

    void Gem()
    {
        Shape(Poly(-0.5f, 0.55f, 0.5f, 0.55f, 0.86f, 0.14f, 0f, -0.8f, -0.86f, 0.14f), C(0.35f, 0.95f, 0.95f), C(0.05f, 0.35f, 0.6f), -0.8f, 0.55f);
        Flat(Poly(-0.5f, 0.55f, -0.3f, 0.14f, -0.86f, 0.14f), C(0.65f, 1f, 1f, 0.85f));
        Flat(Poly(-0.5f, 0.55f, 0f, 0.55f, -0.3f, 0.14f), C(0.3f, 0.8f, 0.9f));
        Flat(Poly(0f, 0.55f, 0.3f, 0.14f, -0.3f, 0.14f), C(0.8f, 1f, 1f));
        Flat(Poly(0f, 0.55f, 0.5f, 0.55f, 0.3f, 0.14f), C(0.25f, 0.72f, 0.88f));
        Flat(Poly(0.5f, 0.55f, 0.86f, 0.14f, 0.3f, 0.14f), C(0.12f, 0.5f, 0.75f));
        Flat(Poly(-0.86f, 0.14f, -0.3f, 0.14f, 0f, -0.8f), C(0.2f, 0.7f, 0.85f));
        Flat(Poly(-0.3f, 0.14f, 0.3f, 0.14f, 0f, -0.8f), C(0.4f, 0.88f, 0.95f));
        Flat(Poly(0.3f, 0.14f, 0.86f, 0.14f, 0f, -0.8f), C(0.06f, 0.36f, 0.6f));
    }

    void Potion()
    {
        Shape(Any(Circle(0f, -0.28f, 0.56f), Poly(-0.17f, 0.5f, 0.17f, 0.5f, 0.17f, 0f, -0.17f, 0f)), C(0.72f, 0.82f, 0.86f), C(0.35f, 0.45f, 0.52f), -0.8f, 0.5f);
        Shape(Both(Circle(0f, -0.28f, 0.47f), p => p.y + 0.12f), C(1f, 0.3f, 0.3f), C(0.55f, 0.03f, 0.1f), -0.75f, -0.1f, 0f);
        Flat(Oval(0f, -0.12f, 0.43f, 0.07f), C(1f, 0.52f, 0.48f));
        Flat(Circle(0.12f, -0.4f, 0.06f), C(1f, 0.65f, 0.6f, 0.8f));
        Flat(Circle(-0.1f, -0.55f, 0.04f), C(1f, 0.65f, 0.6f, 0.8f));
        Shape(Seg(-0.2f, 0.5f, 0.2f, 0.5f, 0.07f), C(0.85f, 0.92f, 0.95f), C(0.5f, 0.6f, 0.66f), 0.4f, 0.58f, 0.045f);
        Shape(Poly(-0.14f, 0.86f, 0.14f, 0.86f, 0.12f, 0.58f, -0.12f, 0.58f), C(0.8f, 0.58f, 0.36f), C(0.5f, 0.32f, 0.18f), 0.58f, 0.86f, 0.045f);
        Flat(Seg(-0.34f, -0.08f, -0.4f, -0.34f, 0.045f), C(1f, 1f, 1f, 0.75f));
    }

    void Crown()
    {
        Shape(Poly(-0.72f, -0.5f, 0.72f, -0.5f, 0.86f, 0.42f, 0.42f, 0.02f, 0f, 0.66f, -0.42f, 0.02f, -0.86f, 0.42f), C(1f, 0.88f, 0.42f), C(0.8f, 0.46f, 0.1f), -0.5f, 0.6f);
        Shape(Seg(-0.7f, -0.52f, 0.7f, -0.52f, 0.11f), C(1f, 0.82f, 0.35f), C(0.7f, 0.4f, 0.08f), -0.64f, -0.4f, 0.05f);
        foreach (float x in new[] { -0.86f, 0f, 0.86f }) Shape(Circle(x, x == 0f ? 0.7f : 0.46f, 0.11f), C(1f, 0.95f, 0.7f), C(0.9f, 0.6f, 0.2f), 0.3f, 0.8f, 0.045f);
        Shape(Poly(0f, 0.12f, 0.15f, -0.1f, 0f, -0.32f, -0.15f, -0.1f), C(1f, 0.35f, 0.35f), C(0.6f, 0.03f, 0.1f), -0.32f, 0.12f, 0.035f);
        foreach (float x in new[] { -0.45f, 0.45f }) Shape(Circle(x, -0.2f, 0.09f), C(0.4f, 0.85f, 1f), C(0.1f, 0.35f, 0.7f), -0.3f, -0.1f, 0.035f);
    }

    void Sword()
    {
        Shape(Poly(0.86f, 0.86f, 0.56f, 0.78f, -0.36f, -0.14f, -0.14f, -0.36f, 0.78f, 0.56f), C(0.95f, 0.97f, 1f), C(0.55f, 0.6f, 0.68f), -0.36f, 0.86f);
        Flat(Poly(0.86f, 0.86f, -0.25f, -0.25f, -0.14f, -0.36f, 0.78f, 0.56f), C(0.48f, 0.53f, 0.62f, 0.75f));
        Shape(Seg(-0.36f, -0.36f, -0.7f, -0.7f, 0.085f), C(0.55f, 0.3f, 0.16f), C(0.3f, 0.15f, 0.08f), -0.8f, -0.3f, 0.05f);
        Shape(Seg(-0.58f, -0.04f, -0.04f, -0.58f, 0.085f), C(1f, 0.82f, 0.38f), C(0.72f, 0.42f, 0.1f), -0.6f, 0f, 0.05f);
        Shape(Circle(-0.76f, -0.76f, 0.13f), C(1f, 0.82f, 0.38f), C(0.72f, 0.42f, 0.1f), -0.9f, -0.6f, 0.05f);
    }

    void Staff()
    {
        Glow(V(0.46f, 0.5f), 0.55f, C(0.45f, 0.75f, 1f, 0.55f));
        Shape(Seg(-0.76f, -0.82f, 0.3f, 0.3f, 0.075f), C(0.66f, 0.42f, 0.24f), C(0.32f, 0.18f, 0.1f), -0.8f, 0.4f);
        Shape(Any(Seg(0.26f, 0.26f, 0.16f, 0.62f, 0.055f), Seg(0.26f, 0.26f, 0.6f, 0.16f, 0.055f), Seg(0.16f, 0.62f, 0.3f, 0.8f, 0.045f), Seg(0.6f, 0.16f, 0.8f, 0.3f, 0.045f)),
              C(0.66f, 0.42f, 0.24f), C(0.36f, 0.2f, 0.11f), 0.1f, 0.8f, 0.05f);
        Shape(Circle(0.48f, 0.5f, 0.23f), C(0.7f, 0.92f, 1f), C(0.12f, 0.35f, 0.85f), 0.26f, 0.72f, 0.045f);
        Flat(Circle(0.41f, 0.59f, 0.06f), C(1f, 1f, 1f, 0.9f));
    }

    void KeyIcon()
    {
        Color a = C(0.8f, 0.8f, 0.84f), b = C(0.4f, 0.4f, 0.46f);
        Shape(Any(Ring(-0.4f, 0.4f, 0.27f, 0.09f), Seg(-0.2f, 0.2f, 0.68f, -0.68f, 0.08f), Seg(0.42f, -0.42f, 0.62f, -0.22f, 0.07f), Seg(0.64f, -0.64f, 0.84f, -0.44f, 0.07f)), a, b, -0.7f, 0.7f);
    }

    void Weight()
    {
        Shape(Ring(0f, 0.52f, 0.2f, 0.07f), C(0.75f, 0.75f, 0.78f), C(0.45f, 0.45f, 0.5f), 0.25f, 0.8f);
        Shape(Poly(-0.42f, 0.34f, 0.42f, 0.34f, 0.76f, -0.72f, -0.76f, -0.72f), C(0.68f, 0.68f, 0.72f), C(0.3f, 0.3f, 0.35f), -0.72f, 0.34f);
        Flat(Seg(-0.38f, 0.2f, -0.6f, -0.52f, 0.035f), C(1f, 1f, 1f, 0.4f));
    }

    void Crate()
    {
        Shape(Poly(-0.7f, 0.6f, 0.7f, 0.6f, 0.7f, -0.7f, -0.7f, -0.7f), C(0.68f, 0.48f, 0.28f), C(0.38f, 0.23f, 0.12f), -0.7f, 0.6f);
        Flat(Any(Seg(-0.62f, 0.18f, 0.62f, 0.18f, 0.03f), Seg(-0.62f, -0.28f, 0.62f, -0.28f, 0.03f)), C(0.2f, 0.11f, 0.06f));
        Shape(Seg(-0.54f, -0.54f, 0.54f, 0.44f, 0.07f), C(0.75f, 0.55f, 0.34f), C(0.45f, 0.28f, 0.15f), -0.6f, 0.6f, 0.04f);
    }

    void Fist()
    {
        Color a = C(0.86f, 0.66f, 0.52f), b = C(0.5f, 0.32f, 0.24f);
        Shape(Any(Seg(-0.3f, -0.25f, 0.3f, -0.25f, 0.34f), Seg(-0.05f, -0.5f, 0.05f, -0.8f, 0.24f)), a, b, -0.9f, 0.3f);
        for (int i = 0; i < 4; i++) Shape(Seg(-0.42f + i * 0.28f, 0.2f, -0.42f + i * 0.28f, -0.1f, 0.125f), a, b, -0.4f, 0.4f, 0.04f);
        Shape(Seg(-0.5f, -0.22f, 0.02f, -0.3f, 0.125f), a, b, -0.6f, 0f, 0.04f);
    }

    /// <summary>2 = ardiendo, 1 = brasa, 0 = apagada.</summary>
    void Torch(int state)
    {
        if (state == 2) Glow(V(0f, 0.3f), 0.95f, C(1f, 0.5f, 0.1f, 0.6f));
        if (state == 1) Glow(V(0f, 0.08f), 0.6f, C(1f, 0.25f, 0.05f, 0.55f));
        Shape(Poly(-0.12f, -0.05f, 0.12f, -0.05f, 0.075f, -0.9f, -0.075f, -0.9f), C(0.62f, 0.4f, 0.22f), C(0.3f, 0.17f, 0.09f), -0.9f, 0f);
        if (state == 2)
        {
            Shape(Any(Circle(0f, 0.18f, 0.33f), Poly(-0.325f, 0.24f, -0.3f, 0.62f, -0.13f, 0.46f, 0.04f, 0.94f, 0.17f, 0.52f, 0.3f, 0.66f, 0.325f, 0.24f)),
                  C(1f, 0.55f, 0.12f), C(0.95f, 0.25f, 0.05f), -0.1f, 0.9f, 0.05f);
            Flat(Any(Circle(0f, 0.14f, 0.21f), Poly(-0.2f, 0.18f, 0.02f, 0.62f, 0.2f, 0.18f)), C(1f, 0.82f, 0.25f));
            Flat(Any(Circle(0f, 0.08f, 0.11f), Poly(-0.1f, 0.1f, 0f, 0.34f, 0.1f, 0.1f)), C(1f, 0.98f, 0.8f));
        }
        Shape(Poly(-0.2f, 0.1f, 0.2f, 0.1f, 0.14f, -0.22f, -0.14f, -0.22f), C(0.5f, 0.46f, 0.44f), C(0.22f, 0.2f, 0.2f), -0.22f, 0.1f, 0.05f);
        if (state == 2) return;
        Shape(Oval(0f, 0.16f, 0.2f, 0.15f), state == 1 ? C(1f, 0.55f, 0.2f) : C(0.3f, 0.28f, 0.28f), state == 1 ? C(0.75f, 0.1f, 0.02f) : C(0.12f, 0.11f, 0.11f), 0f, 0.3f, 0.05f);
        Color smoke = C(0.7f, 0.7f, 0.72f, state == 1 ? 0.35f : 0.18f);
        Flat(Any(Seg(0f, 0.42f, 0.1f, 0.56f, 0.035f), Seg(0.1f, 0.56f, 0.0f, 0.72f, 0.03f), Seg(0f, 0.72f, 0.08f, 0.86f, 0.022f)), smoke);
    }

    /// <summary>Pergamino con el dibujo de su hechizo ('lines': trazos de (x0,y0) a (x1,y1) en un cuadro de -1 a 1).</summary>
    public void Scroll(IEnumerable<Vector4> lines, Color ink)
    {
        Color p1 = C(0.96f, 0.88f, 0.68f), p0 = C(0.74f, 0.6f, 0.38f);
        Shape(Poly(-0.6f, 0.68f, 0.6f, 0.68f, 0.6f, -0.68f, -0.6f, -0.68f), p1, p0, -0.7f, 0.7f);
        foreach (float y in new[] { 0.72f, -0.72f })
        {
            Shape(Seg(-0.78f, y, 0.78f, y, 0.06f), C(0.6f, 0.36f, 0.18f), C(0.34f, 0.18f, 0.08f), y - 0.06f, y + 0.06f, 0.05f);
            Shape(Seg(-0.58f, y, 0.58f, y, 0.115f), p1, p0, y - 0.11f, y + 0.11f, 0.04f);
        }
        var dark = Color.Lerp(ink, Color.black, 0.62f);
        dark.a = 1f;
        var bright = Color.Lerp(ink, Color.black, 0.12f);
        bright.a = 1f;
        var f = new List<Func<Vector2, float>>();
        foreach (var l in lines) f.Add(Seg(l.x * 0.42f, l.y * 0.42f, l.z * 0.42f, l.w * 0.42f, 0f));
        if (f.Count == 0) return;
        var g = Any(f.ToArray());
        Flat(p => g(p) - 0.095f, dark);
        Flat(p => g(p) - 0.05f, bright);
    }
}
