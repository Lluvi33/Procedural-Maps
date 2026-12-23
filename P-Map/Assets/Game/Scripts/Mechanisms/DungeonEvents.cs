using System;
using System.Collections.Generic;
using ProcGen;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;

/// <summary>
/// Eventos y salas especiales de la mazmorra (2026-12-22, petición: que se sienta viva; "este es el estilo de interacción
/// que me gusta": cosas locales, físicas y con aviso sutil). Va en el MapBuilder (se añade solo al entrar en Play si no
/// está: no hace falta abrir el editor). Al generarse el mapa (orden 75: tras objetos, expedición y monstruos) pone, de
/// forma determinista (Mix(seed, 9700 + attempt)), en salas distintas de un piso que no son la inicial ni la del objetivo:
/// - entre <see cref="trapRooms"/> salas trampa (<see cref="TrapRoom"/>: inundación, pinchos que avanzan, aceite y mecha);
/// - <see cref="gasRooms"/> sala(s) con gas (<see cref="GasRoom"/>);
/// - un altar (<see cref="Altar"/>) y una biblioteca (estanterías que arden con pergaminos);
/// - una sala del tesoro cerrada con llave y una secreta tras una pared falsa (<see cref="SealedDoor"/>), y muebles para
///   registrar por las demás (<see cref="Furniture"/>), en uno de los cuales está la llave;
/// - el guardián del objeto del encargo (<see cref="GuardianTraits"/>), que ronda lejos de la sala del tesoro, y casi siempre un Brutus o un
///   Dozer (<see cref="BrutusTraits"/>, <see cref="DozerTraits"/>), hechos sobre el monstruo de prueba del <see cref="MonsterSpawner"/>.
///   El Boomer ya no sale (2026-12-23: "el monstruo del pulso es inútil").
/// El viento es la corriente que se forma al abrir algunas puertas (<see cref="DoorDraft"/>). Los respiraderos de pared (<see cref="WindVent"/>)
/// ya no salen (windVents = 0). Pruebas: F3 hace soplar ya la puerta más cercana; F12 trae un especial.
/// Todo con primitivas en runtime (testeo); materiales sacados de DungeonMechanics y Expedition.
/// </summary>
[RequireComponent(typeof(MapBuilder))]
public class DungeonEvents : MonoBehaviour, IGeneratedOrder
{
    public int GeneratedOrder => 75;

    [Header("Salas")]
    [Tooltip("Salas trampa por mapa: un número al azar entre estos dos (antes 2 siempre; 2026-12-22: \"reduce un poco el % de trampas\").")]
    public Vector2Int trapRooms = new Vector2Int(1, 2);
    [Tooltip("Módulos que hay como mínimo entre dos salas peligrosas (trampa o gas). 4 = al menos una sala tranquila en medio: " +
             "ritmo de ir looteando y encontrárselas de vez en cuando.")]
    [Min(1)] public int dangerSpacing = 4;
    [Min(0)] public int gasRooms = 1;
    public bool altar = true;
    public bool library = true;
    [Range(1, 6)] public int libraryScrolls = 2;
    [Tooltip("Saltos mínimos desde la sala inicial hasta una sala especial.")]
    [Min(1)] public int minHops = 2;

    [Header("Salas selladas")]
    [Tooltip("Sala del tesoro cerrada con llave (la llave, en un mueble de otra sala).")]
    public bool lockedRoom = true;
    [Tooltip("Sala secreta detrás de una pared falsa.")]
    public bool secretRoom = true;

    [Header("Muebles para registrar")]
    public bool furniture = true;
    [Tooltip("Probabilidad de que un cofre de los añadidos lleve algo (los del mapa, 30 %). Casi todos vacíos: hay que buscar.")]
    [Range(0f, 1f)] public float extraChestChance = 0.12f;
    [Tooltip("Muebles por sala según su tamaño: pequeña (6 m), mediana (8 m) y grande (12 m o más). 2026-12-23 (\"habitaciones más llenas\").")]
    public Vector3Int roomFurniture = new Vector3Int(4, 6, 10);
    [Tooltip("% de salas casi vacías.")]
    [Range(0, 100)] public int bareRooms = 8;

    [Header("Monstruos especiales")]
    public bool guardian = true;
    [Tooltip("Lo que hay que andar como mínimo desde el tesoro hasta el guardián, el Brutus o el Dozer (m). 2026-12-23 (el usuario: \"debería estar " +
             "más lejos de la sala del tesoro, si no siempre es encuentro 100 % al coger el ítem\").")]
    public float treasureDistance = 26f;
    [Tooltip("Probabilidad de que el monstruo suelto del mapa sea un Brutus o un Dozer (los que le gustan al usuario) en vez de uno " +
             "del MonsterSpawner. 2026-12-23 (el usuario: \"hay mucho enemigo y no sé ni qué hacen\"): antes salían 2 especiales ADEMÁS del otro; " +
             "ahora, por mapa, el guardián y uno solo, para aprenderlos de uno en uno.")]
    [Range(0f, 1f)] public float specialShare = 0.8f;
    [Tooltip("Cuántos especiales salen cuando toca.")]
    [Range(0, 4)] public int specialMonsters = 1;
    [Tooltip("Guillotinas (subidas) que se aseguran en las puertas más cercanas al Screamer, para que su grito cierre algo.")]
    [Min(0)] public int screamerGuillotines = 3;

    [Header("Viento")]
    [Tooltip("Parte de las puertas batientes con corriente: una ráfaga breve al abrirlas (DoorDraft). Al menos una por mapa, si hay puertas.")]
    [Range(0f, 1f)] public float draftyDoors = 0.7f;
    [Tooltip("Respiraderos rotos por mapa. 0 desde el 2026-12-23 (el usuario: \"lo imaginaba más al abrir una puerta, no tanto una salida de aire en la pared\").")]
    [Range(0, 6)] public int windVents = 0;
    [Tooltip("Segundos entre ráfagas de cada uno (fijo para cada respiradero).")]
    public Vector2 windPeriod = new Vector2(22f, 34f);
    public float windNear = 22f;

    /// <summary>El del mapa en juego.</summary>
    public static DungeonEvents Current { get; private set; }
    /// <summary>El jugador local (para las salas y los monstruos especiales).</summary>
    public static Transform Player { get; private set; }

    // Materiales (de los que ya hay en la escena).
    [System.NonSerialized] public Material ironMaterial, stoneMaterial, woodMaterial, charredMaterial, darkMaterial, boneMaterial,
        waterMaterial, ropeMaterial, sparkMaterial, bookMaterialA, bookMaterialB, bookMaterialC;
    [System.NonSerialized] public GameObject fireFx;
    public OilSpill OilPrefab { get; private set; }
    public WaterJar WaterJarPrefab { get; private set; }

    // Lo que hay en el mapa actual (para el registro, EventsLogger).
    public List<TrapRoom> Traps { get; } = new List<TrapRoom>();
    public List<WindVent> Vents { get; } = new List<WindVent>();
    public List<GasRoom> Gases { get; } = new List<GasRoom>();
    public Altar AltarPlaced { get; private set; }
    /// <summary>Lo que no se ha podido poner y por qué.</summary>
    public List<string> Skipped { get; } = new List<string>();

    MapBuilder _builder;
    Transform _root;
    readonly List<int> _corridors = new List<int>();
    string _summary = "";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void AutoAdd()
    {
        foreach (var b in FindObjectsByType<MapBuilder>(FindObjectsSortMode.None))
        {
            if (b.GetComponent<DungeonEvents>() == null) b.gameObject.AddComponent<DungeonEvents>();
            if (b.GetComponent<EventsLogger>() == null) b.gameObject.AddComponent<EventsLogger>();
        }
    }

    void OnEnable()
    {
        _builder = GetComponent<MapBuilder>();
        _builder.Generated += OnGenerated;
        Current = this;
        SealedDoor.Opened += OnSealedOpened;
        KeyItem.Taken += OnKey;
    }

    void OnDisable()
    {
        if (_builder != null) _builder.Generated -= OnGenerated;
        SealedDoor.Opened -= OnSealedOpened;
        KeyItem.Taken -= OnKey;
        if (Current == this) Current = null;
    }

