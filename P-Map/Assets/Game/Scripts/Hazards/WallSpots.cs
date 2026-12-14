using ProcGen;
using UnityEngine;

/// <summary>
/// Sitios junto a una pared de un módulo (2026-12-14, petición: "las cosas suelen estar al lado de las paredes"):
/// se lanza un rayo desde una celda al azar en una de las 4 direcciones del módulo y se busca la pared que encuentra.
/// Lo usan PropPlacer (objetos), TorchPlacer (braseros de pasillo, antorchas sueltas), las enredaderas y las jaulas.
/// </summary>
public static class WallSpots
{
    // Con margen: Unity no da los choques ordenados y, si no caben todos, podría faltar justo el más cercano.
    static readonly RaycastHit[] Hits = new RaycastHit[64];

    /// <summary>
    /// Parte fija del mapa: paredes, suelos, techos, marcos y tapones. No cuenta nada con Rigidbody (objetos sueltos, pero
    /// tampoco hojas de puerta, rejas ni jaulas colgadas) ni lo de fuera del mapa (jugadores: en cada equipo están en otro sitio).
    /// </summary>
    static bool IsStructure(Collider c, Transform module) =>
        c.attachedRigidbody == null && (module.parent == null || c.transform.IsChildOf(module.parent));

    /// <summary>Primera superficie fija del mapa en esa dirección, si es del módulo.</summary>
    public static bool Wall(Vector3 from, Vector3 dir, float maxDist, Transform module, out RaycastHit wall)
    {
        wall = default;
        int n = Physics.RaycastNonAlloc(from, dir, Hits, maxDist, ~0, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue;
        for (int i = 0; i < n; i++)
        {
            var h = Hits[i];
            if (h.distance >= best || !IsStructure(h.collider, module)) continue;
            best = h.distance;
            wall = h;
        }
        return best < float.MaxValue && wall.collider.transform.IsChildOf(module);
    }

    /// <summary>Suelo fijo del módulo debajo de 'from'.</summary>
    public static bool Floor(Vector3 from, float dist, Transform module, out RaycastHit floor) =>
        Wall(from, Vector3.down, dist, module, out floor) && floor.normal.y > 0.7f;

    /// <summary>¿Nada fijo del mapa entre a y b?</summary>
    public static bool Clear(Vector3 a, Vector3 b, Transform module)
    {
        var d = b - a;
        int n = Physics.RaycastNonAlloc(a, d.normalized, Hits, d.magnitude, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++) if (IsStructure(Hits[i].collider, module)) return false;
        return true;
    }

    /// <summary>
    /// Un sitio al azar junto a una pared del módulo: 'pos' en el suelo, a 'gap' de la pared; 'rot' de espaldas a ella
    /// (+Z hacia la sala); 'normal' = normal de la pared. Puede fallar (rayo hacia una puerta, celda de otro piso...).
    /// </summary>
    public static bool Find(Module inst, ModuleShape shape, PcgRandom rng, float gap, out Vector3 pos, out Quaternion rot, out Vector3 normal)
    {
        pos = default;
        rot = Quaternion.identity;
        normal = Vector3.zero;
        var cell = shape.cells[rng.Range(shape.cells.Length)];
        int k = rng.Range(4);
        if (cell.y != 0) return false;
        var root = inst.transform;
        Vector3 d = root.rotation * (Quaternion.Euler(0f, k * 90f, 0f) * Vector3.forward);
        Vector3 from = root.TransformPoint(ProcGrid.CellToLocal(cell) + Vector3.up * 0.3f);
        if (!Wall(from, d, 20f, root, out var hit) || Vector3.Dot(hit.normal, -d) < 0.9f) return false;
        if (!Floor(hit.point - d * gap + Vector3.up * 1.2f, 2.5f, root, out var fh)) return false;
        pos = fh.point;
        rot = Quaternion.LookRotation(-d, Vector3.up);
        normal = hit.normal;
        return true;
    }

    /// <summary>
    /// ¿Es un fuego del mapa que prendería lo que se ponga a su lado? Antorchas de pared (también las apagadas: se pueden
    /// encender), braseros y lo que empiece ardiendo. Las antorchas de los jugadores no: no están igual en todos los equipos.
    /// </summary>
    public static bool IsMapFire(Flammable f, Transform mapRoot) =>
        f != null && f.transform.IsChildOf(mapRoot) && (f.IsBurning || f.startBurning || f.GetComponentInParent<WallTorch>() != null);

    /// <summary>Límites de las celdas del piso 0 del módulo en su espacio local (metros, de borde a borde).</summary>
    public static Bounds LocalBounds(ModuleShape shape)
    {
        bool any = false;
        var b = new Bounds();
        foreach (var c in shape.cells)
        {
            if (c.y != 0) continue;
            var p = ProcGrid.CellToLocal(c);
            var cb = new Bounds(p, new Vector3(ProcGrid.CellSize, 0f, ProcGrid.CellSize));
            if (!any) { b = cb; any = true; } else b.Encapsulate(cb);
        }
        return b;
    }
}
