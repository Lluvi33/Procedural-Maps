using System.Collections.Generic;
using ProcGen;
using UnityEngine;

/// <summary>
/// Pone enredaderas (<see cref="Vine"/>) al generarse el mapa. Dos partes:
/// 1. Bioma (2026-12-16, petición: "más enredaderas y que en algunas habitaciones cubran todo; zonas con más que otras;
///    una sala con una fuente de agua saliendo de la pared con mucha enredadera, y en las adyacentes que vaya disminuyendo"):
///    - fuentes de agua (<see cref="fountainPrefab"/>) en algunas salas, una por cada <see cref="roomsPerFountain"/> salas,
///      separadas al menos <see cref="minFountainHops"/> módulos;
///    - densidad por módulo = <see cref="falloff"/> ^ (módulos que hay que cruzar desde la fuente más cercana): 1 en su sala,
///      0,6 en sus pasillos, 0,36 en las salas de al lado... (por debajo de <see cref="minDensity"/>, nada);
///    - con densidad ≥ <see cref="coverDensity"/> (la sala de la fuente) cubren todas las paredes del suelo al techo, gran
///      parte del techo y franjas del suelo junto a las paredes; con menos, ese tanto por uno de las paredes (y algo del techo
///      desde <see cref="ceilingDensity"/>), más bajas y menos espesas.
/// 2. Sueltas: <see cref="count"/> al azar por todo el mapa, como antes.
/// Siempre en trozos de pared enteros (sin puertas ni esquinas) y lejos de antorchas, braseros y cuerdas de jaula: si no,
/// empezarían ardiendo. Determinista: fuentes Mix(seed, 8650 + attempt); bioma de cada módulo Mix(seed, 40000 + 4096·attempt
/// + módulo); sueltas Mix(seed, 8700 + attempt) y su forma Mix(seed, 8800 + i).
/// </summary>
[ExecuteAlways]
[RequireComponent(typeof(MapBuilder))]
public class VinePlacer : MonoBehaviour, IGeneratedOrder
{
    /// <summary>Después de antorchas, braseros y jaulas colgadas: se aparta de todos ellos.</summary>
    public int GeneratedOrder => 50;

    public Material liveMaterial;
    public Material burntMaterial;
    public GameObject flamePrefab;

    [Header("Sueltas (al azar por todo el mapa)")]
    [Min(0)] public int count = 10;
    [Tooltip("Ancho (m), entre x e y.")]
    public Vector2 width = new Vector2(1.2f, 2.8f);
    [Tooltip("Alto (m), entre x e y (nunca más que la pared).")]
    public Vector2 height = new Vector2(1.6f, 3.8f);
    [Tooltip("Probabilidad de que cuelgue del techo en vez de trepar desde el suelo.")]
    [Range(0f, 1f)] public float hangingChance = 0.3f;

    [Header("Bioma: fuentes de agua (2026-12-16)")]
    [Tooltip("Fuente de agua que sale de la pared (PG_WaterFountain). Sin ella no hay bioma, solo las sueltas.")]
    public GameObject fountainPrefab;
    [Tooltip("Una fuente por cada tantas salas (redondeando; al menos una).")]
    [Min(1)] public int roomsPerFountain = 7;
    [Min(0)] public int maxFountains = 3;
    [Tooltip("Módulos (salas y pasillos) que tiene que haber como mínimo entre dos fuentes.")]
    [Min(1)] public int minFountainHops = 4;
    [Tooltip("Lo que queda de densidad en cada módulo que se aleja de la fuente: 1 en su sala, ×esto en sus vecinos, ×esto² en los siguientes...")]
    [Range(0.1f, 0.95f)] public float falloff = 0.6f;
    [Tooltip("Por debajo de esta densidad el bioma no pone nada.")]
    [Range(0f, 1f)] public float minDensity = 0.12f;
    [Tooltip("Desde esta densidad cubren todas las paredes del suelo al techo, el techo y franjas del suelo.")]
    [Range(0f, 1f)] public float coverDensity = 0.85f;
    [Tooltip("Desde esta densidad salen también en el techo.")]
    [Range(0f, 1f)] public float ceilingDensity = 0.5f;
    [Tooltip("Espesor (tallos y hojas) con densidad 1. Las sueltas tienen 1.")]
    [Range(1f, 2.5f)] public float denseThickness = 1.8f;

