using System.Collections.Generic;
using System.Linq;
using ProcGen;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Objetos peligrosos del mapa (barril de pólvora, vasija de aceite, charco de aceite, brasas): prefabs,
/// colocación en la escena y tests. Son piezas, no módulos.
/// </summary>
public static class HazardSetup
{
    public const string BarrelPath = "Assets/ProcGen/Prefabs/Parts/PG_PowderBarrel.prefab";
    public const string JarPath = "Assets/ProcGen/Prefabs/Parts/PG_OilJar.prefab";
    public const string PuddlePath = "Assets/ProcGen/Prefabs/Parts/PG_OilPuddle.prefab";
    public const string SpillPath = "Assets/ProcGen/Prefabs/Parts/PG_OilSpill.prefab";
    public const string EmberPath = "Assets/ProcGen/Prefabs/Parts/PG_Ember.prefab";
    const string OldEmbersPath = "Assets/ProcGen/Prefabs/Parts/PG_Embers.prefab";   // el disco de brasas de antes
    public const string OnFireFxPath = "Assets/Game/Resources/OnFireFx.prefab";

    /// <summary>Charco de aceite y brasas (los usan el brasero y la vasija: hay que crearlos antes).</summary>
    public static void CreatePatches(bool rebuild)
    {
        // Fuego de partículas (2026-12-09): lo que siga con llamas de esferas, o con las muchas llamitas de la primera
        // versión (pelillos amarillos), se rehace (son prefabs hechos por código).
        bool fx = TorchSetup.FireFxPrefab() != null;
        bool OldFx(string path) => fx && AssetDatabase.LoadAssetAtPath<GameObject>(path) is GameObject g
            && g.GetComponentInChildren<OnFireFx>(true) is OnFireFx f
            && (!f.particles || f.flames.Length == 0 || TorchSetup.FxFlameSize(f.flames[0]) < 1f);
        bool OldEmber() => fx && AssetDatabase.LoadAssetAtPath<GameObject>(EmberPath) is GameObject g
            && g.GetComponent<Ember>() is Ember e && e.flame != null
            && (e.flame.GetComponent<MeshRenderer>() != null || TorchSetup.FxFlameSize(e.flame) < 1f || e.flame.localScale.x < EmberFlameScale * 0.9f);
        if (!rebuild)
            foreach (var (path, old) in new[] { (OnFireFxPath, OldFx(OnFireFxPath)), (PuddlePath, OldFx(PuddlePath)), (EmberPath, OldEmber()) })
                if (old) Debug.Log($"[Setup] {System.IO.Path.GetFileNameWithoutExtension(path)}: se rehace con fuego de partículas (pocas llamas grandes)");
        if (rebuild || AssetDatabase.LoadAssetAtPath<GameObject>(OnFireFxPath) == null || OldFx(OnFireFxPath)) CreateOnFireFx();
        if (rebuild || AssetDatabase.LoadAssetAtPath<GameObject>(SpillPath) == null) CreateSpill();
        else UpgradeSpill();
        if (AssetDatabase.LoadAssetAtPath<GameObject>(OldEmbersPath) != null) AssetDatabase.DeleteAsset(OldEmbersPath);
        if (rebuild || AssetDatabase.LoadAssetAtPath<GameObject>(EmberPath) == null || OldEmber()) CreateEmber();
        if (!rebuild && AssetDatabase.LoadAssetAtPath<GameObject>(PuddlePath) != null && !OldFx(PuddlePath))
            return;
        var oil = ProjectSetup.Mat("M_Oil", new Color(0.06f, 0.045f, 0.02f), null);
        if (oil.HasProperty("_Smoothness")) { oil.SetFloat("_Smoothness", 0.92f); EditorUtility.SetDirty(oil); }
        // Charco: apagado; prende con fuego a ras de suelo; arde 9 s.
        BuildPatch(PuddlePath, "PG_OilPuddle", oil, 0.004f, igniteTime: 0.3f, burnTime: 9f);
        AssetDatabase.SaveAssets();
    }

    /// <summary>
    /// Carbón encendido suelto (brasero volcado): 2 formas (redondo que rueda / trozo que da tumbos), material
    /// emisivo (el brillo lo lleva cada uno con un MaterialPropertyBlock) y una llamita. Arde ~10 s.
    /// </summary>
    static void CreateEmber()
    {
        var mat = ProjectSetup.Mat("M_Ember", new Color(0.6f, 0.25f, 0.05f), null);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.1f);
        TorchSetup.Glow(mat, new Color(1f, 0.42f, 0.08f) * 4f);
        var pm = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>("Assets/ProcGen/Materials/PM_Ember.physicMaterial");
        if (pm == null)
        {
            pm = new PhysicsMaterial("PM_Ember") { dynamicFriction = 0.55f, staticFriction = 0.7f, bounciness = 0.2f };
            AssetDatabase.CreateAsset(pm, "Assets/ProcGen/Materials/PM_Ember.physicMaterial");
        }

        var go = new GameObject("PG_Ember");
        var round = Prim(PrimitiveType.Sphere, go.transform, "Round", Vector3.zero, new Vector3(0.075f, 0.06f, 0.07f), mat);
        var chunk = Prim(PrimitiveType.Cube, go.transform, "Chunk", Vector3.zero, new Vector3(0.08f, 0.05f, 0.065f), mat);
        chunk.transform.localRotation = Quaternion.Euler(12f, 25f, 8f);
        round.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
        chunk.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
        var sc = go.AddComponent<SphereCollider>();
        sc.radius = 0.033f;
        sc.sharedMaterial = pm;
        var bc = go.AddComponent<BoxCollider>();
        bc.size = new Vector3(0.075f, 0.05f, 0.06f);
        bc.sharedMaterial = pm;
        bc.enabled = false;
        var rb = go.AddComponent<Rigidbody>();
        rb.mass = 0.12f;
        rb.linearDamping = 0.05f;
        rb.angularDamping = 1f;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

        // Llamita: fuego de partículas ancho (2026-12-09; ~20 cm de alto, la escala la anima Ember; solo en los
        // carbones grandes, ver Ember.flameMinSize) o, sin el paquete, una esfera.
        var pf = TorchSetup.AddFx(go.transform, (TorchSetup.WideFx.path, EmberFlameScale, false));
        GameObject flame;
        if (pf != null)
        {
            flame = pf.gameObject;
            flame.name = "Flame";
            pf.localPosition = new Vector3(0f, 0.02f, 0f);
        }
        else
        {
            flame = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            flame.name = "Flame";
            Object.DestroyImmediate(flame.GetComponent<Collider>());
            flame.transform.SetParent(go.transform, false);
            flame.transform.localScale = new Vector3(0.05f, 0.11f, 0.05f);
            flame.transform.localPosition = new Vector3(0f, 0.06f, 0f);
            var fmr = flame.GetComponent<MeshRenderer>();
            fmr.sharedMaterial = TorchSetup.FlameMaterial();
            fmr.shadowCastingMode = ShadowCastingMode.Off;
        }
        flame.SetActive(false);

