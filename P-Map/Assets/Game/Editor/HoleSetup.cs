using System.Collections.Generic;
using System.Linq;
using ProcGen;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Sala con agujero en el suelo (Room_Hole, DropDown) y la sala de aterrizaje de debajo (Room_HoleLanding, DropLanding).
/// Se crean una sola vez (lo pidió el usuario el 2026-12-04); después son módulos suyos como los demás.
/// Regla inviolable (en el generador, LayoutGenerator.HoleIntoVoid): el piso más bajo nunca tiene agujeros.
/// Los agujeros que no se enlazan los tapa PG_HolePlug (ModuleSet.verticalPlugPrefab).
/// </summary>
public static class HoleSetup
{
    const string HoleName = "Room_Hole";
    const string LandingName = "Room_HoleLanding";
    const string HoleDef = ProjectSetup.Root + "/Definitions/MD_" + HoleName + ".asset";
    const string LandingDef = ProjectSetup.Root + "/Definitions/MD_" + LandingName + ".asset";
    public const string PlugPath = ProjectSetup.Root + "/Prefabs/Parts/PG_HolePlug.prefab";

    const float H = 3.6f;        // altura libre
    const float T = 0.2f;        // grosor de pared
    const float DoorW = 2f, DoorH = 2.5f;
    const float Hole = 2.4f;     // lado del agujero

    static readonly Vector2Int N = new Vector2Int(0, 1), S = new Vector2Int(0, -1), E = new Vector2Int(1, 0), W = new Vector2Int(-1, 0);
    static readonly Vector2Int[] Dirs = { N, E, S, W };

    [MenuItem("Tools/ProcGen/5. Crear la sala con agujero y la de aterrizaje (solo si no existen)")]
    public static void CreateModules()
    {
        var set = AssetDatabase.LoadAssetAtPath<ModuleSet>(ProjectSetup.SetPath);
        if (set == null) { Debug.LogError("[Setup] No existe " + ProjectSetup.SetPath); return; }
        bool changed = set.modules.RemoveAll(m => m == null) > 0;

        // Tapa de agujeros sin usar: solo si el set no tiene ninguna (si el usuario pone la suya, se respeta).
        if (AssetDatabase.LoadAssetAtPath<GameObject>(PlugPath) == null) BuildPlug();
        if (set.verticalPlugPrefab == null)
        {
            set.verticalPlugPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlugPath);
            changed = true;
        }

