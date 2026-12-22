using System;
using System.Collections.Generic;
using ProcGen;
using UnityEngine;

/// <summary>
/// Pone objetos del mapa al generarse (también con el botón Generar fuera de Play): barriles de pólvora,
/// vasijas de aceite, cofres, mesas... Determinista: cada tipo usa su propio flujo de la semilla.
/// En slots del tipo indicado si la sala los tiene; si no, en el suelo libre de una sala al azar (no en la inicial).
/// Con sentido (2026-12-14, petición del usuario): lo que estorba al paso (barriles, vasijas, cofres, mesas, jaulas) solo sale
/// en salas y siempre arrimado a una pared, nunca en medio. Los derrames de aceite no estorban: van donde sea.
/// Modos: `count` repartidos al azar, `perRoom` (entre x e y en cada sala) o `atLootSlots` (en los puntos de loot del plan de poblado).
/// Online: son objetos dinámicos → los crearía el host.
/// </summary>
[ExecuteAlways]
[RequireComponent(typeof(MapBuilder))]
public class PropPlacer : MonoBehaviour, IGeneratedOrder
{
    /// <summary>El último de los que colocan: ve antorchas, braseros, puertas y jaulas colgadas.</summary>
    public int GeneratedOrder => 60;

    [Serializable]
    public class Entry
    {
        public string name = "Prop";
        public GameObject prefab;
        [Min(0)] public int count = 4;
        [Tooltip("Uno más en la sala inicial, para probarlo (lejos del spawn).")]
        public bool oneInStartRoom = true;
        [Tooltip("Slots de este tipo, si la sala los tiene.")]
        public SlotType slot = SlotType.Prop;
        [Tooltip("Espacio libre que necesita (radio, m).")]
        public float clearRadius = 0.42f;
        [Tooltip("También en pasillos (si no, solo en salas).")]
        public bool inCorridors = true;
        [Tooltip("Probabilidad (0-1) de que el suelo de su sala baje hacia él: el aceite derramado acaba llegándole.")]
        [Range(0f, 1f)] public float attractsOil = 0f;
        [Tooltip("En los puntos de loot del plan de poblado (uno en cada), en vez de 'count'.")]
        public bool atLootSlots;
        [Tooltip("Si y > 0: entre x e y (incluidos) en cada sala, en vez de 'count'.")]
        public Vector2Int perRoom;
        [Tooltip("Girado en múltiplos de 90° respecto al módulo (muebles), no al azar.")]
        public bool snapRotation;
        [Tooltip("Si es > 0: se arrima de espaldas a la pared más cercana (a ≤ 1,5 m), con el pivote a esta distancia de ella.")]
        public float wallGap;
        [Tooltip("Si es > 0: espacio libre como caja (mitades x, y, z, girada con el objeto) en vez de la esfera de clearRadius. Para muebles anchos.")]
        public Vector3 clearBox;
    }

    public List<Entry> entries = new List<Entry>();
    public string roomTag = "Room";
    [Tooltip("Lo que estorba al paso (tiene collider sólido) solo en salas, nunca en pasillos, aunque su entrada diga inCorridors.")]
    public bool solidsOnlyInRooms = true;
    [Tooltip("Lo que estorba va siempre arrimado a una pared, de espaldas a ella. Si no cabe junto a ninguna, no se pone.")]
    public bool solidsAgainstWalls = true;

    /// <summary>Todo lo colocado, por nombre de entrada.</summary>
    public Dictionary<string, List<GameObject>> Placed { get; } = new Dictionary<string, List<GameObject>>();

    public List<GameObject> Get(string entryName) =>
        Placed.TryGetValue(entryName, out var l) ? l : new List<GameObject>();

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

    // Rejillas de paso por módulo (se crean al poner el primer objeto que estorba en él).
    readonly Dictionary<int, WalkCheck> _walks = new Dictionary<int, WalkCheck>();
    readonly HashSet<int> _noWalk = new HashSet<int>();

    /// <summary>¿El prefab estorba al paso (tiene algún collider sólido)? Los derrames de aceite no.</summary>
    public static bool Blocks(GameObject prefab)
    {
        foreach (var c in prefab.GetComponentsInChildren<Collider>(true)) if (!c.isTrigger) return true;
        return false;
    }

    static float Footprint(Entry e) => e.clearBox.x > 0f ? new Vector2(e.clearBox.x, e.clearBox.z).magnitude : e.clearRadius;