        var f = go.AddComponent<Flammable>();
        f.flame = flame;
        f.catchRadius = 0.05f;
        f.spreadsFire = true;
        f.spreadRadius = 0.3f;
        f.igniteTime = 0.3f;
        f.burnTime = 10f;
        var e = go.AddComponent<Ember>();
        e.roundVisual = round.GetComponent<Renderer>();
        e.chunkVisual = chunk.GetComponent<Renderer>();
        e.roundCollider = sc;
        e.chunkCollider = bc;
        e.flame = flame.transform;
        chunk.SetActive(false);
        PrefabUtility.SaveAsPrefabAsset(go, EmberPath);
        Object.DestroyImmediate(go);
    }

    /// <summary>Escala de la llama (ancha) de un carbón (antes estrecha a 0,13 en todos: 16 motitas; ahora en menos).</summary>
    const float EmberFlameScale = 0.17f;

    /// <summary>Aceite derramado (OilSpill): la malla se genera al derramarse.</summary>
    static void CreateSpill()
    {
        var oil = ProjectSetup.Mat("M_Oil", new Color(0.06f, 0.045f, 0.02f), null);
        if (oil.HasProperty("_Smoothness")) { oil.SetFloat("_Smoothness", 0.92f); EditorUtility.SetDirty(oil); }
        var go = new GameObject("PG_OilSpill");
        go.AddComponent<MeshFilter>();
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = oil;
        mr.shadowCastingMode = ShadowCastingMode.Off;
        var spill = go.AddComponent<OilSpill>();
        spill.flameMaterial = TorchSetup.FlameMaterial();
        spill.flamePrefab = TorchSetup.FireFxPrefab();
        PrefabUtility.SaveAsPrefabAsset(go, SpillPath);
        Object.DestroyImmediate(go);
        AssetDatabase.SaveAssets();
    }

    /// <summary>
    /// Vasija ya creada con lo de antes del 2026-12-16 (45 de aceite, vierte a 3-14/s): la pasa a lo de ahora (100, 2,5-8/s;
    /// los valores por defecto viven en el prefab). Si se ha cambiado a mano, no se toca.
    /// </summary>
    public static void UpgradeJar()
    {
        var asset = AssetDatabase.LoadAssetAtPath<GameObject>(JarPath);
        var j = asset != null ? asset.GetComponent<OilJar>() : null;
        if (j == null) return;
        bool oil = j.spillLength == 45, rate = j.pourRate == new Vector2(3f, 14f);
        if (!oil && !rate) return;
        var root = PrefabUtility.LoadPrefabContents(JarPath);
        var jj = root.GetComponent<OilJar>();
        if (oil) jj.spillLength = 100;                     // = OilJar.spillLength por defecto
        if (rate) jj.pourRate = new Vector2(2.5f, 8f);     // = OilJar.pourRate por defecto
        string note = $"aceite {jj.spillLength}, vierte a {jj.pourRate.x}-{jj.pourRate.y}/s";
        PrefabUtility.SaveAsPrefabAsset(root, JarPath);
        PrefabUtility.UnloadPrefabContents(root);
        Debug.Log("[Setup] PG_OilJar: " + note);
    }

    /// <summary>Derrame ya creado: le pone el fuego de partículas (2026-12-09) sin tocar lo demás.</summary>
    static void UpgradeSpill()
    {
        var asset = AssetDatabase.LoadAssetAtPath<GameObject>(SpillPath);
        var fx = TorchSetup.FireFxPrefab();
        if (asset == null || fx == null || asset.GetComponent<OilSpill>() is not OilSpill s || s.flamePrefab != null) return;
        var root = PrefabUtility.LoadPrefabContents(SpillPath);
        root.GetComponent<OilSpill>().flamePrefab = fx;
        PrefabUtility.SaveAsPrefabAsset(root, SpillPath);
        PrefabUtility.UnloadPrefabContents(root);
        Debug.Log("[Setup] PG_OilSpill: fuego de partículas");
    }

    /// <summary>
    /// Efecto "en llamas": hasta 3 fuegos grandes (OnFireFx usa 1-3 según el tamaño) + luz. Va en Resources para que
    /// OnFire lo cargue en cualquier objeto. Sin el paquete Vefects, 6 llamitas de esferas.
    /// </summary>
    static void CreateOnFireFx()
    {
        if (!AssetDatabase.IsValidFolder("Assets/Game/Resources")) AssetDatabase.CreateFolder("Assets/Game", "Resources");
        var go = new GameObject("OnFireFx");
        BuildFireFx(go, TorchSetup.FireFxPrefab() != null ? 3 : 6, 2f, false, false);   // sin sombras: barato, puede haber varios a la vez
        PrefabUtility.SaveAsPrefabAsset(go, OnFireFxPath);
        Object.DestroyImmediate(go);
    }

    /// <summary>Llamitas animadas + luz en 'go'. fill = repartidas por una superficie (charcos, brasas).</summary>
    static OnFireFx BuildFireFx(GameObject go, int count, float intensity, bool fill, bool shadows)
    {
        var flameMat = TorchSetup.FlameMaterial();
        var fx = go.AddComponent<OnFireFx>();
        fx.fillArea = fill;
        fx.baseIntensity = intensity;
        var flames = new List<Transform>();
        for (int i = 0; i < count; i++)
        {
            // Fuego de partículas del paquete Vefects (2026-12-09), el ancho; sin él, esferas como antes.
            var pf = TorchSetup.AddFx(go.transform, TorchSetup.WideFx);
            if (pf != null)
            {
                pf.name = "Flame";
                pf.localPosition = Vector3.zero;
                fx.particles = true;
                flames.Add(pf);
                continue;
            }
            var f = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            f.name = "Flame";
            Object.DestroyImmediate(f.GetComponent<Collider>());
            f.transform.SetParent(go.transform, false);
            f.transform.localScale = Vector3.one * 0.15f;
            var mr = f.GetComponent<MeshRenderer>();
            mr.sharedMaterial = flameMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            flames.Add(f.transform);
        }
        var lightGo = new GameObject("Light");
        lightGo.transform.SetParent(go.transform, false);
        lightGo.transform.localPosition = Vector3.up * 0.6f;
        var l = lightGo.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = new Color(1f, 0.55f, 0.2f);
        l.intensity = intensity;
        l.range = 4f;
        if (shadows)
        {
            // Con sombras, como las antorchas: si no, el fuego iluminaría la sala de al lado a través de la pared.
            l.shadows = LightShadows.Soft;
            l.shadowNearPlane = 0.1f;
            var so = new SerializedObject(l.GetUniversalAdditionalLightData());
            var tier = so.FindProperty("m_AdditionalLightsShadowResolutionTier");
            if (tier != null) { tier.intValue = 0; so.ApplyModifiedPropertiesWithoutUndo(); }
        }
        else l.shadows = LightShadows.None;
        fx.flames = flames.ToArray();
        fx.flameLight = l;
        return fx;
    }

    static void BuildPatch(string path, string name, Material mat, float thickness, float igniteTime, float burnTime)
    {
        var go = new GameObject(name);
        var visual = new GameObject("Visual").transform;   // se escala con el radio (base: 1 m)
        visual.SetParent(go.transform, false);
        var disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        disc.name = "Disc";
        Object.DestroyImmediate(disc.GetComponent<Collider>());
        disc.transform.SetParent(visual, false);
        disc.transform.localPosition = new Vector3(0f, thickness, 0f);
        disc.transform.localScale = new Vector3(2f, thickness, 2f);
        var mr = disc.GetComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = ShadowCastingMode.Off;
        var fp = new GameObject("FirePoint").transform;
        fp.SetParent(go.transform, false);
        fp.localPosition = new Vector3(0f, 0.05f, 0f);
        var flame = new GameObject("Flames");
        flame.transform.SetParent(fp, false);
        BuildFireFx(flame, TorchSetup.FireFxPrefab() != null ? 5 : 9, 3f, true, true).Fit(new Bounds(Vector3.zero, new Vector3(2f, 0.1f, 2f)), false);
        flame.SetActive(false);
        var f = go.AddComponent<Flammable>();
        f.flame = flame;
        f.firePoint = fp;
        f.catchRadius = 1f;
        f.spreadRadius = 0.6f;
        f.igniteTime = igniteTime;
        f.burnTime = burnTime;
        f.destroyWhenBurnedOut = true;
        var p = go.AddComponent<FirePatch>();
        p.visual = visual;
        p.firePoint = fp;
        PrefabUtility.SaveAsPrefabAsset(go, path);
        Object.DestroyImmediate(go);
    }

    public static void CreateParts(bool rebuild)
    {
        CreatePatches(rebuild);
        if (rebuild || AssetDatabase.LoadAssetAtPath<GameObject>(JarPath) == null) CreateJar();
        if (!rebuild && AssetDatabase.LoadAssetAtPath<GameObject>(BarrelPath) != null)
        {
            TorchSetup.UpgradeFlameFx(BarrelPath, TorchSetup.FuseFx);   // mecha con fuego de partículas (2026-12-09)
            return;
        }

        var wood = ProjectSetup.Mat("M_DoorWood", new Color(0.34f, 0.21f, 0.12f), null);
        var red = ProjectSetup.Mat("M_PowderRed", new Color(0.45f, 0.06f, 0.04f), null);
        var rope = ProjectSetup.Mat("M_Rope", new Color(0.55f, 0.44f, 0.28f), null);
        var flameMat = TorchSetup.FlameMaterial();

        // Pivote en el suelo, centro del barril. 0,6 m de diámetro, 0,9 m de alto.
        var go = new GameObject("PG_PowderBarrel");
        var body = Prim(PrimitiveType.Cylinder, go.transform, "Body", new Vector3(0f, 0.45f, 0f), new Vector3(0.6f, 0.45f, 0.6f), wood);
        var mc = body.AddComponent<MeshCollider>();
        mc.sharedMesh = body.GetComponent<MeshFilter>().sharedMesh;
        mc.convex = true;
        // Bandas rojas: que se vea que es peligroso.
        foreach (float y in new[] { 0.14f, 0.45f, 0.76f })
            Prim(PrimitiveType.Cylinder, go.transform, "Band", new Vector3(0f, y, 0f), new Vector3(0.615f, 0.03f, 0.615f), red);
        Prim(PrimitiveType.Cylinder, go.transform, "Fuse", new Vector3(0.12f, 0.95f, 0.08f), new Vector3(0.025f, 0.06f, 0.025f), rope);
        var tip = new GameObject("FuseTip").transform;
        tip.SetParent(go.transform, false);
        tip.localPosition = new Vector3(0.12f, 1.02f, 0.08f);
        var fuseFlame = TorchSetup.Flame(tip, flameMat, 1.5f, 4f, new Vector3(0.05f, 0.09f, 0.05f), 0, TorchSetup.FuseFx);
        fuseFlame.SetActive(false);
        var center = new GameObject("FirePoint").transform;
        center.SetParent(go.transform, false);
        center.localPosition = new Vector3(0f, 0.45f, 0f);

        var rb = go.AddComponent<Rigidbody>();
        rb.mass = 18f;
        rb.linearDamping = 0.2f;
        rb.angularDamping = 0.4f;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        var fire = go.AddComponent<Flammable>();
        fire.flame = fuseFlame;
        fire.firePoint = center;      // se prende acercando el fuego a cualquier parte del barril
        fire.igniteTime = 0.3f;
        fire.spreadsFire = false;
        fire.burnTime = 2.5f;         // mecha
        go.AddComponent<Health>().max = 20f;
        go.AddComponent<Grabbable>();
        go.AddComponent<PowderBarrel>().fxMaterial = flameMat;

        PrefabUtility.SaveAsPrefabAsset(go, BarrelPath);
        Object.DestroyImmediate(go);
        AssetDatabase.SaveAssets();
        Debug.Log("[Setup] Prefab de barril de pólvora creado.");
    }

    /// <summary>Vasija de aceite: 4 kg, se coge y se lanza; se rompe con un golpe fuerte y derrama un charco.</summary>
    static void CreateJar()
    {
        var clay = ProjectSetup.Mat("M_Clay", new Color(0.62f, 0.36f, 0.2f), null);
        var dark = ProjectSetup.Mat("M_Coals", new Color(0.12f, 0.05f, 0.03f), null);
        var go = new GameObject("PG_OilJar");
        Prim(PrimitiveType.Sphere, go.transform, "Body", new Vector3(0f, 0.27f, 0f), new Vector3(0.42f, 0.5f, 0.42f), clay);
        Prim(PrimitiveType.Cylinder, go.transform, "Band", new Vector3(0f, 0.34f, 0f), new Vector3(0.43f, 0.015f, 0.43f), dark);
        Prim(PrimitiveType.Cylinder, go.transform, "Neck", new Vector3(0f, 0.56f, 0f), new Vector3(0.16f, 0.06f, 0.16f), clay);
        Prim(PrimitiveType.Cylinder, go.transform, "Lip", new Vector3(0f, 0.62f, 0f), new Vector3(0.22f, 0.015f, 0.22f), clay);
        var col = go.AddComponent<CapsuleCollider>();
        col.direction = 1;
        col.center = new Vector3(0f, 0.31f, 0f);
        col.height = 0.62f;
        col.radius = 0.2f;
        var rb = go.AddComponent<Rigidbody>();
        rb.mass = 4f;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        go.AddComponent<Health>().max = 5f;
        go.AddComponent<Grabbable>();
        go.AddComponent<OilJar>().spillPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(SpillPath).GetComponent<OilSpill>();
        PrefabUtility.SaveAsPrefabAsset(go, JarPath);
        Object.DestroyImmediate(go);
        AssetDatabase.SaveAssets();
    }

    static GameObject Prim(PrimitiveType type, Transform parent, string name, Vector3 pos, Vector3 scale, Material mat)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localScale = scale;
        var mr = go.GetComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = ShadowCastingMode.On;
        return go;
    }

    public static void SetupScene(MapBuilder builder)
    {
        var placer = builder.GetComponent<PropPlacer>();
        if (placer == null) placer = builder.gameObject.AddComponent<PropPlacer>();
        placer.entries = new List<PropPlacer.Entry>
        {
            // Primero los barriles: a veces el suelo de su sala baja hacia ellos (attractsOil) y el aceite derramado les llega.
            new PropPlacer.Entry { name = "Barrel", prefab = AssetDatabase.LoadAssetAtPath<GameObject>(BarrelPath), count = 5, oneInStartRoom = true, slot = SlotType.Barrel, clearRadius = 0.42f, inCorridors = true, attractsOil = 0.25f },
            new PropPlacer.Entry { name = "OilJar", prefab = AssetDatabase.LoadAssetAtPath<GameObject>(JarPath), count = 7, oneInStartRoom = true, slot = SlotType.OilJar, clearRadius = 0.3f, inCorridors = true },
            // Aceite ya derramado (vasijas rotas de antes): regueros hechos con la semilla.
            new PropPlacer.Entry { name = "OilSpill", prefab = AssetDatabase.LoadAssetAtPath<GameObject>(SpillPath), count = 3, oneInStartRoom = false, slot = SlotType.OilSpill, clearRadius = 0.25f, inCorridors = true },
        };
        EditorUtility.SetDirty(placer);
    }

    // ------------------------------------------------------------------ test

    public static bool TestInScene(string scenePath)
    {
        var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
        var builder = Object.FindFirstObjectByType<MapBuilder>();
        var placer = builder.GetComponent<PropPlacer>();
        bool ok = true;
        void Fail(string m) { ok = false; Debug.LogError("[Test] Barril: " + m); }

        // ---- Colocación (barriles y vasijas).
        builder.Generate(4242);
        var counts = placer.entries.Select(e => placer.Get(e.name).Count).ToList();
        for (int e = 0; e < placer.entries.Count; e++)
        {
            var en = placer.entries[e];
            if (en.atLootSlots || en.perRoom.y > 0) continue;   // cofres y mesas: los prueba LootSetup
            int max = en.count + (en.oneInStartRoom ? 1 : 0);
            if (counts[e] == 0 || counts[e] > max) Fail($"{en.name}: {counts[e]}, esperados entre 1 y {max}");
        }
        var barrels = placer.Get("Barrel").Select(g => g.GetComponent<PowderBarrel>()).ToList();
        int count = barrels.Count;
        if (barrels.Any(x => x.FuseLit)) Fail("alguno empieza con la mecha encendida");
        var pos = placer.entries.SelectMany(e => placer.Get(e.name)).Select(x => x.transform.position).ToList();
        builder.Generate(4242);
        var pos2 = placer.entries.SelectMany(e => placer.Get(e.name)).Select(x => x.transform.position).ToList();
        if (pos.Count != pos2.Count || pos.Where((p, i) => (p - pos2[i]).sqrMagnitude > 1e-6f).Any()) Fail("no deterministas");
        var spawn = builder.GetSpawnPoint().position;
        if (placer.entries.SelectMany(e => placer.Get(e.name)).Any(x => (x.transform.position - spawn).sqrMagnitude < 2.4f * 2.4f)) Fail("uno encima del spawn");
        string placed = string.Join(", ", placer.entries.Select((e, i) => $"{counts[i]} {e.name}"));

        // Derrames del mapa: charcos de verdad (no un puntito) y siempre iguales.
        List<List<Vector3>> SpillCells() => placer.Get("OilSpill").Select(g => g.GetComponent<OilSpill>())
            .Select(s => Enumerable.Range(0, s.CellCount).Select(s.CellPosition).ToList()).ToList();
        var spillCells = SpillCells();
        if (spillCells.Any(n => n.Count < 200))
            Fail("algún derrame del mapa es muy pequeño: " + string.Join("; ", placer.Get("OilSpill").Select(g => g.GetComponent<OilSpill>())
                .Select(s => $"{s.CellCount} celdas en {s.transform.position} ({s.BlockInfo})")));
        builder.Generate(4242);
        var spillCells2 = SpillCells();
        if (spillCells.Count != spillCells2.Count || spillCells.Where((n, i) => n.Count != spillCells2[i].Count || n.Where((p, k) => (p - spillCells2[i][k]).sqrMagnitude > 1e-6f).Any()).Any())
            Fail("los derrames del mapa no son deterministas");
        placed += $" (derrames de {string.Join("/", placer.Get("OilSpill").Select(g => g.GetComponent<OilSpill>().WetArea.ToString("0.0")))} m²)";

        // Nada cierra el paso (2026-12-07: "bloquean zonas, no permiten abrir puertas"): en cada módulo, todas las puertas usadas,
        // el spawn y el sitio de caída de un agujero siguen unidos con todo puesto, y nada que estorbe donde barre una puerta.
        int walkMaps = 0, walkProps = 0, walkModules = 0;
        foreach (int sd in new[] { 4242, 777, 12345, 2024, 1, 2, 3, 4, 5, 6, 7, 8 })
        {
            builder.Generate(sd);
            Physics.SyncTransforms();
            walkMaps++;
            for (int m = 0; m < builder.Instances.Count; m++)
            {
                var w = PropPlacer.BuildWalk(builder, m);
                if (w == null) continue;
                walkModules++;
                if (w.Separated > 0) Fail($"semilla {sd}: en {builder.Instances[m].name} hay {w.Separated} puertas/entradas aisladas por objetos");
            }
            foreach (var e in placer.entries)
            {
                if (e.prefab == null || !PropPlacer.Blocks(e.prefab)) continue;
                foreach (var g in placer.Get(e.name))
                {
                    walkProps++;
                    int m = builder.ModuleIndexAt(g.transform.position);
                    if (m >= 0 && WalkCheck.NearDoor(PropPlacer.DoorZones(builder, m), g.transform.position, 0f))
                        Fail($"semilla {sd}: {g.name} en el paso de una puerta");
                }
            }
            var tp = builder.GetComponent<TorchPlacer>();
            if (tp != null)
                foreach (var br in tp.Braziers)
                {
                    int m = builder.ModuleIndexAt(br.transform.position);
                    if (m >= 0 && WalkCheck.NearDoor(PropPlacer.DoorZones(builder, m), br.transform.position, 0f)) Fail($"semilla {sd}: brasero en el paso de una puerta");
                }
        }
        placed += $"; paso libre en {walkModules} módulos de {walkMaps} mapas ({walkProps} objetos que estorban, {walkProps / (float)walkMaps:0.0} por mapa)";
        builder.Clear();

        // ---- Mecha, explosión y cadena (lejos del mapa).
        var barrelPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(BarrelPath).GetComponent<PowderBarrel>();
        var o = new Vector3(1020f, 0f, 0f);
        var a = Object.Instantiate(barrelPrefab, o, Quaternion.identity);
        var b = Object.Instantiate(barrelPrefab, o + Vector3.right * 2f, Quaternion.identity);
        var far = Object.Instantiate(barrelPrefab, o + Vector3.right * 9f, Quaternion.identity);
        var dummy = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        dummy.transform.position = o + Vector3.forward * 2.5f + Vector3.up;
        var hp = dummy.AddComponent<Health>();
        var torch = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(TorchSetup.TorchPath), o + Vector3.left * 1.5f, Quaternion.identity).GetComponent<TorchItem>();
        var temp = new List<GameObject> { b.gameObject, far.gameObject, dummy, torch.gameObject };
        a.Hook(); b.Hook(); far.Hook();
        Physics.SyncTransforms();

        // Una antorcha pegada al costado enciende la mecha; lejos, no.
        FireSystem.Expose(a.Fire.FirePosition + Vector3.right * 0.9f, 0.5f, 1f, Flammable.All);
        if (a.FuseLit) Fail("la mecha se enciende desde lejos");
        FireSystem.Expose(a.Fire.FirePosition + Vector3.back * 0.38f, 0.5f, 0.4f, Flammable.All);
        if (!a.FuseLit) Fail("no se enciende al acercarle una antorcha");

        // Mecha consumida → explota: daña lo cercano, prende fuego, prepara al vecino, no toca al lejano.
        a.Fire.BurnOut();
        if (a != null) Fail("no explota al consumirse la mecha");
        if (hp.Current >= hp.max) Fail("la explosión no daña lo cercano");
        if (!torch.IsLit) Fail("la explosión no prende una antorcha cercana");
        if (!b.IsPrimed) Fail("el barril de al lado no reacciona (cadena)");
        if (far.IsPrimed || far.Health.Current < far.Health.max) Fail("afecta a un barril a 9 m");
        string hurt = $"{hp.Current:0}/{hp.max:0}";
        b.Explode();
        if (b != null) Fail("el vecino no revienta");

        foreach (var go in temp) if (go != null) Object.DestroyImmediate(go);
        if (a != null) Object.DestroyImmediate(a.gameObject);
        Debug.Log($"[Test] Barril: en el mapa {placed}; mecha por cercanía, explosión (vida a 2,5 m: {hurt}), prende fuego y cadena " + (ok ? "OK" : "con fallos"));
        ok &= TestLivingDungeon();
        EditorSceneManager.SaveScene(scene);
        return ok;
    }

    /// <summary>
    /// Mazmorra viva: superficies que arden (FirePatch), en llamas (OnFire), brasero que vuelca y aceite derramado
    /// (OilSpill) como un líquido real: se alarga hacia el punto bajo, no atraviesa paredes, el fuego lo recorre y prende un barril.
    /// </summary>
    static bool TestLivingDungeon()
    {
        bool ok = true;
        void Fail(string m) { ok = false; Debug.LogError("[Test] Mazmorra viva: " + m); }
        var o = new Vector3(1040f, 0f, 0f);
        var temp = new List<GameObject>();
        T Make<T>(GameObject prefab, Vector3 p, Quaternion r) where T : Component
        {
            var go = Object.Instantiate(prefab, p, r);
            temp.Add(go);
            return go.GetComponent<T>();
        }
        Health Dummy(Vector3 p)
        {
            var d = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            temp.Add(d);
            d.transform.position = p + Vector3.up;
            return d.AddComponent<Health>();
        }
        var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
        temp.Add(floor);
        floor.transform.position = o + new Vector3(4f, -0.1f, 0f);
        floor.transform.localScale = new Vector3(40f, 0.2f, 40f);
        FloorSlope.Configure(null);
        Physics.SyncTransforms();
        var puddlePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PuddlePath).GetComponent<FirePatch>();
        var spillPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(SpillPath).GetComponent<OilSpill>();
        var jarPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(JarPath);
        var barrelPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(BarrelPath);
        var torchPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(TorchSetup.TorchPath);

        // ---- Superficie que arde (charco redondo / brasas): prende a ras de suelo, quema encima, contagia.
        var puddle = FirePatch.SpawnOnFloor(puddlePrefab, o, 1.1f, false);
        temp.Add(puddle.gameObject);
        FireSystem.Expose(o + Vector3.up * 1.3f, 0.5f, 1f, Flammable.All);
        if (puddle.IsBurning) Fail("un charco prende con una antorcha a la altura de la mano");
        var torch = Make<TorchItem>(torchPrefab, o + Vector3.right * 1.35f + Vector3.up * 0.05f, Quaternion.Euler(0f, 0f, 90f));
        torch.Fire.SetBurning(true, true);
        Physics.SyncTransforms();
        FireSystem.Spread(torch.Fire, 0.2f);
        FireSystem.Spread(torch.Fire, 0.2f);
        if (!puddle.IsBurning) Fail("un charco no prende con una antorcha tirada al lado");
        var inFire = Dummy(o);
        var outside = Dummy(o + Vector3.back * 4f);
        Physics.SyncTransforms();
        puddle.Burn(1f);
        if (inFire.Current >= inFire.max) Fail("no quema a quien está encima");
        if (outside.Current < outside.max) Fail("quema a quien está fuera");
        if (!OnFire.IsOnFire(inFire.gameObject)) Fail("quien pisa el fuego no se prende (OnFire)");
        if (OnFire.IsOnFire(outside.gameObject)) Fail("se prende quien está fuera");
        var puddle2 = FirePatch.SpawnOnFloor(puddlePrefab, o + Vector3.forward * 2f, 1.1f, false);
        temp.Add(puddle2.gameObject);
        var barrel = Make<PowderBarrel>(barrelPrefab, o + Vector3.forward * 2.3f, Quaternion.identity);
        barrel.Hook();
        Physics.SyncTransforms();
        FireSystem.Spread(puddle.Fire, 0.4f);
        if (!puddle2.IsBurning) Fail("un charco no contagia al de al lado");
        FireSystem.Spread(puddle2.Fire, 0.4f);
        if (!barrel.FuseLit) Fail("un charco ardiendo no prende el barril que tiene encima");
        if (!OnFire.IsOnFire(barrel.gameObject)) Fail("el barril con la mecha encendida no se ve en llamas");

        // ---- En llamas: hace daño y prende el aceite que pisa.
        var puddle3 = FirePatch.SpawnOnFloor(puddlePrefab, o + new Vector3(-4f, 0f, -5f), 1.1f, false);
        temp.Add(puddle3.gameObject);
        var walker = Dummy(o + new Vector3(-4f, 0f, -5f));
        Physics.SyncTransforms();
        OnFire.Apply(walker.gameObject, 5f).Tick(0.6f);
        if (walker.Current >= walker.max) Fail("estar en llamas no hace daño");
        if (!puddle3.IsBurning) Fail("alguien en llamas no prende el aceite que pisa");

        // ---- Brasero: de pie no vuelca; tumbado y ardiendo, se apaga y suelta carbones encendidos con física,
        // que salen en cono hacia donde cae, se reparten (no todos al mismo sitio), queman, prenden y se consumen.
        var brPos = o + new Vector3(4f, 0f, 6f);
        var br = Make<TippingBrazier>(AssetDatabase.LoadAssetAtPath<GameObject>(TorchSetup.BrazierPath), brPos, Quaternion.identity);
        br.Fire.SetBurning(true, true);
        if (br.Check()) Fail("el brasero vuelca estando de pie");
        br.transform.rotation = Quaternion.Euler(0f, 0f, 60f);   // cayendo hacia -x
        br.transform.position += Vector3.up * 0.05f;
        br.GetComponent<Rigidbody>().angularVelocity = new Vector3(0f, 0f, 3f);
        Physics.SyncTransforms();
        if (!br.Check() || !br.Spilled) Fail("tumbado no vuelca las brasas");
        if (br.Fire.IsBurning) Fail("tumbado sigue encendido");
        var group = br.Embers;
        string emberInfo = "";
        if (group == null || group.Embers.Count < 8) Fail("no suelta carbones");
        else
        {
            temp.Add(group.gameObject);
            if (group.LitCount != group.Embers.Count) Fail("algún carbón sale apagado");
            var simMode = Physics.simulationMode;
            Physics.simulationMode = SimulationMode.Script;
            for (int k = 0; k < 150; k++) Physics.Simulate(0.02f);
            Physics.simulationMode = simMode;
            var ps = group.Embers.Where(e => e != null).Select(e => e.transform.position).ToList();
            var center = ps.Aggregate(Vector3.zero, (a, b) => a + b) / ps.Count;
            float spread = ps.Average(p => Flat(p - center).magnitude);
            float far = ps.Max(p => Flat(p - brPos).magnitude);
            int ahead = ps.Count(p => Vector3.Dot(Flat(p - brPos), Vector3.left) > 0.2f);
            int onFloor = ps.Count(p => p.y < o.y + 0.12f);
            emberInfo = $"{ps.Count} carbones, separados {spread:0.00} m de media, el más lejos a {far:0.0} m, {ahead} hacia donde cae, {onFloor} en el suelo";
            if (spread < 0.15f) Fail($"los carbones caen todos al mismo sitio ({emberInfo})");
            if (far < 1.2f) Fail($"los carbones no salen despedidos ({emberInfo})");
            if (ahead < ps.Count * 0.7f) Fail($"los carbones no salen hacia donde cae el brasero ({emberInfo})");
            if (onFloor < ps.Count * 0.8f) Fail($"los carbones no acaban en el suelo ({emberInfo})");
            // Queman a quien pisa uno y prenden el aceite que tocan.
            var ember = group.Embers.First(e => e != null);
            var stepper = Dummy(ember.transform.position + Vector3.down * 0.05f);
            Physics.SyncTransforms();
            group.Burn(1f);
            if (stepper.Current >= stepper.max) Fail("pisar un carbón encendido no quema");
            Object.DestroyImmediate(stepper.gameObject);
            var oilNear = FirePatch.SpawnOnFloor(puddlePrefab, ember.transform.position, 0.4f, false);
            temp.Add(oilNear.gameObject);
            Physics.SyncTransforms();
            FireSystem.Spread(ember.Fire, 0.2f);
            FireSystem.Spread(ember.Fire, 0.2f);
            if (!oilNear.IsBurning) Fail("un carbón encendido no prende el aceite");
            // Se consumen: se apagan (negros) y el grupo se va cuando no queda ninguno.
            foreach (var e in group.Embers) if (e != null) e.Fire.BurnOut();
            if (group.LitCount != 0) Fail("los carbones no se consumen");
            foreach (var e in group.Embers.ToList()) if (e != null) Object.DestroyImmediate(e.gameObject);
            group.Tick(0.1f);
            if (group != null) Fail("el grupo de carbones no desaparece al acabarse");
        }

        // ---- Aceite como un líquido de verdad. Zona aparte (x +8..+16) con el punto bajo fijado para cada prueba.
        Vector3 Flat(Vector3 v) { v.y = 0f; return v; }
        float Extent(OilSpill s)
        {
            float m = 0f;
            for (int i = 0; i < s.CellCount; i++) m = Mathf.Max(m, Flat(s.CellPosition(i) - s.Origin).magnitude);
            return m;
        }
        Vector3 Centroid(OilSpill s)
        {
            var c = Vector3.zero;
            for (int i = 0; i < s.CellCount; i++) c += s.CellPosition(i);
            return c / Mathf.Max(1, s.CellCount);
        }
        // Celdas del borde comparadas con las de un círculo de la misma área: 1 = redondo; más = borde fractal, lenguas.
        float Ragged(OilSpill s) => s.EdgeCellCount / (2f * Mathf.Sqrt(Mathf.PI * s.CellCount));
        string Describe(OilSpill s) => $"{s.CellCount} celdas ({s.WetArea:0.00} m²), llega a {Extent(s):0.0} m, borde {Ragged(s):0.0}x el de un círculo, " +
                                       $"{s.HoleCells} celdas de islas secas, {s.DropletCells} de gotas";

        // Vasija rota → charco irregular que se alarga hacia el punto bajo, con salpicaduras.
        var low1 = o + new Vector3(14f, 0f, -8f);
        FloorSlope.TestLowPoint = low1;
        var jar = Make<OilJar>(jarPrefab, o + new Vector3(10f, 0f, -8f), Quaternion.identity);
        jar.Break(false);
        var spill = jar == null ? Object.FindObjectsByType<OilSpill>(FindObjectsSortMode.None).FirstOrDefault(s => (s.transform.position - (o + new Vector3(10f, 0f, -8f))).sqrMagnitude < 1f) : null;
        if (jar != null) Fail("la vasija no desaparece al romperse");
        string flowInfo = "";
        if (spill == null) Fail("al romperse la vasija no deja aceite");
        else
        {
            temp.Add(spill.gameObject);
            var toLow = Flat(low1 - spill.Origin).normalized;
            float shift = Vector3.Dot(Flat(Centroid(spill) - spill.Origin), toLow);
            int behind = Enumerable.Range(0, spill.CellCount).Count(i => Vector3.Dot(Flat(spill.CellPosition(i) - spill.Origin), toLow) < -0.12f);
            flowInfo = Describe(spill) + $", centro {shift:0.00} m hacia el punto bajo, {behind} celdas cuesta arriba";
            if (spill.CellCount < 300) Fail($"muy poco aceite ({flowInfo})");
            if (Extent(spill) < 1.2f) Fail($"no se extiende ({flowInfo})");
            if (shift < 0.12f) Fail($"no corre hacia el punto bajo ({flowInfo})");
            if (behind == 0) Fail($"no se extiende nada hacia los otros lados ({flowInfo})");
            if (Ragged(spill) < 1.4f) Fail($"el charco es casi redondo ({flowInfo})");
            if (spill.DropletCells == 0) Fail($"no salpica gotas ({flowInfo})");
            if (spill.AnyBurning) Fail("el aceite sale ardiendo sin fuego");
            for (int i = 0; i < spill.CellCount; i++)
                if (Mathf.Abs(spill.CellPosition(i).y - o.y) > 0.05f) { Fail("el aceite no va por el suelo"); break; }

            // La antorcha en la mano no lo prende; una tirada en el charco, sí. El fuego recorre todo el aceite.
            FireSystem.Expose(spill.Origin + Vector3.up * 1.3f, 0.5f, 1f, Flammable.All);
            if (spill.AnyBurning) Fail("el aceite prende con la antorcha a la altura de la mano");
            var t2 = Make<TorchItem>(torchPrefab, spill.Origin + new Vector3(0f, 0.05f, 0f), Quaternion.Euler(0f, 0f, 90f));
            t2.Fire.SetBurning(true, true);
            Physics.SyncTransforms();
            FireSystem.Spread(t2.Fire, 0.2f);
            FireSystem.Spread(t2.Fire, 0.2f);
            if (!spill.AnyBurning) Fail("el aceite no prende con una antorcha tirada");
            t2.Fire.SetBurning(false);
            int total = spill.CellCount;
            float reachedAt = -1f, time = 0f, covered = 0f;
            for (int k = 0; k < 200 && spill != null; k++)
            {
                spill.Tick(0.1f);
                time += 0.1f;
                if (spill == null) { if (reachedAt < 0f) reachedAt = time; break; }
                int lit = Enumerable.Range(0, spill.CellCount).Count(i => spill.CellBurning(i) || spill.CellBurnt(i));
                covered = lit / (float)total;
                if (covered >= 0.9f && reachedAt < 0f) reachedAt = time;
            }
            if (reachedAt < 0f) Fail($"el fuego no recorre todo el aceite (llega al {covered:P0})");
            else if (reachedAt < 1f) Fail($"el fuego cruza el aceite de golpe ({reachedAt:0.0} s)");
            else flowInfo += $"; el fuego lo cubre en {reachedAt:0.0} s";
        }

        // Aceite que llega a un barril lo prende (el descuido que lo hace explotar todo).
        var bpos = o + new Vector3(14f, 0f, 0.5f);
        var barrel2 = Make<PowderBarrel>(barrelPrefab, bpos, Quaternion.identity);
        barrel2.Hook();
        FloorSlope.TestLowPoint = bpos;
        Physics.SyncTransforms();
        var s2 = Object.Instantiate(spillPrefab);
        temp.Add(s2.gameObject);
        s2.Begin(o + new Vector3(12.6f, 0.2f, 0.3f), 45, 1234, true);
        float near = float.MaxValue;
        for (int i = 0; i < s2.CellCount; i++) near = Mathf.Min(near, Flat(s2.CellPosition(i) - bpos).magnitude);
        if (near > 0.5f) Fail($"el aceite no llega al barril (se queda a {near:0.00} m del centro; {Describe(s2)})");
        s2.IgniteSource();
        for (int k = 0; k < 150 && s2 != null && !barrel2.FuseLit; k++) s2.Tick(0.1f);
        if (!barrel2.FuseLit)
        {
            string st = "";
            if (s2 != null)
            {
                int ni = Enumerable.Range(0, s2.CellCount).OrderBy(i => Flat(s2.CellPosition(i) - bpos).magnitude).First();
                st = $"celda más cercana a {Flat(s2.CellPosition(ni) - bpos).magnitude:0.00} m, ardiendo {s2.CellBurning(ni)}, quemada {s2.CellBurnt(ni)}";
            }
            Fail(s2 == null ? "el aceite ardiendo no prende el barril al que llega (ya se consumió)" : $"el aceite ardiendo no prende el barril al que llega ({st})");
        }

        // Una pared en medio: el aceite no la atraviesa.
        var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
        temp.Add(wall);
        wall.transform.position = o + new Vector3(12f, 0.5f, 8f);
        wall.transform.localScale = new Vector3(0.3f, 1f, 10f);
        FloorSlope.TestLowPoint = o + new Vector3(15f, 0f, 8f);
        Physics.SyncTransforms();
        var s3 = Object.Instantiate(spillPrefab);
        temp.Add(s3.gameObject);
        s3.Begin(o + new Vector3(11.2f, 0.2f, 8f), 45, 99, true);
        int through = Enumerable.Range(0, s3.CellCount).Count(i => s3.CellPosition(i).x > o.x + 11.85f);
        int atWall = Enumerable.Range(0, s3.CellCount).Count(i => s3.CellPosition(i).x > o.x + 11.6f);
        if (through > 0) Fail($"el aceite atraviesa una pared ({through} celdas al otro lado)");
        if (atWall == 0) Fail("la prueba de la pared no llega a la pared");

        // Mismo sitio y semilla → mismo charco (determinista: igual en host y clientes).
        var s4 = Object.Instantiate(spillPrefab);
        temp.Add(s4.gameObject);
        s4.Begin(o + new Vector3(11.2f, 0.2f, 8f), 45, 99, true);
        bool same = s3.CellCount == s4.CellCount;
        for (int i = 0; same && i < s3.CellCount; i++) same = (s3.CellPosition(i) - s4.CellPosition(i)).sqrMagnitude < 1e-8f;
        if (!same) Fail("el mismo derrame no sale igual (no determinista)");

        // Vasija alcanzada por una explosión, o en llamas → aceite ardiendo.
        FloorSlope.TestLowPoint = null;
        var jar2 = Make<OilJar>(jarPrefab, o + new Vector3(-5f, 0f, 0f), Quaternion.identity);
        jar2.Hook();
        Physics.SyncTransforms();
        Hazards.Explosion(jar2.transform.position + Vector3.right * 1f + Vector3.up * 0.5f, 3f, 40f, 4f);
        var sp2 = Object.FindObjectsByType<OilSpill>(FindObjectsSortMode.None).FirstOrDefault(s => (s.transform.position - (o + new Vector3(-5f, 0f, 0f))).sqrMagnitude < 1f);
        if (sp2 == null || !sp2.AnyBurning) Fail("una explosión no rompe la vasija en aceite ardiendo");
        var jar3 = Make<OilJar>(jarPrefab, o + new Vector3(4f, 0f, -5f), Quaternion.identity);
        jar3.Hook();
        Physics.SyncTransforms();
        OnFire.Apply(jar3.gameObject, 5f).Tick(1f);
        var sp3 = Object.FindObjectsByType<OilSpill>(FindObjectsSortMode.None).FirstOrDefault(s => (s.transform.position - (o + new Vector3(4f, 0f, -5f))).sqrMagnitude < 1f);
        if (sp3 == null || !sp3.AnyBurning) Fail("una vasija en llamas no acaba en aceite ardiendo");

        // ---- Forma de un vertido real (suelo inclinado 3 % hacia +z, despejado): se alarga cuesta abajo, pero el golpe
        // lo extiende algo hacia todos lados; borde fractal, islas secas y gotas alrededor.
        var o2 = new Vector3(1100f, 0f, 0f);
        var floor2 = GameObject.CreatePrimitive(PrimitiveType.Cube);
        temp.Add(floor2);
        floor2.transform.position = o2 + new Vector3(0f, -0.1f, 0f);
        floor2.transform.localScale = new Vector3(40f, 0.2f, 40f);
        FloorSlope.TestLowPoint = null;
        FloorSlope.TestTilt = Vector3.forward;
        Physics.SyncTransforms();
        int spills = 0, elongated = 0, upSpread = 0, ragged = 0, withHoles = 0, withDrops = 0;
        float minArea = float.MaxValue, maxArea = 0f, sumRatio = 0f, sumRag = 0f;
        foreach (int sd in new[] { 11, 22, 33, 44, 55, 66 })
        {
            var sp = Object.Instantiate(spillPrefab);
            temp.Add(sp.gameObject);
            var at = o2 + new Vector3(-15f + spills * 6f, 0f, -12f);
            sp.Begin(at + Vector3.up * 0.2f, 45, sd, true);
            spills++;
            float zMin = 0f, zMax = 0f, xMin = 0f, xMax = 0f;
            for (int i = 0; i < sp.CellCount; i++)
            {
                var d = sp.CellPosition(i) - sp.Origin;
                zMin = Mathf.Min(zMin, d.z); zMax = Mathf.Max(zMax, d.z);
                xMin = Mathf.Min(xMin, d.x); xMax = Mathf.Max(xMax, d.x);
            }
            float ratio = (zMax - zMin) / Mathf.Max(0.01f, xMax - xMin);
            sumRatio += ratio;
            if (zMax > -zMin * 1.4f && ratio > 1.1f) elongated++;
            if (zMin < -0.15f) upSpread++;
            float rg = Ragged(sp);
            sumRag += rg;
            if (rg >= 1.5f) ragged++;
            if (sp.HoleCells > 0) withHoles++;
            if (sp.DropletCells > 0) withDrops++;
            minArea = Mathf.Min(minArea, sp.WetArea);
            maxArea = Mathf.Max(maxArea, sp.WetArea);
        }
        string shapeInfo = $"{spills} vertidos de {minArea:0.0}-{maxArea:0.0} m²: {elongated} alargados cuesta abajo (largo/ancho {sumRatio / spills:0.0}), " +
                           $"{upSpread} también cuesta arriba, borde {sumRag / spills:0.0}x un círculo, {withHoles} con islas, {withDrops} con gotas";
        if (elongated < spills - 1) Fail($"los vertidos no se alargan cuesta abajo ({shapeInfo})");
        if (upSpread < spills / 2) Fail($"el golpe no extiende el aceite hacia los otros lados ({shapeInfo})");
        if (ragged < spills - 1) Fail($"los bordes son casi redondos ({shapeInfo})");
        if (withHoles < spills / 2) Fail($"apenas hay islas secas ({shapeInfo})");
        if (withDrops < spills) Fail($"no salpican gotas ({shapeInfo})");
        FloorSlope.TestTilt = null;
        FloorSlope.TestLowPoint = null;

        // ---- Vasija inclinada: de pie no vierte; tumbada vierte por la boca; si se mueve, deja otro charco.
        var pj = Make<OilJar>(jarPrefab, o + new Vector3(-12f, 0.2f, 8f), Quaternion.identity);
        pj.Hook();
        Physics.SyncTransforms();
        if (pj.Pour(1f) > 0f) Fail("una vasija de pie vierte");
        pj.transform.rotation = Quaternion.Euler(0f, 0f, -95f);
        Physics.SyncTransforms();
        float full = pj.Oil;
        for (int k = 0; k < 3; k++) pj.Pour(0.5f);
        var poured = pj.Poured;
        if (poured == null || pj.Oil >= full) Fail("una vasija tumbada no vierte");
        else
        {
            temp.Add(poured.gameObject);
            var mouthPos = pj.transform.TransformPoint(pj.mouth);
            if (Flat(poured.Origin - mouthPos).magnitude > 0.3f) Fail("el aceite no sale por la boca");
            pj.transform.position += Vector3.forward * 1.5f;
            Physics.SyncTransforms();
            pj.Pour(0.5f);
            var mouth2 = pj.transform.TransformPoint(pj.mouth);
            var pp = pj.Poured;
            if (pp != null && pp != poured) temp.Add(pp.gameObject);
            if (pp == null || !Enumerable.Range(0, pp.CellCount).Any(k => Flat(pp.CellPosition(k) - mouth2).magnitude < 0.15f))
                Fail("al moverse vertiendo, el chorro no moja donde cae");
        }
        float pouredOil = full - pj.Oil;

        // ---- Empujar: el jugador vuelca una vasija al chocar andando (física de verdad, unos segundos).
        var mode = Physics.simulationMode;
        Physics.simulationMode = SimulationMode.Script;
        var push = Make<OilJar>(jarPrefab, o + new Vector3(-12f, 0f, 14f), Quaternion.identity);
        var prb = push.GetComponent<Rigidbody>();
        Physics.SyncTransforms();
        for (int k = 0; k < 15; k++) Physics.Simulate(0.02f);
        var start = push.transform.position;
        for (int k = 0; k < 40; k++)
        {
            BodyPusher.PushBody(prb, Vector3.right, 3.6f, prb.worldCenterOfMass - Vector3.right * 0.2f, o.y + 0.8f, 320f, 0.02f);
            Physics.Simulate(0.02f);
        }
        for (int k = 0; k < 100; k++) Physics.Simulate(0.02f);
        Physics.simulationMode = mode;
        float tip = Vector3.Angle(push.transform.up, Vector3.up);
        float moved = Flat(push.transform.position - start).magnitude;
        if (tip < 60f) Fail($"empujar una vasija no la tumba ({tip:0}°, se mueve {moved:0.00} m)");
        if (push.Pour(1f) <= 0f && tip >= 60f) Fail("la vasija tumbada de un empujón no vierte");
        if (push.Poured != null) temp.Add(push.Poured.gameObject);

        Debug.Log($"[Test] Mazmorra viva: vasija rota ({flowInfo}); forma ({shapeInfo}); vasija tumbada vierte ({pouredOil:0.0} de {full:0}); " +
                  $"empujón la vuelca ({tip:0}°); llega a un barril y lo prende; no atraviesa paredes; determinista; " +
                  $"charcos, en llamas y brasero que vuelca ({emberInfo}) " + (ok ? "OK" : "con fallos"));
        Cleanup();
        return ok;

        void Cleanup()
        {
            FloorSlope.TestLowPoint = null;
            FloorSlope.TestTilt = null;
            foreach (var go in temp) if (go != null) Object.DestroyImmediate(go);
            foreach (var p in Object.FindObjectsByType<FirePatch>(FindObjectsSortMode.None))
                if (p.transform.position.x > 1000f) Object.DestroyImmediate(p.gameObject);
            foreach (var p in Object.FindObjectsByType<OilSpill>(FindObjectsSortMode.None))
                if (p.transform.position.x > 1000f) Object.DestroyImmediate(p.gameObject);
            foreach (var p in Object.FindObjectsByType<EmberGroup>(FindObjectsSortMode.None))
                if (p.transform.position.x > 1000f) Object.DestroyImmediate(p.gameObject);
        }
    }
}
