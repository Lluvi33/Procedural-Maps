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
///   - PG_Cage: jaula de suelo (1,4 × 1 × 1,6 m, 120 kg, con física). La pone el PropPlacer (entrada "Cage"), contra la pared.
///   - PG_HangingCage: jaula colgante (1 × 1,5 × 0,8 m, 150 kg) con su cuerda inflamable. La pone HangingCagePlacer.
///   - M_Vine / M_VineBurnt: materiales de las enredaderas (marrón / quemado). Las pone VinePlacer.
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

    static readonly Vector3 FloorCage = new Vector3(1.4f, 1.6f, 1f);
    static readonly Vector3 HangCage = new Vector3(1f, 1.5f, 0.8f);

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
                clearRadius = 0.9f,
                inCorridors = false,
                snapRotation = true,
                wallGap = FloorCage.z / 2f + 0.06f,
                clearBox = new Vector3(FloorCage.x / 2f + 0.05f, FloorCage.y / 2f, FloorCage.z / 2f + 0.05f),
            });
            EditorUtility.SetDirty(props);
        }

        var hang = go.GetComponent<HangingCagePlacer>();
        if (hang == null) hang = go.AddComponent<HangingCagePlacer>();
        hang.cagePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(HangingPath).GetComponent<HangingCage>();
        EditorUtility.SetDirty(hang);

        var vines = go.GetComponent<VinePlacer>();
        if (vines == null) vines = go.AddComponent<VinePlacer>();
        vines.liveMaterial = ProjectSetup.Mat("M_Vine", new Color(0.36f, 0.22f, 0.10f), null);
        vines.burntMaterial = ProjectSetup.Mat("M_VineBurnt", new Color(0.06f, 0.05f, 0.04f), null);
        vines.flamePrefab = TorchSetup.FireFxPrefab();
        EditorUtility.SetDirty(vines);
    }

    // ------------------------------------------------------------------ prefabs

    static bool Exists(string path) => AssetDatabase.LoadMainAssetAtPath(path) != null;

    public static void CreateParts(bool rebuild)
    {
        const string mats = ProjectSetup.Root + "/Materials/";
        if (!rebuild && Exists(CagePath) && Exists(HangingPath) && Exists(mats + "M_Vine.mat") && Exists(mats + "M_VineBurnt.mat")) return;
        if (!AssetDatabase.IsValidFolder(MeshDir)) AssetDatabase.CreateFolder(Parts, "Meshes");
        var iron = ProjectSetup.Mat("M_DoorIron", new Color(0.17f, 0.17f, 0.19f), null);
        var ropeMat = ProjectSetup.Mat("M_Rope", new Color(0.55f, 0.44f, 0.28f), null);
        var vine = ProjectSetup.Mat("M_Vine", new Color(0.36f, 0.22f, 0.10f), null);
        var burnt = ProjectSetup.Mat("M_VineBurnt", new Color(0.06f, 0.05f, 0.04f), null);
        foreach (var m in new[] { vine, burnt })
            if (m.HasProperty("_Cull") && m.GetFloat("_Cull") != 0f) { m.SetFloat("_Cull", 0f); m.doubleSidedGI = true; EditorUtility.SetDirty(m); }   // dos caras
        if (vine.HasProperty("_Smoothness")) vine.SetFloat("_Smoothness", 0.05f);

        if (rebuild || AssetDatabase.LoadAssetAtPath<GameObject>(CagePath) == null) BuildFloorCage(iron);
        if (rebuild || AssetDatabase.LoadAssetAtPath<GameObject>(HangingPath) == null) BuildHangingCage(iron, ropeMat);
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
        rb.mass = 120f;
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
        rb.mass = 150f;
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
}