    /// <summary>
    /// Rejilla de paso del módulo m: puertas usadas, spawn (sala inicial) y sitio donde se cae por un agujero.
    /// Null en módulos de más de un piso (escaleras): ahí no se pone nada que estorbe.
    /// </summary>
    public static WalkCheck BuildWalk(MapBuilder b, int m)
    {
        var layout = b.CurrentLayout;
        var shape = b.Shapes[layout.modules[m].def];
        foreach (var c in shape.cells) if (c.y != 0) return null;
        var inst = b.Instances[m];
        var used = new List<int>();
        foreach (var l in layout.links)
        {
            if (l.moduleA == m) used.Add(l.connA);
            if (l.moduleB == m) used.Add(l.connB);
        }
        var extra = new List<Vector3>();
        if (m == 0) for (int i = 0; i < 8; i++) { var sp = b.GetSpawnPoint(i); if (sp != null && !extra.Contains(sp.position)) extra.Add(sp.position); }
        foreach (var c in inst.GetConnectors())
            if (c != null && c.type == ConnectorType.DropLanding)
                extra.Add(new Vector3(c.transform.position.x, inst.transform.position.y, c.transform.position.z));
        return new WalkCheck(inst, shape, b.MapRoot, used, extra);
    }

    /// <summary>Conexiones usadas del módulo m (horizontales) y si llevarán puerta (según el DoorPlacer del mapa).</summary>
    public static List<WalkCheck.DoorZone> DoorZones(MapBuilder b, int m)
    {
        var layout = b.CurrentLayout;
        var dp = b.GetComponent<DoorPlacer>();
        var planned = dp != null ? dp.PlannedDoors(layout, b) : new bool[layout.links.Count];
        var conns = b.Instances[m].GetConnectors();
        var list = new List<WalkCheck.DoorZone>();
        for (int i = 0; i < layout.links.Count; i++)
        {
            var l = layout.links[i];
            int c = l.moduleA == m ? l.connA : l.moduleB == m ? l.connB : -1;
            if (c < 0 || c >= conns.Length || conns[c] == null || conns[c].IsVertical) continue;
            list.Add(new WalkCheck.DoorZone { t = conns[c].transform, door = planned[i] });
        }
        return list;
    }

    readonly Dictionary<int, List<WalkCheck.DoorZone>> _zones = new Dictionary<int, List<WalkCheck.DoorZone>>();

    List<WalkCheck.DoorZone> Zones(MapBuilder b, int m)
    {
        if (!_zones.TryGetValue(m, out var z)) _zones[m] = z = DoorZones(b, m);
        return z;
    }

    WalkCheck Walk(MapBuilder b, int m)
    {
        if (_walks.TryGetValue(m, out var w)) return w;
        if (_noWalk.Contains(m)) return null;
        w = BuildWalk(b, m);
        if (w == null) _noWalk.Add(m); else _walks[m] = w;
        return w;
    }

    public void Place(MapBuilder b)
    {
        Clear();
        _walks.Clear();
        _noWalk.Clear();
        _zones.Clear();
        var layout = b.CurrentLayout;
        if (layout == null || b.Shapes == null) return;
        Physics.SyncTransforms();
        FloorSlope.Configure(b);   // pendiente para los líquidos de este mapa
        var rooms = new List<int>();
        var anywhere = new List<int>();   // salas y pasillos
        for (int m = 1; m < layout.modules.Count; m++)
        {
            if (b.Shapes[layout.modules[m].def].def.HasTag(roomTag)) rooms.Add(m);
            anywhere.Add(m);
        }

        for (int e = 0; e < entries.Count; e++)
        {
            var entry = entries[e];
            var list = new List<GameObject>();
            Placed[entry.name] = list;
            if (entry.prefab == null) continue;
            var rng = new PcgRandom(PcgRandom.Mix(layout.seed, 6000 + 97 * e + layout.attempt));
            var where = entry.inCorridors && !(solidsOnlyInRooms && Blocks(entry.prefab)) ? anywhere : rooms;
            if (entry.oneInStartRoom) Spawn(b, entry, 0, rng, b.GetSpawnPoint().position, list, layout.seed, e);
            if (entry.atLootSlots)
            {
                if (b.CurrentPopulation != null)
                    foreach (var r in b.CurrentPopulation.loot)
                        if (where == anywhere || r.module == 0 || rooms.Contains(r.module))   // un slot de loot en un pasillo, no
                            Spawn(b, entry, r.module, rng, null, list, layout.seed, e, r.slot >= 0 ? b.SlotTransform(r) : null);
            }
            else if (entry.perRoom.y > 0)
            {
                foreach (int m in rooms)
                {
                    int n = rng.Range(entry.perRoom.x, entry.perRoom.y + 1);
                    for (int i = 0; i < n; i++) Spawn(b, entry, m, rng, null, list, layout.seed, e);
                }
            }
            else
                for (int i = 0; i < entry.count && where.Count > 0; i++)
                    Spawn(b, entry, where[rng.Range(where.Count)], rng, null, list, layout.seed, e);
        }
    }

