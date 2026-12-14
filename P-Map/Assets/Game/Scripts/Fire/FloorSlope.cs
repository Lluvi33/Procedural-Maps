using System.Collections.Generic;
using ProcGen;
using UnityEngine;

/// <summary>
/// Pendiente "invisible" del suelo para los líquidos. El suelo de los módulos es plano, pero un suelo real no.
/// Es una altura (un campo): el líquido baja siempre por su pendiente, así que nunca da vueltas sobre sí mismo.
/// - cada módulo tiene un punto bajo hacia el que corre lo derramado (por defecto un sitio al azar;
///   los objetos que atraen el aceite, como los barriles, pueden ser ese punto);
/// - y una inclinación general (para lo que cae justo al lado del punto bajo);
/// - encima, irregularidades suaves (ruido) más flojas que la pendiente: hacen serpentear sin crear hoyos.
/// Determinista: todo sale de la semilla del mapa (mismo mapa = mismos regueros en host y clientes).
/// </summary>
public static class FloorSlope
{
    /// <summary>Pendiente hacia el punto bajo (m por m). Un suelo real: 2-5 %.</summary>
    public static float pull = 0.035f;
    /// <summary>Inclinación general del módulo (m por m).</summary>
    public static float tilt = 0.03f;
    public static float bumps = 0.03f;
    public static float fineBumps = 0.008f;
    /// <summary>Rugosidad fina (m): baches de pocos mm a 10-20 cm. Hace los bordes irregulares y las islas secas.</summary>
    public static float roughness = 0.004f;

    /// <summary>Solo para tests: un punto bajo fijo para todo.</summary>
    public static Vector3? TestLowPoint;
    /// <summary>Solo para tests: inclinación general fija (dirección hacia la que baja).</summary>
    public static Vector3? TestTilt;

    static MapBuilder _b;
    static int _seed;
    static readonly Dictionary<int, Vector3> Low = new Dictionary<int, Vector3>();
    static readonly HashSet<int> Manual = new HashSet<int>();
    static Vector2 _o1, _o2;

    /// <summary>Prepara la pendiente del mapa recién generado.</summary>
    public static void Configure(MapBuilder b)
    {
        _b = b;
        _seed = b != null && b.CurrentLayout != null ? b.CurrentLayout.seed : 0;
        Low.Clear();
        Manual.Clear();
        var rng = new PcgRandom(PcgRandom.Mix(_seed, 7000));
        _o1 = new Vector2(rng.Range(10000) * 0.0137f, rng.Range(10000) * 0.0173f);
        _o2 = new Vector2(rng.Range(10000) * 0.0191f, rng.Range(10000) * 0.0119f);
    }

    /// <summary>Hace de 'pos' el punto bajo del módulo (si nadie lo había fijado ya). Devuelve si lo fijó.</summary>
    public static bool TrySetLowPoint(int module, Vector3 pos)
    {
        if (module < 0 || Manual.Contains(module)) return false;
        Manual.Add(module);
        Low[module] = pos;
        return true;
    }

    public static Vector3? LowPointOf(int module)
    {
        if (module < 0 || _b == null || _b.CurrentLayout == null || module >= _b.CurrentLayout.modules.Count) return null;
        if (Low.TryGetValue(module, out var p)) return p;
        // Por defecto: un sitio al azar del módulo (determinista).
        var rng = new PcgRandom(PcgRandom.Mix(_seed, 7100 + module));
        var pm = _b.CurrentLayout.modules[module];
        var cells = _b.Shapes[pm.def].cells;
        var cell = pm.cell + ProcGrid.Rotate(cells[rng.Range(cells.Length)], pm.rot);
        var local = ProcGrid.CellToLocal(cell) + new Vector3(rng.Range(-20, 21) / 100f, 0f, rng.Range(-20, 21) / 100f);   // dentro de su celda de 0,5 m
        p = _b.transform.TransformPoint(local);
        Low[module] = p;
        return p;
    }