    public List<Vine> Vines { get; } = new List<Vine>();
    public List<GameObject> Fountains { get; } = new List<GameObject>();
    /// <summary>Módulos con fuente del último mapa (en el orden en que se pusieron).</summary>
    public List<int> FountainModules { get; } = new List<int>();
    /// <summary>Densidad del bioma por módulo del último mapa (0 = sin bioma).</summary>
    public float[] Density { get; private set; } = new float[0];
    /// <summary>Enredaderas del bioma por módulo del último mapa (las sueltas no cuentan).</summary>
    public int[] BiomeVines { get; private set; } = new int[0];

    MapBuilder _builder;

    void OnEnable()
    {
        _builder = GetComponent<MapBuilder>();
        _builder.Generated += Place;
    }

    void OnDisable()
    {
        if (_builder != null) _builder.Generated -= Place;
    }

    public void Place(MapBuilder b)
    {
        Clear();
        var layout = b.CurrentLayout;
        if (liveMaterial == null || layout == null || b.Shapes == null) return;
        Physics.SyncTransforms();
        PlaceBiome(b);

        var rng = new PcgRandom(PcgRandom.Mix(layout.seed, 8700 + layout.attempt));
        var mods = new List<int>();
        for (int m = 0; m < layout.modules.Count; m++)
            if (b.Shapes[layout.modules[m].def].Floors == 1) mods.Add(m);   // en la escalera no
        if (mods.Count == 0) return;
        for (int i = 0; i < count; i++)
        {
            int m = mods[rng.Range(mods.Count)];
            for (int attempt = 0; attempt < 8; attempt++)
                if (TryPlace(b, m, rng, (int)(PcgRandom.Mix(layout.seed, 8800 + i) & 0x7FFFFFFF))) break;
        }
    }

    // ------------------------------------------------------------------ bioma

    void PlaceBiome(MapBuilder b)
    {
        var layout = b.CurrentLayout;
        int n = layout.modules.Count;
        Density = new float[n];
        BiomeVines = new int[n];
        _runs.Clear();
        if (fountainPrefab == null || maxFountains <= 0) return;
        var rng = new PcgRandom(PcgRandom.Mix(layout.seed, 8650 + layout.attempt));

        var adj = new List<int>[n];
        for (int i = 0; i < n; i++) adj[i] = new List<int>();
        foreach (var l in layout.links) { adj[l.moduleA].Add(l.moduleB); adj[l.moduleB].Add(l.moduleA); }

        // Candidatas: salas de un piso que no sean la inicial.
        var cand = new List<int>();
        int rooms = 0;
        for (int m = 0; m < n; m++)
        {
            var shape = b.Shapes[layout.modules[m].def];
            if (!shape.def.HasTag(RoomTag)) continue;
            rooms++;
            if (m != 0 && shape.Floors == 1) cand.Add(m);
        }
        int want = Mathf.Min(maxFountains, Mathf.Max(1, Mathf.RoundToInt(rooms / (float)roomsPerFountain)));
        var hops = new int[n];
        for (int i = 0; i < n; i++) hops[i] = int.MaxValue;
        while (FountainModules.Count < want && cand.Count > 0)
        {
            int pick = rng.Range(cand.Count);
            int m = cand[pick];
            cand.RemoveAt(pick);
            if (hops[m] < minFountainHops || !TryPlaceFountain(b, m, rng)) continue;
            FountainModules.Add(m);
            var d = Hops(adj, m);
            for (int i = 0; i < n; i++) hops[i] = Mathf.Min(hops[i], d[i]);
        }
        if (FountainModules.Count == 0) return;
        for (int i = 0; i < n; i++)
        {
            if (hops[i] == int.MaxValue) continue;
            float dens = Mathf.Pow(falloff, hops[i]);
            Density[i] = dens >= minDensity ? dens : 0f;
        }

        // Con los colliders de las fuentes apagados: las enredaderas también crecen detrás del pilón y del caño.
        SetColliders(false);
        try
        {
            for (int m = 0; m < n; m++)
                if (Density[m] > 0f && b.Shapes[layout.modules[m].def].Floors == 1)
                    CoverModule(b, m, Density[m], new PcgRandom(PcgRandom.Mix(layout.seed, 40000 + 4096 * layout.attempt + m)));
        }
        finally { SetColliders(true); Physics.SyncTransforms(); }
    }

