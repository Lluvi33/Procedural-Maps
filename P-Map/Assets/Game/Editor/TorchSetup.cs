using System.Linq;
using ProcGen;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>Prefabs de antorcha (pared y mano) y su test. Las antorchas son atrezo, no módulos.</summary>
public static class TorchSetup
{
    public const string WallPath = "Assets/ProcGen/Prefabs/Parts/PG_WallTorch.prefab";
    public const string HandPath = "Assets/ProcGen/Prefabs/Parts/PG_HandTorch.prefab";
    static readonly Color FlameLightColor = new Color(1f, 0.62f, 0.3f);

    /// <summary>Crea los prefabs si no existen (o siempre, con rebuild = true).</summary>
    public static void CreateParts(bool rebuild)
    {
        if (!rebuild && AssetDatabase.LoadAssetAtPath<GameObject>(WallPath) != null && AssetDatabase.LoadAssetAtPath<GameObject>(HandPath) != null)
            return;

        var wood = ProjectSetup.Mat("M_TorchWood", new Color(0.36f, 0.22f, 0.12f), null);
        var metal = ProjectSetup.Mat("M_TorchMetal", new Color(0.16f, 0.16f, 0.17f), null);
        // Brillo propio muy tenue: con luz ambiente negra, las antorchas apagadas se tienen que poder encontrar.
        Glow(wood, new Color(0.10f, 0.055f, 0.025f));
        Glow(metal, new Color(0.05f, 0.045f, 0.04f));
        var flameMat = FlameMaterial();

        // ---- Antorcha de pared: pivote en la superficie de la pared, +Z hacia fuera.
        var wall = new GameObject("PG_WallTorch");
        Part(wall.transform, PrimitiveType.Cube, "Plate", new Vector3(0f, 0f, 0.015f), new Vector3(0.10f, 0.16f, 0.03f), Vector3.zero, metal);
        Part(wall.transform, PrimitiveType.Cube, "Arm", new Vector3(0f, -0.03f, 0.09f), new Vector3(0.035f, 0.035f, 0.14f), Vector3.zero, metal);
        var tilt = new GameObject("Tilt").transform;
        tilt.SetParent(wall.transform, false);
        tilt.localPosition = new Vector3(0f, -0.03f, 0.16f);
        tilt.localRotation = Quaternion.Euler(30f, 0f, 0f);   // inclinada hacia fuera de la pared
        Part(tilt, PrimitiveType.Cylinder, "Stick", new Vector3(0f, 0.12f, 0f), new Vector3(0.045f, 0.2f, 0.045f), Vector3.zero, wood);
        Part(tilt, PrimitiveType.Cylinder, "Cup", new Vector3(0f, 0.33f, 0f), new Vector3(0.08f, 0.04f, 0.08f), Vector3.zero, metal);
        var wallPoint = new GameObject("FlamePoint").transform;
        wallPoint.SetParent(tilt, false);
        wallPoint.localPosition = new Vector3(0f, 0.42f, 0f);
        var wallFlame = Flame(wallPoint, flameMat, 3f, 9f, new Vector3(0.13f, 0.22f, 0.13f), 0);   // sombras Low (256)
        wallFlame.SetActive(false);
        var wt = wall.AddComponent<WallTorch>();
        wt.flame = wallFlame;
        wt.flamePoint = wallPoint;
        Save(wall, WallPath);

        // ---- Antorcha de mano: base del palo en el origen, fuego hacia +Y.
        var hand = new GameObject("PG_HandTorch");
        Part(hand.transform, PrimitiveType.Cylinder, "Stick", new Vector3(0f, 0.25f, 0f), new Vector3(0.04f, 0.25f, 0.04f), Vector3.zero, wood);
        Part(hand.transform, PrimitiveType.Cylinder, "Cup", new Vector3(0f, 0.5f, 0f), new Vector3(0.07f, 0.035f, 0.07f), Vector3.zero, metal);
        var handPoint = new GameObject("FlamePoint").transform;
        handPoint.SetParent(hand.transform, false);
        handPoint.localPosition = new Vector3(0f, 0.58f, 0f);
        Flame(handPoint, flameMat, 2.4f, 9f, new Vector3(0.09f, 0.16f, 0.09f), 1);   // sombras Medium (512)
        hand.AddComponent<HandTorch>().flamePoint = handPoint;
        Save(hand, HandPath);
        AssetDatabase.SaveAssets();
        Debug.Log("[Setup] Prefabs de antorcha creados.");
    }