    void Materials()
    {
        if (stoneMaterial != null) return;
        var dm = GetComponent<DungeonMechanics>();
        var exp = GetComponent<Expedition>();
        ironMaterial = dm != null ? dm.iron : null;
        stoneMaterial = dm != null && dm.plateStone != null ? dm.plateStone : exp != null ? exp.ironMaterial : null;
        woodMaterial = dm != null && dm.wood != null ? dm.wood : exp != null ? exp.woodMaterial : null;
        charredMaterial = dm != null ? dm.charred : null;
        fireFx = dm != null ? dm.fireFx : null;
        if (ironMaterial == null) ironMaterial = exp != null ? exp.ironMaterial : stoneMaterial;
        darkMaterial = RoomArea.Tint(stoneMaterial, new Color(0.05f, 0.05f, 0.05f));
        boneMaterial = RoomArea.Tint(stoneMaterial, new Color(0.82f, 0.78f, 0.68f));
        waterMaterial = RoomArea.Tint(stoneMaterial, new Color(0.1f, 0.22f, 0.3f));
        if (waterMaterial != null && waterMaterial.HasProperty("_Smoothness")) waterMaterial.SetFloat("_Smoothness", 0.95f);
        ropeMaterial = RoomArea.Tint(woodMaterial, new Color(0.55f, 0.43f, 0.27f));
        sparkMaterial = RoomArea.Tint(stoneMaterial, new Color(1f, 0.6f, 0.2f), 4f);
        bookMaterialA = RoomArea.Tint(woodMaterial, new Color(0.45f, 0.12f, 0.1f));
        bookMaterialB = RoomArea.Tint(woodMaterial, new Color(0.15f, 0.25f, 0.4f));
        bookMaterialC = RoomArea.Tint(woodMaterial, new Color(0.25f, 0.35f, 0.15f));
        Motes.sparkMaterial = sparkMaterial;
        Motes.dustMaterial = RoomArea.Tint(stoneMaterial, new Color(0.45f, 0.42f, 0.38f));
        Motes.gasMaterial = RoomArea.Tint(stoneMaterial, new Color(0.45f, 0.6f, 0.3f), 0.25f);
    }

    // ------------------------------------------------------------------ al generarse el mapa

    void OnGenerated(MapBuilder b)
    {
        if (!Application.isPlaying || b.CurrentLayout == null || b.MapRoot == null) return;
        _root = new GameObject("DungeonEvents").transform;
        _root.SetParent(b.MapRoot, false);
        Traps.Clear();
        Gases.Clear();
        Vents.Clear();
        Skipped.Clear();
        AltarPlaced = null;
        _summary = "";
        // Un fallo aquí no debe dejar sin monstruos, registro ni partida: se apunta (ERROR) y se sigue con lo puesto.
        try { Build(b); }
        catch (System.Exception e)
        {
            Debug.LogException(e);
            PlaytestLog.Write("EVENTOS", $"FALLO al colocar los eventos; hasta ahí: {_summary}");
        }
        if (TryGetComponent<TreasureRoom>(out var treasure)) treasure.Release();
    }

    void Build(MapBuilder b)
    {
        Materials();
        Player = b.player;
        var layout = b.CurrentLayout;
        var rng = new PcgRandom(PcgRandom.Mix(layout.seed, 9700 + layout.attempt));
        OilPrefab = null;
        var jar = b.MapRoot.GetComponentInChildren<OilJar>(true);
        if (jar != null) OilPrefab = jar.spillPrefab;
        WaterJarPrefab = null;
        var props = b.GetComponent<PropPlacer>();
        if (props != null)
            foreach (var e in props.entries)
                if (e.prefab != null && e.prefab.TryGetComponent<WaterJar>(out var wj)) WaterJarPrefab = wj;
        Physics.SyncTransforms();

        // Saltos desde la inicial.
        int n = layout.modules.Count;
        var adj = new List<int>[n];
        for (int i = 0; i < n; i++) adj[i] = new List<int>();
        foreach (var l in layout.links) { adj[l.moduleA].Add(l.moduleB); adj[l.moduleB].Add(l.moduleA); }
        var hops = new int[n];
        for (int i = 0; i < n; i++) hops[i] = -1;
        var q = new Queue<int>();
        hops[0] = 0; q.Enqueue(0);
        while (q.Count > 0) { int a = q.Dequeue(); foreach (int c in adj[a]) if (hops[c] < 0) { hops[c] = hops[a] + 1; q.Enqueue(c); } }

        var exp = GetComponent<Expedition>();
        int objectiveRoom = exp != null && exp.Objective != null ? b.ModuleIndexAt(exp.Objective.transform.position) : -1;
        var rooms = new List<int>();
        _corridors.Clear();
        for (int m = 1; m < n; m++)
        {
            var s = b.Shapes[layout.modules[m].def];
            if (s.def.HasTag("Run") && s.Floors == 1) _corridors.Add(m);
            if (!s.def.HasTag("Room") || s.Floors != 1 || s.def.HasTag("FragileRoom") || s.def.HasTag("HoleLanding")) continue;
            if (hops[m] < minHops || m == objectiveRoom) continue;
            rooms.Add(m);
        }
        // Barajar (determinista).
        for (int i = rooms.Count - 1; i > 0; i--) { int j = rng.Range(i + 1); (rooms[i], rooms[j]) = (rooms[j], rooms[i]); }
        var doors = new List<Vector3>();
        foreach (var d in b.MapRoot.GetComponentsInChildren<SwingDoor>()) doors.Add(d.transform.position);
        foreach (var d in b.MapRoot.GetComponentsInChildren<GuillotineDoor>()) doors.Add(d.transform.position);

        var used = new List<int>();
        int traps = 0, gas = 0, libraryRoom = -1;
        int wantTraps = trapRooms.x + rng.Range(Mathf.Max(0, trapRooms.y - trapRooms.x) + 1);
        // Separación entre salas peligrosas, en módulos.
        var danger = new int[n];
        for (int i = 0; i < n; i++) danger[i] = int.MaxValue;
        void MarkDanger(int from)
        {
            var dist = new int[n];
            for (int i = 0; i < n; i++) dist[i] = -1;
            var dq = new Queue<int>();
            dist[from] = 0; dq.Enqueue(from);
            while (dq.Count > 0) { int a = dq.Dequeue(); danger[a] = Mathf.Min(danger[a], dist[a]); foreach (int c in adj[a]) if (dist[c] < 0) { dist[c] = dist[a] + 1; dq.Enqueue(c); } }
        }
        var trapKinds = new List<TrapRoom.Kind> { TrapRoom.Kind.Flood, TrapRoom.Kind.Spikes, TrapRoom.Kind.OilFuse };
        // Selladas (llave y secreta) antes que nada: son las que menos salas admiten.
        KeyItem.Held = 0;
        Sealed.Clear();
        var map = GetComponent<DungeonMap>();
        if (map != null) map.HiddenDoors.Clear();
        foreach (var mode in new[] { SealedDoor.Mode.Key, SealedDoor.Mode.Secret })
        {
            if (mode == SealedDoor.Mode.Key ? !lockedRoom : !secretRoom) continue;
            int pick = -1;
            foreach (int m in rooms)
            {
                if (used.Contains(m) || !CanSeal(b, m, doors)) continue;
                pick = m;
                break;
            }
            if (pick < 0) { Skipped.Add(mode == SealedDoor.Mode.Key ? "sala con llave: ninguna se puede cerrar sin cortar el mapa" : "sala secreta: ninguna se puede tapar sin cortar el mapa"); continue; }
            Seal(b, pick, mode, rng, map);
            used.Add(pick);
            _summary += $"{(mode == SealedDoor.Mode.Key ? "sala con llave" : "sala secreta")} en {pick}, ";
        }
        foreach (int m in rooms)
        {
            if (traps >= wantTraps) break;
            if (used.Contains(m)) continue;
            if (danger[m] < dangerSpacing) continue;
            var area = RoomArea.Of(b, m);
            bool hasDoor = false;
            foreach (var d in area.doors) foreach (var dp in doors) if (RoomArea.Flat(dp - d.pos).magnitude < 1.5f) hasDoor = true;
            if (hasDoor || area.doors.Count == 0) { Skipped.Add($"trampa en {m}: {(hasDoor ? "ya tiene una puerta" : "sin puertas usadas")}"); continue; }   // las rejas van en el hueco: sin puerta propia
            int vines = 0;
            foreach (var v in Vine.All) if (v != null && area.Contains(v.transform.position, -0.4f)) vines++;
            if (vines > 6) { Skipped.Add($"trampa en {m}: {vines} enredaderas"); continue; }   // cubierta de enredaderas: taparían la piedra
            if (trapKinds.Count == 0) trapKinds.AddRange(new[] { TrapRoom.Kind.Flood, TrapRoom.Kind.Spikes, TrapRoom.Kind.OilFuse });
            int k = rng.Range(trapKinds.Count);
            var kind = trapKinds[k];
            trapKinds.RemoveAt(k);
            if (kind == TrapRoom.Kind.OilFuse && (OilPrefab == null || WaterJarPrefab == null)) kind = TrapRoom.Kind.Flood;
            // Sin Mimic dentro: encerrado con él y con la trampa no hay salida (playtest 4: muerto a los 2 s).
            foreach (var mimic in b.MapRoot.GetComponentsInChildren<Mimic>())
                if (area.Contains(mimic.transform.position)) { mimic.gameObject.name = "Chest"; Destroy(mimic); Skipped.Add($"Mimic de la sala trampa {m}: pasa a cofre normal"); }
            var trap = TrapRoom.Create(area, kind, rng, this, _root);
            if (trap.Current == TrapRoom.Phase.Armed) { traps++; used.Add(m); MarkDanger(m); Traps.Add(trap); _summary += $"trampa {kind} en {m}, "; }
            else { Skipped.Add($"trampa {kind} en {m}: no cabe {(kind == TrapRoom.Kind.OilFuse ? "la mecha o los cántaros" : "la piedra")}"); Destroy(trap.gameObject); }
        }
        foreach (int m in rooms)
        {
            if (gas >= gasRooms) break;
            if (used.Contains(m) || danger[m] < dangerSpacing) continue;
            Gases.Add(GasRoom.Create(RoomArea.Of(b, m), new PcgRandom(PcgRandom.Mix(layout.seed, 9780 + m)), this, _root));
            used.Add(m);
            gas++;
            _summary += $"gas en {m}, ";
        }
        if (altar)
            foreach (int m in rooms)
            {
                if (used.Contains(m)) continue;
                var area = RoomArea.Of(b, m);
                if (!area.WallSpot(rng, 2f, out var wp, out var nrm)) continue;
                var floor = new Vector3(wp.x, area.floorY, wp.z);
                if (Physics.CheckBox(floor + nrm * 0.5f + Vector3.up * 0.7f, new Vector3(0.7f, 0.5f, 0.4f), Quaternion.LookRotation(nrm), ~0, QueryTriggerInteraction.Ignore)) continue;
                AltarPlaced = Altar.Create(floor, nrm, _root, new PcgRandom(PcgRandom.Mix(layout.seed, 9760 + m)), this);
                used.Add(m);
                _summary += $"altar en {m}, ";
                break;
            }
        if (library)
            foreach (int m in rooms)
            {
                if (used.Contains(m)) continue;
                if (Library(b, RoomArea.Of(b, m), rng) == 0) continue;
                libraryRoom = m;
                used.Add(m);
                _summary += $"biblioteca en {m}, ";
                break;
            }

        if (traps < wantTraps) Skipped.Add($"solo {traps} de {wantTraps} salas trampa ({rooms.Count} salas posibles, separadas ≥ {dangerSpacing} módulos)");
        if (gas < gasRooms) Skipped.Add($"solo {gas} de {gasRooms} salas con gas");
        if (altar && AltarPlaced == null) Skipped.Add("sin altar: no cabe en ninguna sala libre");
        if (library && !_summary.Contains("biblioteca")) Skipped.Add("sin biblioteca: no cabe en ninguna sala libre");

        PlaceDrafts(b, hops, new PcgRandom(PcgRandom.Mix(layout.seed, 9755 + layout.attempt)));
        if (windVents > 0) PlaceVents(b, new HashSet<int>(used), new PcgRandom(PcgRandom.Mix(layout.seed, 9750 + layout.attempt)));

        // Muebles (antes que los monstruos, para que no salgan encima; no en las salas trampa ni en la biblioteca).
        if (furniture || Sealed.Count > 0) EnsureTemplates();
        if (Sealed.Count > 0) Treasure(b, new PcgRandom(PcgRandom.Mix(layout.seed, 9820 + layout.attempt)));
        if (furniture) Furnish(b, used, libraryRoom, new PcgRandom(PcgRandom.Mix(layout.seed, 9800 + layout.attempt)));

        HideKey(b, new PcgRandom(PcgRandom.Mix(layout.seed, 9840 + layout.attempt)));

        // Monstruos especiales.
        var spawner = GetComponent<MonsterSpawner>();
        var proto = spawner != null ? spawner.prefab : null;
        int guardRoom = -1;
        var goal = exp != null && exp.Objective != null ? exp.Objective.transform.position : Vector3.zero;
        if (exp != null && exp.InTreasureRoom) goal = GetComponent<TreasureRoom>().Approach;
        if (proto != null && guardian && exp != null && exp.Objective != null)
        {
            guardRoom = GuardRoom(b, goal, objectiveRoom, hops, adj, rng, out var post, out float walk);
            if (guardRoom >= 0)
            {
                var mon = Instantiate(proto, post, Quaternion.Euler(0f, rng.Range(360), 0f), b.MapRoot);
                mon.name = "Guardian";
                Tint(mon, new Color(0.8f, 0.65f, 0.3f));
                var g = mon.gameObject.AddComponent<GuardianTraits>();
                g.quest = exp.Objective;
                g.home = post;
                _summary += $"guardián en {guardRoom} (a {walk:0} m andando del tesoro, en {objectiveRoom}), ";
            }
        }
        if (proto != null && spawner.WantOn(layout, 0) >= 0) FloorMonsters(b, spawner, proto, rooms, used, guardRoom, goal, objectiveRoom, hops, rng);
        else if (proto != null && rng.Range(1000) < Mathf.RoundToInt(specialShare * 1000f) && specialMonsters > 0)
        {
            int before = spawner.Monsters.Count;
            bool placed = false;
            var kinds = new List<string> { "Brutus", "Dozer" };
            var free = rooms.FindAll(m => !used.Contains(m) && m != guardRoom);
            if (objectiveRoom >= 0)
            {
                // Tampoco al lado del tesoro.
                var away = free.FindAll(m => WalkDistance(RoomArea.Of(b, m).Center, goal) >= treasureDistance);
                if (away.Count > 0) free = away;
            }
            for (int k = 0; k < specialMonsters && kinds.Count > 0 && free.Count > 0; k++)
            {
                int pick = rng.Range(kinds.Count);
                var kind = kinds[pick];
                kinds.RemoveAt(pick);
                var cands = free.FindAll(m => hops[m] >= 3);
                if (cands.Count == 0) cands = new List<int>(free);
                if (kind == "Screamer")
                {
                    // La sala donde más guillotinas caben (con módulos encima no caben; playtest 3: le tocó una sin ninguna).
                    int most = 0;
                    var fit = new Dictionary<int, int>();
                    foreach (int m in cands) { fit[m] = GuillotinesNear(b, m, used, true); most = Mathf.Max(most, fit[m]); }
                    cands = cands.FindAll(m => fit[m] == most);
                }
                int room = cands[rng.Range(cands.Count)];
                free.Remove(room);
                if (!NavMesh.SamplePosition(RoomArea.Of(b, room).Center, out var hit, 4f, NavMesh.AllAreas)) { Skipped.Add($"{kind}: sin sitio en {room}"); continue; }
                if (!placed && before > 0) spawner.Clear();   // en su lugar, no además
                placed = true;
                Special(kind, proto, hit.position, Quaternion.Euler(0f, rng.Range(360), 0f), b.MapRoot);
                _summary += kind == "Screamer" ? $"Screamer en {room} (+{GuillotinesNear(b, room, used)} guillotinas), " : $"{kind} en {room}, ";
            }
        }
        PoseStatues(b, new PcgRandom(PcgRandom.Mix(layout.seed, 9880 + layout.attempt)));
        if (guardian && guardRoom < 0) Skipped.Add("sin guardián");
        PlaytestLog.Write("EVENTOS", _summary.Length > 0 ? _summary.TrimEnd(',', ' ') : "nada (no hay salas que valgan)");
        _summary = "";
    }

