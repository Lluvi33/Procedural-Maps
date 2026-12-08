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
    /// <summary>Antorcha como objeto (en la mano o suelta en el mundo).</summary>
    public const string TorchPath = "Assets/ProcGen/Prefabs/Parts/PG_Torch.prefab";
    public const string BrazierPath = "Assets/ProcGen/Prefabs/Parts/PG_Brazier.prefab";
    const string OldHandPath = "Assets/ProcGen/Prefabs/Parts/PG_HandTorch.prefab";
    static readonly Color FlameLightColor = new Color(1f, 0.62f, 0.3f);

    /// <summary>Crea los prefabs si no existen (o siempre, con rebuild = true).</summary>
    public static void CreateParts(bool rebuild)
    {
        if (AssetDatabase.LoadAssetAtPath<GameObject>(OldHandPath) != null) AssetDatabase.DeleteAsset(OldHandPath);   // sustituido por PG_Torch
        if (!rebuild && AssetDatabase.LoadAssetAtPath<GameObject>(WallPath) != null && AssetDatabase.LoadAssetAtPath<GameObject>(TorchPath) != null
            && AssetDatabase.LoadAssetAtPath<GameObject>(WallPath).GetComponent<Flammable>() != null
            && AssetDatabase.LoadAssetAtPath<GameObject>(BrazierPath) != null
            && AssetDatabase.LoadAssetAtPath<GameObject>(BrazierPath).GetComponent<TippingBrazier>() != null)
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
        var wallFire = wall.AddComponent<Flammable>();
        wallFire.flame = wallFlame;
        wallFire.firePoint = wallPoint;
        wallFire.spreadRadius = 0.5f;
        wallFire.igniteTime = 0.3f;
        wall.AddComponent<WallTorch>();
        Save(wall, WallPath);

        // ---- Antorcha objeto: base del palo en el origen, fuego hacia +Y. Física + fuego + se puede coger.
        var torch = new GameObject("PG_Torch");
        Part(torch.transform, PrimitiveType.Cylinder, "Stick", new Vector3(0f, 0.25f, 0f), new Vector3(0.04f, 0.25f, 0.04f), Vector3.zero, wood);
        Part(torch.transform, PrimitiveType.Cylinder, "Cup", new Vector3(0f, 0.5f, 0f), new Vector3(0.07f, 0.035f, 0.07f), Vector3.zero, metal);
        var torchPoint = new GameObject("FlamePoint").transform;
        torchPoint.SetParent(torch.transform, false);
        torchPoint.localPosition = new Vector3(0f, 0.58f, 0f);
        var torchFlame = Flame(torchPoint, flameMat, 2.4f, 9f, new Vector3(0.09f, 0.16f, 0.09f), 1);   // sombras Medium (512)
        torchFlame.SetActive(false);
        var col = torch.AddComponent<CapsuleCollider>();
        col.direction = 1;
        col.center = new Vector3(0f, 0.27f, 0f);
        col.height = 0.6f;
        col.radius = 0.045f;
        var rb = torch.AddComponent<Rigidbody>();
        rb.mass = 1f;
        rb.linearDamping = 0.1f;
        rb.angularDamping = 0.6f;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        var torchFire = torch.AddComponent<Flammable>();
        torchFire.flame = torchFlame;
        torchFire.firePoint = torchPoint;
        torchFire.spreadRadius = 0.5f;
        torchFire.igniteTime = 0.3f;
        torch.AddComponent<Grabbable>();
        torch.AddComponent<TorchItem>();
        Save(torch, TorchPath);

        // ---- Brasero: pie + cuenco con brasas, pivote en el suelo. Fijo (sin Rigidbody), siempre encendido.
        var brazier = new GameObject("PG_Brazier");
        Part(brazier.transform, PrimitiveType.Cylinder, "Foot", new Vector3(0f, 0.03f, 0f), new Vector3(0.42f, 0.03f, 0.42f), Vector3.zero, metal);
        Part(brazier.transform, PrimitiveType.Cylinder, "Post", new Vector3(0f, 0.38f, 0f), new Vector3(0.1f, 0.34f, 0.1f), Vector3.zero, metal);
        Part(brazier.transform, PrimitiveType.Cylinder, "Bowl", new Vector3(0f, 0.78f, 0f), new Vector3(0.62f, 0.07f, 0.62f), Vector3.zero, metal);
        Part(brazier.transform, PrimitiveType.Sphere, "Coals", new Vector3(0f, 0.84f, 0f), new Vector3(0.5f, 0.1f, 0.5f), Vector3.zero, flameMat);
        var brPoint = new GameObject("FlamePoint").transform;
        brPoint.SetParent(brazier.transform, false);
        brPoint.localPosition = new Vector3(0f, 0.9f, 0f);
        var brFlame = Flame(brPoint, flameMat, 4f, 11f, new Vector3(0.32f, 0.45f, 0.32f), 0);   // sombras Low (256)
        brFlame.SetActive(false);
        // Colisión por piezas (pie, poste, cuenco) y Rigidbody con el peso arriba: se tumba con un buen golpe.
        var foot = brazier.AddComponent<BoxCollider>();
        foot.center = new Vector3(0f, 0.03f, 0f);
        foot.size = new Vector3(0.42f, 0.06f, 0.42f);
        var post = brazier.AddComponent<CapsuleCollider>();
        post.direction = 1;
        post.center = new Vector3(0f, 0.4f, 0f);
        post.height = 0.72f;
        post.radius = 0.06f;
        var bowl = brazier.AddComponent<BoxCollider>();
        bowl.center = new Vector3(0f, 0.8f, 0f);
        bowl.size = new Vector3(0.6f, 0.12f, 0.6f);
        var brRb = brazier.AddComponent<Rigidbody>();
        brRb.mass = 20f;
        brRb.interpolation = RigidbodyInterpolation.Interpolate;
        brRb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        var brFire = brazier.AddComponent<Flammable>();
        brFire.flame = brFlame;
        brFire.firePoint = brPoint;
        brFire.startBurning = true;
        brFire.spreadRadius = 0.7f;   // más grande: se enciende la antorcha más fácil que en una de pared
        brFire.igniteTime = 0.3f;
        brazier.AddComponent<Grabbable>();
        var tip = brazier.AddComponent<TippingBrazier>();
        tip.emberPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(HazardSetup.EmberPath)?.GetComponent<Ember>();
        Save(brazier, BrazierPath);
        AssetDatabase.SaveAssets();
        Debug.Log("[Setup] Prefabs de antorcha creados.");
    }

    /// <summary>
    /// Mano con antorcha bajo la cámara: CameraPivot/HandTorch (HandTorch) con una PG_Torch dentro.
    /// Con equipNow (capturas) la deja ya en la mano y encendida; en la escena lo hace HandTorch al empezar.
    /// </summary>
    public static HandTorch CreateHandRig(Transform cameraPivot, bool asPrefabInstance, bool equipNow)
    {
        // Quita la mano anterior (también la instancia del antiguo PG_HandTorch, que ahora es un "Missing Prefab").
        for (int i = cameraPivot.childCount - 1; i >= 0; i--)
        {
            var c = cameraPivot.GetChild(i).gameObject;
            if (c.name.StartsWith("HandTorch") || PrefabUtility.IsPrefabAssetMissing(c)) Object.DestroyImmediate(c);
        }
        var hand = new GameObject("HandTorch");
        hand.transform.SetParent(cameraPivot, false);
        var ht = hand.AddComponent<HandTorch>();
        hand.transform.localPosition = ht.restPosition;
        hand.transform.localRotation = Quaternion.Euler(ht.restEuler);
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(TorchPath);
        var item = asPrefabInstance ? (GameObject)PrefabUtility.InstantiatePrefab(prefab, hand.transform) : Object.Instantiate(prefab, hand.transform);
        item.name = "Torch";
        item.transform.localPosition = Vector3.zero;
        item.transform.localRotation = Quaternion.identity;
        ht.startingTorch = item.GetComponent<TorchItem>();
        if (equipNow) ht.Equip(ht.startingTorch, true);
        return ht;
    }

    /// <param name="shadowTier">Resolución de sombra en URP: 0 Low, 1 Medium, 2 High.</param>
    internal static GameObject Flame(Transform parent, Material mat, float intensity, float range, Vector3 size, int shadowTier)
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

    internal static void Glow(Material m, Color emission)
    {
        if (!m.HasProperty("_EmissionColor")) return;
        m.SetColor("_EmissionColor", emission);
        // URP solo conserva _EMISSION si el material está marcado como emisivo (si no, lo quita al validar/importar).
        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        m.SetKeyword(new LocalKeyword(m.shader, "_EMISSION"), true);
        EditorUtility.SetDirty(m);
        AssetDatabase.SaveAssetIfDirty(m);
    }

    internal static Material FlameMaterial()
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
        placer.looseTorchPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(TorchPath).GetComponent<TorchItem>();
        placer.brazierPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(BrazierPath).GetComponent<Flammable>();

        // Jugador: vida, usar y agarrar (F), la mano izquierda con su antorcha (clic der.).
        var player = cameraPivot.parent != null ? cameraPivot.parent.gameObject : cameraPivot.gameObject;
        if (player.GetComponent<Health>() == null) player.AddComponent<Health>();
        if (player.GetComponent<CharacterController>() != null && player.GetComponent<BodyPusher>() == null) player.AddComponent<BodyPusher>();
        if (cameraPivot.GetComponent<Interactor>() == null) cameraPivot.gameObject.AddComponent<Interactor>();
        if (cameraPivot.GetComponent<PhysicsGrabber>() == null) cameraPivot.gameObject.AddComponent<PhysicsGrabber>();
        CreateHandRig(cameraPivot, true, false);
        PlayerSetup.SetupPlayer(cameraPivot);   // espada (clic izq.) y barra de hechizos (E)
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
        var fires = placer.Torches.Select(t => t.Fire).ToList();
        var target = placer.Torches.FirstOrDefault(t => !t.IsLit);
        if (target != null)
        {
            var far = target.FlamePosition + Vector3.up * 2f;
            FireSystem.Expose(far, 0.5f, 1f, fires);
            if (target.IsLit) Fail("se encendió desde lejos");
            // Desde el otro lado de la pared (radio grande a propósito): la pared debe impedirlo.
            var behind = target.FlamePosition - target.transform.forward * 0.62f;
            FireSystem.Expose(behind, 0.7f, 1f, fires);
            if (target.IsLit) Fail("se encendió a través de la pared");
            target.Fire.contact = 0f;
            FireSystem.Expose(target.FlamePosition + Vector3.right * 0.2f, 0.5f, 0.2f, fires);
            if (target.IsLit) Fail("se encendió antes de tiempo");
            FireSystem.Expose(target.FlamePosition + Vector3.right * 0.2f, 0.5f, 0.2f, fires);
            if (!target.IsLit) Fail("no se encendió al acercarla");
            if (!target.Flame.activeSelf) Fail("encendida pero sin llama");
        }

        bool igniteOk = target != null && target.IsLit;
        ok &= TestTorchItem(placer, builder);
        ok &= TestHazards(placer);

        // Solo luces de antorcha en el mapa.
        int stripped = TorchOnlyLighting.StripModuleLights(builder);
        var others = builder.MapRoot.GetComponentsInChildren<Light>(true).Where(l => !TorchOnlyLighting.IsTorchLight(l)).ToList();
        if (others.Count > 0) Fail($"quedan {others.Count} luces que no son de antorcha");
        var torchLight = placer.Torches[0].Flame.GetComponent<Light>();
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
                  $"encendido por cercanía OK = {igniteOk}. Culling: {culling.VisibleCount}/{n} módulos visibles desde el spawn.");

        Object.DestroyImmediate(viewer.gameObject);
        culling.viewer = Camera.main != null ? Camera.main.transform : null;
        builder.Clear();
        EditorSceneManager.SaveScene(scene);
        return ok;
    }

    /// <summary>Antorcha como objeto: sueltas en el mapa, en la mano, guardar, volver a encender, lanzar y recoger.</summary>
    static bool TestTorchItem(TorchPlacer placer, MapBuilder builder)
    {
        bool ok = true;
        void Fail(string m) { ok = false; Debug.LogError("[Test] Antorcha objeto: " + m); }

        // Sueltas por el mapa: deterministas, apagadas y que se puedan coger con F.
        int expected = placer.looseTorches + (placer.looseInStartRoom ? 1 : 0);
        if (placer.looseTorchPrefab == null) Fail("el TorchPlacer no tiene prefab de antorcha suelta");
        else
        {
            // Puede salir alguna menos si no encuentra un hueco libre en el suelo.
            if (placer.LooseTorches.Count == 0 || placer.LooseTorches.Count > expected) Fail($"sueltas {placer.LooseTorches.Count}, esperadas hasta {expected}");
            if (placer.LooseTorches.Any(t => t.IsLit)) Fail("alguna suelta empieza encendida");
            var pos = placer.LooseTorches.Select(t => t.transform.position).ToList();
            placer.Place(builder);
            if (placer.LooseTorches.Count != pos.Count || placer.LooseTorches.Where((t, i) => (t.transform.position - pos[i]).sqrMagnitude > 1e-6f).Any())
                Fail("las sueltas no son deterministas");
            Physics.SyncTransforms();
            if (placer.brazierPrefab != null && placer.braziers > 0)
            {
                if (placer.Braziers.Count == 0 || placer.Braziers.Count > placer.braziers) Fail($"braseros {placer.Braziers.Count}, esperados hasta {placer.braziers}");
                if (placer.Braziers.Any(x => !x.IsBurning)) Fail("algún brasero empieza apagado");
                var bpos = placer.Braziers.Select(x => x.transform.position).ToList();
                placer.Place(builder);
                if (placer.Braziers.Count != bpos.Count || placer.Braziers.Where((x, i) => (x.transform.position - bpos[i]).sqrMagnitude > 1e-6f).Any())
                    Fail("los braseros no son deterministas");
            }
            var lt = placer.LooseTorches.FirstOrDefault();
            if (lt != null && !(Interactor.Look(lt.transform.position + Vector3.up, Vector3.down, 2f, null, out _) is TorchItem))
                Fail("una antorcha suelta no se detecta como usable (F)");
        }

        // En la mano.
        var rig = new GameObject("TestPlayer");
        var pivot = new GameObject("Cam").transform;
        pivot.SetParent(rig.transform, false);
        rig.transform.position = builder.GetSpawnPoint().position;
        pivot.localPosition = Vector3.up * 1.6f;
        var ht = CreateHandRig(pivot, false, true);
        var inter = pivot.gameObject.AddComponent<Interactor>();
        var item = ht.Current;
        TorchItem other = null;
        if (item == null || !ht.IsHolding) Fail("no empieza en la mano");
        else
        {
            var col = item.GetComponent<Collider>();
            if (!item.IsLit) Fail("no empieza encendida");
            if (!item.Body.isKinematic || col.enabled) Fail("en la mano debería ir sin física ni colisión");

            ht.ToggleStore();
            if (!ht.IsStored || item.IsLit || item.gameObject.activeSelf) Fail("al guardarla debería apagarse y ocultarse");
            ht.ToggleStore();
            if (!ht.IsHolding || item.IsLit) Fail("al sacarla debería volver a la mano apagada");

            // Se vuelve a encender en una antorcha de pared encendida...
            var lit = placer.Torches.FirstOrDefault(t => t.IsLit);
            if (lit == null) Fail("no hay antorchas de pared encendidas para probar");
            else
            {
                ht.transform.position += lit.FlamePosition + lit.transform.forward * 0.25f - item.Fire.FirePosition;
                Physics.SyncTransforms();
                FireSystem.Spread(lit.Fire, 0.2f);
                FireSystem.Spread(lit.Fire, 0.2f);
                if (!item.IsLit) Fail("no se vuelve a encender en una antorcha de pared");
            }
            // En un brasero se enciende desde algo más lejos (0,6 m, radio 0,7).
            var br = placer.Braziers.FirstOrDefault();
            if (br != null)
            {
                ht.ToggleStore();
                ht.ToggleStore();   // apagada otra vez
                ht.transform.position += br.FirePosition + br.transform.right * 0.6f - item.Fire.FirePosition;
                Physics.SyncTransforms();
                FireSystem.Spread(br, 0.2f);
                FireSystem.Spread(br, 0.2f);
                if (!item.IsLit) Fail("no se enciende en un brasero");
            }
            // ...y encendida enciende una de pared.
            var unlit = placer.Torches.FirstOrDefault(t => !t.IsLit);
            if (unlit != null && item.IsLit)
            {
                ht.transform.position += unlit.FlamePosition + unlit.transform.forward * 0.25f - item.Fire.FirePosition;
                Physics.SyncTransforms();
                FireSystem.Spread(item.Fire, 0.2f);
                FireSystem.Spread(item.Fire, 0.2f);
                if (!unlit.IsLit) Fail("la antorcha de la mano no enciende una de pared");
            }

            ht.Throw();
            if (ht.Current != null || item.CurrentState != TorchItem.State.World || item.Body.isKinematic || !col.enabled || item.transform.parent != null)
                Fail("al lanzarla debería quedar suelta, con física y colisión");
            if (item.Body.linearVelocity.magnitude < 5f) Fail("lanzada sin velocidad");
            if (item.staysLitWhenThrown && !item.IsLit) Fail("se apagó al lanzarla");

            if (!item.CanInteract(inter)) Fail("no se puede recoger con F");
            else
            {
                item.Interact(inter);
                if (!ht.IsHolding || ht.Current != item) Fail("al recogerla no vuelve a la mano");
            }

            // Coger otra con una en la mano: suelta la que lleva.
            other = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(TorchPath)).GetComponent<TorchItem>();
            other.Interact(inter);
            if (ht.Current != other || item.CurrentState != TorchItem.State.World) Fail("al coger otra no suelta la anterior");
        }

        Object.DestroyImmediate(rig);
        if (item != null) Object.DestroyImmediate(item.gameObject);
        if (other != null) Object.DestroyImmediate(other.gameObject);
        Debug.Log($"[Test] Antorcha objeto: {placer.LooseTorches.Count} sueltas y {placer.Braziers.Count} braseros en el mapa; mano/guardar/encender/lanzar/recoger " + (ok ? "OK" : "con fallos"));
        return ok;
    }

    /// <summary>Vida y explosiones: daño, muerte, revivir; la explosión daña lo que ve, no a través de paredes, y prende fuego.</summary>
    static bool TestHazards(TorchPlacer placer)
    {
        bool ok = true;
        void Fail(string m) { ok = false; Debug.LogError("[Test] Daño: " + m); }

        var hgo = new GameObject("TestHealth");
        var h = hgo.AddComponent<Health>();
        int died = 0;
        h.Died += (_, __) => died++;
        h.Damage(new DamageInfo(30f, DamageType.Generic));
        if (Mathf.Abs(h.Current - 70f) > 0.01f) Fail($"vida {h.Current} tras 30 de daño");
        h.Damage(new DamageInfo(100f, DamageType.Generic));
        h.Damage(new DamageInfo(10f, DamageType.Generic));
        if (!h.IsDead || died != 1) Fail($"muerte: IsDead {h.IsDead}, avisos {died}");
        h.Revive();
        if (h.IsDead || Mathf.Abs(h.Current - h.max) > 0.01f) Fail("no revive");
        Object.DestroyImmediate(hgo);

        var t = placer.Torches.FirstOrDefault(x => !x.IsLit) ?? placer.Torches.FirstOrDefault();
        if (t == null) { Fail("no hay antorchas para la prueba de explosión"); return ok; }
        t.SetLit(false);
        var fwd = t.transform.forward;
        var center = t.FlamePosition + fwd * 0.6f;
        Health Dummy(string name, Vector3 p)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.position = p;
            go.transform.localScale = Vector3.one * 0.4f;
            return go.AddComponent<Health>();
        }
        var front = Dummy("TestFront", center + fwd * 1.2f);
        var back = Dummy("TestBehindWall", t.transform.position - fwd * 0.9f);
        Physics.SyncTransforms();
        int hurt = Hazards.Explosion(center, 3f, 50f, 5f);
        if (front.Current >= front.max) Fail("la explosión no daña lo que tiene delante");
        if (back.Current < back.max) Fail("la explosión daña a través de la pared");
        if (!t.IsLit) Fail("la explosión no prende la antorcha cercana");
        Debug.Log($"[Test] Daño: vida/muerte/revivir OK; explosión: {hurt} dañados, delante {front.Current:0}/100, tras la pared {back.Current:0}/100, antorcha prendida {t.IsLit}");
        Object.DestroyImmediate(front.gameObject);
        Object.DestroyImmediate(back.gameObject);
        return ok;
    }
}