    /// <summary>Hacia dónde baja el suelo de un módulo en general (horizontal, unitario).</summary>
    public static Vector3 TiltOf(Vector3 p)
    {
        if (TestTilt.HasValue) return TestTilt.Value.normalized;
        int m = _b != null ? _b.ModuleIndexAt(p) : -1;
        var rng = new PcgRandom(PcgRandom.Mix(_seed, 7200 + Mathf.Max(0, m)));
        float a = rng.Range(3600) * 0.1f * Mathf.Deg2Rad;
        return new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
    }

    /// <summary>Distancia en horizontal al punto bajo del módulo de 'p' (infinito si no hay).</summary>
    public static float DistanceToLowPoint(Vector3 p)
    {
        var low = LowOf(p);
        if (!low.HasValue) return float.MaxValue;
        var d = low.Value - p;
        d.y = 0f;
        return d.magnitude;
    }

    static Vector3? LowOf(Vector3 p)
    {
        Vector3? low = TestLowPoint;
        if (!low.HasValue && _b != null) low = LowPointOf(_b.ModuleIndexAt(p));
        return low;
    }

    /// <summary>Punto bajo del módulo de 'p' (null si no hay mapa ni punto de test).</summary>
    public static Vector3? LowPointAt(Vector3 p) => LowOf(p);

    /// <summary>
    /// Altura "invisible" del suelo en 'p' (m): cono hacia 'low' (o plano inclinado hacia 'tiltDir' si no hay punto bajo),
    /// más las irregularidades y la rugosidad fina. Un líquido busca siempre lo más bajo.
    /// El que la usa fija 'low' y 'tiltDir' una vez (los de donde cayó): así no hay saltos entre módulos.
    /// </summary>
    public static float Height(Vector3 p, Vector3? low, Vector3 tiltDir)
    {
        float h;
        if (low.HasValue)
        {
            // Cono hacia el punto bajo, redondeado en los últimos 0,6 m.
            var d = low.Value - p;
            d.y = 0f;
            float m = d.magnitude;
            h = m > 0.6f ? pull * (m - 0.3f) : pull * m * m / 1.2f;
        }
        else h = -tilt * (p.x * tiltDir.x + p.z * tiltDir.z);
        return h + Bumps(p);
    }

    /// <summary>
    /// Hacia dónde corre un líquido en 'p' (en horizontal; su tamaño = cuánta pendiente hay).
    /// Es menos el gradiente de <see cref="Height"/>, así que seguirlo no hace espirales.
    /// towardLowPoint = false: solo la inclinación general (lo que cae junto al punto bajo).
    /// </summary>
    public static Vector3 Downhill(Vector3 p, bool towardLowPoint = true)
    {
        var low = towardLowPoint ? LowOf(p) : null;
        var t = TiltOf(p);
        const float e = 0.05f;
        float hx = Height(p + new Vector3(e, 0f, 0f), low, t) - Height(p - new Vector3(e, 0f, 0f), low, t);
        float hz = Height(p + new Vector3(0f, 0f, e), low, t) - Height(p - new Vector3(0f, 0f, e), low, t);
        return new Vector3(-hx, 0f, -hz) / (2f * e);
    }

    /// <summary>Irregularidades suaves + rugosidad fina (la que hace los bordes y las islas de un charco real).</summary>
    static float Bumps(Vector3 p) =>
        bumps * Mathf.PerlinNoise(p.x / 2.6f + _o1.x, p.z / 2.6f + _o1.y) +
        fineBumps * Mathf.PerlinNoise(p.x / 0.8f + _o2.x, p.z / 0.8f + _o2.y) +
        roughness * (Mathf.PerlinNoise(p.x / 0.22f + _o2.y, p.z / 0.22f + _o1.x) +
                     0.6f * Mathf.PerlinNoise(p.x / 0.09f + _o1.y, p.z / 0.09f + _o2.x));
}
