using System.Collections.Generic;
using System.Linq;
using ProcGen;
using ProcGen.EditorTools;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.ProBuilder;
using UnityEngine.ProBuilder.MeshOperations;
using UnityEngine.Rendering;

/// <summary>
/// Crea los módulos grey-box de ejemplo, las piezas (marco de puerta y tapón), el ModuleSet y la escena de prueba.
/// Se puede volver a ejecutar: sobrescribe lo que creó antes.
/// </summary>
public static class ProjectSetup
{
    internal const string Root = "Assets/ProcGen";
    internal const string SetPath = Root + "/MS_Greybox.asset";
    internal const string ScenePath = "Assets/Scenes/Tests Procedural Maps.unity";

    const float H = 3.6f;      // altura libre (suelo a techo)
    const float T = 0.2f;      // grosor de pared
    const float DoorW = 2f;
    const float DoorH = 2.5f;

    static readonly Vector2Int N = new Vector2Int(0, 1), S = new Vector2Int(0, -1),
                               E = new Vector2Int(1, 0), W = new Vector2Int(-1, 0);
    static readonly Vector2Int[] Dirs = { N, E, S, W };

    static Material _floor, _wall, _ceil, _corr, _door, _plug;

    // ------------------------------------------------------------------ menús

    [MenuItem("Tools/ProcGen/1. Preparar proyecto y escena de prueba (no toca tus módulos)")]
    public static void SetupAll()
    {
        CreateContent();
        HoleSetup.CreateModules();          // sala con agujero (solo si no existe)
        HoleVariantsSetup.CreateModules();  // y sus 3 variantes (solo si no existen)
        HazardSetup.CreatePatches(false);   // antes que el brasero, que usa las brasas
        TorchSetup.CreateParts(false);
        DoorSetup.CreateParts(false);
        HazardSetup.CreateParts(false);
        LootSetup.CreateParts(false);
        FragileFloorSetup.CreateParts(false);
        SetupScene();
        Debug.Log("[Setup] Listo. Abre 'Tests Procedural Maps' y dale a Play.");
    }

    [MenuItem("Tools/ProcGen/2. Test de semillas (determinismo)")]
    public static void SeedTestMenu()
    {
        RunSeedTest(300);
        RunRoomCountTest(100);
    }

    /// <summary>Para línea de comandos: -executeMethod ProjectSetup.BatchSetupAndTest [-rebuildParts]</summary>
    public static void BatchSetupAndTest()
    {
        bool ok;
        try
        {
            bool rebuildParts = System.Environment.GetCommandLineArgs().Contains("-rebuildParts");
            CreateContent();
            HoleSetup.CreateModules();                  // sala con agujero (solo si no existe)
            HoleVariantsSetup.CreateModules();          // y sus 3 variantes (solo si no existen)
            HazardSetup.CreatePatches(rebuildParts);   // antes que el brasero, que usa las brasas
            TorchSetup.CreateParts(rebuildParts);
            DoorSetup.CreateParts(rebuildParts);
            HazardSetup.CreateParts(rebuildParts);
            LootSetup.CreateParts(rebuildParts);
            FragileFloorSetup.CreateParts(rebuildParts);
            SetupScene();
            ok = RunSeedTest(300) & RunRoomCountTest(100) & MultiFloorTest.Run(300) & TestBuildInScene() & TorchSetup.TestInScene(ScenePath)
                 & DoorSetup.TestInScene(ScenePath) & HazardSetup.TestInScene(ScenePath) & MapSetup.TestInScene(ScenePath)
                 & StairsSetup.TestInScene(ScenePath) & PlayerSetup.TestInScene(ScenePath) & LootSetup.TestInScene(ScenePath) & HoleSetup.TestInScene(ScenePath)
                 & HoleVariantsSetup.TestInScene(ScenePath) & FragileFloorSetup.TestInScene(ScenePath);
        }
        catch (System.Exception e) { Debug.LogException(e); ok = false; }
        Debug.Log(ok ? "[Setup] BATCH OK" : "[Setup] BATCH FALLÓ");
        EditorApplication.Exit(ok ? 0 : 1);
    }

    // ------------------------------------------------------------------ contenido

    /// <summary>
    /// Crea los módulos grey-box SOLO la primera vez (si no existe MS_Greybox). Los módulos son del usuario:
    /// si ya existen, aquí no se toca nada (ni prefabs, ni definiciones, ni ModuleSet, ni materiales).
    /// </summary>
    static void CreateContent()
    {
        Folder(Root + "/Materials");
        Folder(Root + "/Prefabs/Modules");
        Folder(Root + "/Prefabs/Parts");
        Folder(Root + "/Definitions");
        Folder(Root + "/Textures");

        if (AssetDatabase.LoadAssetAtPath<ModuleSet>(SetPath) != null)
        {
            Debug.Log("[Setup] Ya existe " + SetPath + ": no se tocan módulos ni materiales.");
            return;
        }

        var grid = GridTexture();
        _floor = Mat("M_Floor", new Color(0.50f, 0.50f, 0.53f), grid);
        _wall = Mat("M_Wall", new Color(0.92f, 0.90f, 0.86f), grid);
        _ceil = Mat("M_Ceiling", new Color(0.68f, 0.68f, 0.72f), grid);
        _corr = Mat("M_CorridorFloor", new Color(0.42f, 0.48f, 0.60f), grid);
        _door = Mat("M_DoorFrame", new Color(0.95f, 0.52f, 0.16f), grid);
        _plug = Mat("M_Plug", new Color(0.78f, 0.40f, 0.40f), grid);
        SetProBuilderDefaultMaterial(Mat("M_Grid", Color.white, grid));   // material de las piezas nuevas de ProBuilder

        var door = SavePart(BuildDoorFrame(), "PG_DoorFrame");
        var plug = SavePart(BuildPlug(), "PG_Plug");

        var room = new[] { "Room" };
        var noRoom = new[] { "Room" };   // las salas solo se unen mediante pasillos
        var corridor = new[] { "Corridor" };

        var start = SaveModule(BuildRoom("Room_Start", Cells((0, 0), (1, 0), (0, 1), (1, 1)),
                Doors(((0, 0), S), ((1, 0), E), ((1, 1), N), ((0, 1), W)), spawn: true),
            new[] { "Room", "Start" }, 1f, 1, 0, noRoom);

        var defs = new List<ModuleDefinition>
        {
            SaveModule(BuildRoom("Room_Small", Cells((0, 0)), Doors(((0, 0), S), ((0, 0), E), ((0, 0), N))),
                room, 0.35f, -1, 3, noRoom),
            SaveModule(BuildRoom("Room_Hall", Cells((0, 0), (1, 0), (2, 0), (0, 1), (1, 1), (2, 1), (0, 2), (1, 2), (2, 2)),
                    Doors(((1, 0), S), ((2, 1), E), ((1, 2), N), ((0, 1), W))),
                room, 0.9f, -1, 4, noRoom),
            SaveModule(BuildRoom("Room_Wide", Cells((0, 0), (1, 0), (2, 0), (0, 1), (1, 1), (2, 1)),
                    Doors(((1, 0), S), ((2, 0), E), ((1, 1), N), ((0, 1), W))),
                room, 0.9f, -1, 3, noRoom),
            SaveModule(BuildRoom("Room_Large", Cells((0, 0), (1, 0), (0, 1), (1, 1)),
                    Doors(((0, 0), S), ((1, 1), E), ((0, 1), N), ((0, 1), W))),
                room, 0.8f, -1, 4, noRoom),
            SaveModule(BuildRoom("Room_L", Cells((0, 0), (1, 0), (0, 1)),
                    Doors(((0, 0), S), ((1, 0), E), ((0, 1), N), ((0, 1), W))),
                room, 0.8f, -1, 4, noRoom),
            SaveModule(BuildRoom("Room_Long", Cells((0, 0), (0, 1), (0, 2)),
                    Doors(((0, 0), S), ((0, 2), N), ((0, 1), E), ((0, 1), W))),
                room, 0.7f, -1, 3, noRoom),
            SaveModule(BuildCorridor("Corridor_Straight", N, S), corridor, 3f, -1, 0, null),
            SaveModule(BuildCorridor("Corridor_Corner", S, E), corridor, 2f, -1, 0, null),
            SaveModule(BuildCorridor("Corridor_T", S, E, W), corridor, 1.2f, -1, 0, null),
            SaveModule(BuildCorridor("Corridor_Cross", N, E, S, W), corridor, 0.4f, -1, 0, null),
        };

        var set = LoadOrCreate<ModuleSet>(SetPath);
        set.startModule = start;
        set.modules = defs;
        set.doorPrefab = door;
        set.plugPrefab = plug;
        EditorUtility.SetDirty(set);
        AssetDatabase.SaveAssets();
        Debug.Log($"[Setup] Creados {defs.Count + 1} módulos, marco de puerta, tapón y {SetPath}.");
    }

