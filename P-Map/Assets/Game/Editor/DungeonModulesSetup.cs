using System.Collections.Generic;
using System.Linq;
using ProcGen;
using ProcGen.EditorTools;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Módulos de la mazmorra (2026-12-14, petición del usuario: "simplificar y dar más amplitud en el movimiento").
/// Rejilla de 0,5 m (ProcGrid) y pisos de 5 m. Medidas exteriores (ancho X × largo Z × alto, con losas de suelo y techo):
///   Room_Small 5×5×5 · Room_Medium 8×8×5 (también la sala inicial) · Room_Large 12×12×5
///   Corridor_Straight 4×6×4 · Corridor_T 5×5×4 · Corridor_L 4×4×4 · Corridor_Stairs (escalera, 3×12, sube un piso)
/// Reglas:
///   - Las salas se abren por puertas de 2 m (conector Normal) y solo se unen a pasillos (o a la escalera), nunca a otra sala.
///   - Los pasillos se unen entre sí por los extremos con uniones anchas de 4 m, abiertas hasta el techo (conector Large).
///     Los rectos se encadenan para hacerse más largos; la T y la L solo se unen a pasillos rectos (requiredTags Straight).
///   - Los pasillos tienen puertas laterales (Normal) que dan a una sala, a la escalera o a otro pasillo.
/// Al compilar, si el set aún tiene los módulos de antes, los sustituye solo (una vez). También: menú Tools → ProcGen → 8.
/// </summary>
[InitializeOnLoad]
public static class DungeonModulesSetup
{
    const string Root = ProjectSetup.Root;
    const string ModulesDir = Root + "/Prefabs/Modules";
    const string DefsDir = Root + "/Definitions";
    const string LargePlugPath = Root + "/Prefabs/Parts/PG_PlugLarge.prefab";

    const float T = 0.2f;            // grosor de pared
    const float Slab = 0.2f;         // losas de suelo y techo
    const float RoomH = 4.6f;        // altura libre de las salas (5 m con las losas)
    const float CorridorH = 3.6f;    // altura libre de los pasillos (4 m con las losas)
    const float DoorW = 2f, DoorH = 2.5f;
    const float WideW = 4f;          // unión ancha de pasillos

    // Los módulos se dibujan con el origen en su esquina sur-oeste; el pivote (centro de la celda 0) queda a 0,25 m.
    static readonly Vector3 Corner = new Vector3(ProcGrid.HalfCell, 0f, ProcGrid.HalfCell);

    static readonly string[] Names =
        { "Room_Small", "Room_Medium", "Room_Large", "Corridor_Straight", "Corridor_T", "Corridor_L", "Corridor_Stairs" };

