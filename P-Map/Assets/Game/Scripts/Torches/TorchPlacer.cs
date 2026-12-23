using System.Collections.Generic;
using ProcGen;
using UnityEngine;

/// <summary>
/// Coloca antorchas de pared al generarse el mapa (también con el botón Generar fuera de Play). Determinista (semilla del mapa).
/// - Si un módulo tiene PlacementSlots de tipo Torch, usa esos (forward del slot = hacia fuera de la pared).
/// - Si no, busca paredes sola: lanza rayos desde el centro de cada celda hacia los bordes sin vecino ni puerta.
/// </summary>
[ExecuteAlways]
[RequireComponent(typeof(MapBuilder))]
public class TorchPlacer : MonoBehaviour, IGeneratedOrder
{
    /// <summary>El primero: jaulas y enredaderas se colocan después y se apartan de sus fuegos (nunca al revés).</summary>
    public int GeneratedOrder => 10;

    public WallTorch torchPrefab;

    [Header("Cantidad (modo automático)")]
    [Tooltip("Antorchas por celda de sala (0,5 = una cada dos celdas). Mínimo 1 por sala.")]
    [Range(0f, 2f)] public float torchesPerRoomCell = 0.5f;
    [Min(1)] public int maxPerModule = 4;
    [Tooltip("Pasillos: una antorcha por cada tantos metros de largo (lo que sobra, a suerte). 2026-12-14: con los pasillos de una pieza, " +
             "un 30 % por pasillo dejaba a oscuras los de 20 m.")]
    [Min(2f)] public float corridorTorchSpacing = 12f;
    [Tooltip("Altura del soporte en la pared (m).")]
    public float mountHeight = 1.6f;
    [Tooltip("Distancia mínima entre dos antorchas del mismo módulo (m).")]
    public float minSpacing = 2.5f;

    [Header("Estado inicial")]
    public bool startRoomLit = true;
    public string roomTag = "Room";

    [Header("Antorchas sueltas (loot normal, apagadas, en el suelo)")]
    public TorchItem looseTorchPrefab;
    [Tooltip("Cuántas en salas que no son la inicial.")]
    [Min(0)] public int looseTorches = 4;
    [Tooltip("Una más en la sala inicial (para probar a recogerla).")]
    public bool looseInStartRoom = true;

    [Header("Braseros (fuego fijo y siempre encendido para volver a encender antorchas)")]
    public Flammable brazierPrefab;
    [Tooltip("Cuántos por mapa, como mucho uno por sala (no en la inicial). Usa slots Brazier si la sala los tiene; si no, hacia el centro de la sala.")]
    [Min(0)] public int braziers = 2;
    [Tooltip("Braseros en pasillos (siempre arrimados a una pared, nunca en medio).")]
    [Min(0)] public int corridorBraziers = 1;
    [Tooltip("Probabilidad de uno más, en otra sala. 2026-12-23, petición: \"sube un 20 % la chance de braseros encendidos\": ya salen siempre " +
             "encendidos, así que hay más: de 3 por mapa a 3,6 de media.")]
    [Range(0f, 1f)] public float extraBrazierChance = 0.6f;
    [Tooltip("Parte central de la sala donde puede ir un brasero (0,5 = la mitad del ancho y del largo).")]
    [Range(0.2f, 1f)] public float brazierCenterShare = 0.5f;
    [Tooltip("Lado mínimo de una sala con brasero (m). 2026-12-14, queja: un brasero en la sala más pequeña, entre dos puertas que al abrirse la llenan.")]
    [Min(0f)] public float minBrazierRoomSide = 7.5f;

    public List<WallTorch> Torches { get; } = new List<WallTorch>();
    public List<TorchItem> LooseTorches { get; } = new List<TorchItem>();
    public List<Flammable> Braziers { get; } = new List<Flammable>();

    static readonly Vector3Int[] Dirs =
        { new Vector3Int(0, 0, 1), new Vector3Int(1, 0, 0), new Vector3Int(0, 0, -1), new Vector3Int(-1, 0, 0) };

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