    // ------------------------------------------------------------------ módulos

    static GameObject BuildRoom(string name, Vector2Int[] cells, (Vector2Int cell, Vector2Int dir)[] doors, bool spawn = false)
    {
        var go = new GameObject(name);
        var geo = Child(go.transform, "Geometry");
        var set = new HashSet<Vector2Int>(cells);
        Vector3 sum = Vector3.zero;

        foreach (var c in cells)
        {
            var ctr = new Vector3(c.x * ProcGrid.CellSize, 0f, c.y * ProcGrid.CellSize);
            sum += ctr;
            Box(geo, $"Floor_{c.x}_{c.y}", ctr + Vector3.down * 0.1f, new Vector3(4f, 0.2f, 4f), _floor);
            Box(geo, $"Ceiling_{c.x}_{c.y}", ctr + Vector3.up * (H + 0.1f), new Vector3(4f, 0.2f, 4f), _ceil);
            foreach (var d in Dirs)
            {
                if (set.Contains(c + d)) continue;
                bool isDoor = doors.Contains((c, d));
                EdgeWall(geo, ctr, d, isDoor);
                if (isDoor) AddConnector(go.transform, ctr, d);
            }
            if (!spawn)
                Slot(go.transform, $"Loot_{c.x}_{c.y}", ctr + new Vector3(1f, 0f, 1f), SlotType.Loot);
        }

        var center = sum / cells.Length;
        if (spawn)
        {
            int i = 0;
            foreach (var off in new[] { new Vector3(-1, 0, -1), new Vector3(1, 0, -1), new Vector3(-1, 0, 1), new Vector3(1, 0, 1) })
                Slot(go.transform, $"Spawn_{i++}", center + off, SlotType.Spawn);
        }

        var lightGo = Child(go.transform, "Light").gameObject;
        lightGo.transform.localPosition = center + Vector3.up * (H - 0.4f);
        var light = lightGo.AddComponent<Light>();
        light.type = LightType.Point;
        light.range = 10f + 4f * Mathf.Max(cells.Max(c => Mathf.Abs(c.x)), cells.Max(c => Mathf.Abs(c.y)));
        light.intensity = 3.5f;
        light.shadows = LightShadows.None;
        return go;
    }

    static GameObject BuildCorridor(string name, params Vector2Int[] open)
    {
        var go = new GameObject(name);
        var geo = Child(go.transform, "Geometry");
        const float half = DoorW / 2f + T;   // 1.2: semiancho incluida la pared

        Box(geo, "Floor", Vector3.down * 0.1f, new Vector3(half * 2, 0.2f, half * 2), _corr);
        Box(geo, "Ceiling", Vector3.up * (H + 0.1f), new Vector3(half * 2, 0.2f, half * 2), _ceil);

        foreach (var d in Dirs)
        {
            var n = new Vector3(d.x, 0f, d.y);
            var lat = new Vector3(Mathf.Abs(d.y), 0f, Mathf.Abs(d.x));
            bool alongX = d.x != 0;
            if (open.Contains(d))
            {
                float armLen = ProcGrid.HalfCell - half;           // 0.8
                var arm = n * (half + armLen / 2f);
                var armSize = alongX ? new Vector3(armLen, 0.2f, half * 2) : new Vector3(half * 2, 0.2f, armLen);
                Box(geo, $"Floor_{DirName(d)}", arm + Vector3.down * 0.1f, armSize, _corr);
                Box(geo, $"Ceiling_{DirName(d)}", arm + Vector3.up * (H + 0.1f), armSize, _ceil);
                var wallSize = alongX ? new Vector3(armLen, H, T) : new Vector3(T, H, armLen);
                float lo = DoorW / 2f + T / 2f;
                Box(geo, $"Wall_{DirName(d)}_A", arm + lat * lo + Vector3.up * H / 2f, wallSize, _wall);
                Box(geo, $"Wall_{DirName(d)}_B", arm - lat * lo + Vector3.up * H / 2f, wallSize, _wall);
                AddConnector(go.transform, Vector3.zero, d);
            }
            else
            {
                var size = alongX ? new Vector3(T, H, half * 2) : new Vector3(half * 2, H, T);
                Box(geo, $"Wall_{DirName(d)}", n * (DoorW / 2f + T / 2f) + Vector3.up * H / 2f, size, _wall);
            }
        }
        return go;
    }

    /// <summary>Pared en el borde de una celda, metida hacia dentro. Con hueco de puerta si toca.</summary>
    static void EdgeWall(Transform parent, Vector3 cellCenter, Vector2Int d, bool door)
    {
        var n = new Vector3(d.x, 0f, d.y);
        var lat = new Vector3(Mathf.Abs(d.y), 0f, Mathf.Abs(d.x));
        bool alongX = d.x != 0;
        System.Func<float, float, Vector3> size = (len, h) => alongX ? new Vector3(T, h, len) : new Vector3(len, h, T);
        var basePos = cellCenter + n * (ProcGrid.HalfCell - T / 2f);
        string nm = $"Wall_{Mathf.RoundToInt(cellCenter.x / 4)}_{Mathf.RoundToInt(cellCenter.z / 4)}_{DirName(d)}";

        if (!door)
        {
            Box(parent, nm, basePos + Vector3.up * H / 2f, size(ProcGrid.CellSize, H), _wall);
            return;
        }
        float seg = (ProcGrid.CellSize - DoorW) / 2f;
        float off = DoorW / 2f + seg / 2f;
        Box(parent, nm + "_A", basePos + lat * off + Vector3.up * H / 2f, size(seg, H), _wall);
        Box(parent, nm + "_B", basePos - lat * off + Vector3.up * H / 2f, size(seg, H), _wall);
        Box(parent, nm + "_Lintel", basePos + Vector3.up * (DoorH + (H - DoorH) / 2f), size(DoorW, H - DoorH), _wall);
    }

