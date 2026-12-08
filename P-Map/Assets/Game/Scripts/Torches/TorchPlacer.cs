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
public class TorchPlacer : MonoBehaviour
{
    public WallTorch torchPrefab;

    [Header("Cantidad (modo automático)")]
    [Tooltip("Antorchas por celda de sala (0,5 = una cada dos celdas). Mínimo 1 por sala.")]
    [Range(0f, 2f)] public float torchesPerRoomCell = 0.5f;
    [Min(1)] public int maxPerModule = 4;
    [Tooltip("Probabilidad de una antorcha en cada pasillo.")]
    [Range(0f, 1f)] public float corridorChance = 0.3f;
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
    [Tooltip("Cuántos por mapa, como mucho uno por sala (no en la inicial). Usa slots Brazier si la sala los tiene.")]
    [Min(0)] public int braziers = 2;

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
                count = shape.def.HasTag(roomTag)
                    ? Mathf.Clamp(Mathf.RoundToInt(shape.cells.Length * torchesPerRoomCell), 1, maxPerModule)
                    : (rng.Range(1000) < Mathf.RoundToInt(corridorChance * 1000f) ? 1 : 0);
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
                t.SetLit(startRoomLit && m == 0, true);
                Torches.Add(t);
            }
        }

        PlaceBraziers(b);
        PlaceLoose(b);
    }

    List<int> RoomsExceptStart(MapBuilder b)
    {
        var rooms = new List<int>();
        var layout = b.CurrentLayout;
        for (int m = 1; m < layout.modules.Count; m++)
            if (b.Shapes[layout.modules[m].def].def.HasTag(roomTag)) rooms.Add(m);
        return rooms;
    }

    /// <summary>Braseros siempre encendidos en salas al azar (otro flujo de la semilla). Son fijos: parte del mapa.</summary>
    /// <summary>¿Está a menos de 'radius' (en horizontal) de un agujero del techo (DropLanding) del módulo?</summary>
    static bool UnderHole(Module inst, Vector3 p, float radius)
    {
        foreach (var c in inst.GetConnectors())
        {
            if (c == null || c.type != ConnectorType.DropLanding) continue;
            Vector3 d = c.transform.position - p;
            d.y = 0f;
            if (d.sqrMagnitude < radius * radius) return true;
        }
        return false;
    }

    void PlaceBraziers(MapBuilder b)
    {
        if (brazierPrefab == null || braziers <= 0) return;
        var layout = b.CurrentLayout;
        var rng = new PcgRandom(PcgRandom.Mix(layout.seed, 4000 + layout.attempt));
        var rooms = RoomsExceptStart(b);
        for (int i = 0; i < braziers && rooms.Count > 0; i++)
        {
            int pick = rng.Range(rooms.Count);
            int m = rooms[pick];
            rooms.RemoveAt(pick);
            var inst = b.Instances[m];
            var shape = b.Shapes[layout.modules[m].def];
            Vector3 pos;
            Quaternion rot;
            var slots = new List<PlacementSlot>();
            foreach (var s in inst.GetSlots()) if (s.type == SlotType.Brazier) slots.Add(s);
            if (slots.Count > 0)
            {
                var s = slots[rng.Range(slots.Count)];
                pos = s.transform.position;
                rot = s.transform.rotation;
            }
            else
            {
                // Centro de una celda al azar (lejos de las paredes y de los huecos de puerta).
                var cell = shape.cells[rng.Range(shape.cells.Length)];
                var top = inst.transform.TransformPoint(ProcGrid.CellToLocal(cell) + Vector3.up * 1.5f);
                if (!Physics.Raycast(top, Vector3.down, out var hit, 3f, ~0, QueryTriggerInteraction.Ignore)) continue;
                if (UnderHole(inst, hit.point, 2.1f)) continue;   // ahí cae quien baja por el agujero
                pos = hit.point;
                rot = Quaternion.Euler(0f, rng.Range(4) * 90f, 0f);
            }
            if (WalkCheck.NearDoor(PropPlacer.DoorZones(b, m), pos, 0.45f)) continue;   // ni en el paso ni donde barre una puerta
            var walk = PropPlacer.BuildWalk(b, m);
            var br = Instantiate(brazierPrefab, pos, rot, inst.transform);
            Physics.SyncTransforms();
            if (walk == null || !walk.Accept(br.gameObject)) { DestroyImmediate(br.gameObject); Physics.SyncTransforms(); continue; }
            br.name = $"Brazier_{Braziers.Count:00}";
            br.SetBurning(true, true);
            Braziers.Add(br);
        }
        Physics.SyncTransforms();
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
        var root = b.Instances[module].transform;
        // Hasta 4 intentos: que caiga en el suelo del módulo y no encima de un brasero u otro objeto.
        RaycastHit hit = default;
        bool found = false;
        float yaw = 0f;
        for (int attempt = 0; attempt < 4 && !found; attempt++)
        {
            var cell = shape.cells[rng.Range(shape.cells.Length)];
            var offset = new Vector3(rng.Range(-100, 101) / 100f, 0f, rng.Range(-100, 101) / 100f);
            yaw = rng.Range(360);
            var top = root.TransformPoint(ProcGrid.CellToLocal(cell) + offset + Vector3.up * 1.5f);
            found = Physics.Raycast(top, Vector3.down, out hit, 3f, ~0, QueryTriggerInteraction.Ignore)
                    && hit.collider.transform.IsChildOf(root) && hit.collider.GetComponentInParent<Flammable>() == null
                    && !Occupied(hit.point + Vector3.up * 0.45f, 0.4f, b.MapRoot)
                    && !UnderHole(b.Instances[module], hit.point, 1.6f);
        }
        if (!found) return;
        var rot = Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(90f, 0f, 0f);   // tumbada
        var t = Instantiate(looseTorchPrefab, hit.point + Vector3.up * 0.06f, rot, root);
        t.name = $"LooseTorch_{LooseTorches.Count:00}";
        LooseTorches.Add(t);
        Physics.SyncTransforms();
    }

    /// <summary>Hay algo del mapa en esa esfera. Solo cuenta lo del mapa (no jugadores) para que sea igual en todos los equipos.</summary>
    static bool Occupied(Vector3 center, float radius, Transform mapRoot)
    {
        foreach (var c in Physics.OverlapSphere(center, radius, ~0, QueryTriggerInteraction.Ignore))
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