    /// <summary>Quita las antorchas anteriores y coloca las del mapa actual. Se puede llamar varias veces.</summary>
    public void Place(MapBuilder b)
    {
        ClearTorches();
        if (torchPrefab == null || b.CurrentLayout == null || b.Shapes == null) return;
        Physics.SyncTransforms();
        var layout = b.CurrentLayout;
        var rng = new PcgRandom(PcgRandom.Mix(layout.seed, 2000 + layout.attempt));
        var placed = new List<Vector3>();

        for (int m = 0; m < layout.modules.Count; m++)
        {
            var shape = b.Shapes[layout.modules[m].def];
            var inst = b.Instances[m];
            var spots = new List<(Vector3 pos, Quaternion rot)>();

            foreach (var s in inst.GetSlots())
                if (s.type == SlotType.Torch) spots.Add((s.transform.position, s.transform.rotation));

            int count;
            bool manual = spots.Count > 0;
            if (manual) count = spots.Count;   // slots puestos a mano: todos
            else
            {
                FindWalls(inst, shape, spots);
                // torchesPerRoomCell = por cada 16 m² de planta (lo que medía una celda antes de la rejilla de 0,5 m).
                float area16 = shape.cells.Length * ProcGrid.CellSize * ProcGrid.CellSize / 16f;
                count = shape.def.HasTag(roomTag)
                    ? Mathf.Clamp(Mathf.RoundToInt(area16 * torchesPerRoomCell), 1, maxPerModule)
                    : CorridorTorches(shape, rng);
            }

            placed.Clear();
            int made = 0;
            while (made < count && spots.Count > 0)
            {
                int pick = rng.Range(spots.Count);
                var (pos, rot) = spots[pick];
                spots.RemoveAt(pick);
                if (!manual && TooClose(placed, pos)) continue;
                placed.Add(pos);
                made++;
                var t = Instantiate(torchPrefab, pos, rot, inst.transform);
                t.name = $"Torch_{Torches.Count:000}";
                t.Id = Torches.Count;
                t.itemPrefab = looseTorchPrefab;   // lo que te llevas al cogerla
                t.SetLit(startRoomLit && m == 0, true);
                Torches.Add(t);
            }
        }

        PlaceBraziers(b);
        PlaceLoose(b);
    }

    /// <summary>Antorchas de un pasillo: una cada corridorTorchSpacing m de largo; la parte que sobra, con esa probabilidad.</summary>
    int CorridorTorches(ProcGen.ModuleShape shape, PcgRandom rng)
    {
        float length = Mathf.Max(Side(shape, true), Side(shape, false));
        int milli = Mathf.RoundToInt(length / corridorTorchSpacing * 1000f);
        int count = milli / 1000 + (rng.Range(1000) < milli % 1000 ? 1 : 0);
        return Mathf.Min(count, Mathf.Max(maxPerModule, Mathf.CeilToInt(length / corridorTorchSpacing)));
    }

    /// <summary>Lado del módulo (m) en x o en z, en su piso de abajo.</summary>
    static float Side(ProcGen.ModuleShape shape, bool x)
    {
        int lo = int.MaxValue, hi = int.MinValue;
        foreach (var c in shape.cells)
        {
            if (c.y != 0) continue;
            int v = x ? c.x : c.z;
            lo = Mathf.Min(lo, v);
            hi = Mathf.Max(hi, v);
        }
        return hi < lo ? 0f : (hi - lo + 1) * ProcGrid.CellSize;
    }

    /// <summary>Salas (no la inicial) con sitio para un brasero.</summary>
    List<int> BrazierRooms(MapBuilder b)
    {
        var rooms = RoomsExceptStart(b);
        rooms.RemoveAll(m =>
        {
            var shape = b.Shapes[b.CurrentLayout.modules[m].def];
            return Mathf.Min(Side(shape, true), Side(shape, false)) < minBrazierRoomSide;
        });
        return rooms;
    }

    List<int> RoomsExceptStart(MapBuilder b)
    {
        var rooms = new List<int>();
        var layout = b.CurrentLayout;
        for (int m = 1; m < layout.modules.Count; m++)
            if (b.Shapes[layout.modules[m].def].def.HasTag(roomTag)) rooms.Add(m);
        return rooms;
    }

    /// <summary>
    /// ¿Está debajo de un agujero del techo (a menos de 'radius' del DropLanding, o dentro de sus HoleArea con margen)
    /// o al borde de un agujero del suelo marcado con HoleArea?
    /// </summary>
    static bool UnderHole(Module inst, Vector3 p, float radius) =>
        HoleArea.UnderCeilingHole(inst, p, 0.6f, radius) || HoleArea.OverFloorHole(inst, p, 0.5f);