    /// <summary>
    /// Deja hecha la rejilla de paso del módulo. Hay que llamarlo antes de tapar sus puertas (salas selladas): si no, contaría las
    /// puertas como cerradas y no aceptaría ningún mueble.
    /// </summary>
    public void PrepareWalk(MapBuilder b, int module) => Walk(b, module);

    /// <summary>
    /// Coloca uno más después de <see cref="Place"/>, con las mismas reglas (pegado a la pared, sin tapar puertas ni cerrar el paso):
    /// lo usa <see cref="DungeonEvents"/> para los muebles. 'near' = intentarlo ahí primero. Null si no cabe.
    /// </summary>
    public GameObject PlaceOne(MapBuilder b, Entry entry, int module, PcgRandom rng, int entryIndex, Vector3? near = null)
    {
        if (!Placed.TryGetValue(entry.name, out var list)) Placed[entry.name] = list = new List<GameObject>();
        Transform at = null;
        if (near.HasValue)
        {
            at = new GameObject("PlaceNear").transform;
            at.position = near.Value;
        }
        int before = list.Count;
        Spawn(b, entry, module, rng, null, list, b.CurrentLayout.seed, entryIndex, at);
        if (at != null) DestroyImmediate(at.gameObject);
        return list.Count > before ? list[list.Count - 1] : null;
    }

    void Spawn(MapBuilder b, Entry entry, int module, PcgRandom rng, Vector3? avoid, List<GameObject> list, int seed, int entryIndex,
               Transform preferred = null)
    {
        var inst = b.Instances[module];
        Vector3 pos = default;
        Quaternion rot = Quaternion.identity;
        bool found = false;

        var slots = new List<PlacementSlot>();
        foreach (var s in inst.GetSlots()) if (s.type == entry.slot && entry.slot != SlotType.Prop) slots.Add(s);
        Transform at = preferred != null ? preferred : slots.Count > 0 ? slots[rng.Range(slots.Count)].transform : null;
        if (at != null)
        {
            pos = at.position;
            rot = at.rotation;
            // Al suelo (el slot puede estar algo por encima).
            if (FloorBelow(pos + Vector3.up * 1.2f, 2.5f, inst.transform, out var fh)) pos = fh.point;
            if (entry.snapRotation) rot = inst.transform.rotation * Quaternion.Euler(0f, rng.Range(4) * 90f, 0f);
            found = Fits(entry, inst, Zones(b, module), ref pos, ref rot, b.MapRoot);
        }
        var shape = b.Shapes[b.CurrentLayout.modules[module].def];
        bool wallOnly = MustTouchWall(entry);
        for (int attempt = 0; wallOnly && attempt < 16 && !found; attempt++)
        {
            // Junto a una pared al azar del módulo.
            if (!WallSpots.Find(inst, shape, rng, WallGap(entry), out var wp, out var wr, out _)) continue;
            int yaw = rng.Range(360);
            rot = entry.snapRotation || entry.wallGap > 0f || entry.clearBox.x > 0f ? wr : Quaternion.Euler(0f, yaw, 0f);
            if (avoid.HasValue && (wp - avoid.Value).sqrMagnitude < 2.5f * 2.5f) continue;   // no encima del spawn
            pos = wp;
            found = Fits(entry, inst, Zones(b, module), ref pos, ref rot, b.MapRoot);
        }
        for (int attempt = 0; !wallOnly && attempt < 6 && !found; attempt++)
        {
            var cell = shape.cells[rng.Range(shape.cells.Length)];
            var offset = new Vector3(rng.Range(-110, 111) / 100f, 0f, rng.Range(-110, 111) / 100f);
            rot = entry.snapRotation ? inst.transform.rotation * Quaternion.Euler(0f, rng.Range(4) * 90f, 0f) : Quaternion.Euler(0f, rng.Range(360), 0f);
            var top = inst.transform.TransformPoint(ProcGrid.CellToLocal(cell) + offset + Vector3.up * 1.5f);
            if (!FloorBelow(top, 3f, inst.transform, out var hit)) continue;
            if (avoid.HasValue && (hit.point - avoid.Value).sqrMagnitude < 2.5f * 2.5f) continue;   // no encima del spawn
            pos = hit.point;
            found = Fits(entry, inst, Zones(b, module), ref pos, ref rot, b.MapRoot);
        }
        if (!found) return;
        // La rejilla de paso se hace antes de poner el objeto: si no, el primero de cada módulo contaría como parte de la sala.
        bool blocks = Blocks(entry.prefab);
        var walk = blocks ? Walk(b, module) : null;
        var go = Instantiate(entry.prefab, pos + Vector3.up * 0.01f, rot, inst.transform);
        Physics.SyncTransforms();
        if (blocks)
        {
            // Que no cierre el paso entre las puertas (ni al spawn, ni a donde se cae por un agujero) y que se pueda llegar a él.
            if (walk == null || !walk.Accept(go))
            {
                DestroyImmediate(go);
                Physics.SyncTransforms();
                return;
            }
        }
        _props.Add(go.transform);
        go.name = $"{entry.name}_{list.Count:00}";
        list.Add(go);
        // A veces el suelo de la sala baja hacia este objeto (un barril): el aceite derramado acaba llegándole.
        if (entry.attractsOil > 0f && rng.Range(1000) < Mathf.RoundToInt(entry.attractsOil * 1000f))
            FloorSlope.TrySetLowPoint(module, pos);
        // Objetos que se preparan con la semilla (derrames de aceite que ya vienen en el mapa).
        foreach (var p in go.GetComponents<IPlacedProp>())
            p.OnPlaced((int)(PcgRandom.Mix(seed, 9000 + entryIndex * 1000 + list.Count) & 0x7FFFFFFF));
        Physics.SyncTransforms();
    }