        if (AssetDatabase.LoadAssetAtPath<ModuleDefinition>(HoleDef) == null)
        {
            // 2×2 celdas; el agujero en la celda (1,1). Puertas lejos del agujero, salvo la del este (bordea el hueco).
            var go = BuildRoom(HoleName, new[] { V(0, 0), V(1, 0), V(0, 1), V(1, 1) },
                new[] { (V(0, 0), S), (V(0, 0), W), (V(1, 0), E), (V(0, 1), N) }, V(1, 1), true);
            set.modules.Add(ProjectSetup.SaveModule(go, new[] { "Room", "Hole" }, 1f, -1, 4, new string[0]));
            changed = true;
        }
        if (AssetDatabase.LoadAssetAtPath<ModuleDefinition>(LandingDef) == null)
        {
            // 1×1 con puertas a los cuatro lados: cabe en casi cualquier hueco y se pega fácil al resto del piso.
            // Peso bajo: sobre todo sale debajo de un agujero.
            var go = BuildRoom(LandingName, new[] { V(0, 0) },
                new[] { (V(0, 0), S), (V(0, 0), E), (V(0, 0), N), (V(0, 0), W) }, V(0, 0), false);
            set.modules.Add(ProjectSetup.SaveModule(go, new[] { "Room", "HoleLanding" }, 0.25f, -1, 0, new string[0]));
            changed = true;
        }
        if (!changed) return;
        set.version++;
        EditorUtility.SetDirty(set);
        AssetDatabase.SaveAssets();
        Debug.Log($"[Setup] Sala con agujero, sala de aterrizaje y tapa de agujeros en {ProjectSetup.SetPath} (versión {set.version}).");
    }

    static Vector2Int V(int x, int z) => new Vector2Int(x, z);

    /// <param name="holeCell">Celda del agujero: en el suelo (DropDown) o en el techo (DropLanding).</param>
    static GameObject BuildRoom(string name, Vector2Int[] cells, (Vector2Int cell, Vector2Int dir)[] doors, Vector2Int holeCell, bool holeInFloor)
    {
        var floorMat = Mat("M_Floor");
        var wallMat = Mat("M_Wall");
        var ceilMat = Mat("M_Ceiling");
        var go = new GameObject(name);
        var geo = ProjectSetup.Child(go.transform, "Geometry");
        var set = new HashSet<Vector2Int>(cells);
        Vector3 sum = Vector3.zero;

        foreach (var c in cells)
        {
            var ctr = new Vector3(c.x * ProcGrid.CellSize, 0f, c.y * ProcGrid.CellSize);
            sum += ctr;
            bool hole = c == holeCell;
            if (hole && holeInFloor) Ring(geo, $"Floor_{c.x}_{c.y}", ctr, -0.2f, 0f, floorMat);
            else ProjectSetup.Box(geo, $"Floor_{c.x}_{c.y}", ctr + Vector3.down * 0.1f, new Vector3(4f, 0.2f, 4f), floorMat);
            if (hole && !holeInFloor) Ring(geo, $"Ceiling_{c.x}_{c.y}", ctr, H, H + 0.2f, ceilMat);
            else ProjectSetup.Box(geo, $"Ceiling_{c.x}_{c.y}", ctr + Vector3.up * (H + 0.1f), new Vector3(4f, 0.2f, 4f), ceilMat);
            foreach (var d in Dirs)
            {
                if (set.Contains(c + d)) continue;
                bool isDoor = doors.Contains((c, d));
                EdgeWall(geo, ctr, d, isDoor, wallMat);
                if (isDoor) Door(go.transform, ctr, d);
            }
            // Botín y muebles: no en la celda del agujero.
            if (!(hole && holeInFloor)) ProjectSetup.Slot(go.transform, $"Loot_{c.x}_{c.y}", ctr + new Vector3(1f, 0f, 1f), SlotType.Loot);
        }

        // El agujero: conector vertical en el centro de la celda, a nivel de suelo (DropDown, hacia abajo)
        // o de techo del piso (DropLanding, hacia arriba, a la altura del suelo de arriba).
        var hc = new Vector3(holeCell.x * ProcGrid.CellSize, 0f, holeCell.y * ProcGrid.CellSize);
        var t = ProjectSetup.Child(go.transform, holeInFloor ? "Conn_Hole_Down" : "Conn_Hole_Up");
        t.localPosition = holeInFloor ? hc : hc + Vector3.up * ProcGrid.FloorHeight;
        t.localRotation = Quaternion.LookRotation(holeInFloor ? Vector3.down : Vector3.up, Vector3.forward);
        t.gameObject.AddComponent<Connector>().type = holeInFloor ? ConnectorType.DropDown : ConnectorType.DropLanding;

        var center = sum / cells.Length;
        var lightGo = ProjectSetup.Child(go.transform, "Light").gameObject;
        lightGo.transform.localPosition = center + Vector3.up * (H - 0.4f);
        var light = lightGo.AddComponent<Light>();
        light.type = LightType.Point;
        light.range = 14f;
        light.intensity = 3.5f;
        light.shadows = LightShadows.None;
        return go;
    }

    /// <summary>Losa de una celda con el agujero cuadrado en el centro: cuatro tiras.</summary>
    static void Ring(Transform geo, string name, Vector3 ctr, float y0, float y1, Material mat)
    {
        float h = Hole / 2f, e = ProcGrid.HalfCell;
        void B(string n, float x0, float x1, float z0, float z1) =>
            ProjectSetup.Box(geo, n, ctr + new Vector3((x0 + x1) / 2f, (y0 + y1) / 2f, (z0 + z1) / 2f), new Vector3(x1 - x0, y1 - y0, z1 - z0), mat);
        B(name + "_S", -e, e, -e, -h);
        B(name + "_N", -e, e, h, e);
        B(name + "_W", -e, -h, -h, h);
        B(name + "_E", h, e, -h, h);
    }

    /// <summary>Pared en el borde de una celda, metida hacia dentro, con hueco de puerta si toca (igual que las salas grey-box).</summary>
    internal static void EdgeWall(Transform parent, Vector3 cellCenter, Vector2Int d, bool door, Material mat)
    {
        var n = new Vector3(d.x, 0f, d.y);
        var lat = new Vector3(Mathf.Abs(d.y), 0f, Mathf.Abs(d.x));
        bool alongX = d.x != 0;
        Vector3 Size(float len, float h) => alongX ? new Vector3(T, h, len) : new Vector3(len, h, T);
        var basePos = cellCenter + n * (ProcGrid.HalfCell - T / 2f);
        string nm = $"Wall_{Mathf.RoundToInt(cellCenter.x / 4)}_{Mathf.RoundToInt(cellCenter.z / 4)}_{DirName(d)}";
        if (!door)
        {
            ProjectSetup.Box(parent, nm, basePos + Vector3.up * H / 2f, Size(ProcGrid.CellSize, H), mat);
            return;
        }
        float seg = (ProcGrid.CellSize - DoorW) / 2f;
        float off = DoorW / 2f + seg / 2f;
        ProjectSetup.Box(parent, nm + "_A", basePos + lat * off + Vector3.up * H / 2f, Size(seg, H), mat);
        ProjectSetup.Box(parent, nm + "_B", basePos - lat * off + Vector3.up * H / 2f, Size(seg, H), mat);
        ProjectSetup.Box(parent, nm + "_Lintel", basePos + Vector3.up * (DoorH + (H - DoorH) / 2f), Size(DoorW, H - DoorH), mat);
    }

    internal static void Door(Transform module, Vector3 cellCenter, Vector2Int d)
    {
        var n = new Vector3(d.x, 0f, d.y);
        var t = ProjectSetup.Child(module, $"Conn_{Mathf.RoundToInt(cellCenter.x / 4)}_{Mathf.RoundToInt(cellCenter.z / 4)}_{DirName(d)}");
        t.localPosition = cellCenter + n * ProcGrid.HalfCell;
        t.localRotation = Quaternion.LookRotation(n);
        t.gameObject.AddComponent<Connector>().type = ConnectorType.Normal;
    }

    static string DirName(Vector2Int d) => d == N ? "N" : d == S ? "S" : d == E ? "E" : "W";

    static void BuildPlug()
    {
        var go = new GameObject("PG_HolePlug");
        var slab = ProjectSetup.Child(go.transform, "Slab");
        ProjectSetup.Box(slab, "Cover", Vector3.zero, new Vector3(Hole + 0.02f, Hole + 0.02f, 0.2f), Mat("M_Plug"));
        var vp = go.AddComponent<VerticalPlug>();
        vp.slab = slab;
        PrefabUtility.SaveAsPrefabAsset(go, PlugPath);
        Object.DestroyImmediate(go);
    }

    internal static Material Mat(string name) => AssetDatabase.LoadAssetAtPath<Material>($"{ProjectSetup.Root}/Materials/{name}.mat");

    // ------------------------------------------------------------------ test

    public static bool TestInScene(string scenePath)
    {
        EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
        var builder = Object.FindFirstObjectByType<MapBuilder>();
        var set = builder.moduleSet;
        var shapes = LayoutGenerator.BuildShapes(set, builder.settings.corridorTag);
        int holeShape = shapes.FindIndex(s => s.def.id == HoleName.ToLowerInvariant());
        int landShape = shapes.FindIndex(s => s.def.id == LandingName.ToLowerInvariant());
        if (holeShape < 0 || landShape < 0) { Debug.Log("[Test] Agujeros: el ModuleSet no tiene la sala con agujero, no se prueba."); return true; }
        bool ok = true;
        void Fail(string m) { ok = false; Debug.LogError("[Test] Agujeros: " + m); }
        var defs = set.GetAll();

        bool DropOnFloor0(Layout l)
        {
            foreach (var m in l.modules)
            {
                var sh = shapes[m.def];
                foreach (var c in sh.connectors)
                    if (c.type == ConnectorType.DropDown && (m.cell + ProcGrid.Rotate(c.owner, m.rot)).y == 0) return true;
            }
            return false;
        }

        // ---- Datos: 1, 2 y 3 pisos. Nunca un agujero en el piso más bajo; todo válido; se usan.
        int maps = 0, holes = 0, linked = 0, plugged = 0, invalid = 0;
        foreach (int floors in new[] { 1, 2, 3 })
            for (int seed = 1; seed <= 150; seed++)
            {
                var s = new GenerationSettings { floors = floors };
                var l = LayoutGenerator.Generate(shapes, s, seed, set.version, false);
                maps++;
                if (DropOnFloor0(l)) Fail($"{floors} pisos, semilla {seed}: ¡agujero en el piso más bajo!");
                if (floors == 1 && l.modules.Any(m => m.def == holeShape)) Fail($"1 piso, semilla {seed}: sala con agujero en un mapa de un piso");
                if (!l.valid) invalid++;
                string err = ProjectSetup.Check(l, shapes);
                if (err != null) Fail($"{floors} pisos, semilla {seed}: {err}");
                foreach (var (m, i) in l.modules.Select((m, i) => (m, i)))
                {
                    if (m.def != holeShape) continue;
                    holes++;
                    int ci = System.Array.FindIndex(shapes[holeShape].connectors, c => c.type == ConnectorType.DropDown);
                    if (l.links.Any(k => k.moduleA == i && k.connA == ci && k.oneWay)) linked++;
                    else if (l.plugs.Any(p => p.module == i && p.conn == ci)) plugged++;
                    else Fail($"semilla {seed}: agujero sin enlazar ni tapar");
                }
            }
        if (invalid > 0) Fail($"{invalid} mapas no válidos de {maps}");
        if (holes == 0 || linked == 0) Fail($"no salen agujeros ({holes} salas, {linked} enlazadas)");

        // Formas de prueba sin restricción de piso: aunque el módulo lo permita, el generador no lo pone abajo.
        var free = shapes.ToList();
        var defCopy = Object.Instantiate(shapes[holeShape].def);
        defCopy.allowedFloors = new int[0];
        defCopy.weight = 5f;   // que salga mucho
        free[holeShape] = new ModuleShape { def = defCopy, cells = shapes[holeShape].cells, connectors = shapes[holeShape].connectors, slots = shapes[holeShape].slots };
        int forced = 0;
        for (int seed = 1; seed <= 150; seed++)
        {
            var l = LayoutGenerator.Generate(free, new GenerationSettings { floors = 3 }, seed, set.version, false);
            forced += l.modules.Count(m => m.def == holeShape);
            if (DropOnFloor0(l)) Fail($"forzando agujeros, semilla {seed}: ¡agujero en el piso más bajo!");
        }
        Object.DestroyImmediate(defCopy);

        // ---- En la escena: un mapa con un agujero enlazado. Por el agujero se ve (y se cae) al suelo de la sala de abajo;
        //      los agujeros tapados no dejan caer.
        string sceneInfo = "sin mapa con agujero en la escena";
        var fragile = builder.GetComponent<FragileFloorPlacer>();   // aquí, agujeros abiertos (el suelo frágil tiene su test)
        float fragileChance = fragile != null ? fragile.chance : 0f;
        if (fragile != null) fragile.chance = 0f;
        for (int seed = 1; seed <= 400; seed++)
        {
            var l = LayoutGenerator.Generate(shapes, builder.settings, seed, set.version, false);
            int hi = l.modules.FindIndex(m => m.def == holeShape);
            if (hi < 0) continue;
            int ci = System.Array.FindIndex(shapes[holeShape].connectors, c => c.type == ConnectorType.DropDown);
            if (!l.links.Any(k => k.moduleA == hi && k.connA == ci)) continue;
            builder.Generate(seed);
            Physics.SyncTransforms();
            var inst = builder.Instances[hi];
            var con = inst.GetConnectors()[ci];
            var top = con.transform.position + Vector3.up * 1.5f;
            // Lo primero que se toca al caer: si es un objeto puesto encima del suelo (mesa, barril), mal.
            if (!Physics.Raycast(top, Vector3.down, out var hit, 10f, ~0, QueryTriggerInteraction.Ignore)) { Fail("por el agujero no hay suelo debajo"); break; }
            if (!builder.Instances.Any(x => x != null && hit.collider.transform.IsChildOf(x.transform)))
                Fail($"debajo del agujero hay un objeto: {hit.collider.name}");
            int below = builder.ModuleIndexAt(hit.point + Vector3.up * 0.1f);
            float drop = con.transform.position.y - hit.point.y;
            if (below < 0 || builder.CurrentLayout.modules[below].def != landShape || drop < 3.5f || drop > 4.5f)
                Fail($"por el agujero se cae a {(below >= 0 ? builder.Instances[below].name : "nada")} ({drop:0.0} m, toca {hit.collider.name})");
            // El borde del agujero sí es suelo.
            var edge = con.transform.position + inst.transform.right * 1.6f + Vector3.up * 0.5f;
            if (!Physics.Raycast(edge, Vector3.down, out var eh, 1f, ~0, QueryTriggerInteraction.Ignore) || !eh.collider.transform.IsChildOf(inst.transform))
                Fail("el borde del agujero no tiene suelo");
            // Ningún módulo del piso 0 tiene agujero; los tapados tienen tapa.
            foreach (var p in builder.CurrentLayout.plugs)
            {
                var pc = builder.Instances[p.module].GetConnectors()[p.conn];
                if (pc.type != ConnectorType.DropDown) continue;
                if (!Physics.Raycast(pc.transform.position + Vector3.up * 1f, Vector3.down, out var ph, 1.3f, ~0, QueryTriggerInteraction.Ignore) || ph.point.y < pc.transform.position.y - 0.05f)
                    Fail($"un agujero sin usar no está tapado ({builder.Instances[p.module].name})");
            }
            sceneInfo = $"semilla {seed}: se cae {drop:0.0} m a {builder.Instances[below].name}";
            break;
        }
        if (fragile != null) fragile.chance = fragileChance;
        builder.Clear();

        Debug.Log($"[Test] Agujeros: {maps} mapas de 1-3 pisos, {holes} salas con agujero ({linked} dan a una sala, {plugged} tapadas), ninguno en el piso más bajo " +
                  $"(tampoco forzando: {forced} agujeros); {sceneInfo} " + (ok ? "OK" : "con fallos"));
        return ok;
    }
}
