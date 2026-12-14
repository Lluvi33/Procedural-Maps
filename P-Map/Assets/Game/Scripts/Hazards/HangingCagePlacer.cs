using System.Collections.Generic;
using ProcGen;
using UnityEngine;

/// <summary>
/// Cuelga jaulas del techo de algunas salas (no la inicial), con su cuerda hasta la pared más cercana (ver <see cref="HangingCage"/>).
/// Las jaulas de suelo las pone el PropPlacer (entrada "Cage", contra la pared). Determinista: flujo Mix(seed, 8600 + attempt).
/// La cornamusa (donde se quema la cuerda) nunca queda junto a una puerta ni a un fuego, encendido o no: la cuerda no empieza ardiendo.
/// Debajo no hay ninguna puerta: al caer no cierra el paso.
/// </summary>
[ExecuteAlways]
[RequireComponent(typeof(MapBuilder))]
public class HangingCagePlacer : MonoBehaviour, IGeneratedOrder
{
    /// <summary>Después de las antorchas y los braseros (se aparta de ellos) y antes que enredaderas y objetos (se apartan de ella).</summary>
    public int GeneratedOrder => 40;

    public HangingCage cagePrefab;
    [Tooltip("Jaulas colgadas por mapa (como mucho una por sala).")]
    [Min(0)] public int count = 3;
    [Tooltip("Cuerda entre el techo y la jaula (m).")]
    public float ropeToCeiling = 0.7f;
    [Tooltip("Altura libre mínima bajo la jaula (m): se pasa por debajo.")]
    public float minClearance = 2.2f;
    [Tooltip("Altura de la cornamusa en la pared, donde se ata la cuerda (m): al alcance de la antorcha.")]
    public float cleatHeight = 1.7f;
    [Tooltip("Separación de la jaula con las paredes (m).")]
    public float wallMargin = 1.3f;
    public string roomTag = "Room";

    public List<HangingCage> Cages { get; } = new List<HangingCage>();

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
        if (cagePrefab == null || layout == null || b.Shapes == null) return;
        Physics.SyncTransforms();
        var rng = new PcgRandom(PcgRandom.Mix(layout.seed, 8600 + layout.attempt));
        var rooms = new List<int>();
        for (int m = 1; m < layout.modules.Count; m++)
        {
            var shape = b.Shapes[layout.modules[m].def];
            if (shape.def.HasTag(roomTag) && shape.Floors == 1) rooms.Add(m);
        }
        for (int i = 0; i < count && rooms.Count > 0; i++)
        {
            int pick = rng.Range(rooms.Count);
            int m = rooms[pick];
            rooms.RemoveAt(pick);
            if (!TryPlace(b, m, rng)) i--;   // si en esa sala no cabe, prueba otra
        }
        Physics.SyncTransforms();
    }

    bool TryPlace(MapBuilder b, int m, PcgRandom rng)
    {
        var inst = b.Instances[m];
        var root = inst.transform;
        var shape = b.Shapes[b.CurrentLayout.modules[m].def];
        var bounds = WallSpots.LocalBounds(shape);
        float sx = bounds.extents.x - wallMargin, sz = bounds.extents.z - wallMargin;
        if (sx < 0f || sz < 0f) return false;
        var zones = PropPlacer.DoorZones(b, m);
        var size = cagePrefab.size;

        for (int attempt = 0; attempt < 20; attempt++)
        {
            var local = bounds.center + new Vector3(sx * (rng.Range(-1000, 1001) / 1000f), 0f, sz * (rng.Range(-1000, 1001) / 1000f));
            int yaw = rng.Range(2) * 90;
            var top = root.TransformPoint(local + Vector3.up * 1.2f);
            if (!WallSpots.Floor(top, 2f, root, out var floor)) continue;
            if (!WallSpots.Wall(floor.point + Vector3.up * 0.5f, Vector3.up, 8f, root, out var ceil)) continue;
            float bottom = ceil.point.y - ropeToCeiling - size.y;
            if (bottom - floor.point.y < minClearance) continue;
            if (WalkCheck.NearDoor(zones, floor.point, Mathf.Max(size.x, size.z) / 2f + 0.15f)) continue;

            // Pared para atar la cuerda: la más cercana, en los ejes del módulo, desde la que la cuerda no roce la jaula al bajar.
            var pulley = new Vector3(floor.point.x, ceil.point.y - 0.05f, floor.point.z);
            float drop = pulley.y - (floor.point.y + cleatHeight);
            float overTop = pulley.y - (bottom + size.y) - 0.04f;
            var from = new Vector3(floor.point.x, floor.point.y + cleatHeight, floor.point.z);
            RaycastHit wall = default;
            float best = float.MaxValue;
            for (int k = 0; k < 4; k++)
            {
                var d = root.rotation * (Quaternion.Euler(0f, k * 90f, 0f) * Vector3.forward);
                if (!WallSpots.Wall(from, d, 10f, root, out var h) || Vector3.Dot(h.normal, -d) < 0.9f) continue;
                float half = ((k & 1) == 0) == (yaw == 0) ? size.z / 2f : size.x / 2f;   // lo que sobresale la jaula hacia esa pared
                if (h.distance < drop * (half + 0.06f) / overTop) continue;
                if (h.distance < best) { best = h.distance; wall = h; }
            }
            if (best == float.MaxValue) continue;
            var cleat = wall.point + wall.normal * 0.03f;
            if (WalkCheck.NearDoor(zones, cleat, 0.6f) || NearFire(cleat, 1.4f, b.MapRoot)) continue;
            // La cuerda no puede atravesar nada (un marco de puerta, otra cosa del mapa).
            if (!WallSpots.Clear(pulley + (cleat - pulley).normalized * 0.1f, cleat + wall.normal * 0.08f, root)) continue;

            var pos = new Vector3(floor.point.x, bottom, floor.point.z);
            var rot = root.rotation * Quaternion.Euler(0f, yaw, 0f);
            var cage = Instantiate(cagePrefab, pos, rot, root);
            cage.name = $"HangingCage_{Cages.Count:00}";
            Physics.SyncTransforms();
            cage.Rig(pulley, cleat, wall.normal);
            Cages.Add(cage);
            return true;
        }
        return false;
    }

    /// <summary>¿Hay un fuego del mapa cerca (antorcha de pared, brasero...)? La cuerda prendería sola.</summary>
    static bool NearFire(Vector3 p, float radius, Transform mapRoot)
    {
        foreach (var f in Flammable.All)
            if (WallSpots.IsMapFire(f, mapRoot) && (f.FirePosition - p).sqrMagnitude < radius * radius) return true;
        return false;
    }

    void Clear()
    {
        foreach (var c in Cages)
        {
            if (c == null) continue;
            c.gameObject.SetActive(false);
            if (Application.isPlaying) Destroy(c.gameObject); else DestroyImmediate(c.gameObject);
        }
        Cages.Clear();
    }
}