    /// <param name="shadowTier">Resolución de sombra en URP: 0 Low, 1 Medium, 2 High.</param>
    static GameObject Flame(Transform parent, Material mat, float intensity, float range, Vector3 size, int shadowTier)
    {
        var flame = new GameObject("Flame");
        flame.transform.SetParent(parent, false);
        var mesh = Part(flame.transform, PrimitiveType.Sphere, "FlameMesh", new Vector3(0f, size.y * 0.3f, 0f), size, Vector3.zero, mat);
        var light = flame.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = FlameLightColor;
        light.range = range;
        light.intensity = intensity;
        // Con sombras la luz no atraviesa paredes (si no, una antorcha iluminaría la sala de al lado).
        light.shadows = LightShadows.Soft;
        light.shadowNearPlane = 0.1f;
        var so = new SerializedObject(light.GetUniversalAdditionalLightData());
        var tier = so.FindProperty("m_AdditionalLightsShadowResolutionTier");
        if (tier != null) { tier.intValue = shadowTier; so.ApplyModifiedPropertiesWithoutUndo(); }
        else Debug.LogWarning("[Setup] No encontré la resolución de sombra de URP; queda la de por defecto.");
        var tf = flame.AddComponent<TorchFlame>();
        tf.flameLight = light;
        tf.flameMesh = mesh.transform;
        tf.baseIntensity = intensity;
        return flame;
    }

    static void Glow(Material m, Color emission)
    {
        if (!m.HasProperty("_EmissionColor")) return;
        m.SetColor("_EmissionColor", emission);
        // URP solo conserva _EMISSION si el material está marcado como emisivo (si no, lo quita al validar/importar).
        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        m.SetKeyword(new LocalKeyword(m.shader, "_EMISSION"), true);
        EditorUtility.SetDirty(m);
        AssetDatabase.SaveAssetIfDirty(m);
    }

    static Material FlameMaterial()
    {
        const string path = "Assets/ProcGen/Materials/M_Flame.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m != null) return m;
        m = new Material(Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color"));
        var c = new Color(1f, 0.6f, 0.15f);
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        if (m.HasProperty("_Color")) m.SetColor("_Color", c);
        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    static GameObject Part(Transform parent, PrimitiveType type, string name, Vector3 pos, Vector3 scale, Vector3 euler, Material mat)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        Object.DestroyImmediate(go.GetComponent<Collider>());   // atrezo: sin colisión
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localScale = scale;
        go.transform.localRotation = Quaternion.Euler(euler);
        var mr = go.GetComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = ShadowCastingMode.Off;   // la propia antorcha no se hace sombra a sí misma
        return go;
    }

    /// <summary>
    /// Sube el atlas de sombras de luces adicionales del asset URP de PC a 4096 para que quepan
    /// las sombras de varias antorchas a la vez (cada luz puntual usa 6 caras).
    /// </summary>
    public static void ConfigureShadowAtlas()
    {
        const string path = "Assets/Settings/PC_RPAsset.asset";
        var asset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(path);
        if (asset == null) { Debug.LogWarning("[Setup] No encontré " + path); return; }
        var so = new SerializedObject(asset);
        var res = so.FindProperty("m_AdditionalLightsShadowmapResolution");
        var on = so.FindProperty("m_AdditionalLightShadowsSupported");
        if (res == null || on == null) { Debug.LogWarning("[Setup] Propiedades de sombra de URP no encontradas."); return; }
        if (res.intValue < 4096 || on.intValue == 0)
        {
            res.intValue = Mathf.Max(res.intValue, 4096);
            on.intValue = 1;
            so.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
            Debug.Log("[Setup] Atlas de sombras de luces adicionales (PC) = " + res.intValue);
        }
    }

    static void Save(GameObject go, string path)
    {
        PrefabUtility.SaveAsPrefabAsset(go, path);
        Object.DestroyImmediate(go);
    }

    // ------------------------------------------------------------------ escena

    /// <summary>Añade colocador de antorchas, culling y la antorcha de la mano a la escena abierta.</summary>
    public static void SetupScene(MapBuilder builder, Transform cameraPivot)
    {
        var placer = builder.GetComponent<TorchPlacer>();
        if (placer == null) placer = builder.gameObject.AddComponent<TorchPlacer>();
        placer.torchPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(WallPath).GetComponent<WallTorch>();
        var culling = builder.GetComponent<MapCulling>();
        if (culling == null) culling = builder.gameObject.AddComponent<MapCulling>();
        if (builder.GetComponent<TorchOnlyLighting>() == null) builder.gameObject.AddComponent<TorchOnlyLighting>();
        ConfigureShadowAtlas();
        culling.viewer = cameraPivot;

        var old = cameraPivot.Find("HandTorch");
        if (old != null) Object.DestroyImmediate(old.gameObject);
        var hand = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(HandPath), cameraPivot);
        hand.name = "HandTorch";
        var ht = hand.GetComponent<HandTorch>();
        hand.transform.localPosition = ht.restPosition;
        hand.transform.localRotation = Quaternion.Euler(ht.restEuler);
    }

    // ------------------------------------------------------------------ test

