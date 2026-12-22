using System.Collections.Generic;
using ProcGen;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// TESTEO (2026-12-16, petición: "lo más básico de la guía + algunos elementos, mínimo código, solo testeo"):
/// - bucle de expedición (<see cref="Expedition"/>: bolsa, objeto del encargo al azar, salida, resumen, volver);
/// - pergaminos de Luz, Revelación y Rayo (assets en Assets/Game/Spells, prefabs PG_Scroll_* los hace LootSetup);
/// - el Cinder (PG_Cinder, variante del golem en naranja con <see cref="CinderTraits"/>);
/// - el registro de partida (<see cref="PlaytestLogger"/> → P-Map/Playtest/).
/// Al compilar y al abrir una escena crea lo que falte y lo añade (sin pisar lo retocado). Menú Tools → ProcGen → 13.
/// </summary>
[InitializeOnLoad]
public static class ExpeditionSetup
{
    const string SpellDir = "Assets/Game/Spells";
    public const string LightPath = SpellDir + "/SP_Light.asset";
    public const string RevealPath = SpellDir + "/SP_Reveal.asset";
    public const string LightningPath = SpellDir + "/SP_Lightning.asset";
    public const string WaterPath = SpellDir + "/SP_Water.asset";
    public const string FreezePath = SpellDir + "/SP_Freeze.asset";
    const string IceMatPath = SpellDir + "/M_SpellIce.mat";
    const string WaterMatPath = SpellDir + "/M_SpellWater.mat";
    const string OrbMatPath = SpellDir + "/M_SpellOrb.mat";
    const string BeamMatPath = SpellDir + "/M_SpellBeam.mat";
    public const string CinderPath = "Assets/Game/Enemies/PG_Cinder.prefab";

    static ExpeditionSetup()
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

    [MenuItem("Tools/ProcGen/13. Expedición de prueba (bucle, pergaminos, Cinder, registro)")]
    public static void Menu()
    {
        ApplyAssets();
        for (int i = 0; i < SceneManager.sceneCount; i++) AutoScene(SceneManager.GetSceneAt(i));
        Debug.Log("[Expedición] Aplicado.");
    }

    public static void ApplyAssets()
    {
        CreateSpells();
        LootSetup.CreateParts(false);   // objetos más grandes y pergaminos nuevos (solo si faltan o son de antes)
        if (AssetDatabase.LoadAssetAtPath<GameObject>(CinderPath) == null) BuildCinder();
    }

    // ------------------------------------------------------------------ pergaminos

    static Material Unlit(string path, Color c)
    {
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m != null) return m;
        m = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
        m.SetColor("_BaseColor", c);
        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    public static void CreateSpells()
    {
        if (!AssetDatabase.IsValidFolder(SpellDir)) AssetDatabase.CreateFolder("Assets/Game", "Spells");
        if (AssetDatabase.LoadAssetAtPath<LightSpell>(LightPath) == null)
        {
            var s = ScriptableObject.CreateInstance<LightSpell>();
            s.displayName = "Luz";
            s.color = new Color(0.8f, 0.9f, 1f);
            s.cooldown = 1f;
            s.orbMaterial = Unlit(OrbMatPath, new Color(1.6f, 1.8f, 2.2f));
            AssetDatabase.CreateAsset(s, LightPath);
        }
        if (AssetDatabase.LoadAssetAtPath<RevealSpell>(RevealPath) == null)
        {
            var s = ScriptableObject.CreateInstance<RevealSpell>();
            s.displayName = "Revelación";
            s.color = new Color(0.95f, 0.85f, 0.3f);
            s.cooldown = 1f;
            AssetDatabase.CreateAsset(s, RevealPath);
        }
        if (AssetDatabase.LoadAssetAtPath<LightningSpell>(LightningPath) == null)
        {
            var s = ScriptableObject.CreateInstance<LightningSpell>();
            s.displayName = "Rayo";
            s.color = new Color(0.5f, 0.7f, 1f);
            s.cooldown = 3f;
            s.beamMaterial = Unlit(BeamMatPath, new Color(1.2f, 1.6f, 2.6f));
            AssetDatabase.CreateAsset(s, LightningPath);
        }
        if (AssetDatabase.LoadAssetAtPath<WaterSpell>(WaterPath) == null)
        {
            var s = ScriptableObject.CreateInstance<WaterSpell>();
            s.displayName = "Agua";
            s.color = new Color(0.25f, 0.55f, 0.95f);
            s.cooldown = 3f;
            s.waterMaterial = Unlit(WaterMatPath, new Color(0.3f, 0.5f, 0.75f));
            // El mismo charco que deja un cántaro.
            var jar = AssetDatabase.LoadAssetAtPath<GameObject>(DungeonMechanicsSetup.WaterJarPath);
            s.puddleMaterial = jar != null && jar.GetComponent<WaterJar>().puddleMaterial != null ? jar.GetComponent<WaterJar>().puddleMaterial : s.waterMaterial;
            AssetDatabase.CreateAsset(s, WaterPath);
        }
        if (AssetDatabase.LoadAssetAtPath<FreezeSpell>(FreezePath) == null)
        {
            var s = ScriptableObject.CreateInstance<FreezeSpell>();
            s.displayName = "Hielo";
            s.color = new Color(0.65f, 0.95f, 1f);
            s.cooldown = 2f;
            s.iceMaterial = Unlit(IceMatPath, new Color(0.6f, 0.85f, 1f));
            AssetDatabase.CreateAsset(s, FreezePath);
        }
        AssetDatabase.SaveAssets();
    }

