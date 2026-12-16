using System.Collections.Generic;
using ProcGen;
using UnityEngine;

/// <summary>
/// Comprueba que los objetos colocados no cierran el paso: rejilla de 25 cm sobre el suelo de un módulo (de un piso),
/// donde cada punto es pisable si cabe el jugador (cápsula de 0,35 m de radio, de 0,4 a 1,7 m sobre el suelo).
/// Todas las puertas usadas (y el sitio donde se cae por un agujero, y el spawn) tienen que seguir unidas entre sí,
/// y el objeto nuevo tiene que poder alcanzarse (un sitio pisable a ≤ 1,2 m, unido a las puertas).
/// No cuenta como obstáculo: puertas (se abren), objetos sueltos ligeros (&lt; 5 kg, se apartan) ni triggers.
/// La zona de un agujero del suelo (HoleArea) no se pisa aunque la tape un suelo frágil: al hundirse solo queda el borde,
/// y es ahí donde los objetos no pueden cerrar el paso entre puertas.
/// </summary>
public sealed class WalkCheck
{
    public const float Step = 0.25f;
    public const float PlayerRadius = 0.35f;
    const float CapBottom = 0.4f, CapTop = 1.7f, LightMass = 5f, Reach = 1.2f;

    readonly Transform _module;
    readonly Transform _mapRoot;
    readonly float _floorY;
    readonly Dictionary<Vector2Int, bool> _walk = new Dictionary<Vector2Int, bool>();
    readonly List<Vector2Int> _entries = new List<Vector2Int>();
    readonly List<HoleArea> _holes = new List<HoleArea>();
    static readonly Collider[] Hits = new Collider[32];

    public int EntryCount => _entries.Count;
    /// <summary>Entradas que al crear la rejilla no estaban unidas a la primera (con lo que ya hubiera puesto).</summary>
    public int Separated { get; private set; }

    /// <summary>Puntos de la rejilla en espacio local del módulo (solo las celdas del piso 0 del módulo).</summary>
    public WalkCheck(Module inst, ModuleShape shape, Transform mapRoot, IEnumerable<int> usedConnectors, IEnumerable<Vector3> extraEntries)
    {
        _module = inst.transform;
        _mapRoot = mapRoot;
        _floorY = _module.position.y;
        foreach (var h in inst.GetComponentsInChildren<HoleArea>())
            if (!h.ceiling) _holes.Add(h);
        int per = Mathf.RoundToInt(ProcGrid.CellSize / Step);
        foreach (var cell in shape.cells)
        {
            if (cell.y != 0) continue;
            for (int i = 0; i < per; i++)
                for (int j = 0; j < per; j++)
                {
                    var k = new Vector2Int(cell.x * per + i, cell.z * per + j);
                    _walk[k] = Probe(k);
                }
        }
        // Entradas: un poco hacia dentro de cada puerta usada; las que no son pisables ni con el módulo vacío no cuentan.
        var conns = inst.GetConnectors();
        foreach (int c in usedConnectors)
        {
            if (c < 0 || c >= conns.Length || conns[c] == null || conns[c].IsVertical) continue;
            var t = conns[c].transform;
            Vector3 inward = -t.forward;   // el conector mira hacia fuera del módulo
            inward.y = 0f;
            AddEntry(t.position + inward.normalized * 0.8f);
        }
        foreach (var p in extraEntries) AddEntry(p);
        // Solo las que ya estaban unidas entre sí con el módulo vacío (si la geometría las separa, no es cosa de los objetos).
        if (_entries.Count > 1)
        {
            var reach = Flood(_entries[0]);
            Separated = _entries.RemoveAll(e => !reach.Contains(e));
        }
    }

    void AddEntry(Vector3 world)
    {
        // El punto pisable más cercano (hasta 0,75 m).
        var k0 = Key(world);
        Vector2Int best = default;
        int bestD = int.MaxValue;
        for (int dx = -3; dx <= 3; dx++)
            for (int dz = -3; dz <= 3; dz++)
            {
                var k = new Vector2Int(k0.x + dx, k0.y + dz);
                if (!_walk.TryGetValue(k, out bool w) || !w) continue;
                int d = dx * dx + dz * dz;
                if (d < bestD) { bestD = d; best = k; }
            }
        if (bestD < int.MaxValue && !_entries.Contains(best)) _entries.Add(best);
    }

    Vector2Int Key(Vector3 world)
    {
        var l = _module.InverseTransformPoint(world);
        return new Vector2Int(Mathf.FloorToInt((l.x + ProcGrid.HalfCell) / Step), Mathf.FloorToInt((l.z + ProcGrid.HalfCell) / Step));
    }

    Vector3 World(Vector2Int k) =>
        _module.TransformPoint(new Vector3((k.x + 0.5f) * Step - ProcGrid.HalfCell, 0f, (k.y + 0.5f) * Step - ProcGrid.HalfCell));