    const string RoomTag = "Room";

    /// <summary>Módulos que hay que cruzar desde 'from' hasta cada uno (recorrido por conexiones, en los dos sentidos).</summary>
    static int[] Hops(List<int>[] adj, int from)
    {
        var d = new int[adj.Length];
        for (int i = 0; i < d.Length; i++) d[i] = int.MaxValue;
        var q = new Queue<int>();
        d[from] = 0;
        q.Enqueue(from);
        while (q.Count > 0)
        {
            int a = q.Dequeue();
            foreach (int c in adj[a])
                if (d[c] == int.MaxValue) { d[c] = d[a] + 1; q.Enqueue(c); }
        }
        return d;
    }

    void SetColliders(bool on)
    {
        Physics.SyncTransforms();
        foreach (var f in Fountains)
            if (f != null) foreach (var c in f.GetComponentsInChildren<Collider>(true)) c.enabled = on;
        Physics.SyncTransforms();
    }

    /// <summary>
    /// Fuente en un trozo de pared entera de la sala: lejos de puertas, de fuegos del mapa y de cuerdas de jaula, sin nada
    /// delante (un brasero) y sin agujero en el suelo. Pivote en el suelo junto a la pared, +Z hacia la sala.
    /// </summary>
    bool TryPlaceFountain(MapBuilder b, int m, PcgRandom rng)
    {
        var inst = b.Instances[m];
        var root = inst.transform;
        var runs = Runs(b, m);
        var ok = new List<WallRun>();
        foreach (var r in runs) if (r.Length >= 2f) ok.Add(r);
        if (ok.Count == 0) return false;
        var zones = PropPlacer.DoorZones(b, m);
        for (int attempt = 0; attempt < 12; attempt++)
        {
            var r = ok[rng.Range(ok.Count)];
            float t = Mathf.Lerp(0.9f, r.Length - 0.9f, rng.Range(1001) / 1000f);
            var p = r.a + r.Dir * t;
            var front = p + r.n * 0.4f;
            if (WalkCheck.NearDoor(zones, front, 0.8f) || HoleArea.OverFloorHole(inst, front, 0.8f)) continue;
            if (NearMapFire(b, p + Vector3.up * 1.6f, 1.3f) || NearMapFire(b, front, 1.2f)) continue;
            bool cleat = false;
            foreach (var c in inst.GetComponentsInChildren<HangingCage>())
                if (c.cleat != null && (c.cleat.position - (p + Vector3.up * 1.7f)).sqrMagnitude < 1.4f * 1.4f) cleat = true;
            if (cleat) continue;
            // Nada del mapa delante (pilón 1,3 × 0,8 m y el caño a 1,9 m).
            var rot = Quaternion.LookRotation(r.n, Vector3.up);
            if (Occupied(p + rot * new Vector3(0f, 0.3f, 0.45f), new Vector3(0.7f, 0.25f, 0.4f), rot, b.MapRoot)) continue;
            var go = Instantiate(fountainPrefab, p, rot, root);
            go.name = $"WaterFountain_{Fountains.Count:00}";
            Fountains.Add(go);
            Physics.SyncTransforms();
            return true;
        }
        return false;
    }

    static bool NearMapFire(MapBuilder b, Vector3 p, float radius)
    {
        foreach (var f in Flammable.All)
            if (WallSpots.IsMapFire(f, b.MapRoot) && (f.FirePosition - p).sqrMagnitude < radius * radius) return true;
        return false;
    }

    static readonly Collider[] Hits = new Collider[16];

    static bool Occupied(Vector3 center, Vector3 half, Quaternion rot, Transform mapRoot)
    {
        int k = Physics.OverlapBoxNonAlloc(center, half, Hits, rot, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < k; i++) if (Hits[i].transform.IsChildOf(mapRoot)) return true;
        return false;
    }