    static void AddConnector(Transform module, Vector3 cellCenter, Vector2Int d)
    {
        var n = new Vector3(d.x, 0f, d.y);
        var t = Child(module, $"Conn_{Mathf.RoundToInt(cellCenter.x / 4)}_{Mathf.RoundToInt(cellCenter.z / 4)}_{DirName(d)}");
        t.localPosition = cellCenter + n * ProcGrid.HalfCell;
        t.localRotation = Quaternion.LookRotation(n);
        t.gameObject.AddComponent<Connector>().type = ConnectorType.Normal;
    }

    internal static PlacementSlot Slot(Transform module, string name, Vector3 pos, SlotType type)
    {
        var t = Child(module, name);
        t.localPosition = pos;
        var slot = t.gameObject.AddComponent<PlacementSlot>();
        slot.type = type;
        return slot;
    }

    // ------------------------------------------------------------------ piezas

    static GameObject BuildDoorFrame()
    {
        // Pivote en el conector (centro del borde, suelo). Forward = hacia fuera.
        // Metido 2 cm hacia el hueco para no compartir caras con las paredes (z-fighting).
        var go = new GameObject("PG_DoorFrame");
        const float inset = 0.02f;
        float px = DoorW / 2f + 0.05f - inset;
        Box(go.transform, "Post_L", new Vector3(-px, DoorH / 2f, 0f), new Vector3(0.1f, DoorH, 0.5f), _door);
        Box(go.transform, "Post_R", new Vector3(px, DoorH / 2f, 0f), new Vector3(0.1f, DoorH, 0.5f), _door);
        Box(go.transform, "Lintel", new Vector3(0f, DoorH + 0.05f - inset, 0f), new Vector3(DoorW + 0.2f, 0.1f, 0.5f), _door);
        return go;
    }

    static GameObject BuildPlug()
    {
        // Tapa el hueco por dentro del módulo, un pelín detrás de la cara de la pared (evita parpadeos).
        var go = new GameObject("PG_Plug");
        Box(go.transform, "Wall", new Vector3(0f, H / 2f, -0.1f), new Vector3(DoorW + 0.2f, H, 0.16f), _plug);
        return go;
    }

    // ------------------------------------------------------------------ guardar assets

    internal static ModuleDefinition SaveModule(GameObject go, string[] tags, float weight, int maxCount, int minDist, string[] forbidden)
    {
        var mod = go.AddComponent<Module>();
        mod.cells = ModuleTools.BakeCells(mod);
        foreach (var i in ModuleTools.Validate(mod))
        {
            if (i.isError) Debug.LogError($"[Setup] {go.name}: {i.message}");
            else Debug.LogWarning($"[Setup] {go.name}: {i.message}");
        }

        var prefab = PrefabUtility.SaveAsPrefabAsset(go, $"{Root}/Prefabs/Modules/{go.name}.prefab");
        string name = go.name;
        Object.DestroyImmediate(go);

        var def = LoadOrCreate<ModuleDefinition>($"{Root}/Definitions/MD_{name}.asset");
        def.id = name.ToLowerInvariant();
        def.prefab = prefab.GetComponent<Module>();
        def.tags = tags;
        def.weight = weight;
        def.maxCount = maxCount;
        def.minDistanceSameType = minDist;
        def.forbiddenNeighborTags = forbidden ?? new string[0];
        def.allowedFloors = new int[0];
        EditorUtility.SetDirty(def);
        return def;
    }

    static GameObject SavePart(GameObject go, string name)
    {
        var prefab = PrefabUtility.SaveAsPrefabAsset(go, $"{Root}/Prefabs/Parts/{name}.prefab");
        Object.DestroyImmediate(go);
        return prefab;
    }

    // ------------------------------------------------------------------ escena

    /// <summary>
    /// Prepara la escena de prueba sin borrar lo que ya hay: si existen MapBuilder y Player se reutilizan
    /// (con tus ajustes) y solo se añade lo que falte.
    /// </summary>
    static void SetupScene()
    {
        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        GameObject builderGo = null, player = null;
        foreach (var root in scene.GetRootGameObjects())
        {
            if (root.name == "Main Camera") Object.DestroyImmediate(root);
            else if (root.name == "MapBuilder") builderGo = root;
            else if (root.name == "Player") player = root;
        }

        bool newScene = builderGo == null;
        if (builderGo == null) builderGo = new GameObject("MapBuilder");
        var builder = builderGo.GetComponent<MapBuilder>();
        if (builder == null) builder = builderGo.AddComponent<MapBuilder>();
        if (builder.moduleSet == null) builder.moduleSet = AssetDatabase.LoadAssetAtPath<ModuleSet>(SetPath);
        if (builderGo.GetComponent<MapDebugHud>() == null) builderGo.AddComponent<MapDebugHud>();

        Transform pivot;
        if (player == null)
        {
            player = new GameObject("Player") { tag = "Player" };
            var cc = player.AddComponent<CharacterController>();
            cc.height = 1.8f;
            cc.radius = 0.35f;
            cc.center = new Vector3(0f, 0.9f, 0f);
            cc.stepOffset = 0.4f;
            pivot = Child(player.transform, "CameraPivot");
            pivot.localPosition = new Vector3(0f, 1.6f, 0f);
            pivot.gameObject.tag = "MainCamera";
            var cam = pivot.gameObject.AddComponent<Camera>();
            cam.nearClipPlane = 0.05f;
            cam.fieldOfView = 75f;
            pivot.gameObject.AddComponent<AudioListener>();
            player.AddComponent<FirstPersonController>().cameraPivot = pivot;
        }
        else pivot = player.transform.Find("CameraPivot");
        builder.player = player.transform;

        TorchSetup.SetupScene(builder, pivot);
        DoorSetup.SetupScene(builder);
        HazardSetup.SetupScene(builder);
        LootSetup.SetupScene(builder);
        MapSetup.SetupScene(builder);
        FragileFloorSetup.SetupScene(builder);

        if (newScene)
        {
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.45f, 0.45f, 0.5f);
        }

        EditorSceneManager.SaveScene(scene);

