using System.Collections.Generic;
using System.Linq;
using ProcGen;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Suelos frágiles (2026-12-14, petición: "suelos que se rompan al haber una explosión; que parezcan algo normal").
/// Prefab PG_FragileFloor, FragileFloorPlacer en el MapBuilder, test y capturas.
/// </summary>
public static class FragileFloorSetup
{
    public const string PrefabPath = ProjectSetup.Root + "/Prefabs/Parts/PG_FragileFloor.prefab";

    [MenuItem("Tools/ProcGen/6. Suelos frágiles: preparar y probar")]
    public static void SetupAndTestMenu()
    {
        CreateParts(false);
        var scene = EditorSceneManager.OpenScene(ProjectSetup.ScenePath, OpenSceneMode.Single);
        var builder = Object.FindFirstObjectByType<MapBuilder>();
        if (builder == null) { Debug.LogError("[Setup] La escena no tiene MapBuilder."); return; }
        SetupScene(builder);
        EditorSceneManager.SaveScene(scene);
        TestInScene(ProjectSetup.ScenePath);
    }

    public static void CreateParts(bool rebuild)
    {
        if (!rebuild && AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) != null) return;
        var go = new GameObject("PG_FragileFloor");
        var f = go.AddComponent<FragileFloor>();
        f.topMaterial = AssetDatabase.LoadAssetAtPath<Material>(ProjectSetup.Root + "/Materials/M_Floor.mat");
        f.bottomMaterial = AssetDatabase.LoadAssetAtPath<Material>(ProjectSetup.Root + "/Materials/M_Ceiling.mat");
        PrefabUtility.SaveAsPrefabAsset(go, PrefabPath);
        Object.DestroyImmediate(go);
        Debug.Log("[Setup] Suelo frágil: " + PrefabPath);
    }

    public static void SetupScene(MapBuilder builder)
    {
        var placer = builder.GetComponent<FragileFloorPlacer>();
        if (placer == null) placer = builder.gameObject.AddComponent<FragileFloorPlacer>();
        if (placer.prefab == null) placer.prefab = AssetDatabase.LoadAssetAtPath<FragileFloor>(PrefabPath);
        EditorUtility.SetDirty(placer);
    }

    // ------------------------------------------------------------------ test

    public static bool TestInScene(string scenePath)
    {
        EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
        var builder = Object.FindFirstObjectByType<MapBuilder>();
        var placer = builder.GetComponent<FragileFloorPlacer>();
        bool ok = true;
        void Fail(string m) { ok = false; Debug.LogError("[Test] Suelo frágil: " + m); }
        if (placer == null) { Fail("el MapBuilder no tiene FragileFloorPlacer"); return false; }
        var set = builder.moduleSet;
        var shapes = LayoutGenerator.BuildShapes(set, builder.settings.corridorTag);

        // ---- Datos: solo agujeros, determinista y nunca el único camino (también tapando todos los que se pueda).
        int holes = 0, fragile = 0, onlyPath = 0, firstSeed = -1;
        for (int seed = 1; seed <= 300; seed++)
        {
            var l = LayoutGenerator.Generate(shapes, builder.settings, seed, set.version, false);
            int h = l.links.Count(k => k.oneWay);
            holes += h;
            var planned = FragileFloorPlacer.Planned(l, placer.chance);
            if (!planned.SequenceEqual(FragileFloorPlacer.Planned(l, placer.chance))) Fail($"semilla {seed}: no es determinista");
            if (planned.Any(i => !l.links[i].oneWay)) Fail($"semilla {seed}: tapa una conexión que no es un agujero");
            fragile += planned.Count;
            if (planned.Count > 0 && firstSeed < 0) firstSeed = seed;
            var all = FragileFloorPlacer.Planned(l, 1f);
            int full = FragileFloorPlacer.ReachableCount(l, new HashSet<int>());
            if (FragileFloorPlacer.ReachableCount(l, new HashSet<int>(all)) < full) Fail($"semilla {seed}: con los suelos frágiles no se llega a todo");
            onlyPath += h - all.Count;
        }
        if (holes == 0)
        {
            Debug.Log("[Test] Suelo frágil: la escena no genera agujeros (¿un solo piso?), no se prueba en la escena.");
            return ok;
        }
        if (firstSeed < 0) { Fail($"ningún agujero tapado en 300 semillas ({holes} agujeros)"); return false; }

        // ---- En la escena, sin objetos (encima de la losa puede haberlos; que caen con ella lo prueba HoleVariantsSetup).
        var props = builder.GetComponent<PropPlacer>();
        var torches = builder.GetComponent<TorchPlacer>();
        bool propsOn = props != null && props.enabled, torchesOn = torches != null && torches.enabled;
        if (props != null) props.enabled = false;
        if (torches != null) torches.enabled = false;
        builder.Generate(firstSeed);
        Physics.SyncTransforms();
        var plannedScene = FragileFloorPlacer.Planned(builder.CurrentLayout, placer.chance);
        if (placer.Floors.Count != plannedScene.Count) Fail($"puestos {placer.Floors.Count}, planeados {plannedScene.Count}");
        var f = placer.Floors.FirstOrDefault();
        void Restore()
        {
            builder.Clear();
            if (props != null) props.enabled = propsOn;
            if (torches != null) torches.enabled = torchesOn;
        }
        if (f == null) { Fail("no se ha puesto el suelo frágil"); Restore(); return false; }
        var host = f.transform.parent;
        var r = f.Rects[0];
        var center = f.transform.TransformPoint(new Vector3(r.center.x, 0f, r.center.y));
        float topY = f.transform.position.y;
        string info = $"semilla {firstSeed}, {host.name}: {f.Rects.Count} losa(s) {r.width:0.00} × {r.height:0.00} m, grosor {f.Thickness:0.00}, " +
                      $"arriba {(f.TopUsed != null ? f.TopUsed.name : "null")}, abajo {(f.BottomUsed != null ? f.BottomUsed.name : "null")}";
        if (f.Thickness < 0.15f || f.Thickness > 0.8f) Fail("grosor raro: " + f.Thickness);

        // Se ve como el suelo de su sala y como el techo de la de abajo.
        var floorR = host.GetComponentsInChildren<MeshRenderer>().FirstOrDefault(x => x.name.StartsWith("Floor"));
        if (floorR != null && f.TopUsed != floorR.sharedMaterial) Fail($"arriba no usa el material del suelo ({floorR.sharedMaterial.name})");
        var ceilR = f.debrisParent != null ? f.debrisParent.GetComponentsInChildren<MeshRenderer>().FirstOrDefault(x => x.name.StartsWith("Ceiling")) : null;
        if (ceilR != null && f.BottomUsed != ceilR.sharedMaterial) Fail($"abajo no usa el material del techo ({ceilR.sharedMaterial.name})");
        // UV continuas: el punto del borde da la misma UV en la losa que en el suelo de al lado (si no, se vería la junta).
        float uvGap = UvSeam(f, host);
        if (uvGap > 0.02f) Fail($"la textura no sigue la del suelo (salto de {uvGap:0.000} en UV)");

        // Se pisa como suelo, y desde abajo es techo.
        if (!Physics.Raycast(center + Vector3.up, Vector3.down, out var hit, 2f, ~0, QueryTriggerInteraction.Ignore)
            || !hit.collider.transform.IsChildOf(f.transform) || Mathf.Abs(hit.point.y - topY) > 0.02f)
            Fail("no se puede pisar a ras de suelo");
        if (!Physics.Raycast(center + Vector3.down * 2f, Vector3.up, out var below, 2f, ~0, QueryTriggerInteraction.Ignore)
            || !below.collider.transform.IsChildOf(f.transform) || Mathf.Abs(below.point.y - (topY - f.Thickness)) > 0.02f)
            Fail("desde abajo no se ve la losa como techo");
        // Aceite y marcas de antorcha encima y fuera: al romperse se borran solo los de encima.
        var floorMarks = TorchMarks.Get();
        TorchMarks.Stroke mark = null;
        Vector3 outside = f.transform.TransformPoint(new Vector3(r.xMax + 0.3f, 0f, r.center.y));
        if (floorMarks != null)
        {
            mark = floorMarks.Begin();
            for (int i = 0; i <= 40; i++) floorMarks.Add(mark, Vector3.Lerp(center, outside, i / 40f), Vector3.up);
            floorMarks.End(mark);
        }
        var oilPrefab = props != null ? props.entries.Select(e => e.prefab != null ? e.prefab.GetComponent<OilSpill>() : null).FirstOrDefault(x => x != null) : null;
        OilSpill oil = null;
        if (oilPrefab != null)
        {
            oil = Object.Instantiate(oilPrefab);
            oil.Begin(center, 30, 5, true);
            if (oil.CellCount < 50) Fail($"el aceite no corre por la losa ({oil.CellCount} celdas)");
        }

        // No se rompe: espadazo, fuego, explosión floja o lejana.
        Hazards.Hit(f.Intact.GetComponent<Collider>(), new DamageInfo(200f, DamageType.Slash, center, Vector3.down * 50f));
        FireSystem.Burst(center + Vector3.up * 0.3f, 2f);
        Hazards.Explosion(center + Vector3.up * 2.5f, 4.5f, 20f, 12f);
        Hazards.Explosion(center + Vector3.up * 3.3f, 3f, 90f, 12f);
        if (f.IsBroken) Fail("se rompe sin una explosión fuerte cerca");

        // Una pared en medio protege: explosión en la sala de abajo con una losa de por medio.
        var blocker = GameObject.CreatePrimitive(PrimitiveType.Cube);
        blocker.transform.position = center + Vector3.down * (f.Thickness + 0.5f);
        blocker.transform.localScale = new Vector3(4f, 0.1f, 4f);
        Physics.SyncTransforms();
        Hazards.Explosion(center + Vector3.down * (f.Thickness + 1.2f), 4.5f, 90f, 12f);
        if (f.IsBroken) Fail("se rompe a través de una pared");
        Object.DestroyImmediate(blocker);
        Physics.SyncTransforms();

        // Se rompe: barril encima (explosión a 0,45 m).
        int events = 0;
        System.Action<FragileFloor> count = _ => events++;
        FragileFloor.AnyBroken += count;
        Hazards.Explosion(center + Vector3.up * 0.45f, 4.5f, 90f, 12f);
        FragileFloor.AnyBroken -= count;
        if (!f.IsBroken || events != 1) Fail($"una explosión encima no lo rompe (roto {f.IsBroken}, avisos {events})");
        if (f.Intact != null) Fail("la losa sigue ahí");
        if (floorMarks != null)
        {
            int inside = 0, kept = 0;
            for (int i = 0; i < floorMarks.StrokeCount; i++)
                for (int k = 0; k < floorMarks.GetStroke(i).Count; k++)
                {
                    var l = f.transform.InverseTransformPoint(floorMarks.GetStroke(i).Point(k));
                    if (r.Contains(new Vector2(l.x, l.z))) inside++; else kept++;
                }
            if (inside > 0 || kept < 2) Fail($"marcas de antorcha: {inside} puntos flotando sobre el agujero, {kept} conservados fuera");
            floorMarks.Clear();
        }
        if (oil != null)
        {
            int floating = Enumerable.Range(0, oil.CellCount).Count(k =>
            {
                var l = f.transform.InverseTransformPoint(oil.CellPosition(k));
                return !oil.CellBurnt(k) && f.Rects.Any(x => x.Contains(new Vector2(l.x, l.z)));
            });
            if (floating > 0) Fail($"aceite flotando sobre el agujero: {floating} celdas");
            Object.DestroyImmediate(oil.gameObject);
        }
        int pieces = f.Pieces.Count;
        if (pieces < 8) Fail($"pocos trozos: {pieces}");
        int gravel = f.debrisParent != null ? f.debrisParent.GetComponentsInChildren<Transform>().Count(t => t.name == "FloorGravel") : 0;

        // Los trozos caen a la sala de abajo y se quedan en su suelo.
        var simMode = Physics.simulationMode;
        Physics.simulationMode = SimulationMode.Script;
        for (int i = 0; i < 150; i++) Physics.Simulate(0.02f);
        Physics.simulationMode = simMode;
        Physics.SyncTransforms();
        float landingY = topY - ProcGrid.FloorHeight;
        int fell = f.Pieces.Count(p => p != null && p.position.y < topY - 2.5f && p.position.y > landingY - 0.3f);
        if (fell < pieces * 0.9f) Fail($"solo {fell}/{pieces} trozos han caído al suelo de abajo");
        if (Physics.Raycast(center + Vector3.up, Vector3.down, out var after, 6f, ~0, QueryTriggerInteraction.Ignore) && after.point.y > topY - 2f)
            Fail($"el agujero no ha quedado abierto (toca {after.collider.name} a {after.point.y - topY:0.0} m)");

        // Mismo mapa = mismos suelos frágiles; un mapa nuevo quita los de antes.
        var names = placer.Floors.Select(x => x.name).ToList();
        builder.Generate(firstSeed);
        if (!placer.Floors.Select(x => x.name).SequenceEqual(names) || placer.Floors.Any(x => x.IsBroken || !x.IsBuilt)) Fail("al repetir la semilla no sale igual");
        Restore();

        Debug.Log($"[Test] Suelo frágil: {holes} agujeros en 300 mapas, {fragile} tapados (probabilidad {placer.chance:0.##}); " +
                  $"{onlyPath} se quedan abiertos por ser el único camino. {info}; {pieces} trozos + {gravel} piedrecitas, " +
                  $"{fell} en el suelo de abajo a los 3 s " + (ok ? "OK" : "con fallos"));
        return ok;
    }

    /// <summary>Salto de UV en el borde entre la losa y el suelo de alrededor (0 = sigue igual).</summary>
    static float UvSeam(FragileFloor f, Transform host)
    {
        var r = f.Rects[0];
        var edge = f.transform.TransformPoint(new Vector3(r.xMax - 0.005f, 0f, r.center.y));
        var slabMesh = f.Intact.GetComponent<MeshFilter>().sharedMesh;
        var floor = Physics.RaycastAll(edge + f.transform.right * 0.02f + Vector3.up * 0.3f, Vector3.down, 0.5f)
            .Where(h => !h.collider.transform.IsChildOf(f.transform) && h.collider.transform.IsChildOf(host)).OrderBy(h => h.distance).FirstOrDefault();
        if (floor.collider == null) return 0f;
        var mf = floor.collider.GetComponent<MeshFilter>();
        if (mf == null || !mf.sharedMesh.isReadable) return 0f;
        Vector2 Uv(MeshFilter m, Mesh mesh, Vector3 p)
        {
            var v = mesh.vertices; var uv = mesh.uv; var t = mesh.triangles;
            for (int i = 0; i + 2 < t.Length; i += 3)
            {
                Vector3 a = m.transform.TransformPoint(v[t[i]]), b = m.transform.TransformPoint(v[t[i + 1]]), c = m.transform.TransformPoint(v[t[i + 2]]);
                var n = Vector3.Cross(b - a, c - a).normalized;
                if (n.y < 0.95f) continue;
                var map = FragileFloor.UvMap.From(a, b, c, uv[t[i]], uv[t[i + 1]], uv[t[i + 2]]);
                return map.At(p);
            }
            return new Vector2(float.NaN, float.NaN);
        }
        var p0 = new Vector3(edge.x, f.transform.position.y, edge.z);
        var a1 = Uv(f.Intact.GetComponent<MeshFilter>(), slabMesh, p0);
        var a2 = Uv(mf, mf.sharedMesh, p0);
        if (float.IsNaN(a1.x) || float.IsNaN(a2.x)) return 0f;
        return (a1 - a2).magnitude;
    }

    // ------------------------------------------------------------------ capturas

    /// <summary>Línea de comandos (sin -nographics): -executeMethod FragileFloorSetup.BatchCapture -shotDir RUTA</summary>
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
        var placer = builder.GetComponent<FragileFloorPlacer>();
        var shapes = LayoutGenerator.BuildShapes(builder.moduleSet, builder.settings.corridorTag);
        int seed = -1;
        for (int s = 1; s <= 500 && seed < 0; s++)
            if (FragileFloorPlacer.Planned(LayoutGenerator.Generate(shapes, builder.settings, s, builder.moduleSet.version, false), placer.chance).Count > 0) seed = s;
        if (seed < 0) { Debug.LogError("[Setup] Ninguna semilla con suelo frágil"); return; }
        builder.Generate(seed);
        Physics.SyncTransforms();
        var f = placer.Floors[0];
        var r = f.Rects[0];
        var center = f.transform.TransformPoint(new Vector3(r.center.x, 0f, r.center.y));

        var camGo = new GameObject("ShotCam");
        var cam = camGo.AddComponent<Camera>();
        UnityEngine.Rendering.Universal.CameraExtensions.GetUniversalAdditionalCameraData(cam).renderPostProcessing = true;
        cam.fieldOfView = 75f;
        cam.nearClipPlane = 0.05f;
        var culling = builder.GetComponent<MapCulling>();
        bool wasCulling = culling != null && culling.cullingEnabled;
        if (culling != null) culling.cullingEnabled = false;

        // Arriba: de pie en su sala, a 1,5 m del borde, mirando a la losa. Abajo: en la sala de aterrizaje mirando al techo.
        var top = StandPoint(f.transform.parent, center, Mathf.Max(r.width, r.height) / 2f + 1.5f, f.transform.forward) + Vector3.up * 1.65f;
        var landing = f.debrisParent;
        var low = StandPoint(landing, center + Vector3.down * ProcGrid.FloorHeight, 1.4f, f.transform.right) + Vector3.up * 1.2f;
        void Shot(Vector3 from, Vector3 at, string name)
        {
            cam.transform.SetPositionAndRotation(from, Quaternion.LookRotation(at - from));
            ProjectSetup.Render(cam, System.IO.Path.Combine(dir, $"fragile_{seed}_{name}.png"), 1280, 720);
        }
        Shot(top, center, "top_intact");
        Shot(low, center + Vector3.down * f.Thickness, "below_intact");

        var simMode = Physics.simulationMode;
        Physics.simulationMode = SimulationMode.Script;
        Hazards.Explosion(center + Vector3.up * 0.45f, 4.5f, 90f, 12f);
        for (int i = 0; i < 12; i++) Physics.Simulate(0.02f);
        Shot(top, center + Vector3.down * 0.8f, "top_breaking");
        for (int i = 0; i < 150; i++) Physics.Simulate(0.02f);
        Physics.simulationMode = simMode;
        Shot(top, center + Vector3.down * 2f, "top_broken");
        Shot(low, center + Vector3.down * f.Thickness, "below_broken");
        var deb = center + Vector3.down * (ProcGrid.FloorHeight - 0.2f);
        Shot(low + Vector3.up * 0.4f, deb, "below_debris");

        Object.DestroyImmediate(camGo);
        if (culling != null) culling.cullingEnabled = wasCulling;
        builder.Clear();   // sin guardar la escena: solo son fotos
        Debug.Log($"[Setup] Capturas del suelo frágil (semilla {seed}) en {dir}");
    }

    /// <summary>Un punto del suelo del módulo, a 'dist' en horizontal de 'center', con sitio para estar de pie.</summary>
    static Vector3 StandPoint(Transform module, Vector3 center, float dist, Vector3 first)
    {
        for (int k = 0; k < 16; k++)
        {
            var dir = Quaternion.Euler(0f, k * 22.5f, 0f) * first;
            var p = center + dir * dist + Vector3.up * 1.2f;
            if (!Physics.Raycast(p, Vector3.down, out var hit, 2.5f, ~0, QueryTriggerInteraction.Ignore)) continue;
            if (module != null && !hit.collider.transform.IsChildOf(module)) continue;
            if (Physics.CheckCapsule(hit.point + Vector3.up * 0.45f, hit.point + Vector3.up * 1.7f, 0.3f, ~0, QueryTriggerInteraction.Ignore)) continue;
            return hit.point;
        }
        return center + first * dist;
    }
}