    // ------------------------------------------------------------------ Cinder

    /// <summary>Variante del golem: naranja, más rápido merodeando, oye algo menos, inmune al fuego y lo prende todo.</summary>
    public static void BuildCinder()
    {
        var golem = AssetDatabase.LoadAssetAtPath<GameObject>(GameplaySetup.GolemPath);
        if (golem == null) { Debug.LogWarning("[Expedición] No hay golem: no se crea el Cinder."); return; }
        var body = ProjectSetup.Mat("M_CinderBody", new Color(0.55f, 0.16f, 0.04f), null);
        TorchSetup.Glow(body, new Color(0.35f, 0.08f, 0.01f));
        var eyes = ProjectSetup.Mat("M_CinderEyes", new Color(1f, 0.9f, 0.4f), null);
        TorchSetup.Glow(eyes, new Color(2.5f, 1.6f, 0.4f));
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(golem);
        inst.name = "PG_Cinder";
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
        ai.wanderSpeed = 2.1f;      // merodea más (va prendiendo cosas)
        ai.chaseSpeed = 4.4f;       // algo más lento persiguiendo que el golem (4,8): el fuego ya castiga
        ai.hearingRadius = 12f;
        ai.attackDamage = 18f;      // + quedas en llamas 3 s
        var hp = inst.GetComponent<Health>();
        hp.max = 100f;
        hp.immuneToFire = true;
        inst.AddComponent<CinderTraits>();
        PrefabUtility.SaveAsPrefabAsset(inst, CinderPath);   // instancia de prefab → se guarda como variante del golem
        Object.DestroyImmediate(inst);
        Debug.Log("[Expedición] Cinder creado (variante del golem).");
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
            Debug.Log($"[Expedición] '{s.name}': {string.Join(", ", notes)}" + (wasDirty ? " (guarda la escena con Ctrl+S)." : "."));
        }
    }

    public static List<string> ApplyScene(MapBuilder b)
    {
        var notes = new List<string>();
        var go = b.gameObject;
        var exp = go.GetComponent<Expedition>();
        if (exp == null) { exp = go.AddComponent<Expedition>(); notes.Add("bucle de expedición"); }
        if (exp.goldMaterial == null)
        {
            exp.goldMaterial = ProjectSetup.Mat("M_LootGold", new Color(0.95f, 0.72f, 0.2f), null);
            exp.woodMaterial = ProjectSetup.Mat("M_ChestWood", new Color(0.4f, 0.25f, 0.13f), null);
            exp.ironMaterial = ProjectSetup.Mat("M_DoorIron", new Color(0.17f, 0.17f, 0.19f), null);
            var glow = ProjectSetup.Mat("M_GuildGlow", new Color(0.3f, 0.6f, 1f), null);
            TorchSetup.Glow(glow, new Color(0.4f, 0.9f, 1.6f));
            exp.glowMaterial = glow;
            EditorUtility.SetDirty(exp);
        }
        if (go.GetComponent<PlaytestLogger>() == null) { go.AddComponent<PlaytestLogger>(); notes.Add("registro de partida (P-Map/Playtest)"); }

        var spawner = go.GetComponent<MonsterSpawner>();
        var cinder = AssetDatabase.LoadAssetAtPath<GameObject>(CinderPath);
        if (spawner != null && spawner.secondPrefab == null && cinder != null)
        {
            spawner.secondPrefab = cinder.GetComponent<MonsterAI>();
            spawner.secondCount = 1;
            EditorUtility.SetDirty(spawner);
            notes.Add("Cinder (F10 lo trae)");
        }

        var bar = b.player != null ? b.player.GetComponentInChildren<SpellBar>(true) : null;
        if (bar != null)
        {
            bool added = false;
            foreach (var path in new[] { LightPath, RevealPath, LightningPath, WaterPath, FreezePath })
            {
                var sp = AssetDatabase.LoadAssetAtPath<Spell>(path);
                if (sp != null && !bar.testScrolls.Contains(sp)) { bar.testScrolls.Add(sp); added = true; }
            }
            if (added) { EditorUtility.SetDirty(bar); notes.Add("F8 da también Luz, Revelación, Rayo, Agua y Hielo"); }
        }
        return notes;
    }
}