    /// <summary>Paredes, techo y suelo de un módulo del bioma, según su densidad.</summary>
    void CoverModule(MapBuilder b, int m, float d, PcgRandom rng)
    {
        bool full = d >= coverDensity;
        float thick = Mathf.Lerp(1.15f, denseThickness, Mathf.InverseLerp(minDensity, 1f, d));
        int chance = Mathf.RoundToInt(d * 1000f);
        foreach (var r in Runs(b, m))
        {
            float x = 0f;
            while (r.Length - x >= 0.5f)
            {
                float w = full ? Mathf.Lerp(0.9f, 1.5f, rng.Range(1001) / 1000f) : Mathf.Lerp(width.x, width.y, rng.Range(1001) / 1000f);
                w = Mathf.Min(w, r.Length - x);
                bool place = full || rng.Range(1000) < chance;
                float h = full ? r.wallH - 0.05f
                               : Mathf.Lerp(Mathf.Lerp(height.x, height.y, rng.Range(1001) / 1000f), r.wallH - 0.2f, d);
                bool hanging = !full && rng.Range(1000) < Mathf.RoundToInt(hangingChance * 1000f);
                int seed = (int)(rng.NextUInt() & 0x7FFFFFFF);
                if (place && w >= 0.5f && TryPlaceAt(b, m, r.a + r.Dir * (x + w / 2f), r.n, w, h, hanging, seed, thick, true))
                    BiomeVines[m]++;
                // Cubriéndolo todo, otra capa que cuelga del techo, a caballo entre dos: los tallos que trepan no llegan
                // todos arriba y la parte alta de la pared quedaba vacía.
                if (full)
                {
                    float hw = Mathf.Min(w, r.Length - x - w / 2f);
                    float hh = r.wallH * Mathf.Lerp(0.4f, 0.65f, rng.Range(1001) / 1000f);
                    int hseed = (int)(rng.NextUInt() & 0x7FFFFFFF);
                    if (hw >= 0.5f && TryPlaceAt(b, m, r.a + r.Dir * (x + w / 2f + hw / 2f), r.n, hw, hh, true, hseed, Mathf.Max(1f, thick * 0.75f), true))
                        BiomeVines[m]++;
                }
                // Juntas (un poco solapadas) si lo cubren todo; si no, con huecos que crecen al bajar la densidad.
                x += full ? w - 0.08f : w + Mathf.Lerp(0.2f, 1.6f, 1f - d) * (rng.Range(1001) / 1000f);
            }
        }
        if (d >= ceilingDensity) CoverCeiling(b, m, Mathf.InverseLerp(ceilingDensity, 1f, d), rng, thick);
        if (full) CoverFloor(b, m, rng, thick);
    }

    /// <summary>Techo en losetas de ~1,3 × 2,4 m; cada una sale con probabilidad 'share'. Crecen a lo largo del módulo.</summary>
    void CoverCeiling(MapBuilder b, int m, float share, PcgRandom rng, float thick)
    {
        var inst = b.Instances[m];
        var root = inst.transform;
        var shape = b.Shapes[b.CurrentLayout.modules[m].def];
        var bounds = WallSpots.LocalBounds(shape);
        int chance = Mathf.RoundToInt(Mathf.Lerp(0.15f, 0.9f, share) * 1000f);
        float x0 = bounds.min.x + 0.45f, x1 = bounds.max.x - 0.45f, z0 = bounds.min.z + 0.45f, z1 = bounds.max.z - 0.45f;
        for (float x = x0; x1 - x >= 0.6f;)
        {
            float w = Mathf.Min(Mathf.Lerp(1.1f, 1.6f, rng.Range(1001) / 1000f), x1 - x);
            for (float z = z0; z1 - z >= 0.8f;)
            {
                float len = Mathf.Min(Mathf.Lerp(1.8f, 3f, rng.Range(1001) / 1000f), z1 - z);
                int seed = (int)(rng.NextUInt() & 0x7FFFFFFF);
                if (rng.Range(1000) < chance && TrySurface(inst, root.TransformPoint(new Vector3(x + w / 2f, 0f, z)), root.forward, root.right,
                                                           w, len, true, seed, thick, b.MapRoot))
                    BiomeVines[m]++;
                z += len - 0.05f;
            }
            x += w - 0.05f;
        }
    }

