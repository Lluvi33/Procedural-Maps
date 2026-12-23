using System.Collections.Generic;
using ProcGen;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;

/// <summary>
/// Pone los monstruos al generarse el mapa (2026-12-16: de momento uno, el golem de pruebas): en salas a ≥
/// <see cref="minHopsFromStart"/> módulos de la inicial, sobre el NavMesh. Determinista (Mix(seed, 8900 + attempt)), aunque
/// online los crearía el host. Pruebas: F9 trae el golem y F10 el Cinder a ~10 m del jugador (por el NavMesh).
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
    [Tooltip("Segundo tipo (2026-12-16: el Cinder, golem de fuego). Se pone después del primero: no cambia dónde sale el golem.")]
    public MonsterAI secondPrefab;
    [Min(0)] public int secondCount = 1;
    [Tooltip("Más tipos, uno de cada (2026-12-16: el Sentinel). Después de los dos primeros: no cambian dónde salen.")]
    public List<MonsterAI> extraPrefabs = new List<MonsterAI>();
    [Tooltip("Si es > 0: en cada mapa salen solo estos monstruos, de tipos distintos elegidos al azar entre todos (prefab, " +
             "secondPrefab y extraPrefabs). 2026-12-16: \"solo 2 monstruos al azar de los que hay\". 0 = todos (count + secondCount + uno de cada extra).")]
    [Min(0)] public int randomTotal = 1;   // 2 hasta el 2026-12-22: DungeonEvents pone además el guardián, y a veces cambia este por un especial
    [Tooltip("Con varios pisos (2026-12-23, el usuario: \"que los monstruos aparezcan a partir del segundo, y cada vez que bajes un piso haya más\"): " +
             "primer piso con monstruos. La entrada es el 0.")]
    [Min(1)] public int firstFloor = 2;
    [Tooltip("Monstruos en ese piso y cuántos más en cada piso que se baja (2.º: 1, 3.º: 2, 4.º: 3...). El guardián cuenta en el suyo.")]
    [Min(0)] public int morePerFloor = 1;
    [Tooltip("Módulos (salas y pasillos) que hay que cruzar como mínimo desde la sala inicial hasta su sala.")]
    [Min(0)] public int minHopsFromStart = 3;
    [Tooltip("Distancia en línea recta mínima a la sala inicial (m). 2026-12-16, playtest: con 3 módulos salía a 21 m, oía los " +
             "pasos a 13 m y llegaba a la sala inicial a los 8 s. Si ninguna sala cumple, se ignora.")]
    public float minDistanceFromStart = 30f;
    public string roomTag = "Room";

    /// <summary>Monstruos que tocan en ese piso (0 = entrada). -1 = mapa de un solo piso: manda <see cref="randomTotal"/>.</summary>
    public int WantOn(Layout layout, int depth) => layout.MaxDepth() < firstFloor ? -1 : Mathf.Max(0, depth - firstFloor + 1) * morePerFloor;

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
            if (!b.Shapes[layout.modules[m].def].def.HasTag(TreasureRoom.Tag) && b.Shapes[layout.modules[m].def].def.HasTag(roomTag) && b.Shapes[layout.modules[m].def].Floors == 1 && hops[m] != int.MaxValue && hops[m] >= minHopsFromStart)
                rooms.Add(m);
        Vector3 Center(int m) => b.Instances[m].transform.TransformPoint(WallSpots.LocalBounds(b.Shapes[layout.modules[m].def]).center);
        var startPos = Center(0);
        var far = rooms.FindAll(m => Vector3.Distance(Center(m), startPos) >= minDistanceFromStart);
        if (far.Count > 0) rooms = far;
        if (rooms.Count == 0) for (int m = 1; m < n; m++) if (b.Shapes[layout.modules[m].def].def.HasTag(roomTag)) rooms.Add(m);
        if (WantOn(layout, 0) >= 0)
        {
            ByFloor(b, layout, hops, rng);
            return;
        }
        var kinds = new List<MonsterAI>();
        if (randomTotal > 0)
        {
            // 'randomTotal' tipos distintos al azar entre todos.
            var pool = new List<MonsterAI>();
            foreach (var k in new[] { prefab, secondPrefab }) if (k != null && !pool.Contains(k)) pool.Add(k);
            foreach (var k in extraPrefabs) if (k != null && !pool.Contains(k)) pool.Add(k);
            for (int k = 0; k < randomTotal && pool.Count > 0; k++) { int pick = rng.Range(pool.Count); kinds.Add(pool[pick]); pool.RemoveAt(pick); }
        }
        else
        {
            for (int k = 0; k < count; k++) kinds.Add(prefab);
            for (int k = 0; k < secondCount; k++) kinds.Add(secondPrefab);
            kinds.AddRange(extraPrefabs);
        }
        for (int i = 0; i < kinds.Count && rooms.Count > 0; i++)
        {
            var kind = kinds[i];
            if (kind == null) continue;
            int m = rooms[rng.Range(rooms.Count)];
            if (rooms.Count > 1) rooms.Remove(m);   // cada uno en una sala (playtest 4: dos en la misma llegaban juntos)
            Spawn(b, kind, m, rng);
        }
    }

    /// <summary>Los de cada piso, de tipos distintos mientras haya, cada uno en una sala y no en la que da a la escalera por la que se baja.</summary>
    void ByFloor(MapBuilder b, Layout layout, int[] hops, PcgRandom rng)
    {
        var pool = new List<MonsterAI>();
        for (int d = firstFloor; d <= layout.MaxDepth(); d++)
        {
            var rooms = RoomsOn(b, d, hops);
            for (int i = WantOn(layout, d); i > 0 && rooms.Count > 0; i--)
            {
                if (pool.Count == 0)
                {
                    foreach (var k in new[] { prefab, secondPrefab }) if (k != null && !pool.Contains(k)) pool.Add(k);
                    foreach (var k in extraPrefabs) if (k != null && !pool.Contains(k)) pool.Add(k);
                }
                int pick = rng.Range(pool.Count), at = rng.Range(rooms.Count);
                Spawn(b, pool[pick], rooms[at], rng);
                pool.RemoveAt(pick);
                rooms.RemoveAt(at);
            }
        }
    }

    /// <summary>Salas de ese piso donde puede salir un monstruo: no la del tesoro ni, si hay otras, las que están nada más bajar.</summary>
    public List<int> RoomsOn(MapBuilder b, int depth, int[] hops)
    {
        var layout = b.CurrentLayout;
        var rooms = new List<int>();
        int first = int.MaxValue;
        for (int m = 1; m < layout.modules.Count; m++)
        {
            var s = b.Shapes[layout.modules[m].def];
            if (layout.Depth(m) != depth || s.Floors != 1 || !s.def.HasTag(roomTag) || s.def.HasTag(TreasureRoom.Tag)) continue;
            rooms.Add(m);
            first = Mathf.Min(first, hops[m]);
        }
        var far = rooms.FindAll(m => hops[m] > first + 1);
        return far.Count >= Mathf.Max(1, WantOn(layout, depth)) ? far : rooms;
    }

    void Spawn(MapBuilder b, MonsterAI kind, int m, PcgRandom rng)
    {
        {
            var center = b.Instances[m].transform.TransformPoint(WallSpots.LocalBounds(b.Shapes[b.CurrentLayout.modules[m].def]).center);
            if (!NavMesh.SamplePosition(center, out var hit, 4f, NavMesh.AllAreas)) return;
            // Lejos de las placas de presión (playtest 2: el Sentinel salió encima de una y la pisó en el segundo 0).
            for (int k = 0; k < 5 && NearPlate(hit.position); k++)
            {
                var off = Quaternion.Euler(0f, k * 72f, 0f) * Vector3.forward * 3f;
                if (NavMesh.SamplePosition(center + off, out var h2, 2f, NavMesh.AllAreas)) hit = h2;
            }
            var mon = Instantiate(kind, hit.position, Quaternion.Euler(0f, rng.Range(360), 0f), b.MapRoot);
            mon.name = $"{kind.name}_{Monsters.Count:00}";
            Monsters.Add(mon);
        }
    }

    static bool NearPlate(Vector3 p)
    {
        foreach (var pl in PressurePlate.All)
            if (pl != null && Vector3.Distance(pl.transform.position, p) < 2.5f) return true;
        return false;
    }

    int _nextExtra;

    void Update()
    {
        if (!Application.isPlaying || Keyboard.current == null) return;
        if (Keyboard.current.f9Key.wasPressedThisFrame) BringNearPlayer(10f);
        if (Keyboard.current.f10Key.wasPressedThisFrame) BringNearPlayer(10f, secondPrefab);   // pruebas: el Cinder
        // Los extra (Sentinel, Gloom, Snuffer, Listener...): cada F11, el siguiente.
        if (Keyboard.current.f11Key.wasPressedThisFrame && extraPrefabs.Count > 0)
        {
            for (int i = 0; i < extraPrefabs.Count; i++)
            {
                var kind = extraPrefabs[_nextExtra++ % extraPrefabs.Count];
                if (kind != null && BringNearPlayer(10f, kind)) break;
            }
        }
    }

    /// <summary>Pruebas: pone el primer monstruo vivo a ~'distance' m del jugador, en un sitio al que se llega andando.</summary>
    public bool BringNearPlayer(float distance, MonsterAI kind = null)
    {
        var b = _builder != null ? _builder : GetComponent<MapBuilder>();
        MonsterAI mon = null;
        string want = kind != null ? kind.name : prefab != null ? prefab.name : null;
        foreach (var m in Monsters) if (m != null && m.Current != MonsterAI.State.Dead && (want == null || m.name.StartsWith(want + "_"))) { mon = m; break; }
        // Si ese tipo no ha salido en este mapa (salen 2 al azar), se crea para la prueba.
        var make = kind != null ? kind : prefab;
        if (mon == null && make != null && b.player != null && b.MapRoot != null)
        {
            mon = Instantiate(make, b.player.position, Quaternion.identity, b.MapRoot);
            mon.name = $"{make.name}_{Monsters.Count:00}";
            Monsters.Add(mon);
        }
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

    /// <summary>Quita los que ha puesto (también cuando <see cref="DungeonEvents"/> pone un especial en su lugar).</summary>
    public void Clear()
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
