using System.Collections.Generic;
using System.Linq;
using ProcGen;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

/// <summary>
/// Gameplay básico de pruebas (2026-12-16): puertas de 2,6 × 3,2 m (DoorSize), barra con la espada y pergaminos de un solo
/// uso, ruido, el golem (PG_Golem, de Assets/Game/Enemies/golem.fbx) y las lámparas de techo (PG_Chandelier, de
/// Assets/Game/chandelier.fbx). Al compilar y al abrir una escena crea lo que falte y lo añade a la escena (sin pisar lo
/// retocado a mano). Menú Tools → ProcGen → 11.
/// Pruebas: -executeMethod GameplaySetup.BatchTest [-shotDir dir] (en edición; sin -nographics para las capturas) y
/// -executeMethod GameplaySetup.PlayTest (entra en Play y prueba al golem de verdad: merodear, oír, ver, perseguir, golpear,
/// rendirse, objetos que caen, puertas y morir).
/// </summary>
[InitializeOnLoad]
public static class GameplaySetup
{
    const string GolemFbx = "Assets/Game/Enemies/golem.fbx";
    public const string GolemPath = "Assets/Game/Enemies/PG_Golem.prefab";
    const string GolemController = "Assets/Game/Enemies/AC_Golem.controller";
    const string ChandelierFbx = "Assets/Game/chandelier.fbx";
    public const string ChandelierPath = ProjectSetup.Root + "/Prefabs/Parts/PG_Chandelier.prefab";
    /// <summary>Alto del golem (m): pasa por las puertas de 3,2 m.</summary>
    public const float GolemHeight = 2f;   // 2026-12-16 tarde: 2 (antes 2,4: con sus hombros macizos medía 3,2 m de ancho y no cabía por la puerta de 2,6)
    /// <summary>La lámpara mide 5,4 m de alto con su cadena: a 0,6 queda el aro a ~2,8 m del suelo en salas de 4,6.</summary>
    public const float ChandelierScale = 0.6f;
    /// <summary>Luz de la lámpara: intensidad, alcance (2026-12-16 tarde: 4/10, antes 5,5/16: iluminaba toda la sala).</summary>
    public static readonly Vector2 ChandelierLight = new Vector2(4f, 10f);

