using System.Collections.Generic;
using System.Linq;
using ProcGen;
using ProcGen.EditorTools;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Módulos de la mazmorra. Rejilla de 0,5 m (ProcGrid) y pisos de 5 m. Medidas exteriores (ancho X × largo Z × alto):
///   Room_Small 6×6×5 · Room_Medium 8×8×5 (también la sala inicial) · Room_Large 12×12×5
///   Corridor_Run_2 … Corridor_Run_40: pasillos rectos de una pieza, 4 m de ancho y 2-40 m de largo (4 m de alto)
///   Corridor_Stairs (escalera, 3×12, sube un piso)
/// Reglas (2026-12-14, rehecho tras "parece un laberinto, no una mazmorra"; ver el dibujo del usuario en CLAUDE.md):
///   - Las salas se abren por puertas de 2,6 × 3,2 m (DoorSize; antes 2 × 2,5) (conector Normal) en el centro de cada lado; nunca se unen a otra sala.
///   - Un pasillo une dos salas de frente, de puerta a puerta, de una sola pieza (sin juntas ni marcos por medio).
///     El generador (LayoutGenerator, estilo Planned) coloca las salas en una rejilla y elige el largo exacto.
///   - Los pasillos de 10 m o más llevan puertas laterales cada 6 m para salitas a los lados (las que no se usan se tapan).
///   - Ningún pasillo se engancha a otro por un lado.
/// Salas cuyo suelo se hunde (2026-12-14): Room_FragileMedium 8×8 (zona frágil de 4×4 en el centro) y Room_FragileLarge 12×12
/// (7×7), cada una con su sala de abajo (...Landing, mismo tamaño y el techo abierto igual). Las pone el generador juntas, con
/// el mismo giro (alignLanding), en un piso con otro debajo; el suelo frágil (FragileFloorPlacer) tapa la zona.
/// Sala del tesoro (2026-12-23, petición: "una sala especial mucho más grande"): Room_Treasure 20×20 con cuatro columnas. Una por mapa, lejos de la
/// entrada (DungeonPlanner.PlanTreasure); el altar lo monta TreasureRoom en Play.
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
    const float DoorW = DoorSize.Width, DoorH = DoorSize.Height;   // 2,6 × 3,2 (antes 2 × 2,5; ver DoorSize)
    const float WideW = 4f;          // unión ancha de pasillos

    // Los módulos se dibujan con el origen en su esquina sur-oeste; el pivote (centro de la celda 0) queda a 0,25 m.
    static readonly Vector3 Corner = new Vector3(ProcGrid.HalfCell, 0f, ProcGrid.HalfCell);

    static readonly string[] Names =
        { "Room_Small", "Room_Medium", "Room_Large", "Corridor_Run_2..40", "Corridor_Stairs",
          "Room_FragileMedium(+Landing)", "Room_FragileLarge(+Landing)", "Room_Treasure" };

    public const int MinRun = 2, MaxRun = 40;   // largos de los pasillos de una pieza (m)
    const float SideDoorStep = 6f;              // puertas laterales cada 6 m (pasillos de 10 m o más)

    // Salas que se hunden: nombre, tag propio, lado (m), lado de la zona frágil (m), loot.
    static readonly (string name, string tag, float size, float zone, int loot)[] Fragile =
    {
        ("Room_FragileMedium", "FragileMedium", 8f, 4f, 2),
        ("Room_FragileLarge", "FragileLarge", 12f, 7f, 4),
    };

    static DungeonModulesSetup()
    {
        EditorApplication.delayCall += () =>
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            var set = AssetDatabase.LoadAssetAtPath<ModuleSet>(ProjectSetup.SetPath);
            if (set != null && AssetDatabase.LoadAssetAtPath<ModuleDefinition>($"{DefsDir}/MD_Corridor_Run_10.asset") == null)
            {
                Debug.Log("[Setup] Módulos nuevos (pasillos de una pieza, sala pequeña de 6 m): sustituyendo los de antes...");
                Rebuild();
            }
            else if (set != null && AssetDatabase.LoadAssetAtPath<ModuleDefinition>($"{DefsDir}/MD_Room_FragileMedium.asset") == null)
                AddFragileRooms(set);
            else if (set != null && AssetDatabase.LoadAssetAtPath<ModuleDefinition>($"{DefsDir}/MD_Room_Treasure.asset") == null)
                AddTreasureRoom(set);
            else if (set != null && DoorsOutdated())
            {
                // 2026-12-16: puertas de 2,6 × 3,2 m (DoorSize) para que pasen los monstruos. Los conectores no se mueven: los
                // mapas salen iguales; solo cambian paredes, marco, tapón y puertas.
                Debug.Log($"[Setup] Puertas más grandes ({DoorW} × {DoorH} m): rehaciendo los módulos, el marco y el tapón...");
                ProjectSetup.RebuildDoorParts();
                Rebuild();
            }
        };
    }

    /// <summary>¿Los módulos ya creados tienen huecos de puerta de otra medida? (mira el dintel de Room_Medium)</summary>
    public static bool DoorsOutdated()
    {
        var room = AssetDatabase.LoadAssetAtPath<GameObject>($"{ModulesDir}/Room_Medium.prefab");
        if (room == null) return false;
        foreach (var c in room.GetComponentsInChildren<BoxCollider>(true))
            if (c.name.Contains("Lintel")) return Mathf.Abs(Mathf.Max(c.size.x, c.size.z) - DoorW) > 0.05f;
        return false;
    }

    [MenuItem("Tools/ProcGen/8. Rehacer los módulos (salas 5/8/12 m, pasillos anchos y escalera)")]
    public static void RebuildMenu()
    {
        if (!EditorUtility.DisplayDialog("Rehacer módulos",
                "Borra todos los módulos y definiciones de Assets/ProcGen y crea los nuevos (Room_Small/Medium/Large, " +
                "pasillos de una pieza de 2 a 40 m, la escalera y las salas que se hunden). Los materiales no se tocan.", "Rehacer", "Cancelar")) return;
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

        // 2. Salas: puertas (DoorSize) en el centro de cada lado. Nunca se unen a otra sala.
        var noRoom = new[] { "Room" };
        var small = Save(Room("Room_Small", 6f, 6f, mats, 1), new[] { "Room" }, 0.6f, -1, 2, noRoom);
        var medium = Save(Room("Room_Medium", 8f, 8f, mats, 2, spawns: true), new[] { "Room" }, 1f, -1, 2, noRoom);
        var large = Save(Room("Room_Large", 12f, 12f, mats, 4), new[] { "Room" }, 0.8f, -1, 4, noRoom);

        // 3. Pasillos de una pieza (4 m de ancho y de alto), de puerta a puerta: uno por cada largo.
        var runs = new List<ModuleDefinition>();
        for (int len = MinRun; len <= MaxRun; len++)
        {
            var ops = new List<Opening> { Door(Side.S, 2f), Door(Side.N, 2f) };
            foreach (float at in SideDoors(len)) { ops.Add(Door(Side.E, at)); ops.Add(Door(Side.W, at)); }
            runs.Add(Save(Corridor($"Corridor_Run_{len}", 4f, len, mats, ops.ToArray()), new[] { "Corridor", "Run" }, 1f, -1, 0, null));
        }

        // 4. Escalera: un pasillo más, de puerta a puerta. Nunca dos seguidas.
        var stairs = Save(StairsSetup.Build(), new[] { "Corridor", "Stairs" }, 0.6f, -1, 6, new[] { "Stairs" });

        // 5. Salas cuyo suelo se hunde, cada una con la de abajo.
        var fragile = BuildFragile(mats);

        var treasure = BuildTreasure(mats);

        // 6. Tapón para las uniones anchas que no se usan.
        var largePlug = AssetDatabase.LoadAssetAtPath<GameObject>(LargePlugPath);
        if (largePlug == null) largePlug = BuildLargePlug(wall);

        // 7. ModuleSet: la sala inicial es la mediana (con 4 spawns).
        var set = AssetDatabase.LoadAssetAtPath<ModuleSet>(ProjectSetup.SetPath);
        if (set == null)
        {
            set = ScriptableObject.CreateInstance<ModuleSet>();
            AssetDatabase.CreateAsset(set, ProjectSetup.SetPath);
        }
        set.startModule = medium;
        set.modules = new List<ModuleDefinition> { small, medium, large };
        set.modules.AddRange(runs);
        set.modules.Add(stairs);
        set.modules.AddRange(fragile);
        set.modules.Add(treasure);
        set.largePlugPrefab = largePlug;
        if (set.doorPrefab == null) set.doorPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "/Prefabs/Parts/PG_DoorFrame.prefab");
        if (set.plugPrefab == null) set.plugPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "/Prefabs/Parts/PG_Plug.prefab");
        set.version++;
        EditorUtility.SetDirty(set);
        AssetDatabase.SaveAssets();
        Debug.Log($"[Setup] Módulos nuevos creados ({string.Join(", ", Names)}) en {ProjectSetup.SetPath} (versión {set.version}).");
        return set;
    }

    /// <summary>
    /// Con el set ya rehecho: añade solo las salas que se hunden (y las de abajo) sin borrar ni tocar los demás módulos.
    /// </summary>
    public static void AddFragileRooms(ModuleSet set)
    {
        Debug.Log("[Setup] Añadiendo las salas cuyo suelo se hunde (Room_FragileMedium / Room_FragileLarge y sus salas de abajo)...");
        var mats = DefaultMats();
        var defs = BuildFragile(mats);
        set.modules.RemoveAll(d => d == null);
        foreach (var d in defs)
            if (!set.modules.Contains(d)) set.modules.Add(d);
        set.version++;
        EditorUtility.SetDirty(set);
        AssetDatabase.SaveAssets();
        Debug.Log($"[Setup] Salas que se hunden añadidas a {ProjectSetup.SetPath} (versión {set.version}).");
    }

    static Mats DefaultMats() => new Mats
    {
        floor = Mat("M_Floor", new Color(0.50f, 0.50f, 0.53f)),
        wall = Mat("M_Wall", new Color(0.92f, 0.90f, 0.86f)),
        ceil = Mat("M_Ceiling", new Color(0.68f, 0.68f, 0.72f)),
        corridor = Mat("M_CorridorFloor", new Color(0.42f, 0.48f, 0.60f)),
    };

    /// <summary>Con el set ya rehecho: añade solo la sala del tesoro, sin tocar los demás módulos.</summary>
    public static void AddTreasureRoom(ModuleSet set)
    {
        var def = BuildTreasure(DefaultMats());
        set.modules.RemoveAll(d => d == null);
        if (!set.modules.Contains(def)) set.modules.Add(def);
        set.version++;
        EditorUtility.SetDirty(set);
        AssetDatabase.SaveAssets();
        Debug.Log($"[Setup] Sala del tesoro (Room_Treasure, 20×20 m) añadida a {ProjectSetup.SetPath} (versión {set.version}).");
    }

    /// <summary>Sala del tesoro: 20×20 m, puertas en el centro de cada lado y cuatro columnas a 5 m de las paredes.</summary>
    static ModuleDefinition BuildTreasure(Mats m)
    {
        const float size = 20f;
        var go = Room("Room_Treasure", size, size, m, 4);
        var geo = go.transform.Find("Geometry");
        foreach (float x in new[] { 5f, size - 5f })
            foreach (float z in new[] { 5f, size - 5f })
            {
                var at = new Vector3(x, 0f, z) - Corner;
                ProjectSetup.Box(geo, "Pillar_Base", at + Vector3.up * 0.2f, new Vector3(1.3f, 0.4f, 1.3f), m.wall);
                ProjectSetup.Box(geo, "Pillar", at + Vector3.up * (RoomH / 2f), new Vector3(0.95f, RoomH, 0.95f), m.wall);
                ProjectSetup.Box(geo, "Pillar_Cap", at + Vector3.up * (RoomH - 0.2f), new Vector3(1.3f, 0.4f, 1.3f), m.wall);
            }
        return Save(go, new[] { "Room", "Treasure" }, 1f, 1, 0, new[] { "Room" });
    }

    /// <summary>
    /// Por cada sala que se hunde: la de arriba (agujero tapado en el suelo, DropDown con fragileFloor) y la de abajo
    /// (mismo tamaño, techo abierto igual, DropLanding). Los dos conectores van en el centro de la misma celda (lado/2 + 0,25 m
    /// desde la esquina), con alignLanding y requiredTags cruzados: así la de abajo sale justo debajo y con el mismo giro.
    /// </summary>
    static List<ModuleDefinition> BuildFragile(Mats m)
    {
        var list = new List<ModuleDefinition>();
        var noRoom = new[] { "Room" };
        foreach (var f in Fragile)
        {
            string landingTag = f.tag + "Landing";
            var top = Room(f.name, f.size, f.size, m, f.loot, floorHole: f.zone);
            HoleZone(top.transform, f.size, f.zone, false);
            Drop(top.transform, f.size, false, landingTag);
            list.Add(Save(top, new[] { "Room", "FragileRoom", f.tag }, 1f, -1, 4, noRoom));

            var bottom = Room(f.name + "Landing", f.size, f.size, m, f.loot, ceilHole: f.zone);
            HoleZone(bottom.transform, f.size, f.zone, true);
            Drop(bottom.transform, f.size, true, f.tag);
            list.Add(Save(bottom, new[] { "Room", "HoleLanding", landingTag }, 1f, -1, 0, noRoom));
        }
        return list;
    }

    /// <summary>Zona del agujero (datos): en el suelo (y = 0) o, en la sala de abajo, en la cara de abajo del techo.</summary>
    static void HoleZone(Transform module, float size, float zone, bool ceiling)
    {
        var t = ProjectSetup.Child(module, ceiling ? "HoleArea_Ceiling" : "HoleArea_Floor");
        t.localPosition = new Vector3(size / 2f, ceiling ? RoomH : 0f, size / 2f) - Corner;
        var ha = t.gameObject.AddComponent<HoleArea>();
        ha.size = new Vector2(zone, zone);
        ha.ceiling = ceiling;
    }

    /// <summary>Conector vertical en el centro de la celda central (lado/2 + 0,25 m desde la esquina): abajo en el suelo, arriba en el techo.</summary>
    static void Drop(Transform module, float size, bool landing, string partnerTag)
    {
        var t = ProjectSetup.Child(module, landing ? "Conn_Hole_Up" : "Conn_Hole_Down");
        t.localPosition = new Vector3(size / 2f + ProcGrid.HalfCell, landing ? ProcGrid.FloorHeight : 0f, size / 2f + ProcGrid.HalfCell) - Corner;
        t.localRotation = Quaternion.LookRotation(landing ? Vector3.up : Vector3.down, Vector3.forward);
        var c = t.gameObject.AddComponent<Connector>();
        c.type = landing ? ConnectorType.DropLanding : ConnectorType.DropDown;
        c.requiredTags = new[] { partnerTag };
        c.alignLanding = true;
        c.fragileFloor = !landing;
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

    /// <summary>Puertas laterales de un pasillo de 'len' m: cada 6 m, centradas, a 4 m o más de los extremos (de 10 m en adelante).</summary>
    static List<float> SideDoors(int len)
    {
        var list = new List<float>();
        if (len < 10) return list;
        int k = Mathf.FloorToInt((len / 2f - 4f) / SideDoorStep);
        for (int i = -k; i <= k; i++) list.Add(len / 2f + i * SideDoorStep);
        return list;
    }
    static Opening Wide(Side s, float at, string[] required = null) => new Opening { side = s, at = at, wide = true, requiredTags = required };

    /// <param name="floorHole">Lado del agujero cuadrado del suelo, en el centro (0 = sin agujero).</param>
    /// <param name="ceilHole">Lado del agujero cuadrado del techo, en el centro (0 = sin agujero).</param>
    static GameObject Room(string name, float x, float z, Mats m, int loot, bool spawns = false, float floorHole = 0f, float ceilHole = 0f)
    {
        var openings = new[] { Door(Side.S, x / 2f), Door(Side.E, z / 2f), Door(Side.N, x / 2f), Door(Side.W, z / 2f) };
        var go = Rect(name, x, z, RoomH, m.floor, m, openings, floorHole, ceilHole);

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
    static GameObject Rect(string name, float x, float z, float h, Material floorMat, Mats m, Opening[] openings,
        float floorHole = 0f, float ceilHole = 0f)
    {
        var go = new GameObject(name);
        var geo = ProjectSetup.Child(go.transform, "Geometry");
        void Box(string n, float x0, float x1, float y0, float y1, float z0, float z1, Material mat)
        {
            if (x1 - x0 < 0.01f || y1 - y0 < 0.01f || z1 - z0 < 0.01f) return;
            ProjectSetup.Box(geo, n, new Vector3(x0 + x1, y0 + y1, z0 + z1) / 2f - Corner, new Vector3(x1 - x0, y1 - y0, z1 - z0), mat);
        }

        // Losa entera o con un agujero cuadrado en el centro (cuatro trozos alrededor).
        void Plate(string n, float y0, float y1, float hole, Material mat)
        {
            if (hole <= 0f) { Box(n, 0f, x, y0, y1, 0f, z, mat); return; }
            float a0 = (x - hole) / 2f, a1 = (x + hole) / 2f, b0 = (z - hole) / 2f, b1 = (z + hole) / 2f;
            Box(n + "_S", 0f, x, y0, y1, 0f, b0, mat);
            Box(n + "_N", 0f, x, y0, y1, b1, z, mat);
            Box(n + "_W", 0f, a0, y0, y1, b0, b1, mat);
            Box(n + "_E", a1, x, y0, y1, b0, b1, mat);
        }
        Plate("Floor", -Slab, 0f, floorHole, floorMat);
        Plate("Ceiling", h, h + Slab, ceilHole, m.ceil);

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