    /// <summary>
    /// Los de cada piso (los ha puesto <see cref="MonsterSpawner"/>): el guardián ocupa el sitio de uno del suyo; los demás pasan a ser un
    /// Brutus o un Dozer según <see cref="specialShare"/> (sin repetir) y se ponen en una sala libre, lejos del tesoro si se puede.
    /// </summary>
    void FloorMonsters(MapBuilder b, MonsterSpawner spawner, MonsterAI proto, List<int> rooms, List<int> used, int guardRoom, Vector3 goal, int objectiveRoom, int[] hops, PcgRandom rng)
    {
        var layout = b.CurrentLayout;
        void Remove(MonsterAI x)
        {
            spawner.Monsters.Remove(x);
            x.gameObject.SetActive(false);
            if (Application.isPlaying) Destroy(x.gameObject); else DestroyImmediate(x.gameObject);
        }
        int DepthOf(MonsterAI x) { int m = b.ModuleIndexAt(x.transform.position + Vector3.up * 0.3f); return m < 0 ? 0 : layout.Depth(m); }
        int guardDepth = guardRoom >= 0 ? layout.Depth(guardRoom) : -1;
        var extra = guardDepth >= 0 ? spawner.Monsters.Find(x => DepthOf(x) == guardDepth) : null;
        if (extra != null) Remove(extra);
        var kinds = new List<string> { "Brutus", "Dozer" };
        var taken = new List<int>(used);
        if (guardRoom >= 0) taken.Add(guardRoom);
        var placed = new List<int>();
        var count = new int[layout.MaxDepth() + 1];
        if (guardDepth >= 0) count[guardDepth]++;
        foreach (var mon in new List<MonsterAI>(spawner.Monsters))
        {
            int d = DepthOf(mon);
            count[d]++;
            var free = spawner.RoomsOn(b, d, hops).FindAll(m => rooms.Contains(m) && !taken.Contains(m) && !Sealed.ContainsKey(m));
            // Si no queda ninguna tranquila, cualquier otra del piso sin trampa ni gas (playtest 11: salía encima del guardián).
            if (free.Count == 0)
                free = AnyRoomOn(b, d).FindAll(m => m != guardRoom && m != objectiveRoom && !Sealed.ContainsKey(m) && !Traps.Exists(t => t.Room.module == m)
                                                   && !Gases.Exists(g => g != null && g.Room.module == m) && !placed.Contains(m));
            if (objectiveRoom >= 0 && free.Count > 1)
            {
                var walk = new Dictionary<int, float>();
                foreach (int m in free) walk[m] = WalkDistance(RoomArea.Of(b, m).Center, goal);
                var away = free.FindAll(m => walk[m] >= treasureDistance);
                if (away.Count == 0) { free.Sort((x, y) => walk[y].CompareTo(walk[x])); away.Add(free[0]); }
                free = away;
            }
            int room = free.Count > 0 ? free[rng.Range(free.Count)] : -1;
            if (room >= 0) { taken.Add(room); placed.Add(room); }
            var at = room >= 0 ? RoomArea.Of(b, room).Center : mon.transform.position;
            if (kinds.Count == 0 || rng.Range(1000) >= Mathf.RoundToInt(specialShare * 1000f) || !NavMesh.SamplePosition(at, out var hit, 4f, NavMesh.AllAreas))
            {
                if (room >= 0) mon.Place(at);
                _summary += $"{mon.KindName} en {room} (piso {d}), ";
                continue;
            }
            int pick = rng.Range(kinds.Count);
            Remove(mon);
            spawner.Monsters.Add(Special(kinds[pick], proto, hit.position, Quaternion.Euler(0f, rng.Range(360), 0f), b.MapRoot));
            _summary += $"{kinds[pick]} en {room} (piso {d}), ";
            kinds.RemoveAt(pick);
        }
        for (int d = 0; d < count.Length; d++) _summary += $"{(d == 0 ? "monstruos: entrada" : $"piso {d}")} {count[d]}, ";
    }

