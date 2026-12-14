using System.Collections.Generic;
using System.Linq;
using ProcGen;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Tres variantes de la sala con agujero, 2×2 como Room_Hole (2026-12-14, petición: "una casi toda agujero y otras dos que ocupen
/// gran parte pero se pueda caminar un poco"; el usuario eligió 2×2 y las formas Mitad y Puente):
///  - Room_HoleAbyss: casi toda agujero (6,4 × 6,4 m), repisa de 0,6 m pegada a las paredes y 4 puertas.
///  - Room_HoleHalf: la mitad norte es agujero (7,6 × 4 m); la mitad sur, suelo con las 4 puertas.
///  - Room_HoleBridge: repisa de 0,6 m y una pasarela de 1,5 m que cruza por el medio, con un agujero a cada lado.
/// Cada una con su sala de aterrizaje 2×2 (Room_Hole*Landing) con el techo abierto igual que el agujero. Las parejas se
/// eligen por tags (requiredTags de los dos conectores) y van con el mismo giro (Connector.alignLanding), así el techo abierto
/// queda justo debajo. Las de aterrizaje solo salen debajo de su agujero (no tienen tapa para el techo).
/// Los agujeros llevan HoleArea (suelos frágiles, objetos). Se crean una sola vez; después son módulos del usuario.
///
/// Y tres salas cuyo suelo se hunde entero con una explosión (petición: "que también se rompa el suelo entero en alguna
/// habitación, dejando los lados para poder andar"): parecen salas normales (Connector.fragileFloor: siempre tapadas con suelo
/// frágil, con objetos encima) y al romperse solo queda el borde de 0,6 m:
///  - Room_FragileLarge 2×2 (41 m² de suelo), Room_FragileWide 3×2 (67 m²) y Room_FragileHall 3×3 (108 m²).
/// </summary>
public static class HoleVariantsSetup
{
    const float H = 3.6f;   // altura libre

    class Variant
    {
        public string name, tag;
        public Rect[] holes;                                   // en espacio del módulo (x, z)
        public (Vector2Int cell, Vector2Int dir)[] doors, landingDoors;
        public Vector2Int dropCell;
        public Vector3[] loot = new Vector3[0];
        public Vector2Int size = new Vector2Int(2, 2);         // celdas
        public bool fragile;                                   // el suelo entero se hunde: siempre tapado con suelo frágil
        public float weight = 1f;
        public Vector3 Center => new Vector3((size.x - 1) * ProcGrid.HalfCell, 0f, (size.y - 1) * ProcGrid.HalfCell);
        public IEnumerable<Vector2Int> Cells
        {
            get { for (int z = 0; z < size.y; z++) for (int x = 0; x < size.x; x++) yield return new Vector2Int(x, z); }
        }
        public string Landing => name + "Landing";
        public string LandingTag => tag + "Landing";
    }

    static readonly Vector2Int N = new Vector2Int(0, 1), S = new Vector2Int(0, -1), E = new Vector2Int(1, 0), W = new Vector2Int(-1, 0);
    static readonly Vector2Int[] Dirs = { N, E, S, W };
    static Vector2Int V(int x, int z) => new Vector2Int(x, z);
    const float Ledge = 0.6f;   // borde que queda junto a las paredes (con 0,5 el jugador, de 0,7 m de ancho, iría con medio cuerpo fuera)

    /// <summary>Agujero de toda la sala menos el borde (paredes de 0,2 por dentro de las celdas).</summary>
    static Rect Whole(int nx, int nz) => Rect.MinMaxRect(-1.8f + Ledge, -1.8f + Ledge, 4f * nx - 2.2f - Ledge, 4f * nz - 2.2f - Ledge);

    // Las de aterrizaje, con 6 puertas: es más fácil que una dé a algo del piso de abajo.
    static readonly (Vector2Int, Vector2Int)[] LandingDoors = { (V(0, 0), S), (V(1, 0), S), (V(1, 0), E), (V(1, 1), N), (V(0, 1), N), (V(0, 1), W) };

    static readonly Variant[] Variants =
    {
        new Variant
        {
            name = "Room_HoleAbyss", tag = "HoleAbyss",
            holes = new[] { Rect.MinMaxRect(-1.2f, -1.2f, 5.2f, 5.2f) },
            doors = new[] { (V(0, 0), S), (V(0, 1), W), (V(1, 1), N), (V(1, 0), E) },
            landingDoors = LandingDoors, dropCell = V(0, 0),
        },
        new Variant
        {
            name = "Room_HoleHalf", tag = "HoleHalf",
            holes = new[] { Rect.MinMaxRect(-1.8f, 1.8f, 5.8f, 5.8f) },
            doors = new[] { (V(0, 0), S), (V(1, 0), S), (V(0, 0), W), (V(1, 0), E) },
            landingDoors = LandingDoors, dropCell = V(0, 1),
            loot = new[] { new Vector3(1f, 0f, -0.8f), new Vector3(3f, 0f, -0.8f) },
        },
        new Variant
        {
            name = "Room_HoleBridge", tag = "HoleBridge",
            holes = new[] { Rect.MinMaxRect(-1.2f, -1.2f, 5.2f, 1.25f), Rect.MinMaxRect(-1.2f, 2.75f, 5.2f, 5.2f) },
            doors = new[] { (V(0, 0), S), (V(0, 1), W), (V(1, 1), N), (V(1, 0), E) },
            landingDoors = LandingDoors, dropCell = V(0, 0),
        },
        // ---- Suelo entero que se hunde.
        new Variant
        {
            name = "Room_FragileLarge", tag = "FragileLarge", fragile = true, size = V(2, 2),
            holes = new[] { Whole(2, 2) },
            doors = new[] { (V(0, 0), S), (V(0, 1), W), (V(1, 1), N), (V(1, 0), E) },
            landingDoors = LandingDoors, dropCell = V(0, 0),
            loot = new[] { new Vector3(3.2f, 0f, 2.6f) },
        },
        new Variant
        {
            name = "Room_FragileWide", tag = "FragileWide", fragile = true, size = V(3, 2),
            holes = new[] { Whole(3, 2) },
            doors = new[] { (V(1, 0), S), (V(1, 1), N), (V(0, 0), W), (V(2, 1), E) },
            landingDoors = new[] { (V(0, 0), S), (V(2, 0), S), (V(0, 1), N), (V(2, 1), N), (V(0, 0), W), (V(0, 1), W), (V(2, 0), E), (V(2, 1), E) },
            dropCell = V(1, 0),
            loot = new[] { new Vector3(1.6f, 0f, 2.4f), new Vector3(6.4f, 0f, 1.6f) },
        },
        new Variant
        {
            name = "Room_FragileHall", tag = "FragileHall", fragile = true, size = V(3, 3),
            holes = new[] { Whole(3, 3) },
            doors = new[] { (V(1, 0), S), (V(1, 2), N), (V(0, 1), W), (V(2, 1), E) },
            landingDoors = new[] { (V(0, 0), S), (V(2, 0), S), (V(0, 2), N), (V(2, 2), N), (V(0, 0), W), (V(0, 2), W), (V(2, 0), E), (V(2, 2), E) },
            dropCell = V(1, 1),
            loot = new[] { new Vector3(1.8f, 0f, 6f), new Vector3(6.2f, 0f, 2f) },
        },
    };

    [MenuItem("Tools/ProcGen/7. Crear las variantes de sala con agujero (solo si no existen)")]
    public static void CreateModules()
    {
        var set = AssetDatabase.LoadAssetAtPath<ModuleSet>(ProjectSetup.SetPath);
        if (set == null) { Debug.LogError("[Setup] No existe " + ProjectSetup.SetPath); return; }
        bool changed = set.modules.RemoveAll(m => m == null) > 0;
        foreach (var v in Variants)
        {
            string holeDef = $"{ProjectSetup.Root}/Definitions/MD_{v.name}.asset";
            string landDef = $"{ProjectSetup.Root}/Definitions/MD_{v.Landing}.asset";
            if (AssetDatabase.LoadAssetAtPath<ModuleDefinition>(holeDef) == null)
            {
                set.modules.Add(ProjectSetup.SaveModule(BuildRoom(v, false), new[] { "Room", v.fragile ? "FragileRoom" : "Hole", v.tag }, v.weight, -1, 4, new string[0]));
                changed = true;
            }
            if (AssetDatabase.LoadAssetAtPath<ModuleDefinition>(landDef) == null)
            {
                set.modules.Add(ProjectSetup.SaveModule(BuildRoom(v, true), new[] { "Room", "HoleLanding", v.LandingTag }, 1f, -1, 0, new string[0]));
                changed = true;
            }
        }
        if (!changed) return;
        set.version++;
        EditorUtility.SetDirty(set);
        AssetDatabase.SaveAssets();
        Debug.Log($"[Setup] Variantes de sala con agujero en {ProjectSetup.SetPath} (versión {set.version}).");
    }

    /// <param name="landing">La sala de abajo: suelo entero y el techo abierto como el agujero.</param>
    static GameObject BuildRoom(Variant v, bool landing)
    {
        var floorMat = HoleSetup.Mat("M_Floor");
        var wallMat = HoleSetup.Mat("M_Wall");
        var ceilMat = HoleSetup.Mat("M_Ceiling");
        var go = new GameObject(landing ? v.Landing : v.name);
        var geo = ProjectSetup.Child(go.transform, "Geometry");
        var set = new HashSet<Vector2Int>(v.Cells);
        var doors = landing ? v.landingDoors : v.doors;
        var holes = new List<Rect>(v.holes);
        var none = new List<Rect>();

        foreach (var c in v.Cells)
        {
            var ctr = new Vector3(c.x * ProcGrid.CellSize, 0f, c.y * ProcGrid.CellSize);
            var cellRect = Rect.MinMaxRect(ctr.x - ProcGrid.HalfCell, ctr.z - ProcGrid.HalfCell, ctr.x + ProcGrid.HalfCell, ctr.z + ProcGrid.HalfCell);
            Slab(geo, $"Floor_{c.x}_{c.y}", cellRect, -0.2f, 0f, landing ? none : holes, floorMat);
            Slab(geo, $"Ceiling_{c.x}_{c.y}", cellRect, H, H + 0.2f, landing ? holes : none, ceilMat);
            foreach (var d in Dirs)
            {
                if (set.Contains(c + d)) continue;
                bool isDoor = doors.Contains((c, d));
                HoleSetup.EdgeWall(geo, ctr, d, isDoor, wallMat);
                if (isDoor) HoleSetup.Door(go.transform, ctr, d);
            }
        }
        if (!landing)
            for (int i = 0; i < v.loot.Length; i++) ProjectSetup.Slot(go.transform, $"Loot_{i}", v.loot[i], SlotType.Loot);

        // Zonas del agujero (datos para suelos frágiles y para no poner objetos encima o debajo).
        for (int i = 0; i < holes.Count; i++)
        {
            var t = ProjectSetup.Child(go.transform, $"HoleArea_{i}");
            t.localPosition = new Vector3(holes[i].center.x, landing ? H : 0f, holes[i].center.y);
            var ha = t.gameObject.AddComponent<HoleArea>();
            ha.size = holes[i].size;
            ha.ceiling = landing;
        }

        // El agujero: conector vertical en el centro de una celda del agujero (como en Room_Hole), con su pareja por tags.
        var hc = new Vector3(v.dropCell.x * ProcGrid.CellSize, 0f, v.dropCell.y * ProcGrid.CellSize);
        var ct = ProjectSetup.Child(go.transform, landing ? "Conn_Hole_Up" : "Conn_Hole_Down");
        ct.localPosition = landing ? hc + Vector3.up * ProcGrid.FloorHeight : hc;
        ct.localRotation = Quaternion.LookRotation(landing ? Vector3.up : Vector3.down, Vector3.forward);
        var con = ct.gameObject.AddComponent<Connector>();
        con.type = landing ? ConnectorType.DropLanding : ConnectorType.DropDown;
        con.requiredTags = new[] { landing ? v.tag : v.LandingTag };
        con.alignLanding = true;
        con.fragileFloor = v.fragile && !landing;

        var lightGo = ProjectSetup.Child(go.transform, "Light").gameObject;
        lightGo.transform.localPosition = v.Center + Vector3.up * (H - 0.4f);
        var light = lightGo.AddComponent<Light>();
        light.type = LightType.Point;
        light.range = 16f;
        light.intensity = 3.5f;
        light.shadows = LightShadows.None;
        return go;
    }

    /// <summary>Losa de una celda (de y0 a y1) sin los agujeros: se parte por los bordes de los agujeros y se juntan los trozos por filas.</summary>
    static void Slab(Transform geo, string name, Rect cell, float y0, float y1, List<Rect> holes, Material mat)
    {
        var xs = new List<float> { cell.xMin, cell.xMax };
        var zs = new List<float> { cell.yMin, cell.yMax };
        foreach (var h in holes)
        {
            foreach (var x in new[] { h.xMin, h.xMax }) if (x > cell.xMin + 1e-3f && x < cell.xMax - 1e-3f) xs.Add(x);
            foreach (var z in new[] { h.yMin, h.yMax }) if (z > cell.yMin + 1e-3f && z < cell.yMax - 1e-3f) zs.Add(z);
        }
        xs = xs.Distinct().OrderBy(x => x).ToList();
        zs = zs.Distinct().OrderBy(z => z).ToList();
        int part = 0;
        for (int j = 0; j + 1 < zs.Count; j++)
        {
            int i = 0;
            while (i + 1 < xs.Count)
            {
                bool Solid(int k) => !holes.Any(h => h.Contains(new Vector2((xs[k] + xs[k + 1]) / 2f, (zs[j] + zs[j + 1]) / 2f)));
                if (!Solid(i)) { i++; continue; }
                int end = i;
                while (end + 2 < xs.Count && Solid(end + 1)) end++;
                float x0 = xs[i], x1 = xs[end + 1], z0 = zs[j], z1 = zs[j + 1];
                ProjectSetup.Box(geo, $"{name}_{part++}", new Vector3((x0 + x1) / 2f, (y0 + y1) / 2f, (z0 + z1) / 2f),
                    new Vector3(x1 - x0, y1 - y0, z1 - z0), mat);
                i = end + 1;
            }
        }
    }

    // ------------------------------------------------------------------ test

    public static bool TestInScene(string scenePath)
    {
        EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
        var builder = Object.FindFirstObjectByType<MapBuilder>();
        var set = builder.moduleSet;
        var shapes = LayoutGenerator.BuildShapes(set, builder.settings.corridorTag);
        bool ok = true;
        void Fail(string m) { ok = false; Debug.LogError("[Test] Variantes de agujero: " + m); }
        int Shape(string n) => shapes.FindIndex(s => s.def.id == n.ToLowerInvariant());
        var holeIdx = Variants.Select(v => Shape(v.name)).ToArray();
        var landIdx = Variants.Select(v => Shape(v.Landing)).ToArray();
        if (holeIdx.Any(i => i < 0) || landIdx.Any(i => i < 0)) { Debug.Log("[Test] Variantes de agujero: el ModuleSet no las tiene, no se prueba."); return true; }

        // ---- Datos: cada agujero con su sala de aterrizaje justo debajo y con el mismo giro; las de aterrizaje nunca solas;
        //      nunca en el piso más bajo ni en mapas de un piso; todo válido.
        var count = new int[Variants.Length];
        int maps = 0, invalid = 0;
        foreach (int floors in new[] { 1, 2, 3 })
            for (int seed = 1; seed <= 150; seed++)
            {
                var s = new GenerationSettings { floors = floors };
                var l = LayoutGenerator.Generate(shapes, s, seed, set.version, false);
                maps++;
                if (!l.valid) invalid++;
                string err = ProjectSetup.Check(l, shapes);
                if (err != null) Fail($"{floors} pisos, semilla {seed}: {err}");
                for (int m = 0; m < l.modules.Count; m++)
                {
                    var pm = l.modules[m];
                    int v = System.Array.IndexOf(holeIdx, pm.def);
                    int lv = System.Array.IndexOf(landIdx, pm.def);
                    if (v >= 0)
                    {
                        count[v]++;
                        if (floors == 1 || pm.cell.y == 0) Fail($"{floors} pisos, semilla {seed}: {Variants[v].name} en el piso {pm.cell.y}");
                        var link = l.links.Where(k => k.moduleA == m && k.oneWay).ToList();
                        if (link.Count != 1) { Fail($"semilla {seed}: {Variants[v].name} sin su bajada"); continue; }
                        var lm = l.modules[link[0].moduleB];
                        if (lm.def != landIdx[v] || lm.rot != pm.rot || lm.cell != pm.cell + Vector3Int.down)
                            Fail($"semilla {seed}: {Variants[v].name} cae a {shapes[lm.def].def.id} (giro {lm.rot}/{pm.rot}, celda {lm.cell} / {pm.cell})");
                    }
                    if (lv >= 0 && !l.links.Any(k => k.moduleB == m && k.oneWay && l.modules[k.moduleA].def == holeIdx[lv]))
                        Fail($"semilla {seed}: {Variants[lv].Landing} sin su agujero encima");
                }
                // La sala con agujero de siempre sigue con la suya.
                foreach (var k in l.links.Where(k => k.oneWay))
                    if (System.Array.IndexOf(holeIdx, l.modules[k.moduleA].def) < 0 && System.Array.IndexOf(landIdx, l.modules[k.moduleB].def) >= 0)
                        Fail($"semilla {seed}: el agujero pequeño cae en una sala de aterrizaje grande");
            }
        if (invalid > 0) Fail($"{invalid} mapas no válidos de {maps}");
        for (int v = 0; v < Variants.Length; v++) if (count[v] == 0) Fail($"{Variants[v].name} no sale nunca en {maps} mapas");

        // ---- En la escena: por el agujero se cae a su sala; repisas, mitad y pasarela se pisan; desde abajo el techo está abierto
        //      justo ahí; nada puesto encima del agujero ni debajo; y con suelo frágil, la losa tapa todo el agujero.
        var props = builder.GetComponent<PropPlacer>();
        var fragile = builder.GetComponent<FragileFloorPlacer>();
        float fragileChance = fragile != null ? fragile.chance : 0f;
        if (fragile != null) { fragile.chance = 1f; fragile.enabled = false; }   // agujeros abiertos (el suelo frágil se prueba aparte, abajo)
        int carried = 0;
        var info = new List<string>();
        for (int v = 0; v < Variants.Length; v++)
        {
            int seed = -1, hi = -1;
            for (int s = 1; s <= 600 && seed < 0; s++)
            {
                var l = LayoutGenerator.Generate(shapes, builder.settings, s, set.version, false);
                hi = l.modules.FindIndex(m => m.def == holeIdx[v]);
                if (hi >= 0) seed = s;
            }
            if (seed < 0) { Fail($"{Variants[v].name}: ninguna semilla de la escena la tiene"); continue; }
            builder.Generate(seed);
            Physics.SyncTransforms();
            var inst = builder.Instances[hi];
            var link = builder.CurrentLayout.links.First(k => k.moduleA == hi && k.oneWay);
            var land = builder.Instances[link.moduleB];
            Vector3 W(float x, float z) => inst.transform.TransformPoint(new Vector3(x, 0f, z));
            float y0 = inst.transform.position.y;
            foreach (var h in Variants[v].holes)
            {
                var c = W(h.center.x, h.center.y);
                if (!Physics.Raycast(c + Vector3.up * 1.5f, Vector3.down, out var hit, 8f, ~0, QueryTriggerInteraction.Ignore)
                    || !hit.collider.transform.IsChildOf(land.transform) || y0 - hit.point.y < 3.5f || y0 - hit.point.y > 4.5f)
                    Fail($"{Variants[v].name}: por el agujero no se cae a su sala ({(hit.collider != null ? hit.collider.name : "nada")})");
                // Desde la sala de abajo hacia arriba: no toca nada hasta estar dentro de la sala con agujero.
                if (Physics.Raycast(c + Vector3.down * 2.5f, Vector3.up, out var up, 4.5f, ~0, QueryTriggerInteraction.Ignore))
                    Fail($"{Variants[v].name}: desde abajo el techo no está abierto bajo el agujero (toca {up.collider.name} a {up.point.y - y0:0.00} m)");
            }
            // Sitios que se pisan (repisa / mitad / pasarela) y sitios que no.
            var edge = new Vector2(Variants[v].size.x * 4f - 2.55f, Variants[v].size.y * 4f - 2.55f);
            var walk = v == 0 || Variants[v].fragile ? new[] { W(-1.45f, 2f), W(2f, edge.y), W(edge.x, 2f), W(2f, -1.45f) } : v == 1 ? new[] { W(2f, 0f), W(-1f, 1.2f) } : new[] { W(2f, 2f), W(-1.45f, 0f) };
            foreach (var p in walk)
                if (!Physics.Raycast(p + Vector3.up * 1f, Vector3.down, out var fh, 1.5f, ~0, QueryTriggerInteraction.Ignore) || Mathf.Abs(fh.point.y - y0) > 0.02f)
                    Fail($"{Variants[v].name}: no se pisa en {inst.transform.InverseTransformPoint(p)}");
            // Objetos: ninguno sobre un agujero ni debajo de él.
            int near = 0;
            if (props != null)
                foreach (var go in props.Placed.Values.SelectMany(x => x))
                {
                    if (go == null) continue;
                    var p = go.transform.position;
                    if (go.transform.IsChildOf(inst.transform) && HoleArea.OverFloorHole(inst, p, 0.1f)) { near++; Fail($"{Variants[v].name}: {go.name} encima del agujero"); }
                    if (go.transform.IsChildOf(land.transform) && HoleArea.UnderCeilingHole(land, p, 0.1f, 0f)) { near++; Fail($"{Variants[v].name}: {go.name} debajo del agujero"); }
                }
            // Suelo frágil encima (probabilidad 1 solo para el test): tapa todos sus agujeros, se rompe entero y lo que tenía
            // encima cae con él; lo que queda (el borde) sigue uniendo las puertas.
            string fr = "";
            if (fragile != null)
            {
                fragile.enabled = true;
                builder.Generate(seed);
                fragile.enabled = false;
                inst = builder.Instances[hi];
                var f = fragile.Floors.FirstOrDefault(x => x != null && x.transform.parent == inst.transform);
                if (f == null) fr = "sin suelo frágil (es el único camino)";
                else
                {
                    if (f.Rects.Count != Variants[v].holes.Length) Fail($"{Variants[v].name}: el suelo frágil tapa {f.Rects.Count} de {Variants[v].holes.Length} agujeros");
                    foreach (var fr0 in f.Rects)
                        foreach (var q in new[] { new Vector2(0.03f, 0.03f), new Vector2(0.97f, 0.97f), new Vector2(0.03f, 0.97f), new Vector2(0.97f, 0.03f) })
                        {
                            var pt = f.transform.TransformPoint(new Vector3(Mathf.Lerp(fr0.xMin, fr0.xMax, q.x), 0f, Mathf.Lerp(fr0.yMin, fr0.yMax, q.y)));
                            if (!Physics.RaycastAll(pt + Vector3.up, Vector3.down, 2f, ~0, QueryTriggerInteraction.Ignore).Any(x => x.collider.transform.IsChildOf(f.transform)))
                                Fail($"{Variants[v].name}: el suelo frágil no tapa el agujero");
                        }
                    // Lo que hay encima: entero sobre la losa, nunca a medias con el borde.
                    var onTop = new List<Rigidbody>();
                    foreach (var rb in inst.GetComponentsInChildren<Rigidbody>())
                    {
                        if (rb.isKinematic) continue;
                        var l = f.transform.InverseTransformPoint(rb.worldCenterOfMass);
                        if (f.Rects.Any(x => x.Contains(new Vector2(l.x, l.z)))) onTop.Add(rb);
                    }
                    var fc = f.Rects[0].center;
                    var c = f.transform.TransformPoint(new Vector3(fc.x, 0f, fc.y));
                    Hazards.Explosion(c + Vector3.up * 0.45f, 4.5f, 90f, 12f);
                    if (!f.IsBroken) Fail($"{Variants[v].name}: el suelo frágil no se rompe");
                    var mode = Physics.simulationMode;
                    Physics.simulationMode = SimulationMode.Script;
                    for (int k = 0; k < 150; k++) Physics.Simulate(0.02f);
                    Physics.simulationMode = mode;
                    Physics.SyncTransforms();
                    int fell = f.Pieces.Count(x => x != null && x.position.y < y0 - 2f);
                    if (fell < f.Pieces.Count * 0.95f) Fail($"{Variants[v].name}: solo caen {fell} de {f.Pieces.Count} trozos");
                    onTop.RemoveAll(x => x == null);   // vasijas rotas, barriles que han explotado
                    // Ninguno flotando (la explosión puede dejar algo en el borde: eso vale).
                    var floating = onTop.Where(x =>
                    {
                        var l = f.transform.InverseTransformPoint(x.worldCenterOfMass);
                        return x.position.y > y0 - 1.5f && f.Rects.Any(q => q.Contains(new Vector2(l.x, l.z)));
                    }).ToList();
                    carried += onTop.Count;
                    if (floating.Count > 0) Fail($"{Variants[v].name}: se quedan en el aire {string.Join(", ", floating.Select(x => x.name))}");
                    var walkOpen = PropPlacer.BuildWalk(builder, hi);
                    if (walkOpen.Separated > 0) Fail($"{Variants[v].name}: con el suelo hundido, {walkOpen.Separated} puertas quedan separadas");
                    fr = $"suelo frágil de {f.Area:0.0} m² en {f.Pieces.Count} trozos, {onTop.Count} objetos encima que caen";
                }
            }
            info.Add($"{Variants[v].name} (semilla {seed}, {fr})");
        }
        if (fragile != null) { fragile.chance = fragileChance; fragile.enabled = true; }
        if (fragile != null && props != null && carried == 0) Fail("ningún objeto encima de los suelos frágiles: se notaría cuáles son");
        // Cuántos mapas como los de la escena llevan alguna sala cuyo suelo se hunde entero (y cuántos, un agujero a la vista).
        int withFragile = 0, withHole = 0, plannedWhole = 0;
        for (int seed = 1; seed <= 300; seed++)
        {
            var l = LayoutGenerator.Generate(shapes, builder.settings, seed, set.version, false);
            if (l.links.Any(k => k.fragile)) withFragile++;
            if (l.links.Any(k => k.oneWay && !k.fragile)) withHole++;
            if (FragileFloorPlacer.Planned(l, 0f).Count > 0) plannedWhole++;
            if (FragileFloorPlacer.Planned(l, 0f).Any(k => !l.links[k].fragile)) Fail($"semilla {seed}: con probabilidad 0 tapa un agujero normal");
        }
        info.Add($"de 300 mapas de la escena, {withFragile} con sala de suelo entero ({plannedWhole} tapada) y {withHole} con agujero normal");
        if (builder.settings.floors > 1 && plannedWhole < 150) Fail($"las salas cuyo suelo se hunde salen poco: en {plannedWhole} de 300 mapas");
        builder.Clear();
        Debug.Log($"[Test] Variantes de agujero: {maps} mapas de 1-3 pisos, salen {string.Join(", ", Variants.Select((x, i) => $"{x.name} {count[i]}"))}; " +
                  string.Join("; ", info) + (ok ? " OK" : " con fallos"));
        return ok;
    }

    /// <summary>Línea de comandos: -executeMethod HoleVariantsSetup.BatchTest (solo este test).</summary>
    public static void BatchTest()
    {
        bool ok;
        try { ok = TestInScene(ProjectSetup.ScenePath); }
        catch (System.Exception e) { Debug.LogException(e); ok = false; }
        EditorApplication.Exit(ok ? 0 : 1);
    }

    // ------------------------------------------------------------------ capturas

    /// <summary>Línea de comandos (sin -nographics): -executeMethod HoleVariantsSetup.BatchCapture -shotDir RUTA</summary>
    public static void BatchCapture()
    {
        var args = System.Environment.GetCommandLineArgs();
        string dir = System.IO.Path.GetFullPath("Screenshots");
        for (int i = 0; i < args.Length - 1; i++) if (args[i] == "-shotDir") dir = args[i + 1];
        bool ok = true;
        try { Capture(dir); }
        catch (System.Exception e) { Debug.LogException(e); ok = false; }
        EditorApplication.Exit(ok ? 0 : 1);
    }

    public static void Capture(string dir)
    {
        System.IO.Directory.CreateDirectory(dir);
        EditorSceneManager.OpenScene(ProjectSetup.ScenePath, OpenSceneMode.Single);
        var builder = Object.FindFirstObjectByType<MapBuilder>();
        var shapes = LayoutGenerator.BuildShapes(builder.moduleSet, builder.settings.corridorTag);
        var fragile = builder.GetComponent<FragileFloorPlacer>();
        var camGo = new GameObject("ShotCam");
        var cam = camGo.AddComponent<Camera>();
        UnityEngine.Rendering.Universal.CameraExtensions.GetUniversalAdditionalCameraData(cam).renderPostProcessing = true;
        cam.fieldOfView = 75f;
        cam.nearClipPlane = 0.05f;
        cam.farClipPlane = 200f;
        var culling = builder.GetComponent<MapCulling>();
        bool wasCulling = culling != null && culling.cullingEnabled;
        if (culling != null) culling.cullingEnabled = false;

        foreach (var v in Variants)
        {
            int si = shapes.FindIndex(s => s.def.id == v.name.ToLowerInvariant());
            int seed = -1, hi = -1;
            for (int s = 1; s <= 600 && seed < 0 && si >= 0; s++)
            {
                hi = LayoutGenerator.Generate(shapes, builder.settings, s, builder.moduleSet.version, false).modules.FindIndex(m => m.def == si);
                if (hi >= 0) seed = s;
            }
            if (seed < 0) { Debug.LogWarning("[Setup] Sin semilla para " + v.name); continue; }
            // Las de agujero, con el agujero a la vista; las de suelo entero, antes y después de hundirse.
            if (fragile != null) fragile.enabled = v.fragile;
            builder.Generate(seed);
            Physics.SyncTransforms();
            var inst = builder.Instances[hi].transform;
            var link = builder.CurrentLayout.links.First(k => k.moduleA == hi && k.oneWay);
            var land = builder.Instances[link.moduleB].transform;
            Vector3 P(Transform t, float x, float y, float z) => t.TransformPoint(new Vector3(x, y, z));
            void Shot(Vector3 from, Vector3 at, string name)
            {
                cam.transform.SetPositionAndRotation(from, Quaternion.LookRotation(at - from));
                ProjectSetup.Render(cam, System.IO.Path.Combine(dir, $"{v.name}_{name}.png"), 1280, 720);
            }
            if (v.fragile)
            {
                var f = fragile != null ? fragile.Floors.FirstOrDefault(x => x != null && x.transform.parent == inst) : null;
                if (f == null) { Debug.LogWarning("[Setup] Sin suelo frágil en " + v.name); continue; }
                var eye = P(inst, -1.5f, 1.7f, -1.5f);
                var mid = v.Center;
                var far = P(inst, mid.x, 0f, mid.z);
                var high = P(inst, mid.x, 3.4f, -1.7f);
                var low = P(land, -1.4f, 1.3f, -1.4f);
                Shot(eye, far, "intact");
                Shot(high, P(inst, mid.x, -1.5f, mid.z + 1.5f), "intact_wide");
                Shot(low, P(land, mid.x, 4.5f, mid.z), "below_intact");
                var mode = Physics.simulationMode;
                Physics.simulationMode = SimulationMode.Script;
                Hazards.Explosion(far + Vector3.up * 0.45f, 4.5f, 90f, 12f);
                for (int i = 0; i < 18; i++) Physics.Simulate(0.02f);
                Shot(eye, far + Vector3.down * 0.5f, "breaking");
                for (int i = 0; i < 150; i++) Physics.Simulate(0.02f);
                Physics.simulationMode = mode;
                Shot(eye, far + Vector3.down * 1.5f, "broken");
                Shot(high, P(inst, mid.x, -1.5f, mid.z + 1.5f), "broken_wide");
                Debug.Log($"[Setup] Capturas de {v.name} (semilla {seed})");
                continue;
            }
            // Desde una esquina de la sala (sobre la repisa / la parte de suelo), mirando al agujero; desde abajo, al techo.
            var corner = v.name.EndsWith("Half") ? P(inst, -1.3f, 1.7f, -1.3f) : P(inst, -1.5f, 1.7f, -1.5f);
            Shot(corner, P(inst, 2.5f, -1.5f, 3f), "top");
            Shot(P(inst, 2f, 3.4f, -1.7f), P(inst, 2f, -2f, 3.5f), "top_wide");
            Shot(P(land, -1.4f, 1.3f, -1.4f), P(land, 2.2f, 4.5f, 2.2f), "below");
            // Cenital sin techo de la sala con agujero.
            var hidden = inst.GetComponentsInChildren<Renderer>().Where(r => r.name.StartsWith("Ceiling")).ToList();
            foreach (var r in hidden) r.enabled = false;
            cam.orthographic = true;
            cam.orthographicSize = 5f;
            cam.transform.SetPositionAndRotation(P(inst, 2f, 20f, 2f), Quaternion.LookRotation(Vector3.down, inst.forward));
            ProjectSetup.Render(cam, System.IO.Path.Combine(dir, $"{v.name}_plan.png"), 900, 900);
            cam.orthographic = false;
            foreach (var r in hidden) r.enabled = true;
            Debug.Log($"[Setup] Capturas de {v.name} (semilla {seed})");
        }

        Object.DestroyImmediate(camGo);
        if (culling != null) culling.cullingEnabled = wasCulling;
        if (fragile != null) fragile.enabled = true;
        builder.Clear();   // sin guardar la escena: solo son fotos
    }
}