    public static bool TestInScene(string scenePath)
    {
        var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
        var builder = Object.FindFirstObjectByType<MapBuilder>();
        var placer = builder.GetComponent<TorchPlacer>();
        var culling = builder.GetComponent<MapCulling>();
        bool ok = true;
        string Fail(string m) { ok = false; Debug.LogError("[Test] Antorchas: " + m); return m; }

        // Con el evento Generated deben colocarse solas (también fuera de Play).
        builder.Generate(4242);
        if (placer.Torches.Count == 0) Fail("no se colocan solas al generar (evento Generated)");
        placer.Place(builder);   // repetir no debe duplicar
        int count = placer.Torches.Count;
        int inScene = builder.MapRoot.GetComponentsInChildren<WallTorch>(true).Length;
        if (inScene != count) Fail($"duplicadas al recolocar: {inScene} en escena, {count} en la lista");

        // Separación mínima dentro de cada módulo (modo automático).
        foreach (var inst in builder.Instances)
        {
            var ts = inst.GetComponentsInChildren<WallTorch>().Select(t => t.transform.position).ToList();
            for (int i = 0; i < ts.Count; i++)
                for (int j = i + 1; j < ts.Count; j++)
                    if (Vector3.Distance(ts[i], ts[j]) < placer.minSpacing - 0.01f) Fail($"dos antorchas demasiado juntas en {inst.name}");
        }
        var positions = placer.Torches.Select(t => t.transform.position).ToList();
        int litAtStart = placer.Torches.Count(t => t.IsLit);
        int startTorches = placer.Torches.Count(t => t.transform.IsChildOf(builder.Instances[0].transform));

        builder.Generate(4242);
        placer.Place(builder);
        if (placer.Torches.Count != count) Fail("no deterministas (número)");
        else if (placer.Torches.Where((t, i) => (t.transform.position - positions[i]).sqrMagnitude > 1e-6f).Any()) Fail("no deterministas (posición)");
        if (count == 0) Fail("no se colocó ninguna");
        if (litAtStart != startTorches) Fail($"encendidas al inicio {litAtStart}, en la sala inicial {startTorches}");

        // Encender: cerca + tiempo suficiente sí; lejos no.
        var target = placer.Torches.FirstOrDefault(t => !t.IsLit);
        if (target != null)
        {
            var far = target.FlamePosition + Vector3.up * 2f;
            HandTorch.Ignite(far, placer.Torches, 0.5f, 0.3f, 1f);
            if (target.IsLit) Fail("se encendió desde lejos");
            // Desde el otro lado de la pared (radio grande a propósito): la pared debe impedirlo.
            var behind = target.FlamePosition - target.transform.forward * 0.62f;
            HandTorch.Ignite(behind, placer.Torches, 0.7f, 0.3f, 1f);
            if (target.IsLit) Fail("se encendió a través de la pared");
            target.contact = 0f;
            HandTorch.Ignite(target.FlamePosition + Vector3.right * 0.2f, placer.Torches, 0.5f, 0.3f, 0.2f);
            if (target.IsLit) Fail("se encendió antes de tiempo");
            HandTorch.Ignite(target.FlamePosition + Vector3.right * 0.2f, placer.Torches, 0.5f, 0.3f, 0.2f);
            if (!target.IsLit) Fail("no se encendió al acercarla");
            if (!target.flame.activeSelf) Fail("encendida pero sin llama");
        }

        // Solo luces de antorcha en el mapa.
        int stripped = TorchOnlyLighting.StripModuleLights(builder);
        var others = builder.MapRoot.GetComponentsInChildren<Light>(true).Where(l => !TorchOnlyLighting.IsTorchLight(l)).ToList();
        if (others.Count > 0) Fail($"quedan {others.Count} luces que no son de antorcha");
        var torchLight = placer.Torches[0].flame.GetComponent<Light>();
        if (torchLight.shadows == LightShadows.None) Fail("las antorchas no proyectan sombras (la luz atravesaría paredes)");
        Debug.Log($"[Test] Solo antorchas: quitadas {stripped} luces de módulos.");

        // Culling: desde el spawn se ve la sala inicial y, si el mapa es grande, no todo.
        var viewer = new GameObject("TestViewer").transform;
        viewer.position = builder.GetSpawnPoint().position + Vector3.up * 1.6f;
        culling.viewer = viewer;
        culling.Rebuild();
        int n = builder.Instances.Count;
        bool startVisible = builder.Instances[0].GetComponentsInChildren<Renderer>().All(r => r.enabled);
        if (culling.CurrentModule != 0) Fail("el culling no sitúa al observador en la sala inicial");
        if (!startVisible) Fail("la sala inicial no se ve");
        if (culling.VisibleCount <= 0 || culling.VisibleCount > n) Fail("cuenta de visibles rara");

        Debug.Log($"[Test] Antorchas: {count} colocadas, {startTorches} en la sala inicial (encendidas), " +
                  $"encendido por cercanía OK = {target != null && target.IsLit}. Culling: {culling.VisibleCount}/{n} módulos visibles desde el spawn.");

        Object.DestroyImmediate(viewer.gameObject);
        culling.viewer = Camera.main != null ? Camera.main.transform : null;
        builder.Clear();
        EditorSceneManager.SaveScene(scene);
        return ok;
    }
}