    static DungeonModulesSetup()
    {
        EditorApplication.delayCall += () =>
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            var set = AssetDatabase.LoadAssetAtPath<ModuleSet>(ProjectSetup.SetPath);
            if (set != null && AssetDatabase.LoadAssetAtPath<ModuleDefinition>($"{DefsDir}/MD_Room_Medium.asset") == null)
            {
                Debug.Log("[Setup] Módulos nuevos (rejilla de 0,5 m): sustituyendo los de antes...");
                Rebuild();
            }
        };
    }

    [MenuItem("Tools/ProcGen/8. Rehacer los módulos (salas 5/8/12 m, pasillos anchos y escalera)")]
    public static void RebuildMenu()
    {
        if (!EditorUtility.DisplayDialog("Rehacer módulos",
                "Borra todos los módulos y definiciones de Assets/ProcGen y crea los nuevos (Room_Small/Medium/Large, " +
                "Corridor_Straight/T/L y la escalera). Los materiales no se tocan.", "Rehacer", "Cancelar")) return;
        Rebuild();
    }

    /// <summary>Borra los módulos anteriores y crea los nuevos en el ModuleSet (o lo crea si no existe).</summary>
    public static ModuleSet Rebuild()
    {
        // 1. Fuera todo lo anterior: prefabs de módulo y definiciones.
        foreach (var guid in AssetDatabase.FindAssets("t:ModuleDefinition", new[] { DefsDir }))
            AssetDatabase.DeleteAsset(AssetDatabase.GUIDToAssetPath(guid));
        foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { ModulesDir }))
            AssetDatabase.DeleteAsset(AssetDatabase.GUIDToAssetPath(guid));

        var floor = Mat("M_Floor", new Color(0.50f, 0.50f, 0.53f));
        var wall = Mat("M_Wall", new Color(0.92f, 0.90f, 0.86f));
        var ceil = Mat("M_Ceiling", new Color(0.68f, 0.68f, 0.72f));
        var corr = Mat("M_CorridorFloor", new Color(0.42f, 0.48f, 0.60f));
        var mats = new Mats { floor = floor, wall = wall, ceil = ceil, corridor = corr };

        // 2. Salas: puertas de 2 m en el centro de cada lado. Solo se unen a pasillos o a la escalera.
        var noRoom = new[] { "Room" };
        var small = Save(Room("Room_Small", 5f, 5f, mats, 1), new[] { "Room" }, 0.6f, -1, 2, noRoom);
        var medium = Save(Room("Room_Medium", 8f, 8f, mats, 2, spawns: true), new[] { "Room" }, 1f, -1, 2, noRoom);
        var large = Save(Room("Room_Large", 12f, 12f, mats, 4), new[] { "Room" }, 0.8f, -1, 4, noRoom);

        // 3. Pasillos (4 m de alto). Extremos anchos (Large) entre pasillos; puertas laterales (Normal) a lo que sea.
        var straight = Save(Corridor("Corridor_Straight", 4f, 6f, mats, new[]
            {
                Wide(Side.S, 2f), Wide(Side.N, 2f),
                Door(Side.E, 3f), Door(Side.W, 3f),
            }), new[] { "Corridor", "Straight" }, 3f, -1, 0, null);
        var straightOnly = new[] { "Straight" };
        var tee = Save(Corridor("Corridor_T", 5f, 5f, mats, new[]
            {
                Wide(Side.W, 2.5f, straightOnly), Wide(Side.E, 2.5f, straightOnly), Wide(Side.S, 2.5f, straightOnly),
                Door(Side.N, 2.5f),
            }), new[] { "Corridor", "Junction" }, 1.2f, -1, 0, null);
        var ell = Save(Corridor("Corridor_L", 4f, 4f, mats, new[]
            {
                Wide(Side.S, 2f, straightOnly), Wide(Side.E, 2f, straightOnly),
                Door(Side.N, 2f), Door(Side.W, 2f),
            }), new[] { "Corridor", "Junction" }, 1.5f, -1, 0, null);

        // 4. Escalera: es un pasillo más (si no lleva a ningún sitio, el generador la quita). Nunca dos seguidas.
        var stairs = Save(StairsSetup.Build(), new[] { "Corridor", "Stairs" }, 0.6f, -1, 6, new[] { "Stairs" });

        // 5. Tapón para las uniones anchas que no se usan.
        var largePlug = AssetDatabase.LoadAssetAtPath<GameObject>(LargePlugPath);
        if (largePlug == null) largePlug = BuildLargePlug(wall);

        // 6. ModuleSet: la sala inicial es la mediana (con 4 spawns).
        var set = AssetDatabase.LoadAssetAtPath<ModuleSet>(ProjectSetup.SetPath);
        if (set == null)
        {
            set = ScriptableObject.CreateInstance<ModuleSet>();
            AssetDatabase.CreateAsset(set, ProjectSetup.SetPath);
        }
        set.startModule = medium;
        set.modules = new List<ModuleDefinition> { small, medium, large, straight, tee, ell, stairs };
        set.largePlugPrefab = largePlug;
        if (set.doorPrefab == null) set.doorPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "/Prefabs/Parts/PG_DoorFrame.prefab");
        if (set.plugPrefab == null) set.plugPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "/Prefabs/Parts/PG_Plug.prefab");
        set.version++;
        EditorUtility.SetDirty(set);
        AssetDatabase.SaveAssets();
        Debug.Log($"[Setup] Módulos nuevos creados ({string.Join(", ", Names)}) en {ProjectSetup.SetPath} (versión {set.version}).");
        return set;
    }

    // ------------------------------------------------------------------ piezas

    enum Side { S, E, N, W }

    struct Opening
    {
        public Side side;
        public float at;          // centro del hueco a lo largo del lado (m desde la esquina sur u oeste)
        public bool wide;         // unión ancha de pasillos (4 m, hasta el techo); si no, puerta de 2 × 2,5 m
        public string[] requiredTags;
    }

    struct Mats { public Material floor, wall, ceil, corridor; }

    static Opening Door(Side s, float at) => new Opening { side = s, at = at };
    static Opening Wide(Side s, float at, string[] required = null) => new Opening { side = s, at = at, wide = true, requiredTags = required };

    static GameObject Room(string name, float x, float z, Mats m, int loot, bool spawns = false)
    {
        var openings = new[] { Door(Side.S, x / 2f), Door(Side.E, z / 2f), Door(Side.N, x / 2f), Door(Side.W, z / 2f) };
        var go = Rect(name, x, z, RoomH, m.floor, m, openings);

        // Loot en las esquinas, apartado de paredes y puertas.
        var spots = new[] { new Vector3(1.3f, 0f, 1.3f), new Vector3(x - 1.3f, 0f, z - 1.3f), new Vector3(x - 1.3f, 0f, 1.3f), new Vector3(1.3f, 0f, z - 1.3f) };
        for (int i = 0; i < loot && i < spots.Length; i++)
            ProjectSetup.Slot(go.transform, $"Loot_{i}", spots[i] - Corner, SlotType.Loot);

        var center = new Vector3(x / 2f, 0f, z / 2f) - Corner;
        if (spawns)
        {
            int i = 0;
            foreach (var off in new[] { new Vector3(-1, 0, -1), new Vector3(1, 0, -1), new Vector3(-1, 0, 1), new Vector3(1, 0, 1) })
                ProjectSetup.Slot(go.transform, $"Spawn_{i++}", center + off, SlotType.Spawn);
        }

        // Luz para ver el módulo en el editor (en Play solo alumbran las antorchas: TorchOnlyLighting la quita).
        var lightGo = ProjectSetup.Child(go.transform, "Light").gameObject;
        lightGo.transform.localPosition = center + Vector3.up * (RoomH - 0.4f);
        var light = lightGo.AddComponent<Light>();
        light.type = LightType.Point;
        light.range = 6f + Mathf.Max(x, z);
        light.intensity = 3.5f;
        light.shadows = LightShadows.None;
        return go;
    }

    static GameObject Corridor(string name, float x, float z, Mats m, Opening[] openings) =>
        Rect(name, x, z, CorridorH, m.corridor, m, openings);

    /// <summary>
    /// Módulo rectangular: suelo, techo y paredes por dentro del borde, con huecos. Cada pared ocupa su lado entero
    /// (las esquinas se solapan, por dentro de la pared); si los dos lados de una esquina están abiertos, lleva un poste.
    /// </summary>
    static GameObject Rect(string name, float x, float z, float h, Material floorMat, Mats m, Opening[] openings)
    {
        var go = new GameObject(name);
        var geo = ProjectSetup.Child(go.transform, "Geometry");
        void Box(string n, float x0, float x1, float y0, float y1, float z0, float z1, Material mat)
        {
            if (x1 - x0 < 0.01f || y1 - y0 < 0.01f || z1 - z0 < 0.01f) return;
            ProjectSetup.Box(geo, n, new Vector3(x0 + x1, y0 + y1, z0 + z1) / 2f - Corner, new Vector3(x1 - x0, y1 - y0, z1 - z0), mat);
        }

        Box("Floor", 0f, x, -Slab, 0f, 0f, z, floorMat);
        Box("Ceiling", 0f, x, h, h + Slab, 0f, z, m.ceil);

        foreach (Side s in new[] { Side.S, Side.E, Side.N, Side.W })
        {
            bool alongX = s == Side.S || s == Side.N;
            float len = alongX ? x : z;
            // Tramos de pared (a lo largo del lado) entre los huecos.
            var cuts = openings.Where(o => o.side == s).OrderBy(o => o.at).ToList();
            float from = 0f;
            int k = 0;
            void Wall(float a, float b, float y0, float y1, string suffix)
            {
                if (s == Side.S) Box($"Wall_S{suffix}", a, b, y0, y1, 0f, T, m.wall);
                else if (s == Side.N) Box($"Wall_N{suffix}", a, b, y0, y1, z - T, z, m.wall);
                else if (s == Side.W) Box($"Wall_W{suffix}", 0f, T, y0, y1, a, b, m.wall);
                else Box($"Wall_E{suffix}", x - T, x, y0, y1, a, b, m.wall);
            }
            foreach (var o in cuts)
            {
                float half = (o.wide ? WideW : DoorW) / 2f;
                Wall(from, o.at - half, 0f, h, $"_{k++}");
                if (!o.wide) Wall(o.at - half, o.at + half, DoorH, h, $"_Lintel{k}");   // las uniones anchas llegan al techo
                from = o.at + half;
                AddConnector(go.transform, s, o, x, z);
            }
            Wall(from, len, 0f, h, $"_{k}");
        }

        // Postes en las esquinas con los dos lados abiertos (si no, quedaría una rendija de 20 cm).
        bool Open(Side side, float at) => openings.Any(o => o.side == side && Mathf.Abs(o.at - at) <= (o.wide ? WideW : DoorW) / 2f + 0.01f);
        if (Open(Side.S, 0f) && Open(Side.W, 0f)) Box("Post_SW", 0f, T, 0f, h, 0f, T, m.wall);
        if (Open(Side.S, x) && Open(Side.E, 0f)) Box("Post_SE", x - T, x, 0f, h, 0f, T, m.wall);
        if (Open(Side.N, 0f) && Open(Side.W, z)) Box("Post_NW", 0f, T, 0f, h, z - T, z, m.wall);
        if (Open(Side.N, x) && Open(Side.E, z)) Box("Post_NE", x - T, x, 0f, h, z - T, z, m.wall);

        var mod = go.AddComponent<Module>();
        mod.cells = Cells(0, x, z);
        return go;
    }

    static void AddConnector(Transform module, Side s, Opening o, float x, float z)
    {
        Vector3 pos, dir;
        switch (s)
        {
            case Side.S: pos = new Vector3(o.at, 0f, 0f); dir = Vector3.back; break;
            case Side.N: pos = new Vector3(o.at, 0f, z); dir = Vector3.forward; break;
            case Side.W: pos = new Vector3(0f, 0f, o.at); dir = Vector3.left; break;
            default: pos = new Vector3(x, 0f, o.at); dir = Vector3.right; break;
        }
        var t = ProjectSetup.Child(module, $"Conn_{s}_{o.at:0.#}{(o.wide ? "_Wide" : "")}");
        t.localPosition = pos - Corner;
        t.localRotation = Quaternion.LookRotation(dir);
        var c = t.gameObject.AddComponent<Connector>();
        c.type = o.wide ? ConnectorType.Large : ConnectorType.Normal;
        if (o.requiredTags != null) c.requiredTags = o.requiredTags;
    }

    /// <summary>Celdas de 0,5 m de un rectángulo de x × z metros (desde la esquina), en el piso 'y'.</summary>
    internal static List<Vector3Int> Cells(int y, float x, float z, float z0 = 0f)
    {
        var list = new List<Vector3Int>();
        int nx = Mathf.RoundToInt(x / ProcGrid.CellSize);
        int k0 = Mathf.RoundToInt(z0 / ProcGrid.CellSize), k1 = Mathf.RoundToInt(z / ProcGrid.CellSize);
        for (int i = 0; i < nx; i++)
            for (int k = k0; k < k1; k++)
                list.Add(new Vector3Int(i, y, k));
        return list;
    }

    static GameObject BuildLargePlug(Material wall)
    {
        // Como PG_Plug pero de 4 m: tapa por dentro del módulo, un pelín detrás de la cara de la pared.
        var go = new GameObject("PG_PlugLarge");
        ProjectSetup.Box(go.transform, "Wall", new Vector3(0f, CorridorH / 2f, -0.1f), new Vector3(WideW, CorridorH, 0.16f), wall);
        var prefab = PrefabUtility.SaveAsPrefabAsset(go, LargePlugPath);
        Object.DestroyImmediate(go);
        return prefab;
    }

    // ------------------------------------------------------------------ guardar

    /// <summary>Guarda el módulo (con sus celdas ya puestas) y su definición.</summary>
    static ModuleDefinition Save(GameObject go, string[] tags, float weight, int maxCount, int minDist, string[] forbidden)
    {
        var mod = go.GetComponent<Module>();
        if (mod == null) { mod = go.AddComponent<Module>(); mod.cells = ModuleTools.BakeCells(mod); }
        foreach (var i in ModuleTools.Validate(mod))
        {
            if (i.isError) Debug.LogError($"[Setup] {go.name}: {i.message}");
            else Debug.LogWarning($"[Setup] {go.name}: {i.message}");
        }

        string name = go.name;
        var prefab = PrefabUtility.SaveAsPrefabAsset(go, $"{ModulesDir}/{name}.prefab");
        Object.DestroyImmediate(go);

        string path = $"{DefsDir}/MD_{name}.asset";
        var def = AssetDatabase.LoadAssetAtPath<ModuleDefinition>(path);
        if (def == null)
        {
            def = ScriptableObject.CreateInstance<ModuleDefinition>();
            AssetDatabase.CreateAsset(def, path);
        }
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

    static Material Mat(string name, Color c) =>
        AssetDatabase.LoadAssetAtPath<Material>($"{Root}/Materials/{name}.mat") ?? ProjectSetup.Mat(name, c, null);
}
