using System.Collections.Generic;
using System.Linq;
using ProcGen;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// Jaulas y enredaderas (2026-12-14):
///   - PG_Cage: jaula de suelo (2 × 1,4 × 2 m, 180 kg, con física). La pone el PropPlacer (entrada "Cage"), contra la pared.
///   - PG_HangingCage: jaula colgante (1,4 × 1,65 × 1,1 m, 220 kg) con su cuerda inflamable. La pone HangingCagePlacer.
///     2026-12-16 (petición: "aumenta el tamaño de las jaulas"): antes 1,4 × 1 × 1,6 y 1 × 0,8 × 1,5 m. Los prefabs con
///     otras medidas se rehacen solos (mismo GUID). La colgante no puede ser más alta: con 0,65 m de cuerda hasta el techo
///     (4,6 m) tiene que quedar a ≥ 2,2 m del suelo y la cuerda diagonal tiene que pasar por encima de su esquina.
///   - M_Vine / M_VineBurnt: materiales de las enredaderas (marrón / quemado). Las pone VinePlacer.
///   - PG_WaterFountain (2026-12-16): fuente de agua de pared, centro del bioma de enredaderas (VinePlacer). M_Water es
///     transparente; el chorro es una malla (Meshes/Fountain_Stream) y salpica con partículas.
/// Al compilar crea lo que falte y, en la escena abierta con un MapBuilder, añade los colocadores (una vez: si luego quitas
/// la entrada "Cage" o uno de los dos colocadores, no vuelve solo).
/// Menú Tools → ProcGen → 9 para rehacerlo todo.
/// </summary>
[InitializeOnLoad]
public static class CageVineSetup
{
    const string Parts = ProjectSetup.Root + "/Prefabs/Parts";
    const string MeshDir = Parts + "/Meshes";
    public const string CagePath = Parts + "/PG_Cage.prefab";
    public const string HangingPath = Parts + "/PG_HangingCage.prefab";
    public const string FountainPath = Parts + "/PG_WaterFountain.prefab";

    // Ancho x, alto y, fondo z.
    public static readonly Vector3 FloorCage = new Vector3(2f, 2f, 1.4f);
    public static readonly Vector3 HangCage = new Vector3(1.4f, 1.65f, 1.1f);
    const float FloorCageMass = 180f, HangCageMass = 220f;