    /// <summary>El Sentinel espera como una armadura expuesta: contra una pared de su sala, a la vista desde las puertas si se puede.</summary>
    void PoseStatues(MapBuilder b, PcgRandom rng)
    {
        Physics.SyncTransforms();
        foreach (var mon in MonsterAI.All)
        {
            if (mon == null || !mon.gameObject.activeInHierarchy || !mon.TryGetComponent<SentinelTraits>(out var statue)) continue;
            int m = b.ModuleIndexAt(mon.transform.position + Vector3.up * 0.3f);
            if (m < 0) continue;
            var room = RoomArea.Of(b, m);
            int best = -1;
            Vector3 at = default, face = default;
            for (int i = 0; i < 24; i++)
            {
                if (!room.WallSpot(rng, 2f, out var wall, out var normal)) break;
                var p = wall + normal * 0.62f;
                p.y = room.floorY;
                if (!NavMesh.SamplePosition(p, out var hit, 0.4f, NavMesh.AllAreas) || !room.Contains(hit.position, 0.3f)) continue;
                p = hit.position;
                bool free = true;
                foreach (var c in Physics.OverlapCapsule(p + Vector3.up * 0.55f, p + Vector3.up * 1.6f, 0.42f, ~0, QueryTriggerInteraction.Ignore))
                    if (!c.transform.IsChildOf(mon.transform)) { free = false; break; }
                if (!free || PressurePlate.All.Exists(x => x != null && (x.transform.position - p).sqrMagnitude < 2.2f)) continue;
                int seen = 0;
                foreach (var d in room.doors)
                    if (!Physics.Linecast(d.pos - d.outward * 0.4f + Vector3.up * 1.6f, p + Vector3.up * 1.6f + normal * 0.45f, ~0, QueryTriggerInteraction.Ignore)) seen++;
                if (seen <= best) continue;
                best = seen;
                at = p;
                face = normal;
                if (seen == room.doors.Count) break;
            }
            if (best < 0) { Skipped.Add($"Sentinel sin pared libre en {m}: se queda en medio"); continue; }
            statue.Post(at, Quaternion.LookRotation(face));
            _summary += $"Sentinel de estatua en {m} (se ve desde {best} de {room.doors.Count} puertas), ";
        }
    }

    static List<int> AnyRoomOn(MapBuilder b, int depth)
    {
        var layout = b.CurrentLayout;
        var list = new List<int>();
        for (int m = 1; m < layout.modules.Count; m++)
        {
            var s = b.Shapes[layout.modules[m].def];
            if (layout.Depth(m) == depth && s.Floors == 1 && s.def.HasTag("Room")) list.Add(m);
        }
        return list;
    }

    /// <summary>Metros andando entre dos puntos (infinito si no se llega).</summary>
    static float WalkDistance(Vector3 a, Vector3 b)
    {
        var path = new NavMeshPath();
        if (!NavMesh.SamplePosition(a, out var ha, 4f, NavMesh.AllAreas) || !NavMesh.SamplePosition(b, out var hb, 4f, NavMesh.AllAreas) ||
            !NavMesh.CalculatePath(ha.position, hb.position, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete) return float.PositiveInfinity;
        float d = 0f;
        for (int i = 1; i < path.corners.Length; i++) d += Vector3.Distance(path.corners[i - 1], path.corners[i]);
        return d;
    }

    /// <summary>
    /// Dónde ronda el guardián: una sala a <see cref="treasureDistance"/> m o más del tesoro andando (y no mucho más: tiene que poder
    /// venir), lejos de la entrada y, si puede ser, no una por la que haya que pasar por fuerza. -1 si no hay.
    /// </summary>
    int GuardRoom(MapBuilder b, Vector3 treasure, int objectiveRoom, int[] hops, List<int>[] adj, PcgRandom rng, out Vector3 post, out float walk)
    {
        post = default;
        walk = 0f;
        var layout = b.CurrentLayout;
        var spots = new List<(int m, Vector3 at, float walk, int rank)>();
        var spawner = GetComponent<MonsterSpawner>();
        int deepest = layout.MaxDepth(), noMonsters = spawner != null && deepest >= spawner.firstFloor ? spawner.firstFloor : 0;   // pisos sin monstruos
        int best = int.MaxValue;
        for (int m = 1; m < layout.modules.Count; m++)
        {
            var s = b.Shapes[layout.modules[m].def];
            if (!s.def.HasTag("Room") || s.Floors != 1 || m == objectiveRoom || Sealed.ContainsKey(m) || hops[m] < 2 || s.def.HasTag("FragileRoom")) continue;
            if (noMonsters > layout.Depth(m)) continue;
            bool trap = false;
            foreach (var t in Traps) if (t.Room.module == m) trap = true;
            foreach (var g in Gases) if (g != null && RoomArea.Of(b, m).Contains(g.transform.position, -0.5f)) trap = true;
            if (trap || !NavMesh.SamplePosition(RoomArea.Of(b, m).Center, out var hit, 4f, NavMesh.AllAreas)) continue;
            float d = WalkDistance(hit.position, treasure);
            if (float.IsInfinity(d)) continue;
            int rank = (d < treasureDistance ? 4 : 0) + (OnlyWay(m, objectiveRoom, adj) ? 2 : 0) + (d > treasureDistance * 2.6f || layout.Depth(m) < deepest ? 1 : 0);   // mejor en el piso del tesoro
            spots.Add((m, hit.position, d, rank));
            best = Mathf.Min(best, rank);
        }
        if (spots.Count == 0) return -1;
        spots.RemoveAll(x => x.rank != best);
        if (best >= 4) spots.Sort((x, y) => x.walk != y.walk ? y.walk.CompareTo(x.walk) : x.m.CompareTo(y.m));   // todas cerca: la más lejana
        var pick = best >= 4 ? spots[0] : spots[rng.Range(spots.Count)];
        post = pick.at;
        walk = pick.walk;
        return pick.m;
    }

    /// <summary>¿Hay que pasar por el módulo m para ir de la entrada a 'to'?</summary>
    static bool OnlyWay(int m, int to, List<int>[] adj)
    {
        if (to < 0) return false;
        var seen = new bool[adj.Length];
        var q = new Queue<int>();
        seen[0] = seen[m] = true;
        q.Enqueue(0);
        while (q.Count > 0) { int a = q.Dequeue(); if (a == to) return false; foreach (int c in adj[a]) if (!seen[c]) { seen[c] = true; q.Enqueue(c); } }
        return true;
    }

    /// <summary>
    /// Guillotinas en las puertas de la sala del Screamer y, si faltan, en las del otro extremo de sus pasillos. No en las salas
    /// trampa: ya tienen sus rejas. Devuelve cuántas pone (o cuántas cabrían, con 'dryRun').
    /// </summary>
    int GuillotinesNear(MapBuilder b, int room, List<int> used, bool dryRun = false)
    {
        var placer = GetComponent<DoorPlacer>();
        if (placer == null) return 0;
        var links = b.CurrentLayout.links;
        var near = new List<int> { room };
        var done = new HashSet<int>();
        int n = 0;
        for (int ring = 0; ring < 2 && n < screamerGuillotines; ring++)
        {
            var next = new List<int>(near);
            for (int i = 0; i < links.Count && n < screamerGuillotines; i++)
            {
                var l = links[i];
                bool a = near.Contains(l.moduleA), c = near.Contains(l.moduleB);
                if (!a && !c) continue;
                if (!next.Contains(l.moduleA)) next.Add(l.moduleA);
                if (!next.Contains(l.moduleB)) next.Add(l.moduleB);
                if (used.Contains(l.moduleA) || used.Contains(l.moduleB)) continue;
                if (done.Contains(i)) continue;
                if (dryRun ? placer.CanAddGuillotine(b, i) : placer.TryAddGuillotine(b, i)) { done.Add(i); n++; }
            }
            near = next;
        }
        return n;
    }

    /// <summary>Otro color de cuerpo, solo en ese monstruo (ojos y contorno se quedan como están).</summary>
    static void Tint(MonsterAI mon, Color c)
    {
        var mpb = new MaterialPropertyBlock();
        foreach (var r in mon.GetComponentsInChildren<Renderer>())
        {
            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                if (mats[i] == null || !mats[i].name.Contains("Body")) continue;
                r.GetPropertyBlock(mpb, i);
                mpb.SetColor("_BaseColor", c);
                r.SetPropertyBlock(mpb, i);
            }
        }
    }

