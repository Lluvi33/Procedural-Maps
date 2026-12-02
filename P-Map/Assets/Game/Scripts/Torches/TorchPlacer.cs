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

    public List<WallTorch> Torches { get; } = new List<WallTorch>();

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
