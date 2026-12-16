using System.Collections.Generic;
using System.Linq;
using ProcGen;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Mecanismos de la mazmorra (2026-12-16): placas de presión con pinchos / dardos / chorro de fuego, palancas, jaulas con
/// botín, agua contra fuego (cántaro PG_WaterJar + fuentes), madera que arde, Mimic y Sentinel (PG_Sentinel, variante del
/// golem). Al compilar y al abrir una escena crea lo que falte y lo añade (sin pisar lo retocado). Menú Tools → ProcGen → 14.
/// </summary>
[InitializeOnLoad]
public static class DungeonMechanicsSetup
{
    public const string WaterJarPath = "Assets/ProcGen/Prefabs/Parts/PG_WaterJar.prefab";
    public const string SentinelPath = "Assets/Game/Enemies/PG_Sentinel.prefab";

    static DungeonMechanicsSetup()
    {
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

    [MenuItem("Tools/ProcGen/14. Mecanismos de la mazmorra (trampas, agua, madera, Mimic, Sentinel)")]
    public static void Menu()
    {
        ApplyAssets();
        for (int i = 0; i < SceneManager.sceneCount; i++) AutoScene(SceneManager.GetSceneAt(i));
        Debug.Log("[Mecanismos] Aplicado.");
    }

    public static void ApplyAssets()
    {
        if (AssetDatabase.LoadAssetAtPath<GameObject>(WaterJarPath) == null) BuildWaterJar();
        if (AssetDatabase.LoadAssetAtPath<GameObject>(SentinelPath) == null) BuildSentinel();
    }

    static Material Mat(string name, Color c, float smooth = 0.2f)
    {
        var m = ProjectSetup.Mat(name, c, null);
        if (m.HasProperty("_Smoothness") && !Mathf.Approximately(m.GetFloat("_Smoothness"), smooth)) { m.SetFloat("_Smoothness", smooth); EditorUtility.SetDirty(m); }
        return m;
    }

    // ------------------------------------------------------------------ cántaro de agua

    static void BuildWaterJar()
    {
        var clay = Mat("M_WaterJar", new Color(0.32f, 0.45f, 0.62f), 0.35f);
        var band = Mat("M_WaterJarBand", new Color(0.85f, 0.85f, 0.8f));
        var puddle = Mat("M_WaterPuddle", new Color(0.08f, 0.13f, 0.18f), 0.95f);
        var go = new GameObject("PG_WaterJar");
        Part(go.transform, PrimitiveType.Sphere, new Vector3(0f, 0.27f, 0f), new Vector3(0.42f, 0.5f, 0.42f), clay);
        Part(go.transform, PrimitiveType.Cylinder, new Vector3(0f, 0.34f, 0f), new Vector3(0.43f, 0.015f, 0.43f), band);
        Part(go.transform, PrimitiveType.Cylinder, new Vector3(0f, 0.56f, 0f), new Vector3(0.16f, 0.06f, 0.16f), clay);
        Part(go.transform, PrimitiveType.Cylinder, new Vector3(0f, 0.62f, 0f), new Vector3(0.22f, 0.015f, 0.22f), clay);
        var col = go.AddComponent<CapsuleCollider>();
        col.direction = 1;
        col.center = new Vector3(0f, 0.31f, 0f);
        col.height = 0.62f;
        col.radius = 0.2f;
        var rb = go.AddComponent<Rigidbody>();
        rb.mass = 5f;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        go.AddComponent<Health>().max = 5f;
        go.AddComponent<Grabbable>();
        go.AddComponent<WaterJar>().puddleMaterial = puddle;
        PrefabUtility.SaveAsPrefabAsset(go, WaterJarPath);
        Object.DestroyImmediate(go);
        AssetDatabase.SaveAssets();
        Debug.Log("[Mecanismos] Cántaro de agua creado.");
    }

    static void Part(Transform parent, PrimitiveType type, Vector3 pos, Vector3 scale, Material mat)
    {
        var p = GameObject.CreatePrimitive(type);
        Object.DestroyImmediate(p.GetComponent<Collider>());
        p.transform.SetParent(parent, false);
        p.transform.localPosition = pos;
        p.transform.localScale = scale;
        p.GetComponent<MeshRenderer>().sharedMaterial = mat;
    }

    // ------------------------------------------------------------------ Sentinel

    static void BuildSentinel()
    {
        var golem = AssetDatabase.LoadAssetAtPath<GameObject>(GameplaySetup.GolemPath);
        if (golem == null) { Debug.LogWarning("[Mecanismos] No hay golem: no se crea el Sentinel."); return; }
        var body = Mat("M_SentinelBody", new Color(0.46f, 0.48f, 0.52f), 0.6f);
        var eyes = Mat("M_SentinelEyes", new Color(0.6f, 0.1f, 0.08f), 0.5f);
        TorchSetup.Glow(eyes, new Color(0.9f, 0.08f, 0.04f));
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(golem);
        inst.name = "PG_Sentinel";
        foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
        {
            var mats = r.sharedMaterials;
            bool changed = false;
            for (int i = 0; i < mats.Length; i++)
            {
                if (mats[i] == null) continue;
                if (mats[i].name == "M_GolemBody") { mats[i] = body; changed = true; }
                else if (mats[i].name == "M_GolemEyes") { mats[i] = eyes; changed = true; }
            }
            if (changed) r.sharedMaterials = mats;
        }
        var ai = inst.GetComponent<MonsterAI>();
        ai.visionRange = 10f;       // mira a lo lejos (es una armadura quieta)
        ai.visionAngle = 160f;
        ai.wanderSpeed = 2.4f;
        ai.investigateSpeed = 4.5f;
        ai.chaseSpeed = 6.5f;       // si no le miras, corre más que tú (7 corriendo)
        ai.maxChaseTime = 30f;
        ai.loseSightTime = 6f;
        ai.attackDamage = 35f;
        inst.GetComponent<Health>().max = 200f;
        inst.AddComponent<SentinelTraits>();
        PrefabUtility.SaveAsPrefabAsset(inst, SentinelPath);
        Object.DestroyImmediate(inst);
        Debug.Log("[Mecanismos] Sentinel creado (variante del golem).");
    }

    // ------------------------------------------------------------------ escena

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
            Debug.Log($"[Mecanismos] '{s.name}': {string.Join(", ", notes)}" + (wasDirty ? " (guarda la escena con Ctrl+S)." : "."));
        }
    }

    public static List<string> ApplyScene(MapBuilder b)
    {
        var notes = new List<string>();
        var go = b.gameObject;
        var dm = go.GetComponent<DungeonMechanics>();
        if (dm == null) { dm = go.AddComponent<DungeonMechanics>(); notes.Add("trampas, agua, madera y Mimics"); }
        if (dm.plateStone == null)
        {
            dm.plateStone = Mat("M_PlateStone", new Color(0.5f, 0.47f, 0.42f), 0.1f);
            dm.holes = Mat("M_TrapHoles", new Color(0.03f, 0.03f, 0.03f), 0f);
            dm.iron = ProjectSetup.Mat("M_DoorIron", new Color(0.17f, 0.17f, 0.19f), null);
            dm.wood = ProjectSetup.Mat("M_ChestWood", new Color(0.4f, 0.25f, 0.13f), null);
            dm.dart = Mat("M_Dart", new Color(0.3f, 0.25f, 0.2f));
            dm.charred = Mat("M_Charred", new Color(0.07f, 0.06f, 0.05f), 0f);
            dm.teeth = Mat("M_MimicTeeth", new Color(0.92f, 0.9f, 0.8f), 0.4f);
            dm.tongue = Mat("M_MimicTongue", new Color(0.6f, 0.08f, 0.12f), 0.6f);
            dm.fireFx = AssetDatabase.LoadAssetAtPath<GameObject>(TorchSetup.FireFxPath);
            dm.pool = LootSetup.Pool();
            EditorUtility.SetDirty(dm);
        }

        // Cántaros de agua: como las vasijas de aceite (copia de su entrada), menos.
        var props = go.GetComponent<PropPlacer>();
        var jar = AssetDatabase.LoadAssetAtPath<GameObject>(WaterJarPath);
        if (props != null && jar != null && !props.entries.Any(e => e.prefab == jar))
        {
            var oil = props.entries.FirstOrDefault(e => e.prefab != null && e.prefab.GetComponent<OilJar>() != null);
            var entry = oil != null ? JsonUtility.FromJson<PropPlacer.Entry>(JsonUtility.ToJson(oil)) : new PropPlacer.Entry { slot = SlotType.OilJar, clearRadius = 0.3f };
            entry.name = "WaterJar";
            entry.prefab = jar;
            entry.count = 4;
            entry.oneInStartRoom = true;
            entry.attractsOil = 0f;
            props.entries.Add(entry);
            EditorUtility.SetDirty(props);
            notes.Add("cántaros de agua (4 + 1 en la sala inicial)");
        }

        var spawner = go.GetComponent<MonsterSpawner>();
        var sentinel = AssetDatabase.LoadAssetAtPath<GameObject>(SentinelPath);
        if (spawner != null && sentinel != null && !spawner.extraPrefabs.Any(p => p != null && p.gameObject == sentinel))
        {
            spawner.extraPrefabs.Add(sentinel.GetComponent<MonsterAI>());
            EditorUtility.SetDirty(spawner);
            notes.Add("Sentinel (F11 lo trae)");
        }
        return notes;
    }
}
