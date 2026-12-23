using System.Collections.Generic;
using ProcGen;
using UnityEngine;

/// <summary>
/// Cuelga jaulas del techo de algunas salas (no la inicial), con su cuerda hasta la pared más cercana (ver <see cref="HangingCage"/>).
/// Las jaulas de suelo las pone el PropPlacer (entrada "Cage", contra la pared). Determinista: flujo Mix(seed, 8600 + attempt).
/// La cornamusa (donde se quema la cuerda) nunca queda junto a una puerta ni a un fuego, encendido o no: la cuerda no empieza ardiendo.
/// Debajo no hay ninguna puerta: al caer no cierra el paso.
/// Salas cuyo suelo se hunde (2026-12-14): en torno al 90 % (<see cref="fragileRoomChance"/>; 60 % hasta el 2026-12-16, petición:
/// "las que cuelgan, que tengan mayor probabilidad de estar en una sala con suelo rompible") llevan una jaula entera encima
/// de la zona frágil y sin brasero debajo (al caer puede hundir el suelo); las demás, ninguna. Ni esas salas ni las de debajo
/// de un agujero entran en el reparto normal.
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
    public float ropeToCeiling = 0.65f;
    [Tooltip("Altura libre mínima bajo la jaula (m): se pasa por debajo.")]
    public float minClearance = 2.2f;
    [Tooltip("Altura de la cornamusa en la pared, donde se ata la cuerda (m): al alcance de la antorcha.")]
    public float cleatHeight = 1.7f;
    [Tooltip("Separación de la jaula con las paredes (m).")]
    public float wallMargin = 1.5f;
    public string roomTag = "Room";
    [Tooltip("Probabilidad de que una sala cuyo suelo se hunde lleve una jaula colgada encima de la zona frágil.")]
    [Range(0f, 1f)] public float fragileRoomChance = 0.9f;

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
        var fragileRooms = new List<int>();
        for (int m = 1; m < layout.modules.Count; m++)
        {
            var shape = b.Shapes[layout.modules[m].def];
            if (!shape.def.HasTag(roomTag) || shape.Floors != 1) continue;
            if (FloorHole(b.Instances[m]) != null && HasFragileDrop(shape)) fragileRooms.Add(m);
            else if (!HasHole(b.Instances[m], shape)) rooms.Add(m);
        }
        for (int i = 0; i < count && rooms.Count > 0; i++)
        {
            int pick = rng.Range(rooms.Count);
            int m = rooms[pick];
            rooms.RemoveAt(pick);
            if (!TryPlace(b, m, rng, null)) i--;   // si en esa sala no cabe, prueba otra
        }
        // Salas que se hunden, en orden de módulo: una tirada cada una.
        int threshold = Mathf.RoundToInt(fragileRoomChance * 1000f);
        foreach (int m in fragileRooms)
            if (rng.Range(1000) < threshold) TryPlace(b, m, rng, FloorHole(b.Instances[m]));
        Physics.SyncTransforms();
    }

    /// <summary>Zona del agujero del suelo del módulo (la que tapa el suelo frágil), si tiene.</summary>
    static HoleArea FloorHole(Module inst)
    {
        foreach (var h in inst.GetComponentsInChildren<HoleArea>()) if (!h.ceiling) return h;
        return null;
    }

    static bool HasFragileDrop(ModuleShape shape)
    {
        foreach (var c in shape.connectors) if (c.type == ConnectorType.DropDown && c.fragileFloor) return true;
        return false;
    }

    /// <summary>Agujero en el suelo o en el techo (sala de aterrizaje): ahí no se cuelga nada en el reparto normal.</summary>
    static bool HasHole(Module inst, ModuleShape shape)
    {
        if (inst.GetComponentInChildren<HoleArea>() != null) return true;
        foreach (var c in shape.connectors) if (c.type == ConnectorType.DropDown || c.type == ConnectorType.DropLanding) return true;
        return false;
    }

    /// <param name="zone">Si no es null, la jaula va entera encima de esta zona (suelo que se hunde) y sin brasero debajo.</param>
    bool TryPlace(MapBuilder b, int m, PcgRandom rng, HoleArea zone)
    {
        var inst = b.Instances[m];
        var root = inst.transform;
        var shape = b.Shapes[b.CurrentLayout.modules[m].def];
        var bounds = WallSpots.LocalBounds(shape);
        float sx = bounds.extents.x - wallMargin, sz = bounds.extents.z - wallMargin;
        var size = cagePrefab.size;
        if (zone != null)
        {
            // Dentro de la zona con la jaula girada de cualquier forma (lado mayor) y 10 cm de margen.
            float half = Mathf.Max(size.x, size.z) / 2f + 0.1f;
            sx = zone.size.x / 2f - half;
            sz = zone.size.y / 2f - half;
            bounds.center = root.InverseTransformPoint(zone.transform.position);
            bounds.center = new Vector3(bounds.center.x, 0f, bounds.center.z);
        }
        if (sx < 0f || sz < 0f) return false;
        var zones = PropPlacer.DoorZones(b, m);
        var walls = new List<RaycastHit>();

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
            if (zone != null && (!InsideZone(zone, floor.point, root.rotation * Quaternion.Euler(0f, yaw, 0f), size)
                                 || BrazierBelow(floor.point, Mathf.Max(size.x, size.z) / 2f + 0.5f, b.MapRoot))) continue;

            // Pared para atar la cuerda: en los ejes del módulo, desde la que la cuerda no roce la jaula al bajar. Se prueban
            // todas las que valen, de la más cercana a la más lejana (la más cercana puede tener una puerta o un fuego al lado).
            var pulley = new Vector3(floor.point.x, ceil.point.y - 0.05f, floor.point.z);
            float drop = pulley.y - (floor.point.y + cleatHeight);
            float overTop = pulley.y - (bottom + size.y) - 0.04f;
            var from = new Vector3(floor.point.x, floor.point.y + cleatHeight, floor.point.z);
            walls.Clear();
            for (int k = 0; k < 4; k++)
            {
                var d = root.rotation * (Quaternion.Euler(0f, k * 90f, 0f) * Vector3.forward);
                if (!WallSpots.Wall(from, d, 10f, root, out var h) || Vector3.Dot(h.normal, -d) < 0.9f) continue;
                float half = ((k & 1) == 0) == (yaw == 0) ? size.z / 2f : size.x / 2f;   // lo que sobresale la jaula hacia esa pared
                if (h.distance < drop * (half + 0.06f) / overTop) continue;
                int at = 0;
                while (at < walls.Count && walls[at].distance <= h.distance) at++;   // orden estable: a igual distancia, la primera k
                walls.Insert(at, h);
            }
            bool tied = false;
            RaycastHit wall = default;
            Vector3 cleat = default;
            foreach (var h in walls)
            {
                cleat = h.point + h.normal * 0.03f;
                if (WalkCheck.NearDoor(zones, cleat, 0.6f) || NearFire(cleat, 1.4f, b.MapRoot) || NearFire(Vector3.Lerp(cleat, pulley, 0.5f), 0.9f, b.MapRoot) || NearFire(pulley, 0.9f, b.MapRoot)) continue;
                // La cuerda no puede atravesar nada (un marco de puerta, otra cosa del mapa).
                if (!WallSpots.Clear(pulley + (cleat - pulley).normalized * 0.1f, cleat + h.normal * 0.08f, root)) continue;
                wall = h;
                tied = true;
                break;
            }
            if (!tied) continue;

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

    /// <summary>¿Cabe la planta de la jaula (girada 'rot', centrada en 'p') entera dentro de la zona, con 10 cm de margen?</summary>
    static bool InsideZone(HoleArea zone, Vector3 p, Quaternion rot, Vector3 size)
    {
        for (int i = 0; i < 4; i++)
        {
            var corner = p + rot * new Vector3((i & 1) == 0 ? -size.x / 2f : size.x / 2f, 0f, (i & 2) == 0 ? -size.z / 2f : size.z / 2f);
            if (!zone.Contains(corner, -0.1f)) return false;
        }
        return true;
    }

    /// <summary>¿Hay un brasero (o un fuego del mapa) debajo, a menos de 'radius' en horizontal?</summary>
    static bool BrazierBelow(Vector3 p, float radius, Transform mapRoot)
    {
        foreach (var br in mapRoot.GetComponentsInChildren<TippingBrazier>())
        {
            var d = br.transform.position - p;
            d.y = 0f;
            if (d.sqrMagnitude < radius * radius) return true;
        }
        foreach (var f in Flammable.All)
        {
            if (!WallSpots.IsMapFire(f, mapRoot)) continue;
            var d = f.FirePosition - p;
            d.y = 0f;
            if (d.sqrMagnitude < radius * radius) return true;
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