    /// <summary>Braseros siempre encendidos en salas y pasillos al azar (otro flujo de la semilla). Son fijos: parte del mapa.</summary>
    void PlaceBraziers(MapBuilder b)
    {
        if (brazierPrefab == null) return;
        var layout = b.CurrentLayout;
        var rng = new PcgRandom(PcgRandom.Mix(layout.seed, 4000 + layout.attempt));
        var corridors = new List<int>();
        for (int m = 1; m < layout.modules.Count; m++)
        {
            var sh = b.Shapes[layout.modules[m].def];
            if (!sh.def.HasTag(roomTag) && sh.Floors == 1) corridors.Add(m);   // en la escalera no
        }
        var rooms = BrazierRooms(b);
        PlaceBraziersIn(b, rooms, braziers, false, rng);
        PlaceBraziersIn(b, corridors, corridorBraziers, true, rng);
        // Al final: los demás siguen saliendo donde salían con la misma semilla.
        if (rng.Range(1000) < Mathf.RoundToInt(extraBrazierChance * 1000f)) PlaceBraziersIn(b, rooms, 1, false, rng);
        Physics.SyncTransforms();
    }

    /// <summary>'count' braseros en módulos al azar de 'pool', como mucho uno en cada uno. Si en uno no cabe, prueba en otro.</summary>
    void PlaceBraziersIn(MapBuilder b, List<int> pool, int count, bool corridor, PcgRandom rng)
    {
        for (int made = 0; made < count && pool.Count > 0;)
        {
            int pick = rng.Range(pool.Count);
            int m = pool[pick];
            pool.RemoveAt(pick);
            if (TryBrazier(b, m, corridor, rng)) made++;
        }
    }

    bool TryBrazier(MapBuilder b, int m, bool corridor, PcgRandom rng)
    {
        var inst = b.Instances[m];
        var shape = b.Shapes[b.CurrentLayout.modules[m].def];
        var slots = new List<PlacementSlot>();
        foreach (var s in inst.GetSlots()) if (s.type == SlotType.Brazier) slots.Add(s);
        var zones = PropPlacer.DoorZones(b, m);
        var walk = PropPlacer.BuildWalk(b, m);
        if (walk == null) return false;
        for (int attempt = 0; attempt < 6; attempt++)
        {
            Vector3 pos;
            Quaternion rot;
            if (slots.Count > 0)
            {
                var s = slots[rng.Range(slots.Count)];
                pos = s.transform.position;
                rot = s.transform.rotation;
            }
            else if (corridor)
            {
                // En un pasillo, siempre arrimado a la pared.
                if (!WallSpots.Find(inst, shape, rng, 0.45f, out pos, out rot, out _)) continue;
                if (UnderHole(inst, pos, 2.1f)) continue;
            }
            else
            {
                // En una sala, hacia el centro (la parte central de 'brazierCenterShare').
                var bounds = WallSpots.LocalBounds(shape);
                var local = bounds.center + new Vector3(bounds.extents.x * brazierCenterShare * (rng.Range(-1000, 1001) / 1000f), 0f,
                                                        bounds.extents.z * brazierCenterShare * (rng.Range(-1000, 1001) / 1000f));
                if (!WallSpots.Floor(inst.transform.TransformPoint(local + Vector3.up * 1.5f), 3f, inst.transform, out var hit)) continue;
                pos = hit.point;
                if (UnderHole(inst, pos, 2.1f)) continue;   // ahí cae quien baja por el agujero
                rot = Quaternion.Euler(0f, rng.Range(4) * 90f, 0f);
            }
            if (WalkCheck.NearDoor(zones, pos, 0.45f)) continue;   // ni en el paso ni donde barre una puerta
            var br = Instantiate(brazierPrefab, pos, rot, inst.transform);
            Physics.SyncTransforms();
            if (!walk.Accept(br.gameObject)) { DestroyImmediate(br.gameObject); Physics.SyncTransforms(); continue; }
            br.name = $"Brazier_{Braziers.Count:00}";
            br.SetBurning(true, true);
            Braziers.Add(br);
            return true;
        }
        return false;
    }

    /// <summary>
    /// Antorchas sueltas en el suelo de salas al azar (otro flujo de la semilla: no cambia las de pared).
    /// Online: son objetos dinámicos → las crea el host.
    /// </summary>
    void PlaceLoose(MapBuilder b)
    {
        if (looseTorchPrefab == null) return;
        var layout = b.CurrentLayout;
        var rng = new PcgRandom(PcgRandom.Mix(layout.seed, 3000 + layout.attempt));
        var rooms = RoomsExceptStart(b);

        if (looseInStartRoom) SpawnLoose(b, 0, rng);
        for (int i = 0; i < looseTorches && rooms.Count > 0; i++)
            SpawnLoose(b, rooms[rng.Range(rooms.Count)], rng);
    }