        var scenes = EditorBuildSettings.scenes.Where(s => s.path != ScenePath).ToList();
        scenes.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
        EditorBuildSettings.scenes = scenes.ToArray();
        Debug.Log("[Setup] Escena de prueba preparada: " + ScenePath);
    }

    // ------------------------------------------------------------------ tests

    /// <summary>Genera muchas semillas dos veces y comprueba determinismo, solapes, conectores y alcanzabilidad.</summary>
    public static bool RunSeedTest(int count)
    {
        var set = AssetDatabase.LoadAssetAtPath<ModuleSet>(SetPath);
        if (set == null) { Debug.LogError("[Test] No existe " + SetPath + ". Ejecuta primero el paso 1."); return false; }

        var s = new GenerationSettings();
        var defs = set.GetAll();
        var shapes = LayoutGenerator.BuildShapes(set, s.corridorTag);
        int fails = 0, min = int.MaxValue, max = 0, retries = 0, rooms = 0;
        long total = 0;

        for (int seed = 1; seed <= count; seed++)
        {
            var a = LayoutGenerator.Generate(set, s, seed);
            var b = LayoutGenerator.Generate(set, s, seed);
            string err = Check(a, shapes);
            if (err == null && a.ComputeHash(defs) != b.ComputeHash(defs)) err = "no es determinista";
            if (err != null) { fails++; if (fails <= 10) Debug.LogError($"[Test] Semilla {seed}: {err}"); continue; }

            int n = a.modules.Count;
            min = Mathf.Min(min, n);
            max = Mathf.Max(max, n);
            total += n;
            if (a.attempt > 0) retries++;
            rooms += a.modules.Count(m => defs[m.def].HasTag("Room"));
        }

        string msg = $"[Test] {count} semillas · fallos {fails} · módulos min {min} / media {total / Mathf.Max(1, count - fails)} / max {max} · " +
                     $"salas media {rooms / Mathf.Max(1, count - fails)} · reintentos {retries}";
        if (fails == 0) Debug.Log(msg); else Debug.LogError(msg);
        return fails == 0;
    }

    /// <summary>Pide un número de habitaciones (targetRooms) y comprueba que salen justo esas, sin errores y siempre iguales.</summary>
    public static bool RunRoomCountTest(int seeds)
    {
        var set = AssetDatabase.LoadAssetAtPath<ModuleSet>(SetPath);
        if (set == null) { Debug.LogError("[Test] No existe " + SetPath + ". Ejecuta primero el paso 1."); return false; }

        var defs = set.GetAll();
        int fails = 0;
        foreach (int rooms in new[] { 5, 15, 30, 60 })
        {
            var s = new GenerationSettings { targetRooms = rooms };
            var shapes = LayoutGenerator.BuildShapes(set, s.corridorTag);
            for (int seed = 1; seed <= seeds; seed++)
            {
                var a = LayoutGenerator.Generate(shapes, s, seed, set.version);
                var b = LayoutGenerator.Generate(shapes, s, seed, set.version);
                int got = a.modules.Count(m => defs[m.def].HasTag(s.roomTag));
                string err = Check(a, shapes);
                if (err == null && got != rooms) err = $"salen {got} habitaciones";
                if (err == null && a.ComputeHash(defs) != b.ComputeHash(defs)) err = "no es determinista";
                if (err != null && ++fails <= 10) Debug.LogError($"[Test] {rooms} habitaciones, semilla {seed}: {err}");
            }
        }
        string msg = $"[Test] Número de habitaciones (5, 15, 30 y 60): {seeds} semillas de cada · fallos {fails}";
        if (fails == 0) Debug.Log(msg); else Debug.LogError(msg);
        return fails == 0;
    }

    public static string Check(Layout l, List<ModuleShape> shapes)
    {
        if (l.modules.Count == 0 || l.modules[0].def != 0) return "el módulo 0 no es el inicial";
        var occ = new HashSet<Vector3Int>();
        int connectors = 0;
        foreach (var m in l.modules)
        {
            foreach (var c in shapes[m.def].cells)
                if (!occ.Add(m.cell + ProcGrid.Rotate(c, m.rot))) return "módulos solapados";
            connectors += shapes[m.def].connectors.Length;
        }

        var used = new HashSet<(int, int)>();
        var adj = new List<int>[l.modules.Count];
        for (int i = 0; i < adj.Length; i++) adj[i] = new List<int>();
        foreach (var k in l.links)
        {
            if (!used.Add((k.moduleA, k.connA)) || !used.Add((k.moduleB, k.connB))) return "conector usado dos veces";
            var ma = l.modules[k.moduleA]; var mb = l.modules[k.moduleB];
            var ca = shapes[ma.def].connectors[k.connA]; var cb = shapes[mb.def].connectors[k.connB];
            var oa = ma.cell + ProcGrid.Rotate(ca.owner, ma.rot); var da = ProcGrid.Rotate(ca.dir, ma.rot);
            var ob = mb.cell + ProcGrid.Rotate(cb.owner, mb.rot); var db = ProcGrid.Rotate(cb.dir, mb.rot);
            if (oa + da != ob || da != -db) return "conexión que no encaja";
            adj[k.moduleA].Add(k.moduleB);
            adj[k.moduleB].Add(k.moduleA);
        }
        foreach (var p in l.plugs)
            if (!used.Add((p.module, p.conn))) return "tapón en conector ya usado";
        if (used.Count != connectors) return $"conectores sin resolver ({used.Count}/{connectors})";

        var seen = new bool[l.modules.Count];
        var q = new List<int> { 0 };
        seen[0] = true;
        for (int i = 0; i < q.Count; i++)
            foreach (int nb in adj[q[i]])
                if (!seen[nb]) { seen[nb] = true; q.Add(nb); }
        if (q.Count != l.modules.Count) return "hay módulos inalcanzables";
        return null;
    }

    /// <summary>Construye un mapa en la escena (instancias, puertas, tapones, NavMesh, spawn) y lo borra.</summary>
    static bool TestBuildInScene()
    {
        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        var builder = Object.FindFirstObjectByType<MapBuilder>();
        if (builder == null) { Debug.LogError("[Test] No hay MapBuilder en la escena."); return false; }

        builder.Generate(12345);
        var l = builder.CurrentLayout;
        int doors = builder.MapRoot.GetComponentsInChildren<Transform>().Count(t => t.name.StartsWith("Door_"));
        int flatLinks = l.links.Count(k => !builder.Instances[k.moduleA].GetConnectors()[k.connA].IsVertical);   // los agujeros no llevan puerta
        int plugs = builder.MapRoot.GetComponentsInChildren<Transform>().Count(t => t.name.StartsWith("Plug_"));
        var tri = NavMesh.CalculateTriangulation();
        var spawn = builder.GetSpawnPoint();
        bool onMesh = spawn != null && NavMesh.SamplePosition(spawn.position, out _, 0.6f, NavMesh.AllAreas);

        bool ok = builder.Instances.Count == l.modules.Count && doors == flatLinks && plugs == l.plugs.Count
                  && tri.vertices.Length > 0 && onMesh;
        string msg = $"[Test] Escena: {builder.Instances.Count} módulos, {doors} puertas, {plugs} tapones, " +
                     $"NavMesh {tri.vertices.Length} vértices, spawn en NavMesh: {onMesh}, jugador en {builder.player.position}";
        if (ok) Debug.Log(msg); else Debug.LogError(msg);

        builder.Clear();
        EditorSceneManager.SaveScene(scene);
        return ok;
    }

    // ------------------------------------------------------------------ capturas

    [MenuItem("Tools/ProcGen/3. Capturas (cenital + interior) en /Screenshots")]
    public static void CaptureMenu() => CaptureShots(System.IO.Path.GetFullPath("Screenshots"), 12345);

    /// <summary>
    /// Línea de comandos: -executeMethod ProjectSetup.BatchCapture -shotDir RUTA [-seed N] [-tonemap none|neutral|aces]
    /// (-tonemap prueba otro tonemapping solo en estas capturas, sin guardarlo).
    /// </summary>
    public static void BatchCapture()
    {
        var args = System.Environment.GetCommandLineArgs();
        string dir = System.IO.Path.GetFullPath("Screenshots");
        int seed = 12345;
        string tonemap = null;
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (args[i] == "-shotDir") dir = args[i + 1];
            if (args[i] == "-seed") int.TryParse(args[i + 1], out seed);
            if (args[i] == "-tonemap") tonemap = args[i + 1].ToLowerInvariant();
        }
        UnityEngine.Rendering.Universal.Tonemapping tm = null;
        var oldMode = UnityEngine.Rendering.Universal.TonemappingMode.None;
        var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(TorchSetup.PostProfilePath);
        if (tonemap != null && profile != null && profile.TryGet(out tm))
        {
            oldMode = tm.mode.value;
            tm.mode.value = tonemap == "aces" ? UnityEngine.Rendering.Universal.TonemappingMode.ACES
                          : tonemap == "neutral" ? UnityEngine.Rendering.Universal.TonemappingMode.Neutral
                          : UnityEngine.Rendering.Universal.TonemappingMode.None;
        }
        bool ok = true;
        try { CaptureShots(dir, seed); }
        catch (System.Exception e) { Debug.LogException(e); ok = false; }
        if (tm != null) tm.mode.value = oldMode;
        EditorApplication.Exit(ok ? 0 : 1);
    }

    static void CaptureShots(string dir, int seed)
    {
        System.IO.Directory.CreateDirectory(dir);
        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        var builder = Object.FindFirstObjectByType<MapBuilder>();
        builder.Generate(seed);

        // Cenital sin techos
        var ceilings = builder.MapRoot.GetComponentsInChildren<Renderer>().Where(r => r.name.StartsWith("Ceiling")).ToList();
        foreach (var r in ceilings) r.enabled = false;
        var b = new Bounds(builder.MapRoot.position, Vector3.zero);
        foreach (var r in builder.MapRoot.GetComponentsInChildren<Renderer>()) b.Encapsulate(r.bounds);
        var camGo = new GameObject("ShotCam");
        var cam = camGo.AddComponent<Camera>();
        UnityEngine.Rendering.Universal.CameraExtensions.GetUniversalAdditionalCameraData(cam).renderPostProcessing = true;   // como en el juego
        cam.orthographic = true;
        cam.orthographicSize = Mathf.Max(b.extents.x, b.extents.z) + 2f;
        cam.transform.SetPositionAndRotation(b.center + Vector3.up * 50f, Quaternion.Euler(90f, 0f, 0f));
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.08f, 0.08f, 0.1f);
        cam.farClipPlane = 200f;
        Render(cam, System.IO.Path.Combine(dir, $"map_{seed}_top.png"), 1600, 1600);
        foreach (var r in ceilings) r.enabled = true;

        // Interior desde el spawn, con antorchas, antorcha en mano, culling y niebla
        var placer = builder.GetComponent<TorchPlacer>();
        if (placer != null) placer.Place(builder);

        // Iluminación "solo antorchas" como en Play (y se restaura al final para no guardar la escena a oscuras).
        var oldAmbient = RenderSettings.ambientLight;
        var oldAmbientMode = RenderSettings.ambientMode;
        var oldReflections = RenderSettings.reflectionIntensity;
        var turnedOff = new List<Light>();
        var tol = builder.GetComponent<TorchOnlyLighting>();
        if (tol != null)
        {
            TorchOnlyLighting.StripModuleLights(builder);
            foreach (var l in Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                if (l.enabled && !TorchOnlyLighting.IsTorchLight(l) && !l.transform.IsChildOf(builder.MapRoot)) { l.enabled = false; turnedOff.Add(l); }
            tol.ApplyEnvironment();
        }
        cam.orthographic = false;
        cam.fieldOfView = 75f;
        cam.nearClipPlane = 0.05f;
        var culling = builder.GetComponent<MapCulling>();
        if (AssetDatabase.LoadAssetAtPath<GameObject>(TorchSetup.TorchPath) != null)
            TorchSetup.CreateHandRig(cam.transform, false, true);
        var handSword = PlayerSetup.CreateSword(cam.transform);
        var sp = builder.GetSpawnPoint();
        cam.transform.SetPositionAndRotation(sp.position + Vector3.up * 1.6f, Quaternion.Euler(5f, 200f, 0f));
        if (culling != null) { culling.viewer = cam.transform; culling.Rebuild(); }
        Render(cam, System.IO.Path.Combine(dir, $"map_{seed}_inside.png"), 1280, 720);
        // Las dos manos: en reposo ya está en "inside"; ahora a mitad de un espadazo y al final.
        handSword.Swing();
        handSword.Step(handSword.hitTime * 0.6f);
        Render(cam, System.IO.Path.Combine(dir, $"map_{seed}_sword_wind.png"), 1280, 720);
        handSword.Step(handSword.hitTime * 1.2f);
        Render(cam, System.IO.Path.Combine(dir, $"map_{seed}_sword_end.png"), 1280, 720);
        Object.DestroyImmediate(handSword.gameObject);

        // Marca de carbón: una flecha en la pared más cercana al spawn, con la antorcha tocando la punta.
        TorchSetup.ShootArrowMark(cam.transform, sp.position + Vector3.up * 1.6f, () =>
        {
            if (culling != null) culling.Refresh(true);
            Render(cam, System.IO.Path.Combine(dir, $"map_{seed}_marks.png"), 1280, 720);
        });

        // Primer plano de una antorcha encendida (sala inicial) y otra apagada
        if (placer != null)
        {
            var lit = placer.Torches.FirstOrDefault(t => t.IsLit);
            var unlit = placer.Torches.FirstOrDefault(t => !t.IsLit);
            foreach (var (t, name) in new[] { (lit, "torch_lit"), (unlit, "torch_unlit") })
            {
                if (t == null) continue;
                var fwd = t.transform.forward;
                var pos = t.transform.position + fwd * 2.2f + Vector3.up * 0.1f + Vector3.Cross(Vector3.up, fwd) * 0.6f;
                cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(t.FlamePosition - pos));
                if (culling != null) culling.Refresh(true);
                Render(cam, System.IO.Path.Combine(dir, $"map_{seed}_{name}.png"), 1280, 720);
            }
            // Fuego de cerca (antorcha de pared a 0,9 m).
            if (lit != null)
            {
                var fwd = lit.transform.forward;
                var pos = lit.FlamePosition + fwd * 0.85f + Vector3.Cross(Vector3.up, fwd) * 0.25f - Vector3.up * 0.05f;
                cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(lit.FlamePosition + Vector3.up * 0.08f - pos));
                if (culling != null) culling.Refresh(true);
                Render(cam, System.IO.Path.Combine(dir, $"map_{seed}_fire_close.png"), 1280, 720);
            }
        }

        // Puertas: una batiente entreabierta y una guillotina subida y bajada.
        var doors = builder.GetComponent<DoorPlacer>();
        if (doors != null)
        {
            void Shoot(Transform t, string name, float side)
            {
                var pos = t.position + t.forward * side * 2.6f + Vector3.up * 1.6f + t.right * 0.4f;
                cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(t.position + Vector3.up * 1.2f - pos));
                if (culling != null) culling.Refresh(true);
                Render(cam, System.IO.Path.Combine(dir, $"map_{seed}_{name}.png"), 1280, 720);
            }
            var sd = doors.SwingDoors.FirstOrDefault();
            if (sd != null)
            {
                Shoot(sd.transform, "door_closed", 1f);
                sd.SetTarget(sd.openAngle * 0.6f, 1000f);
                sd.Step(1f);
                Shoot(sd.transform, "door_open", 1f);
            }
            var gd = doors.Guillotines.FirstOrDefault();
            if (gd != null)
            {
                gd.HookRopes();
                Shoot(gd.transform, "guillotine_up", -1f);
                gd.Drop();
                for (int i = 0; i < 100; i++) gd.Step(0.02f);
                Shoot(gd.transform, "guillotine_down", -1f);
            }
        }

        // El mapa de la mazmorra (imagen del pergamino).
        MapSetup.Capture(builder, dir, seed);

        // Objetos del mapa: un barril, una vasija, aceite ardiendo, un barril en llamas y un brasero volcado.
        var props = builder.GetComponent<PropPlacer>();
        void Look(Vector3 at, string name, float dist = 2f, float height = 1.5f)
        {
            // Desde el centro de la sala hacia el objeto (así la cámara no queda dentro de una pared).
            Vector3 side = new Vector3(0.7f, 0f, 0.7f);
            int mi = builder.ModuleIndexAt(at);
            if (mi >= 0)
            {
                var rs = builder.Instances[mi].GetComponentsInChildren<Renderer>();
                if (rs.Length > 0)
                {
                    var bb = rs[0].bounds;
                    foreach (var r in rs) bb.Encapsulate(r.bounds);
                    var toCenter = bb.center - at;
                    toCenter.y = 0f;
                    if (toCenter.sqrMagnitude > 0.25f) side = toCenter.normalized;
                }
            }
            var pos = at + side * dist + Vector3.up * height;
            cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(at + Vector3.up * (height > 3f ? 0f : 0.4f) - pos));
            if (culling != null) culling.Refresh(true);
            Render(cam, System.IO.Path.Combine(dir, $"map_{seed}_{name}.png"), 1280, 720);
        }
        if (props != null)
        {
            var barrelsGo = props.Get("Barrel");
            if (barrelsGo.Count > 0) Look(barrelsGo[barrelsGo.Count > 1 ? 1 : 0].transform.position, "barrel");
            // Cofre (uno con algo, abierto) y mesa (una con algo encima, si la hay).
            var chestsGo = props.Get("Chest");
            var fullChest = chestsGo.Select(g => g.GetComponent<LootChest>()).FirstOrDefault(c => c.Content != null);
            if (chestsGo.Count > 0) Look(chestsGo[0].transform.position + chestsGo[0].transform.forward * 0.3f, "chest", 1.8f, 1.4f);
            if (fullChest != null)
            {
                fullChest.Open();
                fullChest.Step(1f);
                var fwd = fullChest.transform.forward;
                var eyePos = fullChest.transform.position + fwd * 1.1f + Vector3.up * 1.35f;
                cam.transform.SetPositionAndRotation(eyePos, Quaternion.LookRotation(fullChest.transform.position + Vector3.up * 0.2f - eyePos));
                if (culling != null) culling.Refresh(true);
                Render(cam, System.IO.Path.Combine(dir, $"map_{seed}_chest_open.png"), 1280, 720);
            }
            var tablesGo = props.Get("Table");
            var withItem = tablesGo.Select(g => g.GetComponent<LootTable>()).FirstOrDefault(t => t.Item != null);
            if (withItem != null) Look(withItem.transform.position, "table", 2f, 1.7f);
            else if (tablesGo.Count > 0) Look(tablesGo[0].transform.position, "table", 2f, 1.7f);
            var jars = props.Get("OilJar");
            if (jars.Count > 0)
            {
                var jarPos = jars[0].transform.position;
                Look(jarPos, "oiljar");
                jars[0].GetComponent<OilJar>().Break(true);
                Look(jarPos, "oil_fire", 3f);
            }
            // Desde arriba (por debajo del techo, gran angular): la forma del charco.
            void Top(OilSpill sp, string name)
            {
                if (sp.CellCount == 0) return;
                var bb = new Bounds(sp.CellPosition(0), Vector3.zero);
                for (int i = 0; i < sp.CellCount; i++) bb.Encapsulate(sp.CellPosition(i));
                var pos = bb.center + Vector3.up * 2.5f;
                float fov = cam.fieldOfView;
                cam.fieldOfView = 100f;
                cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(Vector3.down, Vector3.forward));
                if (culling != null) culling.Refresh(true);
                Render(cam, System.IO.Path.Combine(dir, $"map_{seed}_{name}.png"), 1280, 720);
                cam.fieldOfView = fov;
            }
            var spills = props.Get("OilSpill");
            for (int i = 0; i < spills.Count; i++)
                if (spills[i] != null) Top(spills[i].GetComponent<OilSpill>(), $"oil_top_{i}");
            if (jars.Count > 1 && jars[1] != null)
            {
                // Una vasija tumbada vierte por la boca.
                var pj = jars[1].GetComponent<OilJar>();
                pj.Hook();
                pj.transform.rotation = Quaternion.Euler(0f, 0f, -95f) * pj.transform.rotation;
                pj.transform.position += Vector3.up * 0.2f;
                Physics.SyncTransforms();
                for (int k = 0; k < 8; k++) pj.Pour(0.5f);
                if (pj.Poured != null) Top(pj.Poured, "oil_poured");
            }
            if (spills.Count > 0 && spills[0] != null)
            {
                var s = spills[0].GetComponent<OilSpill>();
                var mid = s.CellPosition(s.CellCount * 2 / 3);
                Look(mid, "oil_trail", 1.0f, 3.3f);
                s.IgniteSource();
                for (int k = 0; k < 18 && s != null; k++) s.Tick(0.1f);
                if (s != null) Look(mid, "oil_trail_fire", 1.0f, 3.3f);
            }
            if (barrelsGo.Count > 0 && barrelsGo[0] != null)
            {
                OnFire.Apply(barrelsGo[0], 5f);
                Look(barrelsGo[0].transform.position, "barrel_onfire");
            }
        }
        if (placer != null && placer.Braziers.Count > 1)
        {
            var tb = placer.Braziers[placer.Braziers.Count - 1].GetComponent<TippingBrazier>();   // el [0] sale de pie en otra toma
            if (tb != null)
            {
                // Cayendo: suelta los carbones, y un segundo y medio de física para que rueden y se repartan.
                tb.transform.rotation = Quaternion.Euler(0f, 0f, 60f) * tb.transform.rotation;
                tb.transform.position += Vector3.up * 0.05f;
                tb.GetComponent<Rigidbody>().angularVelocity = Vector3.forward * 3f;
                Physics.SyncTransforms();
                tb.Check();
                var simMode = Physics.simulationMode;
                Physics.simulationMode = SimulationMode.Script;
                for (int k = 0; k < 75; k++) Physics.Simulate(0.02f);
                Physics.simulationMode = simMode;
                if (tb.Embers != null) foreach (var e in tb.Embers.Embers) if (e != null) e.Refresh();
                var at = tb.Embers != null && tb.Embers.Embers.Count > 0 ? tb.Embers.Embers[0].transform.position : tb.transform.position;
                Look(at, "brazier_tipped", 2.6f, 1.8f);
            }
        }

        // Derrames aislados vistos desde arriba sobre suelo claro (para ver la forma), con luz de día temporal.
        {
            var spillPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(HazardSetup.SpillPath).GetComponent<OilSpill>();
            var fl = GameObject.CreatePrimitive(PrimitiveType.Cube);
            fl.transform.position = new Vector3(2000f, -0.1f, 0f);
            fl.transform.localScale = new Vector3(40f, 0.2f, 40f);
            var sun = new GameObject("TempSun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.2f;
            sun.transform.rotation = Quaternion.Euler(70f, 30f, 0f);
            FloorSlope.TestTilt = Vector3.forward;
            Physics.SyncTransforms();
            var tmp = new List<GameObject> { fl, sun.gameObject };
            // Cuesta abajo = hacia arriba en la imagen (inclinación del 3 %).
            int[] lens = { 25, 45, 70 };
            OilSpill mid45 = null;
            for (int i = 0; i < lens.Length; i++)
            {
                var shape = Object.Instantiate(spillPrefab);
                tmp.Add(shape.gameObject);
                shape.Begin(new Vector3(2000f - 4.4f + i * 4.4f, 0.2f, -1.2f), lens[i], 101 + i, true);
                if (i == 1) mid45 = shape;
            }
            bool ortho = cam.orthographic;
            float size = cam.orthographicSize;
            cam.orthographic = true;
            cam.orthographicSize = 3.2f;
            cam.transform.SetPositionAndRotation(new Vector3(2000f, 10f, 0f), Quaternion.LookRotation(Vector3.down, Vector3.forward));
            Render(cam, System.IO.Path.Combine(dir, $"map_{seed}_oil_shapes.png"), 1280, 720);
            // De cerca, uno solo (el de una vasija).
            cam.orthographicSize = 1.3f;
            cam.transform.SetPositionAndRotation(new Vector3(2000f, 10f, mid45 != null ? mid45.Origin.z + 0.5f : -0.7f), Quaternion.LookRotation(Vector3.down, Vector3.forward));
            Render(cam, System.IO.Path.Combine(dir, $"map_{seed}_oil_close.png"), 1280, 720);
            cam.orthographic = ortho;
            cam.orthographicSize = size;
            // En perspectiva, como lo ve el jugador.
            if (mid45 != null)
            {
                var c0 = mid45.Origin;
                cam.transform.SetPositionAndRotation(c0 + new Vector3(0f, 1.5f, -1.6f), Quaternion.LookRotation(c0 + Vector3.forward * 0.5f - (c0 + new Vector3(0f, 1.5f, -1.6f))));
                Render(cam, System.IO.Path.Combine(dir, $"map_{seed}_oil_persp.png"), 1280, 720);
            }
            FloorSlope.TestTilt = null;
            foreach (var g in tmp) if (g != null) Object.DestroyImmediate(g);
        }

        // Un brasero.
        if (placer != null && placer.Braziers.Count > 0)
        {
            var br = placer.Braziers[0];
            var pos = br.transform.position + br.transform.forward * 2.3f + Vector3.up * 1.5f;
            cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(br.FirePosition - Vector3.up * 0.3f - pos));
            if (culling != null) culling.Refresh(true);
            Render(cam, System.IO.Path.Combine(dir, $"map_{seed}_brazier.png"), 1280, 720);
        }

        // Una toma con la antorcha alzada junto a una antorcha apagada (lo que ve el jugador al encenderla).
        if (placer != null)
        {
            var unlit = placer.Torches.FirstOrDefault(t => !t.IsLit);
            if (unlit != null)
            {
                var fwd = unlit.transform.forward;
                var pos = unlit.FlamePosition + fwd * 1.1f + Vector3.down * 0.35f;
                cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(unlit.FlamePosition - pos));
                var h = cam.GetComponentInChildren<HandTorch>();
                if (h != null)
                {
                    h.transform.localPosition = h.raisedPosition;
                    h.transform.localRotation = Quaternion.Euler(h.raisedEuler);
                }
                if (culling != null) culling.Refresh(true);
                Render(cam, System.IO.Path.Combine(dir, $"map_{seed}_dark_raised.png"), 1280, 720);
            }
        }

        // Lejos de todo fuego y sin la antorcha de la mano: solo la luz base de la mazmorra.
        {
            var fires = Object.FindObjectsByType<Light>(FindObjectsSortMode.None)
                .Where(l => l.enabled && TorchOnlyLighting.IsTorchLight(l) && !l.transform.IsChildOf(cam.transform)).Select(l => l.transform.position).ToList();
            var darkest = builder.Instances.Where(m => m.transform.position.y < 1f)
                .OrderByDescending(m => fires.Count == 0 ? 0f : fires.Min(p => Vector3.Distance(p, m.transform.position))).FirstOrDefault();
            if (darkest != null)
            {
                var own = cam.GetComponentsInChildren<Light>().Where(l => l.enabled).ToList();
                foreach (var l in own) l.enabled = false;
                cam.transform.SetPositionAndRotation(darkest.transform.position + Vector3.up * 1.6f, Quaternion.Euler(8f, darkest.transform.eulerAngles.y + 30f, 0f));
                if (culling != null) culling.Refresh(true);
                Render(cam, System.IO.Path.Combine(dir, $"map_{seed}_dark_base.png"), 1280, 720);
                foreach (var l in own) l.enabled = true;
            }
        }

        // Sala con agujero: desde el borde mirando abajo, y desde la sala de aterrizaje mirando arriba.
        // Busca la primera semilla (desde la de las capturas) con un agujero enlazado y monta ese mapa.
        var hshapes = ProcGen.LayoutGenerator.BuildShapes(builder.moduleSet, builder.settings.corridorTag);
        for (int hs = seed; hs < seed + 300; hs++)
        {
            var hl = ProcGen.LayoutGenerator.Generate(builder.moduleSet, builder.settings, hs);
            int hi = -1, hc = -1;
            for (int m = 0; m < hl.modules.Count && hi < 0; m++)
            {
                var conns = hshapes[hl.modules[m].def].connectors;
                for (int c = 0; c < conns.Length; c++)
                    if (conns[c].type == ProcGen.ConnectorType.DropDown && hl.links.Any(k => k.moduleA == m && k.connA == c && k.oneWay)) { hi = m; hc = c; break; }
            }
            if (hi < 0) continue;
            builder.Generate(hs);
            Physics.SyncTransforms();
            var con = builder.Instances[hi].GetConnectors()[hc];
            var holeC = con.transform.position;
            var link = builder.CurrentLayout.links.First(k => k.moduleA == hi && k.connA == hc);
            var land = builder.Instances[link.moduleB];
            // Arriba: al borde, hacia el centro de la sala con agujero desde fuera del hueco.
            var away = builder.Instances[hi].transform.position - holeC;
            away.y = 0f;
            away = away.sqrMagnitude > 0.01f ? away.normalized : Vector3.forward;
            var tp = holeC + away * 2.4f + Vector3.up * 1.7f;
            cam.transform.SetPositionAndRotation(tp, Quaternion.LookRotation(holeC + Vector3.down * 1.5f - tp));
            if (culling != null) { culling.viewer = cam.transform; culling.Rebuild(); }   // mapa nuevo: recoger sus módulos
            Render(cam, System.IO.Path.Combine(dir, $"map_{seed}_hole_top.png"), 1280, 720);
            // Abajo: en una esquina de la sala de aterrizaje mirando al agujero del techo.
            var lc = land.GetConnectors()[link.connB].transform.position;   // agujero del techo (y = techo)
            var floorC = new Vector3(lc.x, land.transform.position.y, lc.z);
            var bp = floorC + (land.transform.right + land.transform.forward) * 1.1f + Vector3.up * 1.4f;
            cam.transform.SetPositionAndRotation(bp, Quaternion.LookRotation(lc + Vector3.up * 1.5f - bp));
            if (culling != null) culling.Refresh(true);
            Render(cam, System.IO.Path.Combine(dir, $"map_{seed}_hole_below.png"), 1280, 720);
            Debug.Log($"[Setup] Capturas del agujero con la semilla {hs}");
            break;
        }

        foreach (var l in turnedOff) if (l != null) l.enabled = true;
        RenderSettings.ambientMode = oldAmbientMode;
        RenderSettings.ambientLight = oldAmbient;
        RenderSettings.reflectionIntensity = oldReflections;
        Object.DestroyImmediate(camGo);
        if (culling != null) culling.viewer = Camera.main != null ? Camera.main.transform : null;
        builder.Clear();
        EditorSceneManager.SaveScene(scene);
        Debug.Log("[Setup] Capturas guardadas en " + dir);
    }

    internal static void Render(Camera cam, string path, int w, int h)
    {
        // Fuera de Play las llamas no se actualizan solas: coloca su luz (apartada de las paredes) antes de la foto.
        foreach (var f in Object.FindObjectsByType<TorchFlame>(FindObjectsSortMode.None)) f.PlaceLight();
        // Ni las partículas: se simula 1,5 s de cada fuego (de su sistema raíz, con los hijos).
        foreach (var ps in Object.FindObjectsByType<ParticleSystem>(FindObjectsSortMode.None))
            if (ps.transform.parent == null || ps.transform.parent.GetComponentInParent<ParticleSystem>() == null)
                ps.Simulate(1.5f, true, true);
        var rt = new RenderTexture(w, h, 24);
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
        tex.Apply();
        System.IO.File.WriteAllBytes(path, tex.EncodeToPNG());
        cam.targetTexture = null;
        RenderTexture.active = null;
        Object.DestroyImmediate(rt);
        Object.DestroyImmediate(tex);
    }

    // ------------------------------------------------------------------ utilidades

    static Vector2Int[] Cells(params (int x, int z)[] c) => c.Select(p => new Vector2Int(p.x, p.z)).ToArray();

    static (Vector2Int, Vector2Int)[] Doors(params ((int x, int z) cell, Vector2Int dir)[] d) =>
        d.Select(p => (new Vector2Int(p.cell.x, p.cell.z), p.dir)).ToArray();

    static string DirName(Vector2Int d) => d == N ? "N" : d == S ? "S" : d == E ? "E" : "W";

    internal static Transform Child(Transform parent, string name)
    {
        var t = new GameObject(name).transform;
        t.SetParent(parent, false);
        return t;
    }

    /// <summary>
    /// Caja de ProBuilder (editable). Los vértices van en el espacio del módulo (transform en 0), así las UV
    /// de ProBuilder (1 UV = 1 m) cuadran con la rejilla del módulo y la textura marca metros reales.
    /// </summary>
    internal static GameObject Box(Transform parent, string name, Vector3 center, Vector3 size, Material mat)
    {
        var pb = ShapeGenerator.GenerateCube(PivotLocation.Center, size);
        var go = pb.gameObject;
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = Vector3.zero;
        go.transform.localRotation = Quaternion.identity;

        pb.TranslateVertices(Enumerable.Range(0, pb.vertexCount).ToArray(), center);
        pb.SetMaterial(pb.faces, mat);
        pb.ToMesh();
        pb.Refresh();

        var col = go.AddComponent<BoxCollider>();
        col.center = center;
        col.size = size;
        return go;
    }

    /// <summary>
    /// Preferencia de ProBuilder "Mesh Settings → Material" (es interna: se accede por reflexión).
    /// Si una versión futura la cambia, solo se avisa; se puede poner a mano en Preferences → ProBuilder.
    /// </summary>
    static void SetProBuilderDefaultMaterial(Material mat)
    {
        try
        {
            var type = System.Type.GetType("UnityEditor.ProBuilder.EditorMaterialUtility, Unity.ProBuilder.Editor");
            var field = type?.GetField("s_DefaultMaterial", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            var pref = field?.GetValue(null);
            var set = pref?.GetType().GetMethod("SetValue", new[] { typeof(Material), typeof(bool) });
            if (set == null) throw new System.Exception("API no encontrada");
            set.Invoke(pref, new object[] { mat, true });
            Debug.Log("[Setup] Material por defecto de ProBuilder: " + mat.name);
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("[Setup] No pude fijar el material por defecto de ProBuilder (" + e.Message +
                             "). Ponlo a mano: Edit → Preferences → ProBuilder → Mesh Settings → Material = M_Grid.");
        }
    }

    /// <summary>Textura de prototipo: 1 tile = 1 m, líneas finas cada 25 cm y media cada 50 cm.</summary>
    static Texture2D GridTexture()
    {
        const int N = 512;
        string path = Root + "/Textures/T_Grid1m.png";
        var existing = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        if (existing != null) return existing;
        var tex = new Texture2D(N, N, TextureFormat.RGB24, true);
        var px = new Color32[N * N];
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float v = 0.93f;
                v = Mathf.Min(v, Line(x, N / 4, 1, 0.80f), Line(y, N / 4, 1, 0.80f));   // 25 cm
                v = Mathf.Min(v, Line(x, N / 2, 2, 0.70f), Line(y, N / 2, 2, 0.70f));   // 50 cm
                v = Mathf.Min(v, Line(x, N, 4, 0.38f), Line(y, N, 4, 0.38f));           // 1 m
                byte b = (byte)(v * 255f);
                px[y * N + x] = new Color32(b, b, b, 255);
            }
        tex.SetPixels32(px);
        tex.Apply();
        System.IO.File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path);

        var imp = (TextureImporter)AssetImporter.GetAtPath(path);
        imp.wrapMode = TextureWrapMode.Repeat;
        imp.filterMode = FilterMode.Trilinear;
        imp.anisoLevel = 8;
        imp.mipmapEnabled = true;
        imp.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    /// <summary>Valor de línea (centrada en los bordes del periodo, sin costuras al repetir) o 1 si no hay línea.</summary>
    static float Line(int p, int period, int halfWidth, float value)
    {
        int d = p % period;
        return (d < halfWidth || d >= period - halfWidth) ? value : 1f;
    }

    /// <summary>Crea el material si no existe. Si ya existe lo devuelve tal cual (puede que lo hayas retocado).</summary>
    public static Material Mat(string name, Color c, Texture2D tex)
    {
        string path = $"{Root}/Materials/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m != null) return m;
        m = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
        AssetDatabase.CreateAsset(m, path);
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        if (m.HasProperty("_Color")) m.SetColor("_Color", c);
        if (m.HasProperty("_BaseMap")) { m.SetTexture("_BaseMap", tex); m.SetTextureScale("_BaseMap", Vector2.one); }
        if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", tex);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.15f);
        EditorUtility.SetDirty(m);
        return m;
    }

    static T LoadOrCreate<T>(string path) where T : ScriptableObject
    {
        var a = AssetDatabase.LoadAssetAtPath<T>(path);
        if (a != null) return a;
        a = ScriptableObject.CreateInstance<T>();
        AssetDatabase.CreateAsset(a, path);
        return a;
    }

    static void Folder(string path)
    {
        var parts = path.Split('/');
        string cur = parts[0];
        for (int i = 1; i < parts.Length; i++)
        {
            string next = cur + "/" + parts[i];
            if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(cur, parts[i]);
            cur = next;
        }
    }
}
