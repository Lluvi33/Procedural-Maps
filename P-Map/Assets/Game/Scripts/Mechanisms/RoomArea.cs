using System.Collections.Generic;
using ProcGen;
using UnityEngine;

/// <summary>
/// Una sala del mapa en el mundo (2026-12-22, para los eventos de la mazmorra): caja interior (entre paredes), suelo,
/// puertas usadas y utilidades para poner cosas en sus paredes. Los módulos solo giran de 90 en 90: la caja sigue alineada.
/// </summary>
public class RoomArea
{
    public int module;
    public Module inst;
    public ModuleShape shape;
    /// <summary>Interior en mundo (dentro de las paredes de 0,2 m), del suelo a 'height'.</summary>
    public Bounds bounds;
    public float floorY;
    /// <summary>Huecos de puerta usados (centro del hueco en el suelo) y su dirección hacia fuera de la sala.</summary>
    public readonly List<(Vector3 pos, Vector3 outward)> doors = new List<(Vector3, Vector3)>();

    public Vector3 Center => new Vector3(bounds.center.x, floorY, bounds.center.z);

    public static RoomArea Of(MapBuilder b, int m)
    {
        var layout = b.CurrentLayout;
        var r = new RoomArea { module = m, inst = b.Instances[m], shape = b.Shapes[layout.modules[m].def] };
        var lb = WallSpots.LocalBounds(r.shape);
        var t = r.inst.transform;
        var c0 = t.TransformPoint(lb.min);
        var c1 = t.TransformPoint(lb.max);
        var min = Vector3.Min(c0, c1);
        var max = Vector3.Max(c0, c1);
        r.floorY = t.position.y;
        min.y = r.floorY;
        max.y = r.floorY + 4.4f;
        min += new Vector3(0.2f, 0f, 0.2f);
        max -= new Vector3(0.2f, 0f, 0.2f);
        r.bounds = new Bounds((min + max) * 0.5f, max - min);
        var conns = r.inst.GetConnectors();
        foreach (var l in layout.links)
        {
            int ci = l.moduleA == m ? l.connA : l.moduleB == m ? l.connB : -1;
            if (ci < 0 || ci >= conns.Length) continue;
            var c = conns[ci].transform;
            var o = c.forward; o.y = 0f;
            r.doors.Add((c.position, o.normalized));
        }
        return r;
    }

    /// <summary>¿Dentro de la sala, a ≥ 'inset' m de las paredes?</summary>
    public bool Contains(Vector3 p, float inset = 0f)
    {
        var b = bounds;
        return p.x > b.min.x + inset && p.x < b.max.x - inset && p.z > b.min.z + inset && p.z < b.max.z - inset &&
               p.y > b.min.y - 0.5f && p.y < b.max.y + 0.3f;
    }

    public float DistanceToDoor(Vector3 p)
    {
        float best = float.MaxValue;
        foreach (var d in doors) best = Mathf.Min(best, Flat(d.pos - p).magnitude);
        return best;
    }

    /// <summary>Un sitio en una pared de la sala (no junto a una puerta): punto en la pared, normal hacia la sala.</summary>
    public bool WallSpot(PcgRandom rng, float minDoorDist, out Vector3 wallPoint, out Vector3 normal, List<Vector3> avoid = null, float avoidDist = 1.5f)
    {
        for (int i = 0; i < 30; i++)
        {
            if (!WallSpots.Find(inst, shape, rng, 0.05f, out var pos, out _, out var n)) continue;
            if (!Contains(pos + n * 0.3f, -0.3f)) continue;
            var wp = pos - n * 0.05f;
            if (DistanceToDoor(wp) < minDoorDist) continue;
            bool ok = true;
            if (avoid != null) foreach (var a in avoid) if (Flat(a - wp).magnitude < avoidDist) { ok = false; break; }
            if (!ok) continue;
            wallPoint = wp;
            normal = n;
            return true;
        }
        wallPoint = default;
        normal = default;
        return false;
    }

    public static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

    /// <summary>Copia del material con otro color (para piezas de prueba hechas con primitivas).</summary>
    public static Material Tint(Material src, Color c, float emission = 0f)
    {
        if (src == null) return null;
        var m = new Material(src) { name = src.name };   // el nombre dice de qué es (Matter)
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        if (m.HasProperty("_Color")) m.SetColor("_Color", c);
        if (m.HasProperty("_EmissionColor"))
        {
            if (emission > 0f) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", c * emission); }
            else m.SetColor("_EmissionColor", Color.black);
        }
        return m;
    }
}
