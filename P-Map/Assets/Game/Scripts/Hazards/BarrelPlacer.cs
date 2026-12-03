using System.Collections.Generic;
using ProcGen;
using UnityEngine;

/// <summary>
/// Pone barriles de pólvora en el mapa al generarse (también con el botón Generar fuera de Play). Determinista.
/// En slots Barrel si la sala los tiene; si no, en el suelo libre de una sala al azar (no en la inicial).
/// Online: son objetos dinámicos → los crearía el host.
/// </summary>
[ExecuteAlways]
[RequireComponent(typeof(MapBuilder))]
public class BarrelPlacer : MonoBehaviour
{
    public PowderBarrel barrelPrefab;
    [Min(0)] public int barrels = 5;
    [Tooltip("Uno en la sala inicial, para probarlo (lejos del spawn).")]
    public bool oneInStartRoom = true;
    public string roomTag = "Room";

    public List<PowderBarrel> Barrels { get; } = new List<PowderBarrel>();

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
        if (barrelPrefab == null || layout == null || b.Shapes == null) return;
        Physics.SyncTransforms();
        var rng = new PcgRandom(PcgRandom.Mix(layout.seed, 6000 + layout.attempt));
        var rooms = new List<int>();
        for (int m = 1; m < layout.modules.Count; m++)
            if (b.Shapes[layout.modules[m].def].def.HasTag(roomTag)) rooms.Add(m);

        if (oneInStartRoom) Spawn(b, 0, rng, b.GetSpawnPoint().position);
        for (int i = 0; i < barrels && rooms.Count > 0; i++)
            Spawn(b, rooms[rng.Range(rooms.Count)], rng, null);
    }

    void Spawn(MapBuilder b, int module, PcgRandom rng, Vector3? avoid)
    {
        var inst = b.Instances[module];
        Vector3 pos = default;
        Quaternion rot = Quaternion.identity;
        bool found = false;

        var slots = new List<PlacementSlot>();
        foreach (var s in inst.GetSlots()) if (s.type == SlotType.Barrel) slots.Add(s);
        if (slots.Count > 0)
        {
            var s = slots[rng.Range(slots.Count)];
            pos = s.transform.position;
            rot = s.transform.rotation;
            found = !Occupied(pos + Vector3.up * 0.5f, 0.4f, b.MapRoot);
        }
        var shape = b.Shapes[b.CurrentLayout.modules[module].def];
        for (int attempt = 0; attempt < 6 && !found; attempt++)
        {
            var cell = shape.cells[rng.Range(shape.cells.Length)];
            var offset = new Vector3(rng.Range(-110, 111) / 100f, 0f, rng.Range(-110, 111) / 100f);
            rot = Quaternion.Euler(0f, rng.Range(360), 0f);
            var top = inst.transform.TransformPoint(ProcGrid.CellToLocal(cell) + offset + Vector3.up * 1.5f);
            if (!Physics.Raycast(top, Vector3.down, out var hit, 3f, ~0, QueryTriggerInteraction.Ignore)) continue;
            if (!hit.collider.transform.IsChildOf(inst.transform)) continue;
            if (avoid.HasValue && (hit.point - avoid.Value).sqrMagnitude < 2.5f * 2.5f) continue;   // no encima del spawn
            pos = hit.point;
            found = !Occupied(pos + Vector3.up * 0.5f, 0.42f, b.MapRoot);
        }
        if (!found) return;
        var bar = Instantiate(barrelPrefab, pos + Vector3.up * 0.01f, rot, inst.transform);
        bar.name = $"Barrel_{Barrels.Count:00}";
        Barrels.Add(bar);
        Physics.SyncTransforms();
    }

    /// <summary>Hay algo del mapa en esa esfera (no cuenta jugadores: igual en todos los equipos).</summary>
    static bool Occupied(Vector3 center, float radius, Transform mapRoot)
    {
        foreach (var c in Physics.OverlapSphere(center, radius, ~0, QueryTriggerInteraction.Ignore))
            if (mapRoot == null || c.transform.IsChildOf(mapRoot)) return true;
        return false;
    }

    void Clear()
    {
        foreach (var bar in Barrels)
        {
            if (bar == null) continue;
            bar.gameObject.SetActive(false);
            if (Application.isPlaying) Destroy(bar.gameObject); else DestroyImmediate(bar.gameObject);
        }
        Barrels.Clear();
    }
}