    /// <summary>Crea un monstruo especial sobre el golem de prueba (sin prefab propio).</summary>
    MonsterAI Special(string kind, MonsterAI proto, Vector3 at, Quaternion rot, Transform parent)
    {
        var mon = Instantiate(proto, at, rot, parent);
        mon.name = kind;
        switch (kind)
        {
            case "Screamer": mon.transform.localScale *= 0.85f; Tint(mon, new Color(0.78f, 0.76f, 0.72f)); ScreamerTraits.Setup(mon, darkMaterial); break;
            case "Brutus": mon.transform.localScale *= 1.05f; Tint(mon, new Color(0.45f, 0.12f, 0.08f)); BrutusTraits.Setup(mon); break;
            case "Dozer": Tint(mon, new Color(0.2f, 0.26f, 0.5f)); DozerTraits.Setup(mon); break;
            case "Boomer": mon.transform.localScale *= 0.95f; Tint(mon, new Color(0.35f, 0.5f, 0.2f)); BoomerTraits.Setup(mon); break;
        }
        return mon;
    }

    int _nextSpecial;

    /// <summary>Pruebas (F12): trae el siguiente especial a ~9 m del jugador.</summary>
    void BringSpecial()
    {
        var spawner = GetComponent<MonsterSpawner>();
        if (spawner == null || spawner.prefab == null || Player == null) return;
        var kind = new[] { "Brutus", "Dozer", "Screamer" }[_nextSpecial++ % 3];
        for (int i = 0; i < 24; i++)
        {
            var at = Player.position + Quaternion.Euler(0f, i * 15f, 0f) * Player.forward * 9f;
            if (!NavMesh.SamplePosition(at, out var hit, 2f, NavMesh.AllAreas) || Mathf.Abs(hit.position.y - Player.position.y) > 1.5f) continue;
            var path = new NavMeshPath();
            if (!NavMesh.SamplePosition(Player.position, out var me, 2f, NavMesh.AllAreas) || !NavMesh.CalculatePath(hit.position, me.position, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete) continue;
            Special(kind, spawner.prefab, hit.position, Quaternion.LookRotation(RoomArea.Flat(Player.position - hit.position)), _builder.MapRoot);
            PlaytestLog.Write("EVENTOS", $"F12: trae a {kind}.");
            return;
        }
    }

    // ------------------------------------------------------------------ salas selladas (llave y secreta)

    /// <summary>Salas selladas de este mapa: módulo → cómo.</summary>
    public Dictionary<int, SealedDoor.Mode> Sealed { get; } = new Dictionary<int, SealedDoor.Mode>();
    string _notice;
    float _noticeUntil;
    GUIStyle _keyStyle;

    /// <summary>
    /// Se puede cerrar sin cortar el mapa: sin ella (ni las ya selladas) se sigue llegando andando, ida y vuelta, a todo lo demás.
    /// Las caídas por agujeros no cuentan: simulado con 2000 mapas, contándolas quedaba en el 48 % una zona a la que solo se llegaba
    /// cayendo (y quizá sin vuelta).
    /// </summary>
    bool CanSeal(MapBuilder b, int m, List<Vector3> doors)
    {
        var area = RoomArea.Of(b, m);
        if (area.doors.Count == 0) return false;
        foreach (var d in area.doors) foreach (var dp in doors) if (RoomArea.Flat(dp - d.pos).magnitude < 1.5f && Mathf.Abs(dp.y - d.pos.y) < 2f) return false;
        foreach (var l in b.CurrentLayout.links)
            if ((l.moduleA == m || l.moduleB == m) && b.Instances[l.moduleA].GetConnectors()[l.connA].type != ConnectorType.Normal) return false;
        foreach (var mon in MonsterAI.All) if (mon != null && mon.transform.IsChildOf(b.MapRoot) && area.Contains(mon.transform.position, -0.5f)) return false;
        int n = b.CurrentLayout.modules.Count;
        var adj = new List<int>[n];
        for (int i = 0; i < n; i++) adj[i] = new List<int>();
        foreach (var l in b.CurrentLayout.links)
            if (!l.oneWay) { adj[l.moduleA].Add(l.moduleB); adj[l.moduleB].Add(l.moduleA); }
        var seen = new bool[n];
        var q = new Queue<int>();
        seen[0] = true;
        q.Enqueue(0);
        int count = 1;
        while (q.Count > 0)
            foreach (int c in adj[q.Dequeue()])
                if (!seen[c] && c != m && !Sealed.ContainsKey(c)) { seen[c] = true; count++; q.Enqueue(c); }
        return count == n - 1 - Sealed.Count;
    }

    void Seal(MapBuilder b, int m, SealedDoor.Mode mode, PcgRandom rng, DungeonMap map)
    {
        Sealed[m] = mode;
        GetComponent<PropPlacer>()?.PrepareWalk(b, m);
        var area = RoomArea.Of(b, m);
        var group = new List<SealedDoor>();
        foreach (var d in area.doors)
        {
            var side = Vector3.Cross(Vector3.up, d.outward);
            var mat = RoomArea.Tint(ironMaterial, new Color(0.23f, 0.22f, 0.22f));
            if (mode == SealedDoor.Mode.Secret)
            {
                // El material de la pared de al lado, por el lado del pasillo.
                mat = stoneMaterial;
                foreach (float s in new[] { 1.55f, -1.55f })
                    if (Physics.Raycast(d.pos + d.outward * 1.2f + side * s + Vector3.up * 1.9f, -d.outward, out var wall, 1.6f, ~0, QueryTriggerInteraction.Ignore) &&
                        wall.collider.attachedRigidbody == null && wall.collider.TryGetComponent<Renderer>(out var wr)) { mat = wr.sharedMaterial; break; }
            }
            var door = SealedDoor.Create(d.pos, d.outward, mode, m, mat, ironMaterial, _root);
            door.Group = group;
            group.Add(door);
            if (mode != SealedDoor.Mode.Secret) continue;
            if (map != null) map.HiddenDoors.Add(d.pos);
            // Piedra suelta cerca, por fuera: en la misma pared si sigue a los lados (puerta en el lateral de un pasillo) o en la
            // pared de al lado (final de un pasillo).
            float first = rng.Range(2) == 0 ? 1f : -1f, h = 0.7f + rng.Range(900) / 1000f, along = 0.9f + rng.Range(900) / 1000f;
            var front = d.pos + d.outward * 1.2f + Vector3.up * h;
            bool placed = false;
            for (int k = 0; k < 4 && !placed; k++)
            {
                float s = k % 2 == 0 ? first : -first;
                RaycastHit wall;
                if (k < 2)
                {
                    var from = front + side * s * (1.9f + along * 0.5f);
                    if (Physics.Linecast(front, from, ~0, QueryTriggerInteraction.Ignore) || !Physics.Raycast(from, -d.outward, out wall, 1.6f, ~0, QueryTriggerInteraction.Ignore)) continue;
                }
                else if (!Physics.Raycast(d.pos + d.outward * along + Vector3.up * h, side * s, out wall, 3.5f, ~0, QueryTriggerInteraction.Ignore)) continue;
                if (wall.collider.attachedRigidbody != null || Mathf.Abs(wall.normal.y) > 0.1f || wall.collider.GetComponentInParent<SealedDoor>() != null) continue;
                HiddenStone.Create(wall.point, wall.normal, door, _root, RoomArea.Tint(stoneMaterial, new Color(0.47f, 0.45f, 0.41f)), darkMaterial);
                placed = true;
            }
            if (!placed) Skipped.Add($"piedra de la pared falsa de {m}: no hay pared al lado (solo se abre con una explosión, el Brutus o por otra puerta)");
        }
    }

    /// <summary>Lo de dentro: un pedestal con un objeto valioso y bendito, y cofres que sí llevan algo.</summary>
    void Treasure(MapBuilder b, PcgRandom rng)
    {
        var props = GetComponent<PropPlacer>();
        if (_templates == null || props == null) return;
        var good = new List<GameObject>();
        foreach (var e in _templates.Pool.entries)
            if (e.prefab != null && e.prefab.TryGetComponent<LootItem>(out var li) && (li.itemId == "crown" || li.itemId == "sword" || li.itemId == "staff" || li.itemId == "gem")) good.Add(e.prefab);
        foreach (var kv in Sealed)
        {
            var area = RoomArea.Of(b, kv.Key);
            var at = area.Center;
            for (int i = 0; i < 12 && Physics.CheckBox(at + Vector3.up * 0.8f, new Vector3(0.45f, 0.6f, 0.45f), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore); i++)
                at = area.Center + Quaternion.Euler(0f, i * 60f, 0f) * Vector3.forward * (i < 6 ? 0.9f : 1.6f);
            var stone = RoomArea.Tint(stoneMaterial, new Color(0.4f, 0.38f, 0.36f));
            var ped = new GameObject("Pedestal").transform;
            ped.SetParent(_root, true);
            ped.position = at;
            Prims.Part(ped, PrimitiveType.Cube, new Vector3(0f, 0.08f, 0f), new Vector3(0.7f, 0.16f, 0.7f), stone, true);
            Prims.Part(ped, PrimitiveType.Cube, new Vector3(0f, 0.5f, 0f), new Vector3(0.42f, 0.7f, 0.42f), stone, true);
            Prims.Part(ped, PrimitiveType.Cube, new Vector3(0f, 0.89f, 0f), new Vector3(0.62f, 0.08f, 0.62f), stone, true);
            if (good.Count > 0)
            {
                var item = Instantiate(good[rng.Range(good.Count)], at + Vector3.up * 0.95f, Quaternion.Euler(0f, rng.Range(360), 0f), _root);
                item.name = item.name.Replace("(Clone)", "");
                var li = item.GetComponent<LootItem>();
                li.effect = (ItemEffect)((int)ItemEffect.Ligereza + rng.Range(9));
                li.effectRolled = true;
            }
            int chests = 0;
            for (int i = 0; i < 2; i++) { var full = props.PlaceOne(b, _templates.fullChest, kv.Key, rng, 44); if (full == null) continue; chests++; var mech = GetComponent<DungeonMechanics>(); if (mech != null) mech.AddWood(full); }
            PlaytestLog.Write("EVENTOS", $"{(kv.Value == SealedDoor.Mode.Key ? "Sala con llave" : "Sala secreta")} en el módulo {kv.Key}: {area.doors.Count} puerta(s), pedestal y {chests} cofre(s) llenos.");
        }
    }

    /// <summary>Esconde la llave en un cajón, un armario o una caja vacíos de una sala a la que se llega.</summary>
    void HideKey(MapBuilder b, PcgRandom rng)
    {
        bool need = false;
        foreach (var v in Sealed.Values) if (v == SealedDoor.Mode.Key) need = true;
        if (!need) return;
        if (_templates == null) { Skipped.Add("llave: sin plantillas de muebles (la puerta solo se abre con una explosión o el Brutus)"); return; }
        bool Reachable(Vector3 p, out int m)
        {
            m = b.ModuleIndexAt(p + Vector3.up * 0.3f);
            if (m < 0 || Sealed.ContainsKey(m)) return false;
            foreach (var t in Traps) if (t.Room.module == m) return false;
            return true;
        }
        var key = _templates.Key;
        var spots = new List<Action<GameObject>>();
        var where = new List<string>();
        foreach (var s in b.MapRoot.GetComponentsInChildren<SearchSpot>())
            if (s.Content == null && Reachable(s.transform.position, out int m)) { spots.Add(g => s.Content = g); where.Add($"un {s.label} del módulo {m}"); }
        foreach (var f in b.MapRoot.GetComponentsInChildren<Furniture>())
            if (f.crate && f.CrateContent == null && Reachable(f.transform.position, out int m)) { spots.Add(g => f.CrateContent = g); where.Add($"una caja del módulo {m}"); }
        if (spots.Count > 0)
        {
            int i = rng.Range(spots.Count);
            spots[i](key);
            PlaytestLog.Write("EVENTOS", $"La llave está en {where[i]} ({spots.Count} sitios posibles).");
            return;
        }
        // Sin muebles donde esconderla: por el suelo de una sala.
        for (int m = 1; m < b.Instances.Count; m++)
        {
            if (!b.Shapes[b.CurrentLayout.modules[m].def].def.HasTag("Room") || Sealed.ContainsKey(m)) continue;
            if (!NavMesh.SamplePosition(RoomArea.Of(b, m).Center, out var hit, 2f, NavMesh.AllAreas) || !Reachable(hit.position, out _)) continue;
            Instantiate(key, hit.position + Vector3.up * 0.1f, Quaternion.identity, _root).name = "Key";
            PlaytestLog.Write("EVENTOS", $"La llave está en el suelo del módulo {m} (sin muebles donde esconderla).");
            return;
        }
        Skipped.Add("llave: sin sitio (la puerta solo se abre con una explosión o el Brutus)");
    }

    void OnKey()
    {
        _notice = "Llave de hierro: abre una puerta cerrada";
        _noticeUntil = Time.time + 4f;
        PlaytestLog.Write("SELLADA", "Coge la llave.");
    }

    void OnSealedOpened(SealedDoor d, string how)
    {
        _notice = d.mode == SealedDoor.Mode.Key ? "Se abre la sala del tesoro" : "¡Una sala secreta!";
        _noticeUntil = Time.time + 4f;
        PlaytestLog.Write("SELLADA", $"{(d.mode == SealedDoor.Mode.Key ? "Sala con llave" : "Sala secreta")} ({d.module}) abierta con {how}.");
    }

    static DungeonEvents _self;
    /// <summary>Un aviso corto en el centro de la pantalla.</summary>
    public static void Notify(string text, float seconds)
    {
        if (_self == null) _self = FindAnyObjectByType<DungeonEvents>();
        if (_self == null) return;
        _self._notice = text;
        _self._noticeUntil = Time.time + seconds;
    }

    void OnGUI()
    {
        if (KeyItem.Held <= 0 && Time.time >= _noticeUntil) return;
        if (_keyStyle == null) { _keyStyle = new GUIStyle(GUI.skin.label) { fontSize = 16, alignment = TextAnchor.MiddleCenter }; _keyStyle.normal.textColor = new Color(1f, 0.87f, 0.5f); }
        _keyStyle.fontSize = Ui.Font(16f);
        if (Time.time < _noticeUntil)
        {
            // Sombra: sobre la llama no se leía.
            var c = _keyStyle.normal.textColor;
            _keyStyle.normal.textColor = new Color(0f, 0f, 0f, 0.85f);
            GUI.Label(new Rect(1.5f, Screen.height * 0.3f + 1.5f, Screen.width, 30f * Ui.S), _notice, _keyStyle);
            _keyStyle.normal.textColor = c;
            GUI.Label(new Rect(0f, Screen.height * 0.3f, Screen.width, 30f * Ui.S), _notice, _keyStyle);
        }
        if (KeyItem.Held > 0 && FirstPersonController.InputLocked && Event.current.type == EventType.Repaint)
        {
            float s = Ui.S;   // a la derecha, a la altura de la barra (con la bolsa abierta sale en ella)
            var r = new Rect(Screen.width - 62f * s, Screen.height - 64f * s, 46f * s, 46f * s);
            Ui.Box(r, Ui.Back, 8f * s);
            Ui.Icon(new Rect(r.x + 6f * s, r.y + 6f * s, 34f * s, 34f * s), ItemIcons.Of("key"));
        }
    }

    // ------------------------------------------------------------------ muebles

    Furniture.Templates _templates;
    /// <summary>Muebles y cofres añadidos en este mapa (para el registro).</summary>
    public int FurniturePlaced { get; private set; }

    void EnsureTemplates()
    {
        if (_templates != null) return;
        LootChest chestPrefab = null;
        var props = GetComponent<PropPlacer>();
        if (props != null)
            foreach (var e in props.entries)
                if (e.prefab != null && e.prefab.TryGetComponent<LootChest>(out var lc)) chestPrefab = lc;
        if (chestPrefab == null) { Skipped.Add("muebles: no hay prefab de cofre en el PropPlacer"); return; }
        var torches = GetComponent<TorchPlacer>();
        _templates = new Furniture.Templates(transform, woodMaterial, ironMaterial, stoneMaterial, chestPrefab, extraChestChance,
                                              torches != null && torches.torchPrefab != null && torches.torchPrefab.Fire != null ? torches.torchPrefab.Fire.flame : null);
    }

    /// <summary>
    /// De qué es cada sala: qué muebles lleva, por orden (los primeros entran seguro). 2026-12-23 (el usuario: "me faltan habitaciones
    /// más llenas, muebles donde pueda haber cosas, esconderse, usar"): antes salían sueltos y al azar, 1-5 por sala.
    /// L mesa larga · D escritorio · W armario · M cómoda · R estantería · S sacos · X cajas · C cofres · K candelabro.
    /// </summary>
    static readonly (string name, string pieces)[] Themes =
    {
        ("comedor", "LRKCSRMX"), ("estudio", "DMRKWCDS"), ("vestidor", "WMKCWMDX"), ("despensa", "RSXRKSXC"), ("almacén", "XSXCRXWS"), ("taller", "DXRSLKCX"),
    };

    /// <summary>
    /// Amuebla las salas contra las paredes (sin tapar puertas ni cerrar el paso): cada una es de un tipo (<see cref="Themes"/>) y lleva
    /// tantos muebles como le tocan por tamaño. Pocas están casi vacías.
    /// </summary>
    void Furnish(MapBuilder b, List<int> used, int libraryRoom, PcgRandom rng)
    {
        FurniturePlaced = 0;
        RoomKinds.Clear();
        var props = GetComponent<PropPlacer>();
        var dm = GetComponent<DungeonMechanics>();
        if (_templates == null) return;

        var layout = b.CurrentLayout;
        var counts = new SortedDictionary<string, int>(System.StringComparer.Ordinal);
        GameObject Count(GameObject go, string what)
        {
            if (go == null) return null;
            FurniturePlaced++;
            counts.TryGetValue(what, out int n);
            counts[what] = n + 1;
            if (dm != null) dm.AddWood(go);
            return go;
        }
        for (int m = 1; m < layout.modules.Count; m++)
        {
            var s = b.Shapes[layout.modules[m].def];
            if (!s.def.HasTag("Room") || s.Floors != 1 || m == libraryRoom || Sealed.ContainsKey(m)) continue;
            bool trap = false;
            foreach (var t in Traps) if (t.Room.module == m) trap = true;
            if (trap) continue;
            var area = RoomArea.Of(b, m);
            float size = area.bounds.size.x * area.bounds.size.z;
            int want = size < 40f ? roomFurniture.x : size < 80f ? roomFurniture.y : roomFurniture.z;
            if (rng.Range(100) < bareRooms) want = 2;
            var theme = Themes[rng.Range(Themes.Length)];
            var zones = PropPlacer.DoorZones(b, m);
            GameObject Put(PropPlacer.Entry e, int index, string what, Vector3? near = null) => Count(props.PlaceOne(b, e, m, rng, index, near), what);

            // Suelto junto a un mueble o encima: no estorba al paso (pesa poco), pero no va delante de una puerta.
            void Loose(GameObject prefab, Transform by, Vector3 local, string what, bool floor)
            {
                var p = by.TransformPoint(local);
                if (floor && (WalkCheck.NearDoor(zones, p, 0.2f) || !Physics.Raycast(p + Vector3.up * 0.4f, Vector3.down, 0.6f, ~0, QueryTriggerInteraction.Ignore)
                              || Physics.CheckBox(p + Vector3.up * 0.3f, new Vector3(0.18f, 0.22f, 0.18f), by.rotation, ~0, QueryTriggerInteraction.Ignore))) return;
                var go = Instantiate(prefab, p, by.rotation * Quaternion.Euler(0f, rng.Range(360), 0f), by.parent);
                go.name = prefab.name;
                Count(go, what);
                Physics.SyncTransforms();
            }

            int placed = 0;
            for (int i = 0; i < want + 5 && placed < want; i++)
            {
                char kind = theme.pieces[i % theme.pieces.Length];
                GameObject first = null;
                switch (kind)
                {
                    case 'L':
                        first = Put(_templates.longTable, 50, "mesas largas");
                        if (first == null) break;
                        for (int k = 0; k < 3; k++) if (rng.Range(100) < 70) Loose(_templates.stool, first.transform, new Vector3(-0.7f + k * 0.7f, 0.01f, 0.74f + rng.Range(14) / 100f), "taburetes", true);
                        if (rng.Range(100) < 60) Loose(_templates.candle, first.transform, new Vector3(-0.15f, 0.865f, -0.3f), "velas", false);
                        break;
                    case 'D':
                        first = Put(_templates.desk, 51, "escritorios");
                        if (first == null) break;
                        Loose(_templates.stool, first.transform, new Vector3(-0.2f, 0.01f, 0.62f + rng.Range(14) / 100f), "taburetes", true);
                        Loose(_templates.candle, first.transform, new Vector3(-0.56f, 0.81f, -0.16f), "velas", false);
                        break;
                    case 'W': first = Put(_templates.wardrobe, 43, "armarios"); break;
                    case 'M': first = Put(_templates.drawers, 42, "cómodas"); break;
                    case 'R': first = Put(_templates.rack, 52, "estanterías"); break;
                    case 'S': first = Put(_templates.sacks, 53, "sacos"); break;
                    case 'K': first = Put(_templates.candelabrum, 54, "candelabros"); break;
                    case 'C':
                        first = Put(_templates.chest, 40, "cofres");
                        if (first != null && rng.Range(100) < 30) Put(_templates.chest, 40, "cofres", first.transform.position + first.transform.right);
                        break;
                    default:
                        first = Put(_templates.crate, 41, "cajas");
                        if (first == null) break;
                        if (rng.Range(100) < 55) Put(_templates.crate, 41, "cajas", first.transform.position + first.transform.right * 0.66f);
                        if (rng.Range(100) < 45)
                        {
                            // Otra encima (no cambia el paso: ocupa el mismo suelo).
                            var top = Instantiate(_templates.crate.prefab, first.transform.position + Vector3.up * 0.56f, first.transform.rotation * Quaternion.Euler(0f, rng.Range(30) - 15, 0f), first.transform.parent);
                            top.name = first.name + "_top";
                            top.GetComponent<Furniture>().OnPlaced((int)(PcgRandom.Mix(layout.seed, 49000 + m * 16 + i) & 0x7FFFFFFF));
                            Count(top, "cajas");
                        }
                        break;
                }
                if (first != null) placed++;
            }
            RoomKinds[m] = theme.name;
        }
        var list = new List<string>();
        foreach (var kv in counts) list.Add($"{kv.Value} {kv.Key}");
        _summary += "muebles: " + string.Join(", ", list) + "; ";
    }

    /// <summary>De qué es cada sala amueblada (registro y pruebas).</summary>
    public Dictionary<int, string> RoomKinds { get; } = new Dictionary<int, string>();

    // ------------------------------------------------------------------ biblioteca

    /// <summary>Estanterías contra las paredes (madera que arde) con pergaminos encima. Devuelve cuántas.</summary>
    int Library(MapBuilder b, RoomArea area, PcgRandom rng)
    {
        var dm = GetComponent<DungeonMechanics>();
        var scrolls = new List<GameObject>();
        if (dm != null && dm.pool != null)
            foreach (var e in dm.pool.entries)
                if (e.prefab != null && e.prefab.GetComponent<SpellPickup>() != null) scrolls.Add(e.prefab);
        var shelves = new List<Transform>();
        var placed = new List<Vector3>();
        for (int i = 0; i < 6 && shelves.Count < 3; i++)
        {
            if (!area.WallSpot(rng, 1.8f, out var wp, out var nrm, placed, 2f)) continue;
            var rot = Quaternion.LookRotation(nrm);
            var pos = new Vector3(wp.x, area.floorY, wp.z) + nrm * 0.24f;
            if (Physics.CheckBox(pos + Vector3.up * 1.15f, new Vector3(0.8f, 1f, 0.2f), rot, ~0, QueryTriggerInteraction.Ignore)) continue;
            bool fire = false;
            foreach (var fl in Flammable.All) if (fl != null && WallSpots.IsMapFire(fl, b.MapRoot) && RoomArea.Flat(fl.FirePosition - pos).magnitude < 1.8f && Mathf.Abs(fl.FirePosition.y - pos.y) < 3f) fire = true;
            if (fire) continue;   // junto a una antorcha o un brasero ardería sola
            shelves.Add(Shelf(pos, rot));
            placed.Add(wp);
        }
        if (shelves.Count == 0) return 0;
        int n = Mathf.Min(libraryScrolls, shelves.Count * 4);
        for (int i = 0; i < n && scrolls.Count > 0; i++)
        {
            var s = shelves[i % shelves.Count];
            // Mitad libre de una balda (la otra tiene libros); cada vuelta por las estanterías, en otra balda.
            float board = 0.5f * ((i / shelves.Count + 1) % 4);
            var p = s.TransformPoint(new Vector3(0.36f + rng.Range(100) / 1000f, board + 0.14f, 0f));
            var item = Instantiate(scrolls[rng.Range(scrolls.Count)], p, s.rotation, _root);
            item.name = item.name.Replace("(Clone)", "");
        }
        // Algún libro caído por el suelo.
        for (int i = 0; i < 4; i++)
        {
            var p = area.Center + new Vector3((rng.Range(1000) / 1000f - 0.5f) * area.bounds.size.x * 0.6f, 0.03f, (rng.Range(1000) / 1000f - 0.5f) * area.bounds.size.z * 0.6f);
            var book = Prims.Part(_root, PrimitiveType.Cube, Vector3.zero, new Vector3(0.22f, 0.05f, 0.16f), i % 2 == 0 ? bookMaterialA : bookMaterialB, false, default, false);
            book.transform.SetPositionAndRotation(p, Quaternion.Euler(0f, rng.Range(360), 0f));
        }
        return shelves.Count;
    }

    Transform Shelf(Vector3 pos, Quaternion rot)
    {
        var go = new GameObject("Bookshelf");
        go.transform.SetParent(_root, true);
        go.transform.SetPositionAndRotation(pos, rot);
        var t = go.transform;
        var visual = new GameObject("Visual").transform;
        visual.SetParent(t, false);
        Prims.Part(visual, PrimitiveType.Cube, new Vector3(0f, 1.1f, -0.19f), new Vector3(1.6f, 2.2f, 0.04f), woodMaterial, true);
        foreach (float x in new[] { -0.78f, 0.78f })
            Prims.Part(visual, PrimitiveType.Cube, new Vector3(x, 1.1f, 0f), new Vector3(0.04f, 2.2f, 0.4f), woodMaterial, true);
        var books = new[] { bookMaterialA, bookMaterialB, bookMaterialC };
        for (int s = 0; s < 4; s++)
        {
            float y = 0.5f * s;
            Prims.Part(visual, PrimitiveType.Cube, new Vector3(0f, y + 0.02f, 0f), new Vector3(1.56f, 0.04f, 0.4f), woodMaterial, true);
            // Libros en la mitad de cada balda (la otra mitad, para los pergaminos).
            float x = -0.72f;
            int k = s * 7;
            while (x < -0.05f)
            {
                float w = 0.04f + (k % 3) * 0.015f, h = 0.26f + (k % 4) * 0.04f;
                Prims.Part(visual, PrimitiveType.Cube, new Vector3(x + w * 0.5f, y + 0.04f + h * 0.5f, 0.02f), new Vector3(w, h, 0.26f), books[k % 3], false, default, false);
                x += w + 0.005f;
                k++;
            }
        }
        Prims.Part(visual, PrimitiveType.Cube, new Vector3(0f, 2.18f, 0f), new Vector3(1.6f, 0.04f, 0.4f), woodMaterial, true);
        var obst = go.AddComponent<NavMeshObstacle>();
        obst.carving = true;
        obst.center = new Vector3(0f, 1.1f, 0f);
        obst.size = new Vector3(1.6f, 2.2f, 0.4f);
        Matter.Charred = charredMaterial;
        Matter.Apply(go, BurnableWood.Kind.Table, visual);
        return t;
    }

    // ------------------------------------------------------------------ viento

    void Update()
    {
        if (!Application.isPlaying || _builder == null || _builder.CurrentLayout == null) return;
        if (_root == null) { if (_builder.MapRoot != null) OnGenerated(_builder); return; }   // por si el mapa ya estaba hecho al añadirse
        if (Player == null) Player = _builder.player;
        if (Keyboard.current != null && Keyboard.current.f12Key.wasPressedThisFrame) BringSpecial();
        bool test = Keyboard.current != null && Keyboard.current.f3Key.wasPressedThisFrame;
        if (test) Gust();
    }

    /// <summary>Puertas batientes con corriente: cuáles y hacia dónde soplan, de la semilla.</summary>
    void PlaceDrafts(MapBuilder b, int[] hops, PcgRandom rng)
    {
        var placer = b.GetComponent<DoorPlacer>();
        if (placer == null || placer.SwingDoors.Count == 0) return;
        int sure = rng.Range(placer.SwingDoors.Count), n = 0;
        for (int i = 0; i < placer.SwingDoors.Count; i++)
        {
            bool yes = rng.Range(1000) < Mathf.RoundToInt(draftyDoors * 1000f) || i == sure, forward = rng.Range(2) == 0;
            var door = placer.SwingDoors[i];
            if (!yes || door == null) continue;
            // El aire sube de lo hondo hacia la entrada: a quien llega explorando le da de cara (playtest 11: la mitad le daba por la espalda).
            if (door.Id >= 0 && door.Id < b.CurrentLayout.links.Count)
            {
                var l = b.CurrentLayout.links[door.Id];
                if (hops[l.moduleA] != hops[l.moduleB])
                {
                    bool a = hops[l.moduleA] < hops[l.moduleB];
                    var outward = b.Instances[a ? l.moduleA : l.moduleB].GetConnectors()[a ? l.connA : l.connB].transform.forward;
                    forward = Vector3.Dot(door.transform.forward, outward) < 0f;
                }
            }
            DoorDraft.Create(door, forward);
            n++;
        }
        _summary += $"corriente en {n} de {placer.SwingDoors.Count} puertas, ";
    }

    /// <summary>Pruebas (F3): sopla ya la puerta con corriente más cercana (o el respiradero, si los hay).</summary>
    public bool Gust()
    {
        DoorDraft near = null;
        float dd = float.PositiveInfinity;
        foreach (var v in DoorDraft.All)
        {
            float k = Player != null ? (v.transform.position - Player.position).magnitude : float.PositiveInfinity;
            if (k < dd) { dd = k; near = v; }
        }
        if (near != null) { near.Blow(); return true; }
        WindVent best = null;
        float d = float.PositiveInfinity;
        foreach (var v in Vents)
        {
            if (v == null || Player == null) continue;
            float k = v.DistanceTo(Player.position);
            if (k < d) { d = k; best = v; }
        }
        if (best == null) return false;
        best.Force();
        return true;
    }

    /// <summary>
    /// Respiraderos rotos: en la pared de una sala que queda justo enfrente de un pasillo (sin puerta usada en ese lado), para que
    /// el viento cruce la sala y siga por él. Fijos: siempre salen del mismo sitio y en la misma dirección.
    /// </summary>
    void PlaceVents(MapBuilder b, HashSet<int> used, PcgRandom rng)
    {
        var layout = b.CurrentLayout;
        var fires = b.MapRoot.GetComponentsInChildren<WallTorch>();
        var fountains = b.MapRoot.GetComponentsInChildren<WaterFountain>();
        var order = new List<int>(_corridors);
        for (int i = order.Count - 1; i > 0; i--) { int k = rng.Range(i + 1); (order[i], order[k]) = (order[k], order[i]); }
        foreach (int m in order)
        {
            if (Vents.Count >= windVents) break;
            var t = b.Instances[m].transform;
            var lb = WallSpots.LocalBounds(b.Shapes[layout.modules[m].def]);
            if (lb.size.z < 6f) continue;
            var center = t.TransformPoint(lb.center);
            center.y = t.position.y;
            int side = rng.Range(2);
            for (int e = 0; e < 2; e++)
            {
                var dir = t.forward * ((side + e) % 2 == 0 ? 1f : -1f);   // hacia donde sopla
                float back = WindReach(center, -dir, lb.size.z * 0.5f + 14f, out var wall);
                if (wall == null || wall.attachedRigidbody != null || back < lb.size.z * 0.5f + 3f) continue;
                var at = center - dir * back;
                int room = b.ModuleIndexAt(at + dir * 0.6f + Vector3.up * 0.3f);
                if (room < 0 || used.Contains(room) || !b.Shapes[layout.modules[room].def].def.HasTag("Room") || wall.GetComponentInParent<SealedDoor>() != null) continue;
                bool free = true;
                foreach (var v in Vents) if (RoomArea.Flat(v.transform.position - at).magnitude < 14f && Mathf.Abs(v.transform.position.y - at.y) < 2f) free = false;
                foreach (var f in fires) if (f != null && (f.transform.position - at - Vector3.up * 1.7f).magnitude < 1.6f) free = false;
                foreach (var f in fountains) if (f != null && (f.transform.position - at).magnitude < 3f) free = false;
                if (!free || Physics.CheckBox(at + dir * 0.35f + Vector3.up * 1.9f, new Vector3(0.95f, 0.6f, 0.28f), Quaternion.LookRotation(dir), ~0, QueryTriggerInteraction.Ignore)) continue;
                float ahead = WindReach(center, dir, lb.size.z * 0.5f + 4f, out _);
                float period = windPeriod.x + rng.Range(Mathf.Max(1, Mathf.RoundToInt(windPeriod.y - windPeriod.x)));
                var vent = WindVent.Create(at, center.y, dir, back + ahead, m, period, 8f + rng.Range(12), this, _root);
                vent.near = windNear;
                Vents.Add(vent);
                _summary += $"respiradero en {room} hacia el pasillo {m} (cada {period:0} s), ";
                break;
            }
        }
        if (Vents.Count < windVents) Skipped.Add($"solo {Vents.Count} de {windVents} respiraderos (hace falta una pared entera enfrente de un pasillo)");
    }

    static readonly RaycastHit[] WindHits = new RaycastHit[32];

    /// <summary>Hasta dónde llega el viento desde el centro del pasillo: para en paredes y rejas; no en puertas batientes, objetos, monstruos ni jugadores.</summary>
    static float WindReach(Vector3 center, Vector3 dir, float max, out Collider wall)
    {
        wall = null;
        int n = Physics.RaycastNonAlloc(center + Vector3.up * 1.5f, dir, WindHits, max, ~0, QueryTriggerInteraction.Ignore);
        float best = max;
        for (int i = 0; i < n; i++)
        {
            var c = WindHits[i].collider;
            var rb = c.attachedRigidbody;
            if ((rb != null && !rb.isKinematic) || c is CharacterController || c.GetComponentInParent<SwingDoor>() != null || c.GetComponentInParent<MonsterAI>() != null) continue;
            if (WindHits[i].distance >= best) continue;
            best = WindHits[i].distance;
            wall = c;
        }
        return best;
    }
}
