using System.Collections.Generic;
using ProcGen;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;

/// <summary>
/// Pone los monstruos al generarse el mapa (2026-12-16: de momento uno, el golem de pruebas): en salas a ≥
/// <see cref="minHopsFromStart"/> módulos de la inicial, sobre el NavMesh. Determinista (Mix(seed, 8900 + attempt)), aunque
/// online los crearía el host. Pruebas: F9 trae el primero a ~10 m del jugador (por el NavMesh).
/// En el mapa del juego se ven como un punto rojo grande (DungeonMap.showMonsters; quitarlo fuera de las pruebas).
/// </summary>
[ExecuteAlways]
[RequireComponent(typeof(MapBuilder))]
public class MonsterSpawner : MonoBehaviour, IGeneratedOrder
{
    /// <summary>El último: lo demás ya está puesto.</summary>
    public int GeneratedOrder => 70;

    public MonsterAI prefab;
    [Min(0)] public int count = 1;
    [Tooltip("Módulos (salas y pasillos) que hay que cruzar como mínimo desde la sala inicial hasta su sala.")]
    [Min(0)] public int minHopsFromStart = 3;
    public string roomTag = "Room";

    public List<MonsterAI> Monsters { get; } = new List<MonsterAI>();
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
        if (prefab == null || layout == null || b.Shapes == null || count <= 0) return;
        var rng = new PcgRandom(PcgRandom.Mix(layout.seed, 8900 + layout.attempt));
        int n = layout.modules.Count;
        var adj = new List<int>[n];
        for (int i = 0; i < n; i++) adj[i] = new List<int>();
        foreach (var l in layout.links) { adj[l.moduleA].Add(l.moduleB); adj[l.moduleB].Add(l.moduleA); }
        var hops = new int[n];
        for (int i = 0; i < n; i++) hops[i] = int.MaxValue;
        var q = new Queue<int>();
        hops[0] = 0;
        q.Enqueue(0);
        while (q.Count > 0) { int a = q.Dequeue(); foreach (int c in adj[a]) if (hops[c] == int.MaxValue) { hops[c] = hops[a] + 1; q.Enqueue(c); } }
        var rooms = new List<int>();
        for (int m = 1; m < n; m++)
            if (b.Shapes[layout.modules[m].def].def.HasTag(roomTag) && b.Shapes[layout.modules[m].def].Floors == 1 && hops[m] != int.MaxValue && hops[m] >= minHopsFromStart)
                rooms.Add(m);
        if (rooms.Count == 0) for (int m = 1; m < n; m++) if (b.Shapes[layout.modules[m].def].def.HasTag(roomTag)) rooms.Add(m);
        for (int i = 0; i < count && rooms.Count > 0; i++)
        {
            int m = rooms[rng.Range(rooms.Count)];
            var shape = b.Shapes[layout.modules[m].def];
            var root = b.Instances[m].transform;
            var center = root.TransformPoint(WallSpots.LocalBounds(shape).center);
            if (!NavMesh.SamplePosition(center, out var hit, 4f, NavMesh.AllAreas)) continue;
            var mon = Instantiate(prefab, hit.position, Quaternion.Euler(0f, rng.Range(360), 0f), b.MapRoot);
            mon.name = $"{prefab.name}_{Monsters.Count:00}";
            Monsters.Add(mon);
        }
    }

    void Update()
    {
        if (!Application.isPlaying || Keyboard.current == null || !Keyboard.current.f9Key.wasPressedThisFrame) return;
        BringNearPlayer(10f);
    }

    /// <summary>Pruebas: pone el primer monstruo vivo a ~'distance' m del jugador, en un sitio al que se llega andando.</summary>
    public bool BringNearPlayer(float distance)
    {
        var b = _builder != null ? _builder : GetComponent<MapBuilder>();
        MonsterAI mon = null;
        foreach (var m in Monsters) if (m != null && m.Current != MonsterAI.State.Dead) { mon = m; break; }
        if (mon == null || b.player == null) return false;
        var p = b.player.position;
        for (int i = 0; i < 24; i++)
        {
            float a = i * 15f * Mathf.Deg2Rad;
            var at = p + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * distance;
            if (!NavMesh.SamplePosition(at, out var hit, 2f, NavMesh.AllAreas) || Mathf.Abs(hit.position.y - p.y) > 1.5f) continue;
            var path = new NavMeshPath();
            if (!NavMesh.CalculatePath(hit.position, p, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete) continue;
            mon.Place(hit.position);
            Debug.Log($"[Monstruo] {mon.name} traído a {Vector3.Distance(hit.position, p):0.0} m del jugador");
            return true;
        }
        return false;
    }

    void Clear()
    {
        foreach (var m in Monsters)
        {
            if (m == null) continue;
            m.gameObject.SetActive(false);
            if (Application.isPlaying) Destroy(m.gameObject); else DestroyImmediate(m.gameObject);
        }
        Monsters.Clear();
    }
}