    /// <summary>Franjas en el suelo que salen de la base de las paredes hacia la sala (raíces), en la mitad de los trozos.</summary>
    void CoverFloor(MapBuilder b, int m, PcgRandom rng, float thick)
    {
        var inst = b.Instances[m];
        foreach (var r in Runs(b, m))
        {
            float x = 0f;
            while (r.Length - x >= 0.6f)
            {
                float w = Mathf.Min(Mathf.Lerp(0.9f, 1.6f, rng.Range(1001) / 1000f), r.Length - x);
                float len = Mathf.Lerp(0.6f, 1.5f, rng.Range(1001) / 1000f);
                int seed = (int)(rng.NextUInt() & 0x7FFFFFFF);
                if (rng.Range(1000) < 500 && TrySurface(inst, r.a + r.Dir * (x + w / 2f) + r.n * 0.03f, r.n, r.Dir, w, len, false, seed, thick, b.MapRoot))
                    BiomeVines[m]++;
                x += w + 0.1f;
            }
        }
    }

    /// <summary>
    /// Enredadera en el techo (ceiling) o el suelo, desde 'start' creciendo 'len' m hacia 'grow', 'w' de ancho a lo largo de
    /// 'across'. La superficie tiene que estar entera y a la misma altura (sin agujeros ni escalones) y lejos de fuegos.
    /// </summary>
    bool TrySurface(Module inst, Vector3 start, Vector3 grow, Vector3 across, float w, float len, bool ceiling, int seed, float thick, Transform mapRoot)
    {
        var root = inst.transform;
        if (!WallSpots.Floor(start + Vector3.up * 1.2f, 2.5f, root, out var floor)) return false;
        float surfY;
        if (ceiling)
        {
            if (!WallSpots.Wall(floor.point + Vector3.up * 0.5f, Vector3.up, 8f, root, out var c0) || c0.normal.y > -0.9f) return false;
            surfY = c0.point.y;
        }
        else surfY = floor.point.y;
        var mid = new Vector3(start.x, surfY, start.z) + grow * (len / 2f);
        // Entera: muestras en una rejilla de 3 × 3, a la misma altura.
        for (int i = 0; i <= 2; i++)
            for (int k = 0; k <= 2; k++)
            {
                var p = new Vector3(start.x, surfY, start.z) + across * ((i - 1) * w / 2f * 0.95f) + grow * (len * k / 2f * 0.98f);
                if (ceiling)
                {
                    if (!WallSpots.Floor(p + Vector3.down * 0.3f, 6f, root, out var f2)) return false;
                    if (!WallSpots.Wall(f2.point + Vector3.up * 0.5f, Vector3.up, 8f, root, out var c) || c.normal.y > -0.9f || Mathf.Abs(c.point.y - surfY) > 0.05f) return false;
                }
                else if (!WallSpots.Floor(p + Vector3.up * 0.4f, 0.6f, root, out var f) || Mathf.Abs(f.point.y - surfY) > 0.05f) return false;
            }
        float reach = Mathf.Max(w, len) / 2f + 0.3f;
        if (ceiling ? HoleArea.UnderCeilingHole(inst, mid, reach, 1.4f + reach) : HoleArea.OverFloorHole(inst, mid, reach)) return false;
        foreach (var f in Flammable.All)
            if (WallSpots.IsMapFire(f, mapRoot))
            {
                var dd = f.FirePosition - mid;
                if (Mathf.Abs(dd.y) < 1.2f && new Vector2(dd.x, dd.z).magnitude < reach + 0.9f) return false;
            }
        var go = new GameObject($"Vine_{Vines.Count:00}", typeof(MeshFilter), typeof(MeshRenderer), typeof(Vine));
        go.transform.SetParent(root, true);
        var normal = ceiling ? Vector3.down : Vector3.up;
        go.transform.SetPositionAndRotation(new Vector3(start.x, surfY, start.z), Quaternion.LookRotation(normal, grow));
        var vine = go.GetComponent<Vine>();
        vine.liveMaterial = liveMaterial;
        vine.burntMaterial = burntMaterial;
        vine.flamePrefab = flamePrefab;
        vine.Build(seed, w, len, false, -1f, thick);
        Vines.Add(vine);
        return true;
    }

    // ------------------------------------------------------------------ trozos de pared

    /// <summary>Trozo recto de pared entera (sin puertas) de un módulo: de 'a' a 'b' a ras de suelo, sobre la cara de la pared.</summary>
    public struct WallRun
    {
        public Vector3 a, b, n;   // n: normal de la pared, hacia la sala
        public float wallH;       // alto hasta el techo
        public float Length => Vector3.Distance(a, b);
        public Vector3 Dir => (b - a).normalized;
    }