    static GameplaySetup()
    {
        EditorApplication.update -= PlayTick;
        EditorApplication.update += PlayTick;
        EditorApplication.delayCall += () =>
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || Application.isBatchMode) return;
            if (AssetDatabase.LoadAssetAtPath<ModuleSet>(ProjectSetup.SetPath) == null) return;
            ApplyAssets();
            for (int i = 0; i < SceneManager.sceneCount; i++) AutoScene(SceneManager.GetSceneAt(i));
            EditorSceneManager.sceneOpened -= OnOpened;
            EditorSceneManager.sceneOpened += OnOpened;
        };
    }

    static void OnOpened(Scene s, OpenSceneMode mode) => AutoScene(s);

    [MenuItem("Tools/ProcGen/11. Gameplay básico (puertas, barra, golem, lámparas)")]
    public static void Menu()
    {
        ApplyAssets();
        for (int i = 0; i < SceneManager.sceneCount; i++) AutoScene(SceneManager.GetSceneAt(i));
        Debug.Log("[Gameplay] Aplicado.");
    }

    /// <summary>Módulos y puertas del tamaño nuevo, prefabs del golem y la lámpara, pesos de los pergaminos.</summary>
    public static void ApplyAssets()
    {
        if (DungeonModulesSetup.DoorsOutdated())
        {
            Debug.Log($"[Setup] Puertas más grandes ({DoorSize.Width} × {DoorSize.Height} m): rehaciendo los módulos, el marco y el tapón...");
            ProjectSetup.RebuildDoorParts();
            DungeonModulesSetup.Rebuild();
        }
        else if (ProjectSetup.DoorPartsOutdated()) ProjectSetup.RebuildDoorParts();
        DoorSetup.CreateParts(false);
        if (AssetDatabase.LoadAssetAtPath<GameObject>(GolemPath) == null) BuildGolem();
        else FitGolemHeight();
        if (AssetDatabase.LoadAssetAtPath<GameObject>(ChandelierPath) == null) BuildChandelier();
        ScrollWeights();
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
            Debug.Log($"[Gameplay] '{s.name}': {string.Join(", ", notes)}" + (wasDirty ? " (guarda la escena con Ctrl+S)." : "."));
        }
    }

    /// <summary>Monstruos, lámparas, ruido del jugador y barra nueva en la escena. Devuelve lo que ha cambiado.</summary>
    public static List<string> ApplyScene(MapBuilder b)
    {
        var notes = new List<string>();
        var go = b.gameObject;
        var golem = AssetDatabase.LoadAssetAtPath<GameObject>(GolemPath);
        var spawner = go.GetComponent<MonsterSpawner>();
        if (spawner == null && golem != null) { spawner = go.AddComponent<MonsterSpawner>(); notes.Add("monstruo (golem)"); }
        if (spawner != null && spawner.prefab == null && golem != null) { spawner.prefab = golem.GetComponent<MonsterAI>(); EditorUtility.SetDirty(spawner); }
        var chand = AssetDatabase.LoadAssetAtPath<GameObject>(ChandelierPath);
        var lamps = go.GetComponent<ChandelierPlacer>();
        if (lamps == null && chand != null) { lamps = go.AddComponent<ChandelierPlacer>(); notes.Add("lámparas de techo"); }
        if (lamps != null && lamps.prefab == null && chand != null) { lamps.prefab = chand.GetComponent<Flammable>(); EditorUtility.SetDirty(lamps); }
        if (b.player != null)
        {
            if (b.player.GetComponent<PlayerNoise>() == null && b.player.GetComponent<FirstPersonController>() != null)
            {
                b.player.gameObject.AddComponent<PlayerNoise>();
                notes.Add("ruido del jugador");
            }
            var bar = b.player.GetComponentInChildren<SpellBar>(true);
            if (bar != null && bar.startingSpells.Count > 0 && bar.testScrolls.Count == 0)
            {
                // Los pergaminos se gastan y se encuentran por el mapa: se empieza sin ninguno; F8 da uno de cada.
                bar.testScrolls = new List<Spell>(bar.startingSpells.Where(x => x != null));
                bar.startingSpells.Clear();
                EditorUtility.SetDirty(bar);
                notes.Add("barra: espada + pergaminos (F8 da uno de cada)");
            }
        }
        return notes;
    }

    /// <summary>Pergaminos algo más frecuentes en el botín (ahora se gastan): 8/7 → 14/12.</summary>
    static void ScrollWeights()
    {
        var pool = LootSetup.Pool();
        bool changed = false;
        foreach (var e in pool.entries)
        {
            if (e.prefab == null) continue;
            var path = AssetDatabase.GetAssetPath(e.prefab);
            if (path == LootSetup.ScrollFirePath && e.weight == 8) { e.weight = 14; changed = true; }
            if (path == LootSetup.ScrollPushPath && e.weight == 7) { e.weight = 12; changed = true; }
        }
        if (!changed) return;
        EditorUtility.SetDirty(pool);
        AssetDatabase.SaveAssets();
        Debug.Log("[Setup] Pergaminos más frecuentes en el botín (bola de fuego 14, empujón 12).");
    }

    // ------------------------------------------------------------------ golem

    static Material Mat(string name, Color c, float smooth = 0.2f)
    {
        var m = ProjectSetup.Mat(name, c, null);
        if (m.HasProperty("_Smoothness") && !Mathf.Approximately(m.GetFloat("_Smoothness"), smooth)) { m.SetFloat("_Smoothness", smooth); EditorUtility.SetDirty(m); }
        return m;
    }

    /// <summary>Cambia los materiales que trae dentro un FBX por los nuestros y reimporta si hace falta. Devuelve si cambió algo.</summary>
    static bool Remap(ModelImporter imp, params (string name, Material mat)[] maps)
    {
        bool changed = false;
        var current = imp.GetExternalObjectMap();
        foreach (var (name, mat) in maps)
        {
            var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), name);
            if (current.TryGetValue(id, out var cur) && cur == mat) continue;
            imp.AddRemap(id, mat);
            changed = true;
        }
        return changed;
    }

    public static void BuildGolem()
    {
        var imp = AssetImporter.GetAtPath(GolemFbx) as ModelImporter;
        if (imp == null) { Debug.LogWarning("[Setup] No está " + GolemFbx + ": no hay golem."); return; }
        // Materiales propios: cuerpo de piedra oscura, contorno negro (malla invertida: se dibuja por dentro) y ojos que brillan.
        var body = Mat("M_GolemBody", new Color(0.24f, 0.22f, 0.2f), 0.1f);
        var outline = Mat("M_GolemOutline", new Color(0.02f, 0.02f, 0.02f), 0f);
        if (outline.HasProperty("_Cull") && outline.GetFloat("_Cull") != 1f) { outline.SetFloat("_Cull", 1f); EditorUtility.SetDirty(outline); }
        var eyes = Mat("M_GolemEyes", new Color(1f, 0.8f, 0.55f), 0.5f);
        TorchSetup.Glow(eyes, new Color(1.6f, 0.8f, 0.3f));
        AssetDatabase.SaveAssets();
        bool changed = Remap(imp, ("Black", body), ("Outline", outline), ("White", eyes));
        var clips = imp.clipAnimations.Length > 0 ? imp.clipAnimations : imp.defaultClipAnimations;
        foreach (var c in clips) if (!c.loopTime) { c.loopTime = true; changed = true; }
        if (changed) { imp.clipAnimations = clips; imp.SaveAndReimport(); }
        var clip = AssetDatabase.LoadAllAssetsAtPath(GolemFbx).OfType<AnimationClip>().FirstOrDefault(c => !c.name.StartsWith("__preview"));

        if (AssetDatabase.LoadAssetAtPath<AnimatorController>(GolemController) != null) AssetDatabase.DeleteAsset(GolemController);
        var ctrl = clip != null ? AnimatorController.CreateAnimatorControllerAtPathWithClip(GolemController, clip) : null;

        var go = new GameObject("PG_Golem");
        var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(GolemFbx));
        model.name = "Model";
        model.transform.SetParent(go.transform, false);
        var ico = model.transform.Find("Icosphere");   // esfera de 2 m que viene en el FBX (resto de Blender)
        if (ico != null) ico.gameObject.SetActive(false);
        // Medidas de verdad (mallas en su postura de reposo), a escala 1; luego a 2,4 m de alto con los pies en el suelo.
        var bb = Measure(model);
        float s = GolemHeight / Mathf.Max(0.01f, bb.size.y);
        model.transform.localScale = Vector3.one * s;
        model.transform.localPosition = new Vector3(-bb.center.x * s, -bb.min.y * s, -bb.center.z * s);
        var anim = model.GetComponent<Animator>();
        if (anim == null) anim = model.AddComponent<Animator>();
        anim.runtimeAnimatorController = ctrl;
        anim.applyRootMotion = false;
        anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;

        var agent = go.AddComponent<NavMeshAgent>();
        agent.radius = 0.6f;
        agent.height = GolemHeight;
        agent.speed = 1.6f;
        agent.acceleration = 14f;
        agent.angularSpeed = 300f;
        agent.stoppingDistance = 0.5f;
        agent.obstacleAvoidanceType = ObstacleAvoidanceType.LowQualityObstacleAvoidance;
        var hp = go.AddComponent<Health>();
        hp.max = 120f;
        var rb = go.AddComponent<Rigidbody>();
        rb.isKinematic = true;
        rb.useGravity = false;
        var col = go.AddComponent<CapsuleCollider>();
        col.height = GolemHeight;
        col.center = new Vector3(0f, GolemHeight / 2f, 0f);
        col.radius = Mathf.Clamp(Mathf.Max(bb.size.x, bb.size.z) * s * 0.3f, 0.45f, 0.7f);
        go.AddComponent<MonsterAI>();
        var rig = go.AddComponent<MonsterRig>();
        rig.model = model.transform;
        rig.animator = anim;
        PrefabUtility.SaveAsPrefabAsset(go, GolemPath);
        Object.DestroyImmediate(go);
        Debug.Log($"[Setup] Golem creado: {bb.size.x * s:0.00} × {bb.size.z * s:0.00} × {GolemHeight} m (escala {s:0.000}), clip {(clip != null ? clip.name : "ninguno")}.");
    }

    /// <summary>
    /// Golem ya creado con otra altura: lo escala sin rehacerlo (mismos objetos: el Cinder y el Sentinel son variantes suyas
    /// y siguen funcionando). Modelo, cápsula, agente y altura de los ojos.
    /// </summary>
    static void FitGolemHeight()
    {
        var asset = AssetDatabase.LoadAssetAtPath<GameObject>(GolemPath);
        var cap = asset != null ? asset.GetComponent<CapsuleCollider>() : null;
        if (cap == null || Mathf.Abs(cap.height - GolemHeight) < 0.01f) return;
        float k = GolemHeight / cap.height;
        var root = PrefabUtility.LoadPrefabContents(GolemPath);
        var rig = root.GetComponent<MonsterRig>();
        if (rig != null && rig.model != null) { rig.model.localScale *= k; rig.model.localPosition *= k; }
        var c = root.GetComponent<CapsuleCollider>();
        c.height *= k; c.center *= k; c.radius = Mathf.Max(0.4f, c.radius * k);
        var ag = root.GetComponent<NavMeshAgent>();
        ag.height *= k;
        var ai = root.GetComponent<MonsterAI>();
        ai.eyeHeight *= k;
        PrefabUtility.SaveAsPrefabAsset(root, GolemPath);
        PrefabUtility.UnloadPrefabContents(root);
        Debug.Log($"[Setup] Golem a {GolemHeight} m de alto (×{k:0.00}).");
    }

    /// <summary>Caja de las mallas con esqueleto tal como están (en reposo, fuera de Play), en el espacio del padre del modelo.</summary>
    static Bounds Measure(GameObject model)
    {
        bool any = false;
        var b = new Bounds();
        foreach (var smr in model.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            if (!smr.gameObject.activeInHierarchy) continue;
            var m = new Mesh();
            smr.BakeMesh(m, true);
            // Probado con el golem (2026-12-16): los vértices salen sin la escala del FBX (×41): TransformPoint la pone.
            foreach (var v in m.vertices)
            {
                var w = smr.transform.TransformPoint(v);
                if (!any) { b = new Bounds(w, Vector3.zero); any = true; } else b.Encapsulate(w);
            }
            Object.DestroyImmediate(m);
        }
        if (!any) foreach (var r in model.GetComponentsInChildren<Renderer>()) { if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds); }
        return b;
    }

    // ------------------------------------------------------------------ lámpara

    public static void BuildChandelier()
    {
        var imp = AssetImporter.GetAtPath(ChandelierFbx) as ModelImporter;
        if (imp == null) { Debug.LogWarning("[Setup] No está " + ChandelierFbx + ": no hay lámparas."); return; }
        var metal = Mat("M_ChandelierMetal", new Color(0.3f, 0.23f, 0.13f), 0.45f);
        if (metal.HasProperty("_Metallic") && metal.GetFloat("_Metallic") < 0.5f) { metal.SetFloat("_Metallic", 0.7f); EditorUtility.SetDirty(metal); }
        var candleMat = Mat("M_Candle", new Color(0.93f, 0.88f, 0.75f), 0.3f);
        TorchSetup.Glow(candleMat, new Color(0.06f, 0.045f, 0.02f));
        AssetDatabase.SaveAssets();
        if (Remap(imp, ("Chandelier", metal))) imp.SaveAndReimport();
        var flameMat = TorchSetup.FlameMaterial();

        var go = new GameObject("PG_Chandelier");
        var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(ChandelierFbx));
        model.name = "Model";
        model.transform.SetParent(go.transform, false);
        foreach (var c in model.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
        // Colgada: lo más alto (la cadena) en el pivote, centrada.
        var all = RendererBounds(model);
        float s = ChandelierScale;
        model.transform.localScale = Vector3.one * s;
        model.transform.localPosition = new Vector3(-all.center.x * s, -all.max.y * s, -all.center.z * s);
        var ringR = model.GetComponentsInChildren<Renderer>().FirstOrDefault(r => r.name == "Cylinder017");   // el aro grande
        var ring = ringR != null ? ringR.bounds : new Bounds(new Vector3(0f, -all.size.y * s * 0.55f, 0f), new Vector3(1.6f, 0.1f, 1.6f));
        float top = ring.max.y, radius = Mathf.Min(ring.extents.x, ring.extents.z) * 0.86f;
        foreach (var r in model.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;

        // Velas sobre el aro (entre los brazos) y su llamita; todas encendidas o apagadas a la vez.
        var flames = new GameObject("Flames");
        flames.transform.SetParent(go.transform, false);
        var candleFx = (TorchSetup.RopeFx.path, 0.09f, false);
        for (int i = 0; i < 12; i++)
        {
            float a = (i * 30f + 15f) * Mathf.Deg2Rad;
            var p = new Vector3(Mathf.Cos(a) * radius, top, Mathf.Sin(a) * radius);
            var candle = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            candle.name = "Candle";
            Object.DestroyImmediate(candle.GetComponent<Collider>());
            candle.transform.SetParent(go.transform, false);
            candle.transform.localPosition = p + Vector3.up * 0.08f;
            candle.transform.localScale = new Vector3(0.045f, 0.08f, 0.045f);
            candle.GetComponent<MeshRenderer>().sharedMaterial = candleMat;
            var tip = new GameObject("CandleFlame").transform;
            tip.SetParent(flames.transform, false);
            tip.localPosition = p + Vector3.up * 0.17f;
            if (TorchSetup.AddFx(tip, candleFx) == null)
            {
                var f = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Object.DestroyImmediate(f.GetComponent<Collider>());
                f.transform.SetParent(tip, false);
                f.transform.localPosition = Vector3.up * 0.02f;
                f.transform.localScale = new Vector3(0.025f, 0.05f, 0.025f);
                var mr = f.GetComponent<MeshRenderer>();
                mr.sharedMaterial = flameMat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }
        // Una sola luz para toda la lámpara, algo por debajo del aro.
        var lp = new GameObject("LightPoint").transform;
        lp.SetParent(flames.transform, false);
        lp.localPosition = new Vector3(0f, top - 0.3f, 0f);
        TorchSetup.Flame(lp, flameMat, ChandelierLight.x, ChandelierLight.y, new Vector3(0.001f, 0.001f, 0.001f), 0);
        flames.SetActive(false);

        var fp = new GameObject("FirePoint").transform;
        fp.SetParent(go.transform, false);
        fp.localPosition = new Vector3(0f, top + 0.1f, 0f);
        var fl = go.AddComponent<Flammable>();
        fl.flame = flames;
        fl.firePoint = fp;
        fl.catchRadius = radius + 0.1f;   // disco del aro: la bola de fuego o una antorcha lanzada contra él lo prenden
        fl.canIgnite = true;
        fl.igniteTime = 0.4f;
        fl.spreadsFire = false;
        fl.burnTime = -1f;
        fl.startBurning = false;
        // Collider del aro: lo que se lanza (y la bola de fuego) choca con la lámpara.
        var col = go.AddComponent<BoxCollider>();
        col.center = new Vector3(0f, top - 0.1f, 0f);
        col.size = new Vector3(radius * 2f + 0.2f, 0.3f, radius * 2f + 0.2f);
        PrefabUtility.SaveAsPrefabAsset(go, ChandelierPath);
        Object.DestroyImmediate(go);
        Debug.Log($"[Setup] Lámpara creada: aro de {radius * 2f:0.00} m a {-top:0.00} m del techo, {all.size.y * s:0.00} m de alto.");
    }

    static Bounds RendererBounds(GameObject go)
    {
        bool any = false;
        var b = new Bounds();
        foreach (var r in go.GetComponentsInChildren<Renderer>()) { if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds); }
        return b;
    }

    // ------------------------------------------------------------------ prueba en edición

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
            if (notes.Count > 0) { EditorSceneManager.SaveScene(scene); Debug.Log("[Gameplay] Escena: " + string.Join(", ", notes)); }
            int seed = b.seed;
            ok = Test(b);
            if (dir != null) Capture(b, dir);
            b.Clear();
            b.seed = seed;
            EditorSceneManager.SaveScene(scene);
        }
        catch (System.Exception e) { Debug.LogException(e); ok = false; }
        Debug.Log(ok ? "[Gameplay] BATCH OK" : "[Gameplay] BATCH FALLÓ");
        EditorApplication.Exit(ok ? 0 : 1);
    }

    static bool Test(MapBuilder b)
    {
        bool ok = true;
        void Fail(string m) { ok = false; Debug.LogError("[Test] Gameplay: " + m); }
        void Info(string m) => Debug.Log("[Test] Gameplay: " + m);

        // ---- Puertas.
        if (DungeonModulesSetup.DoorsOutdated()) Fail("los módulos siguen con huecos de otra medida");
        if (ProjectSetup.DoorPartsOutdated()) Fail("el marco de puerta sigue con otra medida");
        var sw = AssetDatabase.LoadAssetAtPath<GameObject>(DoorSetup.SwingPath).GetComponent<SwingDoor>();
        float leaf = sw.leaf.size.x * sw.leaf.transform.localScale.x;
        if (leaf < DoorSize.Width - 0.2f) Fail($"hoja de puerta de {leaf:0.00} m");

        // ---- Mapas: monstruo, lámparas, NavMesh.
        var spawner = b.GetComponent<MonsterSpawner>();
        var lamps = b.GetComponent<ChandelierPlacer>();
        int maps = 0, lit = 0, unlit = 0, monsters = 0, reach = 0;
        foreach (int seed in new[] { 4242, 777, 12345, 99, 2024, 31 })
        {
            b.Generate(seed);
            maps++;
            var layout = b.CurrentLayout;
            int expected = spawner.randomTotal > 0 ? spawner.randomTotal : spawner.count;
            if (spawner.Monsters.Count < expected) Fail($"semilla {seed}: {spawner.Monsters.Count} monstruos");
            foreach (var m in spawner.Monsters)
            {
                monsters++;
                if (!NavMesh.SamplePosition(m.transform.position, out var hit, 0.4f, NavMesh.AllAreas)) Fail($"semilla {seed}: monstruo fuera del NavMesh");
                var path = new NavMeshPath();
                if (NavMesh.CalculatePath(m.transform.position, b.GetSpawnPoint().position, NavMesh.AllAreas, path) && path.status == NavMeshPathStatus.PathComplete) reach++;
                if (b.ModuleIndexAt(m.transform.position + Vector3.up * 0.3f) == 0) Fail($"semilla {seed}: monstruo en la sala inicial");
            }
            foreach (var c in lamps.Chandeliers)
            {
                if (c.IsBurning) lit++; else unlit++;
                int m = b.ModuleIndexAt(c.transform.position + Vector3.down * 3f);
                var size = m >= 0 ? WallSpots.LocalBounds(b.Shapes[layout.modules[m].def]).size : Vector3.zero;
                if (Mathf.Min(size.x, size.z) < lamps.minRoomSide) Fail($"semilla {seed}: lámpara fuera de una sala grande");
                // Suelo del módulo (no lo que haya encima: mesas, jaulas) bajo la lámpara (~2,2 m de alto).
                if (m >= 0 && WallSpots.Floor(c.transform.position + Vector3.down * 2.3f, 4f, b.Instances[m].transform, out var fh)
                    && c.transform.position.y - 2.2f - fh.point.y < 2.2f) Fail($"semilla {seed}: la lámpara queda a menos de 2,2 m del suelo");
            }
        }
        if (reach < monsters) Fail($"solo {reach}/{monsters} monstruos llegan andando a la sala inicial");
        if (lit == 0 || unlit == 0) Fail($"lámparas: {lit} encendidas y {unlit} apagadas (tiene que haber de las dos)");
        Info($"{maps} mapas: {monsters} monstruos (todos llegan a la sala inicial: {reach == monsters}), lámparas {lit} encendidas y {unlit} apagadas");

        // ---- Ruido del jugador: de pie suena, agachado no.
        var lab = new GameObject("GameplayLab");
        try
        {
            var pgo = new GameObject("NoisyPlayer");
            pgo.transform.SetParent(lab.transform);
            pgo.transform.position = new Vector3(3000f, 0f, 3000f);
            pgo.AddComponent<CharacterController>();
            pgo.AddComponent<FirstPersonController>();
            var pn = pgo.AddComponent<PlayerNoise>();
            int steps = 0;
            void Count(Noise.Event e) { if (e.kind == NoiseKind.Step) steps++; }
            Noise.Heard += Count;
            for (int i = 0; i < 50; i++) pn.Tick(0.05f, new Vector3(4f, 0f, 0f), true, false);
            int standing = steps;
            steps = 0;
            for (int i = 0; i < 50; i++) pn.Tick(0.05f, new Vector3(2f, 0f, 0f), true, true);
            int crouched = steps;
            steps = 0;
            for (int i = 0; i < 50; i++) pn.Tick(0.05f, Vector3.zero, true, false);
            int still = steps;
            Noise.Heard -= Count;
            if (standing < 3 || crouched != 0 || still != 0) Fail($"pasos: {standing} de pie en 2,5 s, {crouched} agachado, {still} quieto");
            else Info($"pasos: {standing} de pie en 2,5 s, ninguno agachado ni quieto");
        }
        finally { Object.DestroyImmediate(lab); }

        // ---- Golem: prefab.
        var golem = AssetDatabase.LoadAssetAtPath<GameObject>(GolemPath);
        var anim = golem.GetComponentInChildren<Animator>();
        if (anim == null || anim.runtimeAnimatorController == null) Fail("el golem no tiene animación");
        var gi = (GameObject)PrefabUtility.InstantiatePrefab(golem);
        var rig = gi.GetComponent<MonsterRig>();
        var open = Measure(rig.model.gameObject);
        rig.TuckArms(1f);   // en Play lo hace cada frame: brazos recogidos
        var gb = Measure(rig.model.gameObject);
        Object.DestroyImmediate(gi);
        if (gb.size.y > DoorSize.Height - 0.1f || gb.size.x > DoorSize.Width - 0.1f) Fail($"el golem ({gb.size}; con los brazos abiertos {open.size}) no cabe por las puertas");
        Info($"golem de {gb.size.x:0.00} × {gb.size.z:0.00} × {gb.size.y:0.00} m con los brazos recogidos (abiertos: {open.size.x:0.00} de ancho); puertas de {DoorSize.Width} × {DoorSize.Height} m");
        return ok;
    }

    // ------------------------------------------------------------------ capturas

    static void Capture(MapBuilder b, string dir)
    {
        System.IO.Directory.CreateDirectory(dir);
        b.Generate(4242);
        var camGo = new GameObject("ShotCam");
        var cam = camGo.AddComponent<Camera>();
        UnityEngine.Rendering.Universal.CameraExtensions.GetUniversalAdditionalCameraData(cam).renderPostProcessing = true;
        cam.fieldOfView = 75f;
        cam.nearClipPlane = 0.05f;
        cam.farClipPlane = 120f;
        try
        {
            // El golem de cara, en su sala.
            var mon = b.GetComponent<MonsterSpawner>().Monsters.FirstOrDefault();
            if (mon != null)
            {
                mon.GetComponent<MonsterRig>()?.TuckArms(1f);
                var eye = mon.transform.position + mon.transform.forward * 4f + Vector3.up * 1.6f;
                cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(mon.transform.position + Vector3.up * 1.2f - eye));
                ProjectSetup.Render(cam, System.IO.Path.Combine(dir, "golem.png"), 1600, 900);
                // Una puerta con el golem al lado (tamaño).
                var con = b.Instances.SelectMany(i => i.GetConnectors()).Where(c => c != null && c.type == ConnectorType.Normal)
                    .OrderBy(c => (c.transform.position - mon.transform.position).sqrMagnitude).FirstOrDefault();
                if (con != null)
                {
                    var keep = mon.transform.position;
                    mon.transform.position = con.transform.position + con.transform.right * 0f - con.transform.forward * 1.2f;
                    mon.transform.rotation = Quaternion.LookRotation(-con.transform.forward);
                    var e2 = con.transform.position - con.transform.forward * 6f + Vector3.up * 1.6f;
                    cam.transform.SetPositionAndRotation(e2, Quaternion.LookRotation(con.transform.position + Vector3.up * 1.5f - e2));
                    ProjectSetup.Render(cam, System.IO.Path.Combine(dir, "golem_door.png"), 1600, 900);
                    mon.transform.position = keep;
                }
            }
            // Lámparas: una encendida y una apagada.
            var lamps = b.GetComponent<ChandelierPlacer>().Chandeliers;
            foreach (var on in new[] { true, false })
            {
                var c = lamps.FirstOrDefault(x => x.IsBurning == on);
                if (c == null) continue;
                var below = c.transform.position + Vector3.down * 2.6f;
                var e = below + c.transform.forward * 4.5f + Vector3.down * 1.2f;
                cam.transform.SetPositionAndRotation(e, Quaternion.LookRotation(c.transform.position + Vector3.down * 1.8f - e));
                ProjectSetup.Render(cam, System.IO.Path.Combine(dir, on ? "chandelier_lit.png" : "chandelier_unlit.png"), 1600, 900);
            }
            Debug.Log("[Gameplay] Capturas en " + dir);
        }
        finally { Object.DestroyImmediate(camGo); }
    }

    // ------------------------------------------------------------------ prueba en Play

    const string PlayKey = "GameplaySetup.PlayTest";
    static IEnumerator<float> _routine;
    static float _waitUntil, _deadline;
    static bool _playOk = true;
    static readonly List<string> _playLog = new List<string>();

    /// <summary>-executeMethod GameplaySetup.PlayTest: entra en Play con la escena de pruebas y prueba al golem.</summary>
    public static void PlayTest()
    {
        ApplyAssets();
        var scene = EditorSceneManager.OpenScene(ProjectSetup.ScenePath, OpenSceneMode.Single);
        var b = Object.FindFirstObjectByType<MapBuilder>();
        if (ApplyScene(b).Count > 0) EditorSceneManager.SaveScene(scene);
        SessionState.SetInt(PlayKey, 1);
        EditorApplication.EnterPlaymode();
    }

    static void PlayTick()
    {
        if (SessionState.GetInt(PlayKey, 0) == 0 || !EditorApplication.isPlaying) return;
        if (_routine == null)
        {
            _routine = Scenario();
            _waitUntil = Time.time + 1.5f;   // el mapa se genera al empezar
            _deadline = Time.realtimeSinceStartup + 300f;
            _playOk = true;
            _playLog.Clear();
        }
        bool done = false;
        try
        {
            if (Time.realtimeSinceStartup > _deadline) { PFail("se acabó el tiempo"); done = true; }
            else if (Time.time >= _waitUntil)
            {
                if (_routine.MoveNext()) _waitUntil = Time.time + _routine.Current;
                else done = true;
            }
        }
        catch (System.Exception e) { Debug.LogException(e); _playOk = false; done = true; }
        if (!done) return;
        SessionState.EraseInt(PlayKey);
        Debug.Log("[Test] Golem en Play: " + string.Join("; ", _playLog));
        Debug.Log(_playOk ? "[Gameplay] PLAY OK" : "[Gameplay] PLAY FALLÓ");
        EditorApplication.Exit(_playOk ? 0 : 1);
    }

    static void PFail(string m) { _playOk = false; Debug.LogError("[Test] Golem: " + m); }
    static void PInfo(string m) => _playLog.Add(m);

    static Vector3 PointNear(Vector3 from, float dist, Vector3 to)
    {
        for (int i = 0; i < 36; i++)
        {
            float a = i * 10f * Mathf.Deg2Rad;
            var p = from + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * dist;
            if (!NavMesh.SamplePosition(p, out var hit, 1.5f, NavMesh.AllAreas) || Mathf.Abs(hit.position.y - from.y) > 1f) continue;
            var path = new NavMeshPath();
            if (NavMesh.CalculatePath(from, hit.position, NavMesh.AllAreas, path) && path.status == NavMeshPathStatus.PathComplete) return hit.position;
        }
        return to;
    }

    static IEnumerator<float> Scenario()
    {
        var b = Object.FindFirstObjectByType<MapBuilder>();
        b.Generate(4242);
        yield return 1f;
        var spawner = b.GetComponent<MonsterSpawner>();
        var first = spawner.Monsters.FirstOrDefault();
        if (first == null) { PFail("no hay monstruo"); yield break; }
        // Solo un golem nuevo donde salió el primero: los demás (salen 2 al azar) harían ruido y estorbarían.
        var at = first.transform.position;
        foreach (var other in MonsterAI.All.ToList()) if (other != null) other.gameObject.SetActive(false);
        var mon = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(GolemPath).GetComponent<MonsterAI>(), at, first.transform.rotation, b.MapRoot);
        mon.Place(at);
        mon.Health.invulnerable = true;   // que no lo mate una trampa mientras merodea (pasó en una prueba)
        yield return 0.2f;
        var player = b.player;
        var fpc = player.GetComponent<FirstPersonController>();
        var hp = player.GetComponent<Health>();
        var spawn = b.GetSpawnPoint().position;

        // 1. Merodea.
        var p0 = mon.transform.position;
        yield return 6f;
        float wandered = Vector3.Distance(p0, mon.transform.position);
        if (wandered < 1f) PFail($"no merodea (se ha movido {wandered:0.0} m en 6 s, estado {mon.Current})");
        else PInfo($"merodea ({wandered:0.0} m en 6 s)");

        // 2. Oye un ruido a 10 m y va; uno a 25 m no lo oye.
        var noise = PointNear(mon.transform.position, 10f, mon.transform.position);
        Noise.Emit(noise, 1f, NoiseKind.Other);
        yield return 0.2f;
        if (mon.Current != MonsterAI.State.Investigate) PFail($"no reacciona a un ruido a 10 m (estado {mon.Current})");
        float t = 0f;
        while (t < 10f && Vector3.Distance(mon.transform.position, noise) > 2.5f) { t += 0.25f; yield return 0.25f; }
        if (Vector3.Distance(mon.transform.position, noise) > 2.5f) PFail($"no llega al ruido ({Vector3.Distance(mon.transform.position, noise):0.0} m)");
        else PInfo($"oye un ruido a 10 m y llega en {t:0.0} s");
        t = 0f;
        while (t < 6f && mon.Current != MonsterAI.State.Wander) { t += 0.25f; yield return 0.25f; }
        var far = mon.transform.position + mon.transform.right * 25f;
        Noise.Emit(far, 1f, NoiseKind.Other);
        yield return 0.2f;
        if (mon.Current == MonsterAI.State.Investigate) PFail("oye un ruido a 25 m");

        // 3. Le ve a 2,5 m delante: persigue y golpea.
        var front = mon.transform.position + mon.transform.forward * 2.5f;
        if (NavMesh.SamplePosition(front, out var fh, 1f, NavMesh.AllAreas)) front = fh.position;
        fpc.Teleport(front + Vector3.up * 0.05f);
        float hp0 = hp.Current;
        yield return 0.4f;
        if (mon.Current != MonsterAI.State.Chase && mon.Current != MonsterAI.State.Attack) PFail($"no ve al jugador a 2,5 m delante (estado {mon.Current})");
        t = 0f;
        while (t < 4f && hp.Current >= hp0) { t += 0.2f; yield return 0.2f; }
        if (hp.Current >= hp0) PFail("no golpea al jugador");
        else PInfo($"le ve, le persigue y le golpea en {t:0.0} s (vida {hp0:0} → {hp.Current:0})");

        // 4. Detrás de él, a 2,5 m (fuera del cono) y quieto: no le ve.
        hp.Revive();
        fpc.Teleport(spawn + Vector3.up * 0.05f);
        yield return 4.5f;
        if (mon.Current == MonsterAI.State.Chase || mon.Current == MonsterAI.State.Attack) PFail($"sigue persiguiendo tras perderle de vista 4,5 s (estado {mon.Current})");
        else PInfo($"le pierde de vista y lo deja ({mon.Current})");
        t = 0f;
        while (t < 8f && mon.Current != MonsterAI.State.Wander) { t += 0.25f; yield return 0.25f; }
        var behind = mon.transform.position - mon.transform.forward * 2.5f;
        if (NavMesh.SamplePosition(behind, out var bh, 1f, NavMesh.AllAreas)) behind = bh.position;
        var keepPos = mon.transform.position;
        fpc.Teleport(behind + Vector3.up * 0.05f);
        mon.Agent.isStopped = true;
        yield return 0.3f;
        bool sawBehind = mon.Current == MonsterAI.State.Chase || mon.Current == MonsterAI.State.Attack;
        mon.Agent.isStopped = false;
        if (sawBehind) PFail("ve al jugador a su espalda");

        // 5. Persecución de 10 s como mucho (jugador invulnerable delante): se rinde.
        hp.invulnerable = true;
        fpc.Teleport(spawn + Vector3.up * 0.05f);
        yield return 0.5f;
        front = mon.transform.position + mon.transform.forward * 2f;
        if (NavMesh.SamplePosition(front, out fh, 1f, NavMesh.AllAreas)) front = fh.position;
        fpc.Teleport(front + Vector3.up * 0.05f);
        t = 0f;
        while (t < 2f && mon.Current != MonsterAI.State.Chase && mon.Current != MonsterAI.State.Attack) { t += 0.1f; yield return 0.1f; }
        float chased = 0f;
        while (chased < 13f && mon.Current != MonsterAI.State.GiveUp)
        {
            // Siempre delante de él: que no le pierda de vista.
            if (mon.ChaseTime >= 0f && Vector3.Distance(player.position, mon.transform.position) > 2.5f)
            {
                var f2 = mon.transform.position + mon.transform.forward * 1.6f;
                if (NavMesh.SamplePosition(f2, out var f2h, 1f, NavMesh.AllAreas)) fpc.Teleport(f2h.position + Vector3.up * 0.05f);
            }
            chased += 0.25f;
            yield return 0.25f;
        }
        if (mon.Current != MonsterAI.State.GiveUp) PFail($"no se rinde tras 13 s persiguiendo (estado {mon.Current})");
        else PInfo($"se rinde a los {chased:0.0} s de persecución");
        hp.invulnerable = false;
        hp.Revive();
        fpc.Teleport(spawn + Vector3.up * 0.05f);

        // 6. Un objeto que cae cerca: va a ver.
        t = 0f;
        while (t < 8f && mon.Current != MonsterAI.State.Wander) { t += 0.25f; yield return 0.25f; }
        var drop = PointNear(mon.transform.position, 8f, mon.transform.position);
        var gold = (GameObject)Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(LootSetup.GoldPath), drop + Vector3.up * 2.5f, Quaternion.identity);
        var grb = gold.GetComponent<Rigidbody>();
        grb.isKinematic = true;
        yield return 1.2f;   // el ruido de impacto se arma al segundo
        grb.isKinematic = false;
        t = 0f;
        while (t < 3f && mon.Current != MonsterAI.State.Investigate) { t += 0.1f; yield return 0.1f; }
        if (mon.Current != MonsterAI.State.Investigate || Vector3.Distance(mon.Goal, drop) > 3f) PFail($"no va a ver un objeto que cae a 8 m (estado {mon.Current})");
        else PInfo("oye caer una bolsa de oro a 8 m y va a ver");
        Object.Destroy(gold);

        // 7. Puerta batiente en medio: la abre y pasa.
        var doors = b.GetComponent<DoorPlacer>();
        var door = doors != null ? doors.SwingDoors.FirstOrDefault(d => d != null) : null;
        if (door != null)
        {
            var from = door.transform.position - door.transform.forward * 3f;
            var to = door.transform.position + door.transform.forward * 3f;
            if (NavMesh.SamplePosition(from, out var a1, 1.5f, NavMesh.AllAreas) && NavMesh.SamplePosition(to, out var a2, 1.5f, NavMesh.AllAreas))
            {
                mon.Place(a1.position);
                yield return 0.2f;
                mon.Investigate(a2.position, null);
                t = 0f;
                while (t < 10f && Vector3.Distance(mon.transform.position, a2.position) > 1.2f) { t += 0.25f; yield return 0.25f; }
                if (Vector3.Distance(mon.transform.position, a2.position) > 1.2f) PFail($"no pasa una puerta batiente (queda a {Vector3.Distance(mon.transform.position, a2.position):0.0} m, puerta a {door.Angle:0}°)");
                else PInfo($"pasa una puerta batiente en {t:0.0} s (la deja a {door.Angle:0}°)");
            }
        }

        // 8. Muere.
        mon.Health.invulnerable = false;
        mon.Health.Damage(new DamageInfo(1000f, DamageType.Generic, mon.transform.position, Vector3.zero, player.gameObject));
        yield return 0.5f;
        if (mon.Current != MonsterAI.State.Dead) PFail("no muere");
        else PInfo("muere");
    }
}