    readonly HashSet<Transform> _props = new HashSet<Transform>();
    static readonly RaycastHit[] RayHits = new RaycastHit[16];

    /// <summary>
    /// Primer suelo del módulo bajo 'from'. No cuenta lo ya colocado (no se apila encima de una vasija o una mesa) ni lo que no es
    /// del mapa (un jugador de pie ahí: en cada equipo está en otro sitio).
    /// </summary>
    bool FloorBelow(Vector3 from, float dist, Transform module, out RaycastHit floor)
    {
        floor = default;
        int n = Physics.RaycastNonAlloc(from, Vector3.down, RayHits, dist, ~0, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue;
        for (int i = 0; i < n; i++)
        {
            var h = RayHits[i];
            if (h.distance >= best || IsProp(h.collider.transform) || !h.collider.transform.IsChildOf(module.parent)) continue;
            best = h.distance;
            floor = h;
        }
        return best < float.MaxValue && floor.collider.transform.IsChildOf(module);
    }

    bool IsProp(Transform t)
    {
        for (; t != null; t = t.parent) if (_props.Contains(t)) return true;
        return false;
    }

    /// <summary>Tiene que ir pegado a una pared: estorba y está activado <see cref="solidsAgainstWalls"/>.</summary>
    bool MustTouchWall(Entry entry) => solidsAgainstWalls && entry.prefab != null && Blocks(entry.prefab);

    /// <summary>Distancia del pivote a la pared: la de la entrada o, si es 0 y va pegado, la de su tamaño.</summary>
    float WallGap(Entry entry)
    {
        if (entry.wallGap > 0f) return entry.wallGap;
        if (!MustTouchWall(entry)) return 0f;
        return entry.clearBox.x > 0f ? entry.clearBox.z + 0.06f : entry.clearRadius + 0.02f;
    }

    /// <summary>
    /// ¿Cabe aquí? Sitio libre en 'clearRadius' y, si va contra la pared, se arrima de espaldas a la más cercana
    /// (en los ejes del módulo, a ≤ 1,5 m) y se comprueba que siga libre por delante. Si tiene que ir pegado y no puede, no cabe.
    /// </summary>
    bool Fits(Entry entry, Module inst, List<WalkCheck.DoorZone> zones, ref Vector3 pos, ref Quaternion rot, Transform mapRoot)
    {
        bool blocks = entry.prefab != null && Blocks(entry.prefab);
        bool must = MustTouchWall(entry);
        float gap = WallGap(entry);
        if (Blocked(entry, pos, rot, mapRoot) || !Supported(entry, inst, pos, rot) || UnderHole(entry, inst, pos)) return false;
        if (blocks && WalkCheck.NearDoor(zones, pos, Footprint(entry))) return false;   // ni en el paso ni donde barre una puerta
        if (gap <= 0f) return !CoversWall(entry, inst, pos);
        Vector3 from = pos + Vector3.up * 0.3f;
        float best = 1.5f;
        Vector3 wallDir = Vector3.zero;
        for (int k = 0; k < 4; k++)
        {
            Vector3 d = inst.transform.rotation * (Quaternion.Euler(0f, k * 90f, 0f) * Vector3.forward);
            if (!WallSpots.Wall(from, d, best, inst.transform, out var hit) || Vector3.Dot(hit.normal, -d) < 0.9f) continue;
            best = hit.distance;
            wallDir = d;
        }
        if (wallDir == Vector3.zero) return !must;   // sin pared cerca: se queda donde está (si puede)
        var p = pos + wallDir * (best - gap);
        var r = Quaternion.LookRotation(-wallDir, Vector3.up);   // de espaldas a la pared: +Z hacia la sala
        // Lo redondo (barriles, vasijas) conserva su giro; los muebles miran a la sala.
        var rr = entry.snapRotation || entry.wallGap > 0f || entry.clearBox.x > 0f ? r : rot;
        if (Blocked(entry, p, rr, mapRoot) || !Supported(entry, inst, p, rr) || UnderHole(entry, inst, p)
            || (blocks && WalkCheck.NearDoor(zones, p, Footprint(entry))) || CoversWall(entry, inst, p)) return !must;   // no cabe pegado: se queda donde estaba (si puede)
        pos = p;
        rot = rr;
        return true;
    }

    /// <summary>Lo alto (la jaula de suelo) no va delante de una antorcha de pared ni de donde se ata la cuerda de una jaula colgada.</summary>
    static bool CoversWall(Entry entry, Module inst, Vector3 pos)
    {
        if (entry.clearBox.y * 2f < 1.2f) return false;
        float r = Footprint(entry) + 0.2f;
        bool Near(Vector3 p) { p -= pos; p.y = 0f; return p.sqrMagnitude < r * r; }
        foreach (var t in inst.GetComponentsInChildren<WallTorch>()) if (Near(t.transform.position)) return true;
        foreach (var c in inst.GetComponentsInChildren<HangingCage>()) if (c.cleat != null && Near(c.cleat.position)) return true;
        return false;
    }

    static readonly Collider[] Hits = new Collider[32];

    /// <summary>
    /// Nada justo debajo de un agujero del techo (ahí cae quien baja por él) ni al borde de un agujero del suelo
    /// (se caería dentro). Encima de un suelo frágil sí, entero dentro de él: al hundirse cae con el suelo. Los agujeros grandes llevan HoleArea; el pequeño de Room_Hole, un radio alrededor del conector.
    /// </summary>
    static bool UnderHole(Entry entry, Module inst, Vector3 pos)
    {
        float size = Footprint(entry);
        return HoleArea.UnderCeilingHole(inst, pos, size + 0.5f, 1.4f + size) || HoleArea.OverFloorHole(inst, pos, size + 0.1f);
    }

    /// <summary>Muebles anchos (clearBox): suelo del módulo bajo las cuatro esquinas, a la misma altura (no al borde de un agujero).</summary>
    bool Supported(Entry entry, Module inst, Vector3 pos, Quaternion rot)
    {
        if (entry.clearBox.x <= 0f) return true;
        for (int k = 0; k < 4; k++)
        {
            var corner = pos + rot * new Vector3((k & 1) == 0 ? -entry.clearBox.x : entry.clearBox.x, 0f, (k & 2) == 0 ? -entry.clearBox.z : entry.clearBox.z);
            if (!FloorBelow(corner + Vector3.up * 0.5f, 0.7f, inst.transform, out var h) || Mathf.Abs(h.point.y - pos.y) > 0.08f) return false;
        }
        return true;
    }

    /// <summary>¿Hay algo del mapa donde iría? Caja (clearBox) o esfera (clearRadius).</summary>
    static bool Blocked(Entry entry, Vector3 pos, Quaternion rot, Transform mapRoot)
    {
        if (entry.clearBox.x <= 0f) return Occupied(pos + Vector3.up * (entry.clearRadius + 0.08f), entry.clearRadius, mapRoot);
        int n = Physics.OverlapBoxNonAlloc(pos + Vector3.up * (entry.clearBox.y + 0.05f), entry.clearBox, Hits, rot, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
            if (mapRoot == null || Hits[i].transform.IsChildOf(mapRoot)) return true;
        return false;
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
        foreach (var list in Placed.Values)
            foreach (var go in list)
            {
                if (go == null) continue;
                go.SetActive(false);
                if (Application.isPlaying) Destroy(go); else DestroyImmediate(go);
            }
        Placed.Clear();
        _props.Clear();
    }
}