    readonly Dictionary<int, List<WallRun>> _runs = new Dictionary<int, List<WallRun>>();

    List<WallRun> Runs(MapBuilder b, int m)
    {
        if (!_runs.TryGetValue(m, out var list)) _runs[m] = list = WallRuns(b, m);
        return list;
    }

    /// <summary>
    /// Recorre los cuatro lados del módulo cada 25 cm con rayos a 1 y 2,3 m de alto (los huecos de puerta miden 2,5) y junta
    /// los puntos seguidos con la pared en el mismo plano. En orden fijo (lado 0-3, de izquierda a derecha): determinista.
    /// </summary>
    public static List<WallRun> WallRuns(MapBuilder b, int m)
    {
        var list = new List<WallRun>();
        var inst = b.Instances[m];
        var root = inst.transform;
        var shape = b.Shapes[b.CurrentLayout.modules[m].def];
        var bounds = WallSpots.LocalBounds(shape);
        for (int k = 0; k < 4; k++)
        {
            var dl = Quaternion.Euler(0f, k * 90f, 0f) * Vector3.forward;
            var pl = Quaternion.Euler(0f, k * 90f + 90f, 0f) * Vector3.forward;
            float ed = Mathf.Abs(Vector3.Dot(bounds.extents, new Vector3(Mathf.Abs(dl.x), 0f, Mathf.Abs(dl.z))));
            float ep = Mathf.Abs(Vector3.Dot(bounds.extents, new Vector3(Mathf.Abs(pl.x), 0f, Mathf.Abs(pl.z))));
            var dw = root.TransformDirection(dl);
            bool open = false;
            WallRun cur = default;
            float lastDist = 0f;
            void Close()
            {
                if (open && cur.Length >= 0.5f) list.Add(cur);
                open = false;
            }
            for (float s = -ep + 0.3f; s <= ep - 0.3f + 0.001f; s += 0.25f)
            {
                var local = bounds.center + pl * s + dl * Mathf.Max(0f, ed - 1.2f);
                local.y = 1f;
                var from = root.TransformPoint(local);
                bool ok = WallSpots.Wall(from, dw, 2.5f, root, out var h1) && Vector3.Dot(h1.normal, -dw) > 0.95f
                          && WallSpots.Wall(from + Vector3.up * 1.3f, dw, 2.5f, root, out var h2) && Vector3.Dot(h2.normal, -dw) > 0.95f
                          && Mathf.Abs(h2.distance - h1.distance) < 0.04f;
                RaycastHit fl = default, ce = default;
                ok = ok && WallSpots.Floor(h1.point - dw * 0.3f + Vector3.up * 0.2f, 2f, root, out fl)
                        && WallSpots.Wall(fl.point + Vector3.up * 0.5f, Vector3.up, 8f, root, out ce);
                if (!ok) { Close(); continue; }
                var p = new Vector3(h1.point.x, fl.point.y, h1.point.z);
                if (open && Mathf.Abs(h1.distance - lastDist) < 0.04f) cur.b = p;
                else
                {
                    Close();
                    cur = new WallRun { a = p, b = p, n = -dw, wallH = ce.point.y - fl.point.y };
                    open = true;
                }
                lastDist = h1.distance;
            }
            Close();
        }
        return list;
    }

    // ------------------------------------------------------------------ una enredadera en una pared

    /// <summary>Una suelta: sitio al azar junto a una pared del módulo.</summary>
    bool TryPlace(MapBuilder b, int m, PcgRandom rng, int seed)
    {
        var inst = b.Instances[m];
        var shape = b.Shapes[b.CurrentLayout.modules[m].def];
        float w = Mathf.Lerp(width.x, width.y, rng.Range(1001) / 1000f);
        float h = Mathf.Lerp(height.x, height.y, rng.Range(1001) / 1000f);
        bool hanging = rng.Range(1000) < Mathf.RoundToInt(hangingChance * 1000f);
        if (!WallSpots.Find(inst, shape, rng, 0.05f, out var floorPos, out _, out var n)) return false;
        return TryPlaceAt(b, m, floorPos - n * 0.05f, n, w, h, hanging, seed, 1f, false);
    }