    void SpawnLoose(MapBuilder b, int module, PcgRandom rng)
    {
        var shape = b.Shapes[b.CurrentLayout.modules[module].def];
        var inst = b.Instances[module];
        // Tumbada junto a una pared, a lo largo de ella (nunca en medio de la sala) y sin nada encima ni al lado.
        for (int attempt = 0; attempt < 8; attempt++)
        {
            if (!WallSpots.Find(inst, shape, rng, 0.4f, out var pos, out var back, out _)) continue;
            var along = Quaternion.Euler(0f, (back.eulerAngles.y + 90f + rng.Range(-15, 16)) % 360f, 0f);
            var low = pos + Vector3.up * 0.32f;
            if (Occupied(low, low + along * Vector3.forward * 0.6f, 0.2f, b.MapRoot) || UnderHole(inst, pos, 1.6f)) continue;
            var t = Instantiate(looseTorchPrefab, pos + Vector3.up * 0.06f, along * Quaternion.Euler(90f, 0f, 0f), inst.transform);
            t.name = $"LooseTorch_{LooseTorches.Count:00}";
            LooseTorches.Add(t);
            Physics.SyncTransforms();
            return;
        }
    }

    /// <summary>Hay algo del mapa en esa cápsula. Solo cuenta lo del mapa (no jugadores) para que sea igual en todos los equipos.</summary>
    static bool Occupied(Vector3 from, Vector3 to, float radius, Transform mapRoot)
    {
        foreach (var c in Physics.OverlapCapsule(from, to, radius, ~0, QueryTriggerInteraction.Ignore))
            if (mapRoot == null || c.transform.IsChildOf(mapRoot)) return true;
        return false;
    }

    bool TooClose(List<Vector3> placed, Vector3 p)
    {
        float min2 = minSpacing * minSpacing;
        foreach (var q in placed)
            if ((q - p).sqrMagnitude < min2) return true;
        return false;
    }

    void ClearTorches()
    {
        foreach (var t in Torches)
        {
            if (t == null) continue;
            t.gameObject.SetActive(false);   // sale de WallTorch.All al momento
            if (Application.isPlaying) Destroy(t.gameObject);
            else DestroyImmediate(t.gameObject);
        }
        Torches.Clear();

        foreach (var t in LooseTorches)
            if (t != null && t.Holder == null) Kill(t.gameObject);   // las que lleva un jugador se quedan con él
        LooseTorches.Clear();
        foreach (var br in Braziers) if (br != null) Kill(br.gameObject);
        Braziers.Clear();

        // Antorchas tiradas fuera del mapa (lanzadas en el mapa anterior) que ya no son de nadie.
        if (Application.isPlaying)
            foreach (var t in FindObjectsByType<TorchItem>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                if (t.transform.parent == null && t.CurrentState == TorchItem.State.World && (t.LastHolder == null || t.LastHolder.Owned != t))
                    Kill(t.gameObject);
    }

    static void Kill(GameObject go)
    {
        go.SetActive(false);
        if (Application.isPlaying) Destroy(go); else DestroyImmediate(go);
    }

    /// <summary>Paredes del módulo: bordes de celda sin celda vecina ni conector, confirmados con un rayo.</summary>
    void FindWalls(Module inst, ModuleShape shape, List<(Vector3, Quaternion)> spots)
    {
        var cells = new HashSet<Vector3Int>(shape.cells);
        var doors = new HashSet<(Vector3Int, Vector3Int)>();
        foreach (var c in shape.connectors)
            if (c.dir.y == 0) doors.Add((c.owner, c.dir));

        var root = inst.transform;
        foreach (var cell in shape.cells)
            foreach (var d in Dirs)
            {
                if (cells.Contains(cell + d) || doors.Contains((cell, d))) continue;
                var origin = root.TransformPoint(ProcGrid.CellToLocal(cell) + Vector3.up * mountHeight);
                var dir = root.TransformDirection((Vector3)d);
                if (!Physics.Raycast(origin, dir, out var hit, ProcGrid.HalfCell + 0.3f, ~0, QueryTriggerInteraction.Ignore)) continue;
                if (!hit.collider.transform.IsChildOf(root) || Vector3.Dot(hit.normal, -dir) < 0.9f) continue;
                spots.Add((hit.point, Quaternion.LookRotation(hit.normal)));
            }
    }
}
