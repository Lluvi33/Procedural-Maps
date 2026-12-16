using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using ProcGen;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Debug = UnityEngine.Debug;

/// <summary>
/// Ajustes de prueba del 2026-12-16 (petición del usuario antes del gameplay básico; temporales, para probar):
/// jaulas más grandes y colgadas más a menudo en salas cuyo suelo se hunde, objetos más grandes + corona, espada y báculo,
/// más botín (cofres 40 %, mesas 35 %, botín suelto), bioma de enredaderas con fuentes de agua, menos oscuridad y braseros
/// que alumbran más, agacharse con Ctrl y vasijas con el doble de aceite que vierten más tiempo.
/// Al compilar (y al abrir una escena) pasa los prefabs y la escena a los valores nuevos, solo donde siguen con los de antes
/// (lo retocado a mano no se toca). Cada cambio vive en su sitio (CageVineSetup, LootSetup, TorchSetup, HazardSetup y los
/// valores por defecto de los scripts); aquí solo se llama a todo y se prueba:
///   -batchmode -executeMethod TestTweaksSetup.BatchTest [-shotDir dir]   (sin -nographics para las capturas)
/// </summary>
[InitializeOnLoad]
public static class TestTweaksSetup
{
    static TestTweaksSetup()
    {
        EditorApplication.delayCall += () =>
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || Application.isBatchMode) return;
            if (AssetDatabase.LoadAssetAtPath<ModuleSet>(ProjectSetup.SetPath) == null) return;   // proyecto sin preparar
            ApplyAssets();
            for (int i = 0; i < SceneManager.sceneCount; i++) AutoScene(SceneManager.GetSceneAt(i));
            EditorSceneManager.sceneOpened -= OnOpened;
            EditorSceneManager.sceneOpened += OnOpened;
        };
    }

    static void OnOpened(Scene s, OpenSceneMode mode) => AutoScene(s);

    [MenuItem("Tools/ProcGen/10. Ajustes de prueba 16-12 (aplicar a prefabs y escena)")]
    public static void Menu()
    {
        ApplyAssets();
        for (int i = 0; i < SceneManager.sceneCount; i++) AutoScene(SceneManager.GetSceneAt(i));
        Debug.Log("[Ajustes] Aplicados.");
    }

    /// <summary>Prefabs: jaulas, fuente, objetos de botín, luces de los fuegos y vasija.</summary>
    public static void ApplyAssets()
    {
        CageVineSetup.CreateParts(false);
        LootSetup.CreateParts(false);
        if (TorchSetup.LightsNeedUpgrade()) TorchSetup.UpgradeFlames();
        HazardSetup.UpgradeJar();
    }

    static void AutoScene(Scene s)
    {
        if (!s.isLoaded) return;
        foreach (var root in s.GetRootGameObjects())
        {
            var b = root.GetComponentInChildren<MapBuilder>(true);
            if (b == null) continue;
            bool wasDirty = s.isDirty;
            var notes = ApplyScene(b);
            if (notes.Count == 0) continue;
            EditorSceneManager.MarkSceneDirty(s);
            if (!wasDirty && !string.IsNullOrEmpty(s.path)) EditorSceneManager.SaveScene(s);
            Debug.Log($"[Ajustes] '{s.name}': {string.Join(", ", notes)}" + (wasDirty ? " (guarda la escena con Ctrl+S)." : "."));
        }
    }

    /// <summary>Valores de la escena que siguen con los de antes → los de ahora. Devuelve lo que ha cambiado.</summary>
    public static List<string> ApplyScene(MapBuilder b)
    {
        var notes = new List<string>();
        void Set<T>(T comp, bool cond, System.Action change, string note) where T : Object
        {
            if (comp == null || !cond) return;
            change();
            EditorUtility.SetDirty(comp);
            notes.Add(note);
        }
        var light = b.GetComponent<TorchOnlyLighting>();
        Set(light, light != null && Mathf.Approximately(light.baseLight, 0.05f), () => light.baseLight = 0.12f, "luz base 0,05 → 0,12");
        var cull = b.GetComponent<MapCulling>();
        Set(cull, cull != null && Mathf.Approximately(cull.fogStartFraction, 0.35f), () => cull.fogStartFraction = 0.5f, "niebla desde el 50 %");
        var hang = b.GetComponent<HangingCagePlacer>();
        if (hang != null)
        {
            Set(hang, Mathf.Approximately(hang.fragileRoomChance, 0.6f), () => hang.fragileRoomChance = 0.9f, "jaulas en salas que se hunden 60 → 90 %");
            Set(hang, Mathf.Approximately(hang.ropeToCeiling, 0.7f), () => hang.ropeToCeiling = 0.65f, "cuerda hasta el techo 0,65");
            Set(hang, Mathf.Approximately(hang.wallMargin, 1.3f), () => hang.wallMargin = 1.5f, "jaula colgada a 1,5 m de las paredes");
        }
        var vines = b.GetComponent<VinePlacer>();
        Set(vines, vines != null && vines.fountainPrefab == null && AssetDatabase.LoadAssetAtPath<GameObject>(CageVineSetup.FountainPath) != null,
            () => vines.fountainPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(CageVineSetup.FountainPath), "fuentes de agua y bioma de enredaderas");
        var props = b.GetComponent<PropPlacer>();
        if (props != null)
        {
            if (CageVineSetup.FitCageEntry(props)) notes.Add("hueco de la jaula de suelo");
            if (LootSetup.AddLooseLoot(props)) notes.Add("botín suelto");
        }
        return notes;
    }

    // ------------------------------------------------------------------ prueba

    public static void BatchTest()
    {
        bool ok;
        string dir = null;
        var args = System.Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length - 1; i++) if (args[i] == "-shotDir") dir = args[i + 1];
        try
        {
            ApplyAssets();
            var scene = EditorSceneManager.OpenScene(ProjectSetup.ScenePath, OpenSceneMode.Single);
            var b = Object.FindFirstObjectByType<MapBuilder>();
            var notes = ApplyScene(b);
            if (notes.Count > 0) { EditorSceneManager.SaveScene(scene); Debug.Log("[Ajustes] Escena: " + string.Join(", ", notes)); }
            int seed = b.seed;
            ok = Test(b);
            if (dir != null) Capture(b, dir);
            b.Clear();
            b.seed = seed;
            EditorSceneManager.SaveScene(scene);
        }
        catch (System.Exception e) { Debug.LogException(e); ok = false; }
        Debug.Log(ok ? "[Ajustes] BATCH OK" : "[Ajustes] BATCH FALLÓ");
        EditorApplication.Exit(ok ? 0 : 1);
    }

    static bool Test(MapBuilder b)
    {
        bool ok = true;
        void Fail(string m) { ok = false; Debug.LogError("[Test] Ajustes: " + m); }
        void Info(string m) => Debug.Log("[Test] Ajustes: " + m);

        // ---- Prefabs y valores.
        var hangPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(CageVineSetup.HangingPath).GetComponent<HangingCage>();
        if (hangPrefab.size != CageVineSetup.HangCage) Fail($"jaula colgada de {hangPrefab.size}");
        var floorCol = AssetDatabase.LoadAssetAtPath<GameObject>(CageVineSetup.CagePath).GetComponent<BoxCollider>();
        if (!Mathf.Approximately(floorCol.size.x, CageVineSetup.FloorCage.x)) Fail($"jaula de suelo de {floorCol.size}");
        var fountain = AssetDatabase.LoadAssetAtPath<GameObject>(CageVineSetup.FountainPath);
        if (fountain == null || fountain.GetComponent<WaterFountain>() == null || fountain.GetComponent<BoxCollider>() == null) Fail("falta la fuente de agua");
        var pool = LootSetup.Pool();
        foreach (var p in new[] { LootSetup.CrownPath, LootSetup.SwordPath, LootSetup.StaffPath })
        {
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(p);
            if (go == null || go.GetComponent<LootItem>() == null) Fail("falta " + p);
            else if (!pool.entries.Any(e => e.prefab == go)) Fail("no está en la tabla de botín: " + go.name);
        }
        var chestPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(LootSetup.ChestPath).GetComponent<LootChest>();
        float sword = LootPool.Length(AssetDatabase.LoadAssetAtPath<GameObject>(LootSetup.SwordPath));
        float staff = LootPool.Length(AssetDatabase.LoadAssetAtPath<GameObject>(LootSetup.StaffPath));
        if (sword > chestPrefab.maxItemLength || staff <= chestPrefab.maxItemLength) Fail($"espada {sword} / báculo {staff} con cofre de {chestPrefab.maxItemLength}");
        float gold = LootPool.Length(AssetDatabase.LoadAssetAtPath<GameObject>(LootSetup.GoldPath));
        if (gold < 0.25f) Fail($"la bolsa de oro sigue pequeña ({gold} m)");
        var jar = AssetDatabase.LoadAssetAtPath<GameObject>(HazardSetup.JarPath).GetComponent<OilJar>();
        if (jar.spillLength != 100) Fail($"vasija con {jar.spillLength} de aceite");
        var brazier = AssetDatabase.LoadAssetAtPath<GameObject>(TorchSetup.BrazierPath).GetComponentInChildren<TorchFlame>(true);
        if (brazier == null || !Mathf.Approximately(brazier.flameLight.range, TorchSetup.BrazierLight.y)) Fail("luz del brasero sin cambiar");
        if (!Mathf.Approximately(b.GetComponent<TorchOnlyLighting>().baseLight, 0.12f)) Fail("luz base sin cambiar");

        // ---- Mapas.
        var vines = b.GetComponent<VinePlacer>();
        var hang = b.GetComponent<HangingCagePlacer>();
        var props = b.GetComponent<PropPlacer>();
        int maps = 0, fountains = 0, sourceVines = 0, nearVines = 0, nearMods = 0, farVines = 0, farMods = 0, totalVines = 0;
        int fragileRooms = 0, fragileWithCage = 0, cages = 0, loose = 0, looseItems = 0, chestsFull = 0, staffInChest = 0;
        long worstMs = 0, totalMs = 0;
        var kinds = new Dictionary<string, int>();
        foreach (int seed in new[] { 4242, 777, 12345, 99, 2024, 31, 5150, 8080 })
        {
            var sw = Stopwatch.StartNew();
            b.Generate(seed);
            sw.Stop();
            maps++;
            totalMs += sw.ElapsedMilliseconds;
            worstMs = System.Math.Max(worstMs, sw.ElapsedMilliseconds);
            var layout = b.CurrentLayout;
            if (vines.FountainModules.Count == 0) Fail($"semilla {seed}: ninguna fuente");
            fountains += vines.FountainModules.Count;
            totalVines += vines.Vines.Count;
            for (int m = 0; m < layout.modules.Count; m++)
            {
                float d = vines.Density[m];
                if (vines.FountainModules.Contains(m)) sourceVines += vines.BiomeVines[m];
                else if (d >= 0.5f) { nearVines += vines.BiomeVines[m]; nearMods++; }
                else if (d > 0f) { farVines += vines.BiomeVines[m]; farMods++; }
            }
            foreach (int m in vines.FountainModules)
            {
                if (!b.Shapes[layout.modules[m].def].def.HasTag("Room")) Fail($"semilla {seed}: fuente fuera de una sala");
                if (vines.BiomeVines[m] < 10) Fail($"semilla {seed}: sala de la fuente con solo {vines.BiomeVines[m]} enredaderas");
            }
            // Fuentes: no estorban a las puertas.
            foreach (var f in vines.Fountains)
            {
                int m = b.ModuleIndexAt(f.transform.position + Vector3.up * 0.2f + f.transform.forward * 0.4f);
                if (m >= 0 && WalkCheck.NearDoor(PropPlacer.DoorZones(b, m), f.transform.position + f.transform.forward * 0.4f, 0.6f))
                    Fail($"semilla {seed}: fuente junto a una puerta");
            }
            // Jaulas colgadas en salas que se hunden.
            for (int m = 1; m < layout.modules.Count; m++)
            {
                var inst = b.Instances[m];
                bool fragile = inst.GetComponentsInChildren<HoleArea>().Any(h => !h.ceiling) && b.Shapes[layout.modules[m].def].connectors.Any(c => c.type == ConnectorType.DropDown && c.fragileFloor);
                if (!fragile) continue;
                fragileRooms++;
                if (hang.Cages.Any(c => c != null && c.transform.IsChildOf(inst.transform))) fragileWithCage++;
            }
            cages += hang.Cages.Count;
            // Botín suelto y contenido de los cofres.
            foreach (var spot in props.Get("Loot").Select(g => g.GetComponent<LootSpot>()))
            {
                loose++;
                if (spot.Item != null) { looseItems++; kinds[spot.Item.name] = kinds.TryGetValue(spot.Item.name, out int k) ? k + 1 : 1; }
            }
            foreach (var c in props.Get("Chest").Select(g => g.GetComponent<LootChest>()))
            {
                if (c.Content == null) continue;
                chestsFull++;
                kinds[c.Content.name] = kinds.TryGetValue(c.Content.name, out int k) ? k + 1 : 1;
                if (LootPool.Length(c.Content) > c.maxItemLength) staffInChest++;
            }
            foreach (var t in props.Get("Table").Select(g => g.GetComponent<LootTable>()))
                if (t.Item != null) kinds[t.Item.name] = kinds.TryGetValue(t.Item.name, out int k) ? k + 1 : 1;
        }
        if (loose == 0 || looseItems < loose) Fail($"botín suelto: {looseItems} objetos en {loose} sitios");
        if (staffInChest > 0) Fail($"{staffInChest} cofres con algo que no cabe");
        if (nearMods > 0 && farMods > 0 && nearVines / (float)nearMods <= farVines / (float)farMods) Fail("el bioma no baja al alejarse de la fuente");
        if (fragileRooms > 0 && fragileWithCage < fragileRooms * 0.6f) Fail($"jaula en solo {fragileWithCage}/{fragileRooms} salas que se hunden");
        Info($"{maps} mapas en {totalMs / maps} ms de media (el peor {worstMs}): {fountains} fuentes, {totalVines} enredaderas " +
             $"({sourceVines} en salas con fuente, {nearVines} en {nearMods} módulos cercanos, {farVines} en {farMods} lejanos); " +
             $"jaulas colgadas {cages}, en {fragileWithCage}/{fragileRooms} salas que se hunden; botín suelto {looseItems}/{loose}; cofres con algo {chestsFull}; " +
             string.Join(", ", kinds.OrderByDescending(k => k.Value).Select(k => $"{k.Value} {k.Key.Replace("PG_Loot_", "").Replace("PG_Scroll_", "pergamino ")}")));

        // Lo que tardan fuentes y enredaderas (otra vez sobre el mismo mapa).
        b.Generate(4242);
        var swv = Stopwatch.StartNew();
        vines.Place(b);
        swv.Stop();
        Info($"semilla 4242: fuentes y enredaderas en {swv.ElapsedMilliseconds} ms ({vines.Vines.Count} enredaderas, {vines.Vines.Sum(v => v.NodeCount)} nudos)");

        // Determinista.
        b.Generate(777);
        string Snap() => string.Join("|", vines.Vines.Select(v => v.transform.position.ToString("F3") + v.NodeCount))
                         + string.Join("|", vines.Fountains.Select(f => f.transform.position.ToString("F3")))
                         + string.Join("|", props.Get("Loot").Select(g => g.transform.position.ToString("F3") + (g.GetComponent<LootSpot>().Item?.name ?? "-")));
        var s1 = Snap();
        b.Generate(777);
        if (Snap() != s1) Fail("enredaderas, fuentes o botín suelto no deterministas");

        // ---- Agacharse (suelo de prueba lejos del mapa).
        var lab = new GameObject("TweaksLab");
        try
        {
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.SetParent(lab.transform);
            floor.transform.SetPositionAndRotation(new Vector3(3000f, -0.5f, 3000f), Quaternion.identity);
            floor.transform.localScale = new Vector3(30f, 1f, 30f);
            var pgo = new GameObject("CrouchTester");
            pgo.transform.SetParent(lab.transform);
            pgo.transform.position = new Vector3(3000f, 0.01f, 3000f);
            var cc = pgo.AddComponent<CharacterController>();
            cc.height = 1.8f; cc.radius = 0.35f; cc.center = new Vector3(0f, 0.9f, 0f);
            var fpc = pgo.AddComponent<FirstPersonController>();
            Physics.SyncTransforms();
            fpc.UpdateCrouch(true, 1f);
            if (!fpc.IsCrouching || Mathf.Abs(cc.height - fpc.crouchHeight) > 0.01f || Mathf.Abs(cc.center.y - fpc.crouchHeight / 2f) > 0.01f)
                Fail($"agachado: alto {cc.height}, centro {cc.center.y}");
            if (Mathf.Abs(fpc.CrouchDrop - (1.8f - fpc.crouchHeight)) > 0.01f) Fail($"la cámara baja {fpc.CrouchDrop}");
            fpc.UpdateCrouch(false, 1f);
            if (fpc.IsCrouching || Mathf.Abs(cc.height - 1.8f) > 0.01f) Fail($"no se levanta (alto {cc.height})");
            // Techo bajo encima: se agacha, suelta Ctrl y sigue agachado; sin techo, se levanta.
            fpc.UpdateCrouch(true, 1f);
            var low = GameObject.CreatePrimitive(PrimitiveType.Cube);
            low.transform.SetParent(lab.transform);
            low.transform.SetPositionAndRotation(new Vector3(3000f, 1.35f + 0.1f, 3000f), Quaternion.identity);
            low.transform.localScale = new Vector3(2f, 0.2f, 2f);
            Physics.SyncTransforms();
            fpc.UpdateCrouch(false, 1f);
            if (!fpc.IsCrouching || cc.height > fpc.crouchHeight + 0.01f) Fail("se levanta con un techo a 1,35 m");
            Object.DestroyImmediate(low);
            Physics.SyncTransforms();
            fpc.UpdateCrouch(false, 1f);
            if (fpc.IsCrouching || cc.height < 1.79f) Fail("no se levanta al quitar el techo");
            else Info($"agacharse: {fpc.crouchHeight} m de alto (la cabeza baja {1.8f - fpc.crouchHeight:0.00}), no se levanta bajo un techo bajo");

            // ---- Vasija: doble de charco y más tiempo vertiendo.
            var spillPrefab = jar.spillPrefab;
            // En el mismo sitio, uno después de otro (lejos del mapa hay puntos donde el aceite se queda encerrado con
            // cualquier cantidad: el ruido de Perlin pierde precisión a 3 km; en el mapa no pasa).
            var at = new Vector3(2996f, 0.3f, 2996f);
            var smallSpill = OilJar.SpillAt(spillPrefab, at, 45, false, lab.transform);
            float smallArea = smallSpill.WetArea;
            Object.DestroyImmediate(smallSpill.gameObject);
            var big = OilJar.SpillAt(spillPrefab, at, jar.spillLength, false, lab.transform);
            float ratio = big.WetArea / Mathf.Max(0.01f, smallArea);
            if (ratio < 1.9f) Fail($"el charco de la vasija solo es {ratio:0.0} veces el de antes ({big.WetArea:0.0} / {smallArea:0.0} m²)");
            var oldPour = OilJar.PourRequest;
            OilJar.PourRequest = (x, p, a) => true;   // sin derramar: solo cuenta el tiempo
            float TimeToEmpty(float angle)
            {
                var fresh = (GameObject)PrefabUtility.InstantiatePrefab(jar.gameObject, lab.transform);
                fresh.transform.rotation = Quaternion.Euler(angle, 0f, 0f);
                var fj = fresh.GetComponent<OilJar>();
                float t = 0f;
                while (t < 120f && fj.Pour(0.05f) > 0f) t += 0.05f;
                Object.DestroyImmediate(fresh);
                return t;
            }
            float tipped = TimeToEmpty(90f), upside = TimeToEmpty(180f);
            OilJar.PourRequest = oldPour;
            if (tipped < 15f || upside < 10f) Fail($"vierte poco tiempo: tumbada {tipped:0} s, boca abajo {upside:0} s");
            Info($"vasija: charco de {big.WetArea:0.0} m² (antes {smallArea:0.0}, ×{ratio:0.0}); vierte {tipped:0} s tumbada y {upside:0} s boca abajo");
        }
        finally { Object.DestroyImmediate(lab); }
        return ok;
    }

    // ------------------------------------------------------------------ capturas

    /// <summary>Sala de la fuente (con la luz del editor y con la del juego), y los objetos y jaulas nuevos en fila.</summary>
    static void Capture(MapBuilder b, string dir)
    {
        System.IO.Directory.CreateDirectory(dir);
        var vines = b.GetComponent<VinePlacer>();
        int seed = 4242;
        b.Generate(seed);
        foreach (var w in Object.FindObjectsByType<WaterFountain>(FindObjectsSortMode.None)) w.Refresh(0.37f);
        var camGo = new GameObject("ShotCam");
        var cam = camGo.AddComponent<Camera>();
        UnityEngine.Rendering.Universal.CameraExtensions.GetUniversalAdditionalCameraData(cam).renderPostProcessing = true;
        cam.fieldOfView = 75f;
        cam.nearClipPlane = 0.05f;
        cam.farClipPlane = 120f;
        try
        {
            if (vines.Fountains.Count > 0)
            {
                var f = vines.Fountains[0].transform;
                // Desde la pared de enfrente, mirando a la fuente y algo hacia arriba (techo).
                float back = Physics.Raycast(f.position + Vector3.up * 1.6f + f.forward * 0.9f, f.forward, out var hit, 20f) ? hit.distance + 0.9f - 0.5f : 5f;
                var eye = f.position + Vector3.up * 1.6f + f.forward * back;
                cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(f.position + Vector3.up * 1.9f - eye));
                ProjectSetup.Render(cam, System.IO.Path.Combine(dir, $"biome_{seed}_editor_light.png"), 1600, 900);
                cam.transform.rotation = Quaternion.LookRotation((f.position + Vector3.up * 1.2f - eye).normalized + Vector3.up * 0.6f);
                ProjectSetup.Render(cam, System.IO.Path.Combine(dir, $"biome_{seed}_ceiling.png"), 1600, 900);
                var close = f.position + f.forward * 2.2f + f.right * 0.8f + Vector3.up * 1.5f;
                cam.transform.SetPositionAndRotation(close, Quaternion.LookRotation(f.position + Vector3.up * 1.1f - close));
                ProjectSetup.Render(cam, System.IO.Path.Combine(dir, $"biome_{seed}_fountain.png"), 1600, 900);
            }
            // Objetos nuevos y jaulas en fila sobre un suelo aparte.
            var lab = new GameObject("TweaksShotLab");
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.SetParent(lab.transform);
            floor.transform.SetPositionAndRotation(new Vector3(3000f, -0.5f, 3000f), Quaternion.identity);
            floor.transform.localScale = new Vector3(20f, 1f, 20f);
            var paths = new[] { LootSetup.GoldPath, LootSetup.GemPath, LootSetup.PotionPath, LootSetup.ScrollFirePath, LootSetup.CrownPath, LootSetup.SwordPath, LootSetup.StaffPath };
            const float x0 = 2998f;
            float x = x0;
            foreach (var p in paths)
            {
                var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(p), lab.transform);
                float len = LootPool.Length(go);
                x += len / 2f + 0.15f;
                go.transform.SetPositionAndRotation(new Vector3(x, 0f, 3000f), Quaternion.Euler(0f, len > 0.5f ? 0f : 20f, 0f));
                x += len / 2f;
                foreach (var rb in go.GetComponentsInChildren<Rigidbody>()) rb.isKinematic = true;
            }
            float mid = (x0 + x) / 2f;
            var chest = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(LootSetup.ChestPath), lab.transform);
            chest.transform.position = new Vector3(mid - 1.6f, 0f, 3001.3f);
            var cage = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(CageVineSetup.CagePath), lab.transform);
            cage.transform.position = new Vector3(mid + 1.4f, 0f, 3002.2f);
            var eye2 = new Vector3(mid, 1.5f, 2997.3f);
            cam.transform.SetPositionAndRotation(eye2, Quaternion.LookRotation(new Vector3(mid, 0.35f, 3000.6f) - eye2));
            ProjectSetup.Render(cam, System.IO.Path.Combine(dir, "items_new.png"), 1600, 900);
            Object.DestroyImmediate(lab);

            // Con la luz del juego (solo fuegos + luz base) y una antorcha en la mano: la sala de la fuente, la inicial y un brasero.
            var oldAmbient = RenderSettings.ambientLight;
            var oldMode = RenderSettings.ambientMode;
            var oldRefl = RenderSettings.reflectionIntensity;
            var turnedOff = new List<Light>();
            var tol = b.GetComponent<TorchOnlyLighting>();
            try
            {
                TorchOnlyLighting.StripModuleLights(b);
                foreach (var l in Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                    if (l.enabled && !TorchOnlyLighting.IsTorchLight(l) && !l.transform.IsChildOf(b.MapRoot)) { l.enabled = false; turnedOff.Add(l); }
                tol.ApplyEnvironment();
                var hand = new GameObject("HandLight").AddComponent<Light>();
                hand.transform.SetParent(cam.transform, false);
                hand.transform.localPosition = new Vector3(0.35f, -0.25f, 0.5f);
                hand.type = LightType.Point;
                hand.color = new Color(1f, 0.62f, 0.3f);
                hand.intensity = TorchSetup.HandLight.x;
                hand.range = TorchSetup.HandLight.y;
                hand.shadows = LightShadows.Soft;
                if (vines.Fountains.Count > 0)
                {
                    var f = vines.Fountains[0].transform;
                    float back = Physics.Raycast(f.position + Vector3.up * 1.6f + f.forward * 0.9f, f.forward, out var hit, 20f) ? hit.distance + 0.9f - 0.5f : 5f;
                    var eye = f.position + Vector3.up * 1.6f + f.forward * back;
                    cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(f.position + Vector3.up * 1.4f - eye));
                    ProjectSetup.Render(cam, System.IO.Path.Combine(dir, $"biome_{seed}_game_light.png"), 1600, 900);
                }
                var sp = b.GetSpawnPoint();
                cam.transform.SetPositionAndRotation(sp.position + Vector3.up * 1.6f, Quaternion.Euler(5f, 200f, 0f));
                ProjectSetup.Render(cam, System.IO.Path.Combine(dir, $"start_{seed}_game_light.png"), 1600, 900);
                var br = b.MapRoot.GetComponentInChildren<TippingBrazier>();
                if (br != null)
                {
                    hand.enabled = false;
                    var bp = br.transform.position;
                    int m = b.ModuleIndexAt(bp + Vector3.up * 0.2f);
                    var c = m >= 0 ? b.Instances[m].transform.TransformPoint(WallSpots.LocalBounds(b.Shapes[b.CurrentLayout.modules[m].def]).center) : bp + Vector3.forward;
                    var away = new Vector3(bp.x - c.x, 0f, bp.z - c.z);
                    away = away.sqrMagnitude > 0.01f ? away.normalized : Vector3.forward;
                    // Desde el otro lado de la sala, mirando al brasero.
                    float dist = Physics.Raycast(bp + Vector3.up * 1.6f, -away, out var wh, 30f) ? Mathf.Max(2f, wh.distance - 0.4f) : 6f;
                    var eye = bp + Vector3.up * 1.6f - away * dist;
                    cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(bp + Vector3.up * 0.6f - eye));
                    ProjectSetup.Render(cam, System.IO.Path.Combine(dir, $"brazier_{seed}_game_light.png"), 1600, 900);
                }
            }
            finally
            {
                foreach (var l in turnedOff) if (l != null) l.enabled = true;
                RenderSettings.ambientLight = oldAmbient;
                RenderSettings.ambientMode = oldMode;
                RenderSettings.reflectionIntensity = oldRefl;
            }
            Debug.Log("[Ajustes] Capturas en " + dir);
        }
        finally { Object.DestroyImmediate(camGo); }
    }
}