    /// <summary>
    /// Enredadera en la pared: 'wallPos' a ras de suelo sobre la cara de la pared, 'n' su normal. Comprueba que la pared esté
    /// entera en todo el rectángulo y que no haya fuegos ni cornamusas cerca. Las del bioma ('dense') pueden ir juntas y se
    /// apartan algo menos de los fuegos; las sueltas, no junto a otra enredadera.
    /// </summary>
    bool TryPlaceAt(MapBuilder b, int m, Vector3 wallPos, Vector3 n, float w, float h, bool hanging, int seed, float thick, bool dense)
    {
        var inst = b.Instances[m];
        var root = inst.transform;
        var right = Vector3.Cross(Vector3.up, n).normalized;
        var floorPos = wallPos + n * 0.05f;

        // Altura de la pared (hasta el techo).
        if (!WallSpots.Wall(floorPos + Vector3.up * 0.5f + n * 0.3f, Vector3.up, 8f, root, out var ceil)) return false;
        float wallH = ceil.point.y - floorPos.y;
        h = Mathf.Min(h, wallH - 0.05f);
        if (h < 1f) return false;

        // Pared entera en todo el rectángulo (sin puertas, esquinas ni huecos).
        for (float x = -w / 2f; x <= w / 2f + 0.01f; x += w / 4f)
            for (float y = 0.2f; y <= (hanging ? wallH - 0.1f : h); y += 0.6f)
            {
                float yy = hanging ? Mathf.Max(y, wallH - h) : y;
                var o = wallPos + right * x + Vector3.up * yy + n * 0.35f;
                if (!WallSpots.Wall(o, -n, 0.6f, root, out var hit) || Mathf.Abs(hit.distance - 0.35f) > 0.06f || Vector3.Dot(hit.normal, n) < 0.95f) return false;
            }

        // Lejos de fuegos (empezaría ardiendo), de cuerdas de jaula y (las sueltas) de otras enredaderas.
        var mid = wallPos + Vector3.up * (hanging ? wallH - h / 2f : h / 2f);
        float margin = dense ? 0.9f : 1.2f;
        float reach = w / 2f + margin;
        foreach (var f in Flammable.All)
            if (WallSpots.IsMapFire(f, b.MapRoot) && Inside(f.FirePosition, mid, right, n, reach, h / 2f + margin)) return false;
        foreach (var c in inst.GetComponentsInChildren<HangingCage>())
            if (c.cleat != null && Inside(c.cleat.position, mid, right, n, reach, h / 2f + margin)) return false;
        if (!dense)
            foreach (var v in Vines)
                if (v != null && Inside(v.transform.position, wallPos, right, n, w / 2f + 1.6f, 10f)) return false;

        var go = new GameObject($"Vine_{Vines.Count:00}", typeof(MeshFilter), typeof(MeshRenderer), typeof(Vine));
        go.transform.SetParent(root, true);
        go.transform.SetPositionAndRotation(wallPos, Quaternion.LookRotation(n, Vector3.up));
        var vine = go.GetComponent<Vine>();
        vine.liveMaterial = liveMaterial;
        vine.burntMaterial = burntMaterial;
        vine.flamePrefab = flamePrefab;
        vine.Build(seed, w, hanging ? wallH - 0.05f : h, hanging, h, thick);
        Vines.Add(vine);
        return true;
    }

    /// <summary>¿'p' cae en la caja de la pared centrada en 'c' (medio ancho 'hx' a lo largo, medio alto 'hy', 1,2 m hacia la sala)?</summary>
    static bool Inside(Vector3 p, Vector3 c, Vector3 right, Vector3 n, float hx, float hy)
    {
        var d = p - c;
        return Mathf.Abs(Vector3.Dot(d, right)) <= hx && Mathf.Abs(d.y) <= hy && Vector3.Dot(d, n) > -0.3f && Vector3.Dot(d, n) < 1.2f;
    }

    void Clear()
    {
        foreach (var v in Vines)
        {
            if (v == null) continue;
            v.gameObject.SetActive(false);
            if (Application.isPlaying) Destroy(v.gameObject); else DestroyImmediate(v.gameObject);
        }
        Vines.Clear();
        foreach (var f in Fountains)
        {
            if (f == null) continue;
            f.SetActive(false);
            if (Application.isPlaying) Destroy(f); else DestroyImmediate(f);
        }
        Fountains.Clear();
        FountainModules.Clear();
    }
}