    static CageVineSetup()
    {
        EditorApplication.delayCall += () =>
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (AssetDatabase.LoadAssetAtPath<ModuleSet>(ProjectSetup.SetPath) == null) return;   // proyecto sin preparar
            CreateParts(false);
            for (int i = 0; i < SceneManager.sceneCount; i++) AutoScene(SceneManager.GetSceneAt(i));
            EditorSceneManager.sceneOpened -= OnOpened;
            EditorSceneManager.sceneOpened += OnOpened;
        };
    }

    static void OnOpened(Scene s, OpenSceneMode mode) => AutoScene(s);

    /// <summary>Si la escena tiene un MapBuilder sin jaulas ni enredaderas, se las añade (y la guarda si no tenía cambios sin guardar).</summary>
    static void AutoScene(Scene s)
    {
        if (!s.isLoaded) return;
        foreach (var root in s.GetRootGameObjects())
        {
            var b = root.GetComponentInChildren<MapBuilder>(true);
            if (b == null || !NeedsSetup(b)) continue;
            bool wasDirty = s.isDirty;
            SetupScene(b);
            EditorSceneManager.MarkSceneDirty(s);
            if (!wasDirty && !string.IsNullOrEmpty(s.path)) EditorSceneManager.SaveScene(s);
            Debug.Log($"[Setup] Jaulas y enredaderas añadidas a '{s.name}'" + (wasDirty ? " (guarda la escena con Ctrl+S)." : "."));
        }
    }

    static bool NeedsSetup(MapBuilder b) => b.GetComponent<VinePlacer>() == null && b.GetComponent<HangingCagePlacer>() == null;

    [MenuItem("Tools/ProcGen/9. Jaulas y enredaderas (rehacer prefabs y añadirlas a la escena)")]
    public static void Menu()
    {
        CreateParts(true);
        var b = Object.FindFirstObjectByType<MapBuilder>();
        if (b != null) { SetupScene(b); EditorSceneManager.MarkSceneDirty(b.gameObject.scene); }
        Debug.Log("[Setup] Jaulas y enredaderas listas" + (b != null ? ". Guarda la escena (Ctrl+S)." : " (no hay MapBuilder en la escena)."));
    }

    // ------------------------------------------------------------------ escena

    public static void SetupScene(MapBuilder b)
    {
        var go = b.gameObject;

        var props = go.GetComponent<PropPlacer>();
        if (props != null && !props.entries.Any(e => e.name == "Cage"))
        {
            props.entries.Add(new PropPlacer.Entry
            {
                name = "Cage",
                prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CagePath),
                count = 0,
                perRoom = new Vector2Int(0, 1),   // la mitad de las salas, de media
                oneInStartRoom = false,
                inCorridors = false,
                snapRotation = true,
            });
            EditorUtility.SetDirty(props);
        }
        if (props != null) FitCageEntry(props);

        var hang = go.GetComponent<HangingCagePlacer>();
        if (hang == null) hang = go.AddComponent<HangingCagePlacer>();
        hang.cagePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(HangingPath).GetComponent<HangingCage>();
        EditorUtility.SetDirty(hang);

        var vines = go.GetComponent<VinePlacer>();
        if (vines == null) vines = go.AddComponent<VinePlacer>();
        vines.liveMaterial = ProjectSetup.Mat("M_Vine", new Color(0.36f, 0.22f, 0.10f), null);
        vines.burntMaterial = ProjectSetup.Mat("M_VineBurnt", new Color(0.06f, 0.05f, 0.04f), null);
        vines.flamePrefab = TorchSetup.FireFxPrefab();
        vines.fountainPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(FountainPath);
        EditorUtility.SetDirty(vines);
    }

    /// <summary>Hueco, separación de la pared y radio de la entrada "Cage" según el tamaño de la jaula. Devuelve si cambió algo.</summary>
    public static bool FitCageEntry(PropPlacer props)
    {
        var e = props.entries.FirstOrDefault(x => x.name == "Cage");
        if (e == null) return false;
        var box = new Vector3(FloorCage.x / 2f + 0.05f, FloorCage.y / 2f, FloorCage.z / 2f + 0.05f);
        float gap = FloorCage.z / 2f + 0.06f, radius = FloorCage.x / 2f + 0.2f;
        if (e.clearBox == box && Mathf.Approximately(e.wallGap, gap) && Mathf.Approximately(e.clearRadius, radius)) return false;
        e.clearBox = box;
        e.wallGap = gap;
        e.clearRadius = radius;
        EditorUtility.SetDirty(props);
        return true;
    }

    // ------------------------------------------------------------------ prefabs

    static bool Exists(string path) => AssetDatabase.LoadMainAssetAtPath(path) != null;

    /// <summary>¿Las jaulas ya creadas tienen otras medidas que las de ahora (FloorCage, HangCage)?</summary>
    static bool CagesOutdated()
    {
        var hangGo = AssetDatabase.LoadAssetAtPath<GameObject>(HangingPath);
        var floorGo = AssetDatabase.LoadAssetAtPath<GameObject>(CagePath);
        if (hangGo == null || floorGo == null) return false;   // las que falten se crean igualmente
        var hang = hangGo.GetComponent<HangingCage>();
        var floor = floorGo.GetComponent<BoxCollider>();
        return hang == null || hang.size != HangCage || floor == null || !Mathf.Approximately(floor.size.x, FloorCage.x)
               || !Mathf.Approximately(floor.size.z, FloorCage.z);
    }

    public static void CreateParts(bool rebuild)
    {
        const string mats = ProjectSetup.Root + "/Materials/";
        bool cages = CagesOutdated();
        if (!rebuild && !cages && Exists(CagePath) && Exists(HangingPath) && Exists(FountainPath)
            && Exists(mats + "M_Vine.mat") && Exists(mats + "M_VineBurnt.mat")) return;
        if (!AssetDatabase.IsValidFolder(MeshDir)) AssetDatabase.CreateFolder(Parts, "Meshes");
        var iron = ProjectSetup.Mat("M_DoorIron", new Color(0.17f, 0.17f, 0.19f), null);
        var ropeMat = ProjectSetup.Mat("M_Rope", new Color(0.55f, 0.44f, 0.28f), null);
        var vine = ProjectSetup.Mat("M_Vine", new Color(0.36f, 0.22f, 0.10f), null);
        var burnt = ProjectSetup.Mat("M_VineBurnt", new Color(0.06f, 0.05f, 0.04f), null);
        foreach (var m in new[] { vine, burnt })
            if (m.HasProperty("_Cull") && m.GetFloat("_Cull") != 0f) { m.SetFloat("_Cull", 0f); m.doubleSidedGI = true; EditorUtility.SetDirty(m); }   // dos caras
        if (vine.HasProperty("_Smoothness")) vine.SetFloat("_Smoothness", 0.05f);

        if (rebuild || cages || AssetDatabase.LoadAssetAtPath<GameObject>(CagePath) == null) BuildFloorCage(iron);
        if (rebuild || cages || AssetDatabase.LoadAssetAtPath<GameObject>(HangingPath) == null) BuildHangingCage(iron, ropeMat);
        if (cages) Debug.Log($"[Setup] Jaulas más grandes: de suelo {FloorCage.x} × {FloorCage.z} × {FloorCage.y} m, colgada {HangCage.x} × {HangCage.z} × {HangCage.y} m.");
        if (rebuild || AssetDatabase.LoadAssetAtPath<GameObject>(FountainPath) == null) { BuildFountain(); Debug.Log("[Setup] Fuente de agua creada (PG_WaterFountain)."); }
        AssetDatabase.SaveAssets();
    }

    static void BuildFloorCage(Material iron)
    {
        var s = FloorCage;
        var go = new GameObject("PG_Cage");
        go.AddComponent<MeshFilter>().sharedMesh = BarsMesh("Cage_Floor", s, true, false);
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = iron;
        mr.shadowCastingMode = ShadowCastingMode.On;
        AddPanels(go, s);
        var rb = go.AddComponent<Rigidbody>();
        rb.mass = FloorCageMass;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        PrefabUtility.SaveAsPrefabAsset(go, CagePath);
        Object.DestroyImmediate(go);
    }

    static void BuildHangingCage(Material iron, Material ropeMat)
    {
        var s = HangCage;
        var go = new GameObject("PG_HangingCage");
        var hc = go.AddComponent<HangingCage>();
        hc.size = s;

        var body = new GameObject("Cage");
        body.transform.SetParent(go.transform, false);
        body.AddComponent<MeshFilter>().sharedMesh = BarsMesh("Cage_Hanging", s, true, true);
        var mr = body.AddComponent<MeshRenderer>();
        mr.sharedMaterial = iron;
        mr.shadowCastingMode = ShadowCastingMode.On;
        AddPanels(body, s);
        var rb = body.AddComponent<Rigidbody>();
        rb.mass = HangCageMass;
        rb.isKinematic = true;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        body.AddComponent<CageBody>();
        hc.body = rb;
        hc.hanger = Cylinder(body.transform, "Hanger", ropeMat).transform;

        hc.pulley = Cylinder(go.transform, "Pulley", iron).transform;
        hc.pulley.localScale = new Vector3(0.14f, 0.03f, 0.14f);

        var rope = new GameObject("Rope");
        rope.transform.SetParent(go.transform, false);
        hc.ropeMesh = Cylinder(rope.transform, "RopeMesh", ropeMat).transform;
        var fp = new GameObject("FirePoint").transform;
        fp.SetParent(rope.transform, false);
        var flame = TorchSetup.Flame(fp, TorchSetup.FlameMaterial(), 1.2f, 4f, new Vector3(0.06f, 0.14f, 0.06f), 0, TorchSetup.RopeFx);
        flame.SetActive(false);
        var f = rope.AddComponent<Flammable>();
        f.flame = flame;
        f.firePoint = fp;
        f.igniteTime = 0.5f;
        f.spreadsFire = true;      // prende lo que tenga al lado (una enredadera...)
        f.spreadRadius = 0.35f;
        f.burnTime = 2.5f;         // lo que tarda en romperse la cuerda
        hc.rope = f;

        var cleat = GameObject.CreatePrimitive(PrimitiveType.Cube);
        cleat.name = "Cleat";
        Object.DestroyImmediate(cleat.GetComponent<Collider>());
        cleat.transform.SetParent(go.transform, false);
        cleat.transform.localScale = new Vector3(0.18f, 0.05f, 0.06f);
        cleat.GetComponent<MeshRenderer>().sharedMaterial = iron;
        hc.cleat = cleat.transform;
        hc.tail = Cylinder(go.transform, "Tail", ropeMat).transform;

        PrefabUtility.SaveAsPrefabAsset(go, HangingPath);
        Object.DestroyImmediate(go);
    }

    static GameObject Cylinder(Transform parent, string name, Material mat)
    {
        var c = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        c.name = name;
        Object.DestroyImmediate(c.GetComponent<Collider>());
        c.transform.SetParent(parent, false);
        c.transform.localScale = new Vector3(0.04f, 0.5f, 0.04f);
        var r = c.GetComponent<MeshRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = ShadowCastingMode.Off;
        return c;
    }

    /// <summary>Colliders de la jaula: suelo, techo y cuatro lados finos (pivote en el centro de la base).</summary>
    static void AddPanels(GameObject go, Vector3 s)
    {
        const float t = 0.05f;
        void Box(Vector3 c, Vector3 size) { var b = go.AddComponent<BoxCollider>(); b.center = c; b.size = size; }
        Box(new Vector3(0f, t / 2f, 0f), new Vector3(s.x, t, s.z));
        Box(new Vector3(0f, s.y - t / 2f, 0f), new Vector3(s.x, t, s.z));
        Box(new Vector3(-s.x / 2f + t / 2f, s.y / 2f, 0f), new Vector3(t, s.y, s.z));
        Box(new Vector3(s.x / 2f - t / 2f, s.y / 2f, 0f), new Vector3(t, s.y, s.z));
        Box(new Vector3(0f, s.y / 2f, -s.z / 2f + t / 2f), new Vector3(s.x, s.y, t));
        Box(new Vector3(0f, s.y / 2f, s.z / 2f - t / 2f), new Vector3(s.x, s.y, t));
    }

    /// <summary>
    /// Barrotes de hierro en una sola malla (una llamada de dibujo por jaula): postes, marcos arriba y abajo, travesaño a media
    /// altura, barrotes cada ~14 cm, suelo de chapa y, en la colgante, la argolla de arriba. Se guarda como asset.
    /// </summary>
    static Mesh BarsMesh(string name, Vector3 s, bool floorPlate, bool ring)
    {
        var tmp = GameObject.CreatePrimitive(PrimitiveType.Cube);
        var cube = tmp.GetComponent<MeshFilter>().sharedMesh;
        Object.DestroyImmediate(tmp);
        var parts = new List<CombineInstance>();
        void Bar(Vector3 c, Vector3 size) => parts.Add(new CombineInstance { mesh = cube, transform = Matrix4x4.TRS(c, Quaternion.identity, size) });

        float hx = s.x / 2f, hz = s.z / 2f;
        const float post = 0.06f, bar = 0.025f, beam = 0.05f;
        foreach (float x in new[] { -hx + post / 2f, hx - post / 2f })
            foreach (float z in new[] { -hz + post / 2f, hz - post / 2f })
                Bar(new Vector3(x, s.y / 2f, z), new Vector3(post, s.y, post));
        foreach (float y in new[] { beam / 2f, s.y / 2f, s.y - beam / 2f })
        {
            Bar(new Vector3(0f, y, -hz + beam / 2f), new Vector3(s.x, beam, beam));
            Bar(new Vector3(0f, y, hz - beam / 2f), new Vector3(s.x, beam, beam));
            Bar(new Vector3(-hx + beam / 2f, y, 0f), new Vector3(beam, beam, s.z));
            Bar(new Vector3(hx - beam / 2f, y, 0f), new Vector3(beam, beam, s.z));
        }
        int nx = Mathf.Max(2, Mathf.RoundToInt(s.x / 0.14f)), nz = Mathf.Max(2, Mathf.RoundToInt(s.z / 0.14f));
        for (int i = 1; i < nx; i++)
        {
            float x = -hx + s.x * i / nx;
            Bar(new Vector3(x, s.y / 2f, -hz + beam / 2f), new Vector3(bar, s.y, bar));
            Bar(new Vector3(x, s.y / 2f, hz - beam / 2f), new Vector3(bar, s.y, bar));
        }
        for (int i = 1; i < nz; i++)
        {
            float z = -hz + s.z * i / nz;
            Bar(new Vector3(-hx + beam / 2f, s.y / 2f, z), new Vector3(bar, s.y, bar));
            Bar(new Vector3(hx - beam / 2f, s.y / 2f, z), new Vector3(bar, s.y, bar));
        }
        // Techo de barrotes cruzados.
        for (int i = 1; i < nx; i++) Bar(new Vector3(-hx + s.x * i / nx, s.y - beam / 2f, 0f), new Vector3(bar, bar, s.z));
        if (floorPlate) Bar(new Vector3(0f, 0.015f, 0f), new Vector3(s.x - 0.02f, 0.03f, s.z - 0.02f));
        if (ring)
        {
            Bar(new Vector3(0f, s.y + 0.06f, 0f), new Vector3(0.16f, 0.03f, 0.03f));
            Bar(new Vector3(-0.07f, s.y + 0.03f, 0f), new Vector3(0.03f, 0.08f, 0.03f));
            Bar(new Vector3(0.07f, s.y + 0.03f, 0f), new Vector3(0.03f, 0.08f, 0.03f));
        }

        var mesh = new Mesh { name = name };
        mesh.indexFormat = IndexFormat.UInt32;
        mesh.CombineMeshes(parts.ToArray(), true, true);
        mesh.RecalculateBounds();
        string path = $"{MeshDir}/{name}.asset";
        var old = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (old != null) { EditorUtility.CopySerialized(mesh, old); Object.DestroyImmediate(mesh); return old; }
        AssetDatabase.CreateAsset(mesh, path);
        return mesh;
    }

    // ------------------------------------------------------------------ fuente de agua (2026-12-16)

    const string ParticleMatPath = "Packages/com.unity.render-pipelines.universal/Runtime/Materials/ParticlesUnlit.mat";

    /// <summary>
    /// Fuente de pared low-poly: placa y caño de piedra a 1,9 m, chorro curvo hasta un pilón de 1,3 × 0,8 × 0,5 m (único
    /// collider), mancha húmeda y musgo en la pared, charquito delante y salpicadura. Pivote en el suelo junto a la pared, +Z hacia la sala.
    /// </summary>
    static void BuildFountain()
    {
        var stone = ProjectSetup.Mat("M_FountainStone", new Color(0.42f, 0.42f, 0.40f), null);
        var wet = ProjectSetup.Mat("M_WetStone", new Color(0.13f, 0.14f, 0.13f), null);
        if (wet.HasProperty("_Smoothness") && wet.GetFloat("_Smoothness") < 0.7f) { wet.SetFloat("_Smoothness", 0.8f); EditorUtility.SetDirty(wet); }
        var moss = ProjectSetup.Mat("M_Moss", new Color(0.15f, 0.27f, 0.08f), null);
        var water = WaterMaterial();

        var go = new GameObject("PG_WaterFountain");
        var t = go.transform;
        const float bw = 1.3f, bd = 0.8f, bh = 0.5f, th = 0.08f, waterY = 0.42f;

        // Caño en la pared.
        Box(t, "Plaque", new Vector3(0f, 1.9f, 0.025f), new Vector3(0.8f, 1f, 0.05f), stone);
        Box(t, "Spout", new Vector3(0f, 1.92f, 0.16f), new Vector3(0.34f, 0.3f, 0.22f), stone);
        Box(t, "SpoutTop", new Vector3(0f, 2.1f, 0.14f), new Vector3(0.42f, 0.06f, 0.28f), stone);
        var pipe = Cylinder(t, "Pipe", stone);
        pipe.transform.localPosition = new Vector3(0f, 1.86f, 0.31f);
        pipe.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        pipe.transform.localScale = new Vector3(0.08f, 0.06f, 0.08f);
        pipe.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.On;
        // Mancha húmeda por donde escurre y musgo.
        Box(t, "WetStain", new Vector3(0f, 1.05f, 0.005f), new Vector3(0.6f, 1.2f, 0.01f), wet, false);
        Box(t, "Moss_A", new Vector3(-0.3f, 2.33f, 0.055f), new Vector3(0.3f, 0.16f, 0.012f), moss, false);
        Box(t, "Moss_B", new Vector3(0.36f, 1.55f, 0.055f), new Vector3(0.18f, 0.32f, 0.012f), moss, false);
        Box(t, "Moss_C", new Vector3(-0.42f, bh + 0.012f, bd - 0.05f), new Vector3(0.34f, 0.025f, 0.09f), moss, false);
        Box(t, "Moss_D", new Vector3(0.55f, 0.75f, 0.01f), new Vector3(0.22f, 0.5f, 0.012f), moss, false);

        // Pilón (la pared es su fondo; lleva su propia trasera por si la pared tiene relieve).
        Box(t, "BasinFront", new Vector3(0f, bh / 2f, bd - th / 2f), new Vector3(bw, bh, th), stone);
        Box(t, "BasinLeft", new Vector3(-bw / 2f + th / 2f, bh / 2f, bd / 2f), new Vector3(th, bh, bd), stone);
        Box(t, "BasinRight", new Vector3(bw / 2f - th / 2f, bh / 2f, bd / 2f), new Vector3(th, bh, bd), stone);
        Box(t, "BasinBack", new Vector3(0f, bh / 2f, th / 2f), new Vector3(bw, bh, th), stone);
        Box(t, "BasinBottom", new Vector3(0f, 0.06f, bd / 2f), new Vector3(bw, 0.12f, bd), stone);
        var surface = Box(t, "Water", new Vector3(0f, waterY, bd / 2f), new Vector3(bw - 2f * th, 0.01f, bd - 2f * th), water, false);

        // Chorro: parábola desde la boca del caño hasta el agua del pilón.
        var mouth = new Vector3(0f, 1.86f, 0.37f);
        const float speed = 0.5f, g = 9.81f;
        float fall = Mathf.Sqrt(2f * (mouth.y - waterY) / g);
        var stream = new GameObject("Stream");
        stream.transform.SetParent(t, false);
        stream.AddComponent<MeshFilter>().sharedMesh = StreamMesh(mouth, speed, fall, g);
        var smr = stream.AddComponent<MeshRenderer>();
        smr.sharedMaterial = water;
        smr.shadowCastingMode = ShadowCastingMode.Off;
        var land = mouth + new Vector3(0f, -(mouth.y - waterY), speed * fall);

        // Charquito delante (agua que rebosa).
        var puddle = Cylinder(t, "Puddle", water);
        puddle.transform.localPosition = new Vector3(0.18f, 0.003f, bd + 0.22f);
        puddle.transform.localScale = new Vector3(0.9f, 0.002f, 0.45f);

        // Salpicadura donde cae.
        var pmat = AssetDatabase.LoadAssetAtPath<Material>(ParticleMatPath);
        if (pmat != null)
        {
            var sp = new GameObject("Splash");
            sp.transform.SetParent(t, false);
            sp.transform.localPosition = land + Vector3.up * 0.01f;
            sp.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);   // el cono mira hacia arriba
            var ps = sp.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.5f, 1.1f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.015f, 0.04f);
            main.startColor = new Color(0.85f, 0.93f, 1f, 0.7f);
            main.gravityModifier = 1f;
            main.maxParticles = 60;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            var em = ps.emission;
            em.rateOverTime = 40f;
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Cone;
            sh.angle = 35f;
            sh.radius = 0.03f;
            var pr = sp.GetComponent<ParticleSystemRenderer>();
            pr.sharedMaterial = pmat;
            pr.shadowCastingMode = ShadowCastingMode.Off;
            pr.receiveShadows = false;
        }

        var col = go.AddComponent<BoxCollider>();
        col.center = new Vector3(0f, bh / 2f, bd / 2f);
        col.size = new Vector3(bw, bh, bd);
        var wf = go.AddComponent<WaterFountain>();
        wf.stream = smr;
        wf.surface = surface.GetComponent<MeshRenderer>();
        PrefabUtility.SaveAsPrefabAsset(go, FountainPath);
        Object.DestroyImmediate(go);
    }

    static GameObject Box(Transform parent, string name, Vector3 pos, Vector3 size, Material mat, bool shadows = true)
    {
        var c = GameObject.CreatePrimitive(PrimitiveType.Cube);
        c.name = name;
        Object.DestroyImmediate(c.GetComponent<Collider>());
        c.transform.SetParent(parent, false);
        c.transform.localPosition = pos;
        c.transform.localScale = size;
        var r = c.GetComponent<MeshRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
        return c;
    }

    /// <summary>Agua: URP Lit transparente, muy lisa y con un brillo propio muy tenue (con poca luz se sigue viendo).</summary>
    static Material WaterMaterial()
    {
        string path = ProjectSetup.Root + "/Materials/M_Water.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m != null) return m;
        m = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
        m.SetColor("_BaseColor", new Color(0.55f, 0.75f, 0.85f, 0.55f));
        m.SetFloat("_Smoothness", 0.92f);
        m.SetFloat("_Surface", 1f);   // transparente
        m.SetFloat("_Blend", 0f);     // alfa
        m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
        m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_ZWrite", 0f);
        m.SetOverrideTag("RenderType", "Transparent");
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.renderQueue = (int)RenderQueue.Transparent;
        m.SetShaderPassEnabled("ShadowCaster", false);
        m.SetShaderPassEnabled("DepthOnly", false);
        m.EnableKeyword("_EMISSION");
        m.SetColor("_EmissionColor", new Color(0.02f, 0.05f, 0.06f));
        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;   // si no, URP quita _EMISSION al importarlo
        AssetDatabase.CreateAsset(m, path);
        AssetDatabase.SaveAssetIfDirty(m);
        return m;
    }

    /// <summary>
    /// Chorro: dos cintas cruzadas (una de frente, otra de lado) que siguen la parábola, más finas abajo, con las dos caras.
    /// V de la textura = metros desde la boca / largo (0 arriba, 1 abajo). Se guarda como asset.
    /// </summary>
    static Mesh StreamMesh(Vector3 mouth, float speed, float fall, float g)
    {
        const int N = 12;
        var pts = new Vector3[N + 1];
        for (int i = 0; i <= N; i++)
        {
            float tt = fall * i / N;
            pts[i] = mouth + new Vector3(0f, -0.5f * g * tt * tt, speed * tt);
        }
        var len = new float[N + 1];
        for (int i = 1; i <= N; i++) len[i] = len[i - 1] + Vector3.Distance(pts[i - 1], pts[i]);
        var v = new List<Vector3>();
        var nrm = new List<Vector3>();
        var uv = new List<Vector2>();
        var tris = new List<int>();
        for (int ribbon = 0; ribbon < 2; ribbon++)
            for (int face = 0; face < 2; face++)
            {
                int start = v.Count;
                for (int i = 0; i <= N; i++)
                {
                    var tan = (pts[Mathf.Min(N, i + 1)] - pts[Mathf.Max(0, i - 1)]).normalized;
                    var side = ribbon == 0 ? Vector3.right : Vector3.Cross(tan, Vector3.right).normalized;
                    var normal = ribbon == 0 ? Vector3.Cross(Vector3.right, tan).normalized : Vector3.right;
                    if (face == 1) normal = -normal;
                    float w = Mathf.Lerp(0.075f, 0.045f, i / (float)N) / 2f;
                    float vv = len[i] / len[N];
                    v.Add(pts[i] - side * w); nrm.Add(normal); uv.Add(new Vector2(0f, vv));
                    v.Add(pts[i] + side * w); nrm.Add(normal); uv.Add(new Vector2(1f, vv));
                }
                for (int i = 0; i < N; i++)
                {
                    int a = start + i * 2, b = a + 1, c = a + 2, d = a + 3;
                    // Unity dibuja la cara en la que los vértices van en sentido horario: la de la normal.
                    if (face == 0) { tris.Add(a); tris.Add(b); tris.Add(c); tris.Add(b); tris.Add(d); tris.Add(c); }
                    else { tris.Add(a); tris.Add(c); tris.Add(b); tris.Add(b); tris.Add(c); tris.Add(d); }
                }
            }
        var mesh = new Mesh { name = "Fountain_Stream" };
        mesh.SetVertices(v);
        mesh.SetNormals(nrm);
        mesh.SetUVs(0, uv);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateBounds();
        string path = $"{MeshDir}/Fountain_Stream.asset";
        var old = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (old != null) { EditorUtility.CopySerialized(mesh, old); Object.DestroyImmediate(mesh); return old; }
        AssetDatabase.CreateAsset(mesh, path);
        return mesh;
    }
}