    bool Probe(Vector2Int k)
    {
        var p = World(k);
        // Zona frágil o agujero marcado: no cuenta como suelo (al hundirse no está).
        foreach (var zone in _holes) if (zone.Contains(p)) return false;
        // Suelo del módulo debajo, a su altura (los agujeros no se pisan).
        if (!Physics.Raycast(p + Vector3.up * 1.2f, Vector3.down, out var h, 1.6f, ~0, QueryTriggerInteraction.Ignore)) return false;
        if (!h.collider.transform.IsChildOf(_module) || Mathf.Abs(h.point.y - _floorY) > 0.3f) return false;
        int n = Physics.OverlapCapsuleNonAlloc(p + Vector3.up * (CapBottom + PlayerRadius), p + Vector3.up * (CapTop - PlayerRadius),
                                               PlayerRadius, Hits, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
            if (Blocks(Hits[i])) return false;
        return true;
    }

    bool Blocks(Collider c)
    {
        if (_mapRoot != null && !c.transform.IsChildOf(_mapRoot)) return false;   // jugador, cosas de fuera del mapa
        var rb = c.attachedRigidbody;
        if (rb != null && !rb.isKinematic && rb.mass < LightMass) return false;
        if (c.GetComponentInParent<SwingDoor>() != null || c.GetComponentInParent<GuillotineDoor>() != null) return false;
        return true;
    }

    HashSet<Vector2Int> Flood(Vector2Int from)
    {
        var seen = new HashSet<Vector2Int> { from };
        var q = new Queue<Vector2Int>();
        q.Enqueue(from);
        while (q.Count > 0)
        {
            var k = q.Dequeue();
            for (int d = 0; d < 4; d++)
            {
                var n = new Vector2Int(k.x + (d == 0 ? 1 : d == 1 ? -1 : 0), k.y + (d == 2 ? 1 : d == 3 ? -1 : 0));
                if (seen.Contains(n) || !_walk.TryGetValue(n, out bool w) || !w) continue;
                seen.Add(n);
                q.Enqueue(n);
            }
        }
        return seen;
    }

    /// <summary>
    /// Tras poner 'prop' (ya instanciado y con SyncTransforms): ¿sigue todo unido y se llega a él? Si no, deja la rejilla como estaba.
    /// </summary>
    public bool Accept(GameObject prop)
    {
        var cols = prop.GetComponentsInChildren<Collider>();
        bool any = false;
        var b = new Bounds();
        foreach (var c in cols)
        {
            if (c.isTrigger) continue;
            if (!any) { b = c.bounds; any = true; } else b.Encapsulate(c.bounds);
        }
        if (!any) return true;
        b.Expand(new Vector3(PlayerRadius * 2f + Step, 0f, PlayerRadius * 2f + Step));
        // Puntos afectados (en los ejes del módulo: se miran todos los de la caja girada).
        var changed = new List<Vector2Int>();
        var corners = new[] { new Vector3(b.min.x, 0, b.min.z), new Vector3(b.max.x, 0, b.min.z), new Vector3(b.min.x, 0, b.max.z), new Vector3(b.max.x, 0, b.max.z) };
        int x0 = int.MaxValue, x1 = int.MinValue, z0 = int.MaxValue, z1 = int.MinValue;
        foreach (var w in corners)
        {
            var k = Key(w);
            x0 = Mathf.Min(x0, k.x); x1 = Mathf.Max(x1, k.x); z0 = Mathf.Min(z0, k.y); z1 = Mathf.Max(z1, k.y);
        }
        for (int x = x0; x <= x1; x++)
            for (int z = z0; z <= z1; z++)
            {
                var k = new Vector2Int(x, z);
                if (!_walk.TryGetValue(k, out bool was) || !was) continue;
                if (!Probe(k)) { _walk[k] = false; changed.Add(k); }
            }
        if (changed.Count == 0) return true;

        bool ok = true;
        HashSet<Vector2Int> reach = null;
        if (_entries.Count > 0)
        {
            foreach (var e in _entries) if (!_walk[e]) ok = false;   // tapa una entrada
            if (ok)
            {
                reach = Flood(_entries[0]);
                foreach (var e in _entries) if (!reach.Contains(e)) ok = false;
            }
        }
        if (ok && reach != null)
        {
            // Se llega al objeto: algún punto alcanzable a ≤ Reach de su borde.
            bool near = false;
            var center = new Vector3(b.center.x, _floorY, b.center.z);
            float r = Mathf.Max(b.extents.x, b.extents.z) - PlayerRadius * 2f - Step + Reach;
            foreach (var k in reach)
            {
                var d = World(k) - center;
                d.y = 0f;
                if (d.sqrMagnitude <= r * r) { near = true; break; }
            }
            ok = near;
        }
        if (!ok) foreach (var k in changed) _walk[k] = true;
        return ok;
    }

    /// <summary>Una conexión usada del módulo: su conector y si lleva puerta.</summary>
    public struct DoorZone { public Transform t; public bool door; }

    /// <summary>
    /// ¿Estorba al paso de alguna conexión? En los ejes del conector (x a lo largo de la pared, z hacia dentro/fuera):
    /// hueco libre: |x| ≤ 1,1 + r y |z| ≤ 1,3 + r (entrar y salir sin rodeos);
    /// con puerta: además lo que barre una hoja de 2 m al abrirse hacia cualquier lado, |x| ≤ 1,2 + r y |z| ≤ 2,2 + r.
    /// </summary>
    public static bool NearDoor(List<DoorZone> zones, Vector3 pos, float radius)
    {
        foreach (var z in zones)
        {
            if (z.t == null) continue;
            var l = z.t.InverseTransformPoint(pos);
            var con = z.t.GetComponent<Connector>();
            // Con puertas de 2,6 m (DoorSize; antes 2 m: 1,1/1,2 y 1,3/2,2).
            float half = DoorSize.Width / 2f;
            float hx = half + (z.door ? 0.2f : 0.1f), hz = z.door ? DoorSize.Width - 0.1f + 0.2f : 1.4f;
            if (con != null && con.type == ConnectorType.Large) hx = 2.1f;   // unión ancha de pasillos (4 m)
            if (Mathf.Abs(l.x) <= hx + radius && Mathf.Abs(l.z) <= hz + radius) return true;
        }
        return false;
    }
}
