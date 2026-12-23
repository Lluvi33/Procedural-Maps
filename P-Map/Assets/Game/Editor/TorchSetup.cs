using System.Collections.Generic;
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

    // Luz de cada fuego: x = intensidad, y = alcance (m). 2026-12-09 se subieron (más área; el brasero, más):
    // antes pared 3/9, mano 2,4/9 y brasero 4/11. 2026-12-16 otra vez (petición: "reduce la oscuridad general y aumenta el
    // área de iluminación de los calderos"): pared 3,6/13 → 4,2/15, mano 2,8/12 → 3,2/14, brasero 6,5/18 → 9/26.
    // 2026-12-16 (tarde, tras probarlo: "la visibilidad es una mierda, se ve casi todo y las antorchas no sirven"): las luces
    // fijas, cortas, para que la antorcha del jugador sea la que importa: pared 2,5/8, brasero 5/12 (la de mano la pone
    // TorchLighting: 4/7).
    // 2026-12-22 ("las antorchas deberían iluminar hasta mucho más lejos... un brasero debería iluminar la sala entera"): pared
    // 3,5/14 y brasero 6/18; la luz que rebota y llena la sala la pone RoomGlow.
    public static readonly Vector2 WallLight = new Vector2(3.5f, 14f), HandLight = new Vector2(3.2f, 14f), BrazierLight = new Vector2(6f, 18f);
    /// <summary>Valores de antes (UpgradeFlames pasa los prefabs que sigan con alguno de ellos a los de ahora).</summary>
    static readonly Vector2[] OldWallLights = { new Vector2(3f, 9f), new Vector2(3.6f, 13f), new Vector2(4.2f, 15f), new Vector2(2.5f, 8f) },
        OldHandLights = { new Vector2(2.4f, 9f), new Vector2(2.8f, 12f) },
        OldBrazierLights = { new Vector2(4f, 11f), new Vector2(6.5f, 18f), new Vector2(9f, 26f), new Vector2(5f, 12f) };
    /// <summary>Antorcha objeto (mano o suelo): tope de luz sobre lo más cercano (TorchFlame.maxSurfaceLight).
    /// Con 5 (primera prueba) la pared pegada se veía lavada; con 2 queda naranja.</summary>
    public const float HandSurfaceLight = 2f;
    /// <summary>Antorcha de pared: su luz se aparta 0,8 m de la pared (con 0,6, la pared de al lado salía lavada).</summary>
    public const float WallSurfaceDistance = 0.8f;

    // Fuego de partículas de cada llama (paquete Free Fire VFX de Vefects, 2026-12-09): prefab, escala y si lleva
    // distorsión de calor (en la mano no: deformaría media pantalla).
    const string FxDir = "Assets/Vefects/Free Fire VFX URP/Particles/";
    public static readonly (string path, float scale, bool haze) WallFx = (FxDir + "VFX_Fire_01_Small.prefab", 0.38f, true),
        HandFx = (FxDir + "VFX_Fire_01_Small.prefab", 0.28f, false), BrazierFx = (FxDir + "VFX_Fire_01_Medium.prefab", 0.55f, true);
    /// <summary>Escalas de pruebas anteriores (2026-12-09: 0,3 / 0,25 / 0,4, se veía pequeño): se cambian solas.</summary>
    static readonly float[] OldFxScales = { 0.3f, 0.25f, 0.4f };
    // Copias de sus materiales (no se tocan los del paquete): su "Depth Fade" de 1 m borra las llamas a menos de 1 m
    // de lo que tienen detrás, y una antorcha está a 20-40 cm de la pared.
    const string FxMatDir = "Assets/ProcGen/Materials/FireFx";
    public const float FxDepthFade = 0.08f;

    /// <summary>Crea los prefabs si no existen (o siempre, con rebuild = true).</summary>
    public static void CreateParts(bool rebuild)
    {
        if (AssetDatabase.LoadAssetAtPath<GameObject>(OldHandPath) != null) AssetDatabase.DeleteAsset(OldHandPath);   // sustituido por PG_Torch
        if (!rebuild && AssetDatabase.LoadAssetAtPath<GameObject>(WallPath) != null && AssetDatabase.LoadAssetAtPath<GameObject>(TorchPath) != null
            && AssetDatabase.LoadAssetAtPath<GameObject>(WallPath).GetComponent<Flammable>() != null
            && AssetDatabase.LoadAssetAtPath<GameObject>(BrazierPath) != null
            && AssetDatabase.LoadAssetAtPath<GameObject>(BrazierPath).GetComponent<TippingBrazier>() != null)
        {
            UpgradeFlames();
            return;
        }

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
        var wallFlame = Flame(wallPoint, flameMat, WallLight.x, WallLight.y, new Vector3(0.13f, 0.22f, 0.13f), 0, WallFx);   // sombras Low (256)
        var wallTf = wallFlame.GetComponent<TorchFlame>();
        wallTf.minSurfaceDistance = WallSurfaceDistance;
        wallTf.maxOffset = WallSurfaceDistance + 0.05f;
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
        var torchFlame = Flame(torchPoint, flameMat, HandLight.x, HandLight.y, new Vector3(0.09f, 0.16f, 0.09f), 1, HandFx);   // sombras Medium (512)
        torchFlame.GetComponent<TorchFlame>().maxSurfaceLight = HandSurfaceLight;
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
        var brFlame = Flame(brPoint, flameMat, BrazierLight.x, BrazierLight.y, new Vector3(0.32f, 0.45f, 0.32f), 0, BrazierFx);   // sombras Low (256)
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
        hand.AddComponent<TorchMarker>();   // alzada contra una pared: marcas de carbón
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

    /// <summary>¿Queda algún prefab de fuego (pared, objeto, brasero) con la luz de antes? Barato: no abre los prefabs.</summary>
    public static bool LightsNeedUpgrade()
    {
        foreach (var (path, olds) in new[] { (WallPath, OldWallLights), (TorchPath, OldHandLights), (BrazierPath, OldBrazierLights) })
        {
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (go == null) continue;
            foreach (var tf in go.GetComponentsInChildren<TorchFlame>(true))
                if (tf.flameLight != null && olds.Any(o => Mathf.Approximately(tf.baseIntensity, o.x) && Mathf.Approximately(tf.flameLight.range, o.y)))
                    return true;
        }
        return false;
    }

    /// <summary>
    /// Prefabs ya creados: sube intensidad y alcance de su luz a los valores nuevos si siguen con los antiguos
    /// (si se han ajustado a mano, no se tocan), pone el tope junto a paredes de la antorcha objeto y cambia la
    /// llama de malla por el fuego de partículas (si está el paquete).
    /// </summary>
    public static void UpgradeFlames()
    {
        var list = new[]
        {
            (WallPath, OldWallLights, WallLight, WallFx),
            (TorchPath, OldHandLights, HandLight, HandFx),
            (BrazierPath, OldBrazierLights, BrazierLight, BrazierFx),
        };
        foreach (var (path, olds, now, fire) in list)
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(path) == null) continue;
            var root = PrefabUtility.LoadPrefabContents(path);
            var notes = new List<string>();
            foreach (var tf in root.GetComponentsInChildren<TorchFlame>(true))
            {
                var l = tf.flameLight;
                if (l == null) continue;
                var old = olds.FirstOrDefault(o => Mathf.Approximately(tf.baseIntensity, o.x) && Mathf.Approximately(l.range, o.y));
                bool atOld = old != Vector2.zero;
                bool atNow = Mathf.Approximately(tf.baseIntensity, now.x) && Mathf.Approximately(l.range, now.y);
                if (atOld)
                {
                    tf.baseIntensity = now.x;
                    l.intensity = now.x;
                    l.range = now.y;
                    notes.Add($"luz {old.x}/{old.y} m → {now.x}/{now.y} m");
                }
                // Tope junto a paredes de la antorcha objeto (campo nuevo, 2026-12-09; 5 fue la primera prueba),
                // solo si la luz sigue con los valores del setup.
                if ((atOld || atNow) && path == TorchPath && (tf.maxSurfaceLight == 0f || Mathf.Approximately(tf.maxSurfaceLight, 5f))
                    && !Mathf.Approximately(tf.maxSurfaceLight, HandSurfaceLight))
                {
                    tf.maxSurfaceLight = HandSurfaceLight;
                    notes.Add($"tope junto a paredes {HandSurfaceLight}");
                }
                if (path == WallPath && Mathf.Approximately(tf.minSurfaceDistance, 0.6f) && Mathf.Approximately(tf.maxOffset, 0.7f))
                {
                    tf.minSurfaceDistance = WallSurfaceDistance;
                    tf.maxOffset = WallSurfaceDistance + 0.05f;
                    notes.Add($"luz a {WallSurfaceDistance} m de la pared");
                }
                if (tf.fx == null)
                {
                    tf.fx = AddFx(tf.transform, fire);
                    if (tf.fx != null)
                    {
                        if (tf.flameMesh != null) Object.DestroyImmediate(tf.flameMesh.gameObject);
                        tf.flameMesh = null;
                        notes.Add("fuego de partículas");
                    }
                }
                else
                {
                    if (FixFx(tf.fx)) notes.Add("ajustes del fuego");
                    float sc = tf.fx.localScale.x;
                    if (!Mathf.Approximately(sc, fire.scale) && OldFxScales.Any(o => Mathf.Approximately(o, sc)))
                    {
                        tf.fx.localScale = Vector3.one * fire.scale;
                        notes.Add($"fuego ×{fire.scale}");
                    }
                }
            }
            if (notes.Count > 0)
            {
                PrefabUtility.SaveAsPrefabAsset(root, path);
                Debug.Log($"[Setup] {System.IO.Path.GetFileNameWithoutExtension(path)}: {string.Join(", ", notes.Distinct())}");
            }
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    /// <summary>
    /// Fuego del paquete Vefects bajo la llama (copia desempaquetada), sin sus luces (la luz es la de la llama, con
    /// sombras) ni su sonido. Null si el paquete no está: entonces se queda la llama de malla.
    /// </summary>
    internal static Transform AddFx(Transform flame, (string path, float scale, bool haze) fire)
    {
        var src = fire.path != null ? AssetDatabase.LoadAssetAtPath<GameObject>(fire.path) : null;
        if (src == null)
        {
            if (fire.path != null) Debug.LogWarning("[Setup] No encuentro el fuego " + fire.path + ": se queda la llama sencilla.");
            return null;
        }
        var go = (GameObject)PrefabUtility.InstantiatePrefab(src, flame);
        PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        go.name = "FireFx";
        go.transform.localPosition = Vector3.down * 0.045f;   // desde el borde de la copa / las brasas
        go.transform.localRotation = Quaternion.identity;
        go.transform.localScale = Vector3.one * fire.scale;
        var drop = go.GetComponentsInChildren<ParticleSystem>(true)
            .Where(p => p.lights.enabled || (!fire.haze && p.name.Contains("Distortion"))).Select(p => p.gameObject).ToList();
        foreach (var d in drop) Object.DestroyImmediate(d);
        foreach (var a in go.GetComponentsInChildren<AudioSource>(true)) Object.DestroyImmediate(a);
        // Los sistemas sin dibujo (la raíz) no emiten: el culling enciende todos los renderers de la sala.
        foreach (var p in go.GetComponentsInChildren<ParticleSystem>(true))
            if (!p.GetComponent<ParticleSystemRenderer>().enabled) { var em = p.emission; em.enabled = false; }
        FixFx(go.transform);
        return go.transform;
    }

    // Fuegos pequeños (2026-12-09): variante "Simple" del paquete (solo llamas, sin chispas ni cenizas), sin distorsión.
    public static readonly (string path, float scale, bool haze) SmallFx = (FxDir + "VFX_Fire_01_Small_Simple.prefab", 1f, false),
        RopeFx = (FxDir + "VFX_Fire_01_Small_Simple.prefab", 0.18f, false), FuseFx = (FxDir + "VFX_Fire_01_Small_Simple.prefab", 0.12f, false);

    /// <summary>
    /// Fuego ancho (variante Medium "Simple"; escala 1 ≈ 1,1 m de alto y 45 cm de ancho) para lo que arde en el suelo o
    /// envuelve un objeto: aceite, charco, "en llamas". Pocas llamas grandes: muchas pequeñas parecían pelillos
    /// amarillos (queja del usuario, 2026-12-09).
    /// </summary>
    public static readonly (string path, float scale, bool haze) WideFx = (FxDir + "VFX_Fire_01_Medium_Simple.prefab", 1f, false);

    /// <summary>Fuego suelto (<see cref="WideFx"/>) para lo que crea llamas en juego: el aceite derramado.</summary>
    public const string FireFxPath = "Assets/ProcGen/Prefabs/Parts/PG_FireFx.prefab";

    /// <summary>Tamaño de partícula de las llamas de un fuego (0,75 en Small, 1,5 en Medium): para saber de cuál se hizo.</summary>
    public static float FxFlameSize(Transform fx)
    {
        if (fx == null) return 0f;
        var ps = fx.GetComponentsInChildren<ParticleSystem>(true).FirstOrDefault(p => p.name == "Flames");
        return ps != null ? ps.main.startSize.constantMax : 0f;
    }

    /// <summary>
    /// Crea <see cref="FireFxPath"/> si no existe o si sigue siendo el pequeño de antes (se rehace en el mismo sitio:
    /// conserva su GUID, así el derrame lo sigue usando). Null si falta el paquete.
    /// </summary>
    public static GameObject FireFxPrefab()
    {
        var p = AssetDatabase.LoadAssetAtPath<GameObject>(FireFxPath);
        if (p != null && FxFlameSize(p.transform) >= 1f) return p;
        var holder = new GameObject("tmp");
        var fx = AddFx(holder.transform, WideFx);
        if (fx == null) { Object.DestroyImmediate(holder); return p; }
        fx.SetParent(null, false);
        fx.name = "PG_FireFx";
        fx.localPosition = Vector3.zero;
        if (p != null) Debug.Log("[Setup] PG_FireFx: llamas más anchas (Medium)");
        p = PrefabUtility.SaveAsPrefabAsset(fx.gameObject, FireFxPath);
        Object.DestroyImmediate(fx.gameObject);
        Object.DestroyImmediate(holder);
        return p;
    }

    /// <summary>
    /// Prefab ya creado con llamas de <see cref="TorchFlame"/> de malla (cuerdas de la guillotina, mecha del barril):
    /// las cambia por fuego de partículas.
    /// </summary>
    public static void UpgradeFlameFx(string path, (string path, float scale, bool haze) fire)
    {
        var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (asset == null || asset.GetComponentsInChildren<TorchFlame>(true).All(t => t.fx != null)) return;
        var root = PrefabUtility.LoadPrefabContents(path);
        int n = 0;
        foreach (var tf in root.GetComponentsInChildren<TorchFlame>(true))
        {
            if (tf.fx != null) continue;
            tf.fx = AddFx(tf.transform, fire);
            if (tf.fx == null) continue;
            if (tf.flameMesh != null) Object.DestroyImmediate(tf.flameMesh.gameObject);
            tf.flameMesh = null;
            n++;
        }
        if (n > 0)
        {
            PrefabUtility.SaveAsPrefabAsset(root, path);
            Debug.Log($"[Setup] {System.IO.Path.GetFileNameWithoutExtension(path)}: fuego de partículas en {n} llamas");
        }
        PrefabUtility.UnloadPrefabContents(root);
    }

    /// <summary>
    /// Ajusta el fuego del paquete a una llama pequeña. True si ha cambiado algo.
    /// - Simulación en local con escala de la jerarquía: en espacio mundo Unity encoge el tamaño pero no la velocidad
    ///   (salía una columna de motas de 1 m). En local todo encoge junto, y en la mano no se queda atrás al andar.
    /// - Copias de sus materiales con el Depth Fade corto.
    /// </summary>
    static bool FixFx(Transform fx)
    {
        bool changed = false;
        foreach (var ps in fx.GetComponentsInChildren<ParticleSystem>(true))
        {
            var main = ps.main;
            if (main.simulationSpace != ParticleSystemSimulationSpace.Local || main.scalingMode != ParticleSystemScalingMode.Hierarchy)
            {
                main.simulationSpace = ParticleSystemSimulationSpace.Local;
                main.scalingMode = ParticleSystemScalingMode.Hierarchy;
                changed = true;
            }
        }
        foreach (var r in fx.GetComponentsInChildren<ParticleSystemRenderer>(true))
        {
            var mats = r.sharedMaterials;
            bool c = false;
            for (int i = 0; i < mats.Length; i++)
            {
                var m = FxMaterial(mats[i]);
                if (m != mats[i]) { mats[i] = m; c = true; }
            }
            if (c) { r.sharedMaterials = mats; changed = true; }
        }
        return changed;
    }

    /// <summary>
    /// Copia del material del paquete: Depth Fade corto, brillo ×0,25 (con 20-42, pensado para bloom, el naranja se
    /// satura y sale amarillo verdoso) y, en las llamas, más cuerpo (OpacityBoost 3). Se crea una vez; los ajustes se
    /// ponen solo si la copia sigue con el brillo del paquete (si se ha tocado a mano, no se pisa).
    /// </summary>
    static Material FxMaterial(Material src)
    {
        if (src == null || !src.HasProperty("_DepthFade")) return src;
        string srcPath = AssetDatabase.GetAssetPath(src);
        if (srcPath.StartsWith(FxMatDir))   // ya es una copia: buscar su original para ver si está sin ajustar
        {
            var orig = AssetDatabase.FindAssets(src.name.Replace("M_Fx_", "M_VFX_") + " t:Material", new[] { "Assets/Vefects" })
                .Select(g => AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(g))).FirstOrDefault(x => x != null && x.name == src.name.Replace("M_Fx_", "M_VFX_"));
            if (orig != null) TuneFxMaterial(src, orig);
            return src;
        }
        string path = $"{FxMatDir}/M_Fx_{src.name.Replace("M_VFX_", "")}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            if (!AssetDatabase.IsValidFolder(FxMatDir)) AssetDatabase.CreateFolder("Assets/ProcGen/Materials", "FireFx");
            m = new Material(src);
            AssetDatabase.CreateAsset(m, path);
        }
        TuneFxMaterial(m, src);
        return m;
    }

    public const float FxEmission = 0.25f, FxFlameOpacity = 3f;
    /// <summary>Brillos de pruebas anteriores (×1 = el del paquete; ×0,12 salía apagado): se cambian solos.</summary>
    static readonly float[] OldFxEmission = { 1f, 0.12f };

    static void TuneFxMaterial(Material m, Material src)
    {
        const string E = "_EmissionIntensity";
        if (!m.HasProperty(E) || Mathf.Approximately(m.GetFloat(E), src.GetFloat(E) * FxEmission)
            || !OldFxEmission.Any(k => Mathf.Approximately(m.GetFloat(E), src.GetFloat(E) * k))) return;
        m.SetFloat(E, src.GetFloat(E) * FxEmission);
        m.SetFloat("_DepthFade", FxDepthFade);
        if (src.name.Contains("Fire") && m.HasProperty("_OpacityBoost")) m.SetFloat("_OpacityBoost", FxFlameOpacity);
        EditorUtility.SetDirty(m);
        AssetDatabase.SaveAssetIfDirty(m);
    }

    public const string PostProfilePath = "Assets/Settings/VP_Dungeon.asset";

    /// <summary>
    /// Tonemapping Neutral: lo muy iluminado se va comprimiendo en vez de quemarse en blanco (antes no había
    /// postproceso). Perfil (solo se crea si no existe) + objeto "Postproceso" con un Volume global + postproceso
    /// en la cámara del jugador.
    /// </summary>
    public static void SetupPostProcessing(Camera cam)
    {
        var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(PostProfilePath);
        if (profile == null)
        {
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, PostProfilePath);
            var tm = profile.Add<Tonemapping>(true);
            tm.mode.Override(TonemappingMode.Neutral);
            tm.name = "Tonemapping";
            tm.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
            AssetDatabase.AddObjectToAsset(tm, profile);
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
            Debug.Log("[Setup] Perfil de postproceso creado: " + PostProfilePath);
        }
        var volume = Object.FindObjectsByType<Volume>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault(v => v.sharedProfile == profile);
        if (volume == null)
        {
            volume = new GameObject("Postproceso").AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = profile;
            EditorUtility.SetDirty(volume);
        }
        if (cam != null)
        {
            var data = cam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            EditorUtility.SetDirty(data);
        }
    }

    /// <param name="shadowTier">Resolución de sombra en URP: 0 Low, 1 Medium, 2 High.</param>
    /// <param name="fire">Fuego de partículas (path null = llama de malla de tamaño 'size').</param>
    internal static GameObject Flame(Transform parent, Material mat, float intensity, float range, Vector3 size, int shadowTier,
        (string path, float scale, bool haze) fire = default)
    {
        var flame = new GameObject("Flame");
        flame.transform.SetParent(parent, false);
        var fx = AddFx(flame.transform, fire);
        var mesh = fx != null ? null : Part(flame.transform, PrimitiveType.Sphere, "FlameMesh", new Vector3(0f, size.y * 0.3f, 0f), size, Vector3.zero, mat);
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
        tf.flameMesh = mesh != null ? mesh.transform : null;
        tf.fx = fx;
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

    /// <summary>Carbón de las marcas: casi negro, mate, iluminado (en la oscuridad no brilla).</summary>
    internal static Material MarkMaterial()
    {
        var m = ProjectSetup.Mat("M_TorchMark", TorchMarks.Charcoal, null);
        if (m.HasProperty("_Smoothness") && m.GetFloat("_Smoothness") > 0.05f)
        {
            m.SetFloat("_Smoothness", 0.05f);
            EditorUtility.SetDirty(m);
            AssetDatabase.SaveAssetIfDirty(m);
        }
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
        var marks = builder.GetComponent<TorchMarks>();
        if (marks == null) marks = builder.gameObject.AddComponent<TorchMarks>();
        marks.material = MarkMaterial();
        EditorUtility.SetDirty(marks);
        ConfigureShadowAtlas();
        SetupPostProcessing(cameraPivot.GetComponent<Camera>());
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
        ok &= TestMarks(builder, culling);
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
            int maxBraziers = placer.braziers + placer.corridorBraziers + (placer.extraBrazierChance > 0f ? 1 : 0);
            if (placer.brazierPrefab != null && maxBraziers > 0)
            {
                if (placer.Braziers.Count == 0 || placer.Braziers.Count > maxBraziers) Fail($"braseros {placer.Braziers.Count}, esperados hasta {maxBraziers}");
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

    // ------------------------------------------------------------------ marcas de carbón

    /// <summary>
    /// Marcas: pegadas a la superficie y de cara a quien mira, la antorcha toca el punto sin cruzar la cámara,
    /// se cortan en las esquinas, no en lo que se mueve ni fuera de alcance ni con la antorcha guardada,
    /// trazos largos que siguen, tope, una malla por módulo que se oculta con él y un mapa nuevo las borra.
    /// </summary>
    static bool TestMarks(MapBuilder builder, MapCulling culling)
    {
        bool ok = true;
        void Fail(string m) { ok = false; Debug.LogError("[Test] Marcas: " + m); }
        var marks = builder.GetComponent<TorchMarks>();
        if (marks == null) { Fail("el MapBuilder no tiene TorchMarks"); return false; }
        if (marks.material == null) Fail("TorchMarks sin material");
        marks.Clear();
        var temp = new List<GameObject>();
        var o = new Vector3(1060f, 0f, 0f);
        const float face = 1.2f;   // cara de la pared de prueba (z), mirando a -z
        int maxPoints = marks.maxPoints, maxStroke = marks.maxStrokePoints;
        var oldViewer = culling.viewer;
        float oldDistance = culling.viewDistance;
        float oldFogStart = RenderSettings.fogStartDistance, oldFogEnd = RenderSettings.fogEndDistance; // Rebuild pone la niebla a 4 m: que no se guarde en la escena
        string summary = "";
        try
        {
            GameObject Box(Vector3 c, Vector3 size)
            {
                var b = GameObject.CreatePrimitive(PrimitiveType.Cube);
                temp.Add(b);
                b.transform.position = c;
                b.transform.localScale = size;
                return b;
            }
            Box(o + new Vector3(0f, -0.5f, 2f), new Vector3(6f, 1f, 8f));     // suelo (cara en y = 0)
            Box(o + new Vector3(0f, 1.5f, face + 0.1f), new Vector3(6f, 3f, 0.2f));
            var root = new GameObject("TestPlayer");
            temp.Add(root);
            root.transform.position = o;
            var eye = new GameObject("Eye").transform;
            eye.SetParent(root.transform, false);
            eye.localPosition = new Vector3(0f, 1.6f, 0f);
            var hand = CreateHandRig(eye, false, true);
            var marker = hand.GetComponent<TorchMarker>();
            if (marker == null) { Fail("la mano no tiene TorchMarker"); return false; }
            Physics.SyncTransforms();

            void Move(float z) { root.transform.position = o + new Vector3(0f, 0f, z); }
            void Sweep(Vector3 a, Vector3 b, bool release = true)
            {
                int steps = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(a, b) / 0.02f));
                for (int i = 0; i <= steps; i++)
                {
                    eye.rotation = Quaternion.LookRotation(Vector3.Lerp(a, b, (float)i / steps) - eye.position);
                    marker.Step(true);
                }
                if (release) marker.Step(false);
            }
            Vector3 W(float x, float y) => o + new Vector3(x, y, face);

            // 0. Lo que lo activa: alzar la antorcha (clic derecho) contra la pared dibuja; sin alzarla, no.
            var setRaise = typeof(HandTorch).GetProperty("RaiseHeld").GetSetMethod(true);
            var update = typeof(TorchMarker).GetMethod("Update", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            void Frame(bool raised) { setRaise.Invoke(hand, new object[] { raised }); update.Invoke(marker, null); }
            eye.rotation = Quaternion.LookRotation(W(0f, 1.5f) - eye.position);
            Frame(false);
            if (marker.IsDrawing) Fail("dibuja sin alzar la antorcha");
            Frame(true);
            if (!marker.IsDrawing) Fail("alzada contra la pared no dibuja");
            Frame(false);
            if (marker.IsDrawing) Fail("sigue dibujando al bajarla");
            eye.rotation = Quaternion.LookRotation(Vector3.back);   // alzada al aire (detrás no hay nada): no dibuja
            Frame(true);
            if (marker.IsDrawing) Fail("alzada al aire dibuja");
            Frame(false);
            marks.Clear();

            // 1. Una raya en la pared: un trazo pegado a ella; la antorcha toca el punto sin cruzar la cámara.
            Sweep(W(-0.4f, 1.5f), W(0.4f, 1.5f), false);
            marker.PoseHand(1f);
            var fire = hand.Current.Fire.FirePosition;
            float tipErr = Vector3.Distance(fire, marker.Target);
            if (tipErr > 0.01f) Fail($"la antorcha no llega al punto que dibuja ({tipErr:0.000} m)");
            if (Mathf.Abs(marker.Target.z - (o.z + face - marker.tipGap)) > 0.005f) Fail("la cabeza de la antorcha no queda delante de la pared");
            float camGap = HandleUtility.DistancePointLine(eye.position, hand.transform.position, fire);
            if (camGap < 0.15f) Fail($"el palo pasa por la cámara ({camGap:0.00} m)");
            marker.Step(false);
            // Pared muy cerca (0,4 m): tampoco.
            Move(face - 0.4f);
            Sweep(W(0.1f, 1.4f), W(0.2f, 1.4f), false);
            marker.PoseHand(1f);
            float camGapNear = HandleUtility.DistancePointLine(eye.position, hand.transform.position, hand.Current.Fire.FirePosition);
            if (camGapNear < 0.15f) Fail($"con la pared cerca el palo pasa por la cámara ({camGapNear:0.00} m)");
            marker.Step(false);
            Move(0f);
            if (marks.StrokeCount != 2) Fail($"dos rayas dan {marks.StrokeCount} trazos");
            var s0 = marks.GetStroke(0);
            int linePoints = s0.Count;
            if (linePoints < 30) Fail($"pocos puntos en 80 cm ({linePoints})");
            for (int i = 1; i < s0.Count; i++)
                if (Vector3.Distance(s0.Point(i), s0.Point(i - 1)) < marker.spacing * 0.99f) { Fail("puntos más juntos que 'spacing'"); break; }
            for (int i = 0; i < s0.Count; i++)
                if (Mathf.Abs(s0.Point(i).z - (o.z + face)) > 0.002f) { Fail("un punto no está en la pared"); break; }
            marks.Flush();
            var mr = marks.ChunkRenderer(-1);
            var mesh = mr != null ? mr.GetComponent<MeshFilter>().sharedMesh : null;
            if (mesh == null || mesh.vertexCount != 2 * marks.PointCount) Fail($"malla rara ({(mesh != null ? mesh.vertexCount : 0)} vértices para {marks.PointCount} puntos)");
            else
            {
                var vs = mesh.vertices;
                var tris = mesh.triangles;
                float z = o.z + face - marks.lift;
                if (vs.Any(v => Mathf.Abs(v.z - z) > 0.0005f)) Fail("la cinta no está separada 'lift' de la pared");
                for (int i = 0; i < tris.Length; i += 3)
                    if (Vector3.Cross(vs[tris[i + 1]] - vs[tris[i]], vs[tris[i + 2]] - vs[tris[i]]).z >= 0f) { Fail("hay triángulos de espaldas (no se verían)"); break; }
                float w = 0f;
                for (int i = 0; i < 2 * linePoints; i += 2) w = Mathf.Max(w, Vector3.Distance(vs[i], vs[i + 1]));
                if (w < marks.width * 0.8f || w > marks.width * 1.3f) Fail($"ancho raro ({w:0.000} m)");
            }

            // 2. De la pared al suelo por la esquina: cada trazo en una sola superficie (nunca cruza por el aire).
            marks.Clear();
            Move(0.6f);
            Sweep(W(0.3f, 0.4f), W(0.3f, 0f), false);
            Sweep(W(0.3f, 0f), o + new Vector3(0.3f, 0f, 0.95f));
            int onWall = 0, onFloor = 0;
            for (int k = 0; k < marks.StrokeCount; k++)
            {
                var s = marks.GetStroke(k);
                bool wall = true, floor = true;
                for (int i = 0; i < s.Count; i++)
                {
                    wall &= Mathf.Abs(s.Point(i).z - (o.z + face)) < 0.002f;
                    floor &= Mathf.Abs(s.Point(i).y) < 0.002f;
                }
                if (wall) onWall++;
                else if (floor) onFloor++;
                else Fail($"el trazo {k} cruza la esquina");
            }
            if (onWall == 0 || onFloor == 0) Fail($"esquina: {onWall} trazos en la pared y {onFloor} en el suelo");
            string corner = $"{marks.StrokeCount} trazos";

            // 3. Nada en un objeto suelto, fuera de alcance ni con la antorcha guardada.
            marks.Clear();
            Move(0f);
            var loose = Box(o + new Vector3(-0.8f, 1.4f, 0.9f), Vector3.one * 0.3f);
            loose.AddComponent<Rigidbody>().isKinematic = true;
            Physics.SyncTransforms();
            Sweep(loose.transform.position + Vector3.left * 0.05f, loose.transform.position + Vector3.right * 0.05f);
            if (marks.PointCount > 0) Fail("dibuja en un objeto suelto");
            Move(-1.5f);
            Sweep(W(-0.3f, 1.5f), W(0.3f, 1.5f));
            if (marks.PointCount > 0) Fail("dibuja fuera de alcance");
            Move(0f);
            hand.ToggleStore();
            Sweep(W(-0.3f, 1.5f), W(0.3f, 1.5f));
            if (marks.PointCount > 0) Fail("dibuja con la antorcha guardada");
            hand.ToggleStore();
            Sweep(W(-0.3f, 1.5f), W(0.3f, 1.5f));
            if (marks.PointCount == 0) Fail("no dibuja al volver a sacar la antorcha (apagada)");

            // 4. Un trazo largo sigue en otro, sin hueco; y el tope borra los más viejos.
            marks.Clear();
            marks.maxStrokePoints = 20;
            Sweep(W(-0.4f, 1.3f), W(0.4f, 1.3f));
            if (marks.StrokeCount < 3) Fail($"un trazo largo no se parte ({marks.StrokeCount})");
            for (int k = 1; k < marks.StrokeCount; k++)
                if (Vector3.Distance(marks.GetStroke(k).Point(0), marks.GetStroke(k - 1).Last) > 0.001f) { Fail("hueco entre un trazo y el que sigue"); break; }
            marks.maxStrokePoints = maxStroke;
            marks.Clear();
            int cap = linePoints * 5 / 2;   // caben dos rayas, no tres
            marks.maxPoints = cap;
            for (int k = 0; k < 3; k++) Sweep(W(-0.4f, 1.2f + 0.1f * k), W(0.4f, 1.2f + 0.1f * k));
            if (marks.PointCount > cap) Fail($"pasa del tope ({marks.PointCount}/{cap})");
            if (marks.StrokeCount == 0 || Mathf.Abs(marks.GetStroke(marks.StrokeCount - 1).Last.y - 1.4f) > 0.01f) Fail("el tope no deja el trazo más nuevo");
            if (marks.StrokeCount >= 3) Fail("el tope no borra el trazo más viejo");
            marks.maxPoints = maxPoints;

            // 5. Mapa nuevo: se borran. En el mapa: malla del módulo, que se oculta con él.
            if (marks.PointCount == 0) Sweep(W(-0.3f, 1.5f), W(0.3f, 1.5f));
            builder.Generate(4242);
            if (marks.PointCount != 0 || marks.StrokeCount != 0) Fail("un mapa nuevo no borra las marcas");
            Physics.SyncTransforms();
            var sp = builder.GetSpawnPoint().position + Vector3.up * 1.6f;
            RaycastHit wallHit = default;
            bool found = false;
            foreach (var d in new[] { Vector3.forward, Vector3.right, Vector3.back, Vector3.left })
                if (Physics.Raycast(sp, d, out var h, 8f, ~0, QueryTriggerInteraction.Ignore) && h.collider.attachedRigidbody == null
                    && Mathf.Abs(h.normal.y) < 0.1f && h.distance > 1f && (!found || h.distance < wallHit.distance)) { wallHit = h; found = true; }
            if (!found) Fail("no encuentro pared en la sala inicial");
            else
            {
                int mod = builder.ModuleIndexAt(wallHit.point + wallHit.normal * 0.05f);
                var n = wallHit.normal;
                var r = Vector3.Cross(Vector3.up, -n);
                root.transform.position = wallHit.point + n * 0.8f - Vector3.up * 1.6f;
                Sweep(wallHit.point - r * 0.2f, wallHit.point + r * 0.2f);
                marks.Flush();
                var chunk = marks.ChunkRenderer(mod);
                if (mod < 0 || chunk == null) Fail($"las marcas del mapa no van a la malla de su módulo ({mod})");
                else
                {
                    var far = builder.Instances.Select((m, i) => (m, i)).OrderByDescending(t => Vector3.Distance(t.m.transform.position, wallHit.point)).First();
                    var v = new GameObject("MarksViewer").transform;
                    temp.Add(v.gameObject);
                    v.position = far.m.transform.position + Vector3.up * 1.6f;
                    culling.viewer = v;
                    culling.viewDistance = 4f;
                    culling.Rebuild();
                    marks.SyncVisibility();
                    if (culling.IsVisible(mod) || chunk.enabled) Fail($"las marcas no se ocultan con su módulo (visible {culling.IsVisible(mod)}, malla {chunk.enabled})");
                    v.position = sp;
                    culling.Refresh(true);
                    marks.SyncVisibility();
                    if (!chunk.enabled) Fail("las marcas no vuelven a verse con su módulo");
                }
            }
            summary = $"raya de 80 cm = {linePoints} puntos, esquina = {corner}, cámara a {Mathf.Min(camGap, camGapNear):0.00} m del palo";
        }
        catch (System.Exception e) { Debug.LogException(e); ok = false; }
        finally
        {
            marks.maxPoints = maxPoints;
            marks.maxStrokePoints = maxStroke;
            culling.viewer = oldViewer;
            culling.viewDistance = oldDistance;
            RenderSettings.fogStartDistance = oldFogStart;
            RenderSettings.fogEndDistance = oldFogEnd;
            marks.Clear();
            foreach (var go in temp) if (go != null) Object.DestroyImmediate(go);
        }
        Debug.Log($"[Test] Marcas: {summary} " + (ok ? "OK" : "con fallos"));
        return ok;
    }

    /// <summary>
    /// Capturas: con la mano de 'eye', dibuja una flecha en la pared más cercana a 'from' (a 1-8 m), llama a 'shoot'
    /// con la antorcha tocando la punta de la flecha y deja la mano como estaba. False si no hay pared.
    /// </summary>
    public static bool ShootArrowMark(Transform eye, Vector3 from, System.Action shoot)
    {
        var marker = eye.GetComponentInChildren<TorchMarker>();
        var marks = TorchMarks.Get();
        if (marker == null || marks == null) return false;
        Physics.SyncTransforms();
        // Un trozo de pared fijo y plano donde quepa la flecha entera, con sitio libre delante para los ojos.
        bool Fits(Vector3 eyePos, Vector3 center, Vector3 nrm, Vector3 right)
        {
            if (Physics.CheckSphere(eyePos, 0.25f, ~0, QueryTriggerInteraction.Ignore)) return false;
            for (int i = 0; i < 9; i++)
            {
                var q = center + right * (0.4f * (i % 3 - 1)) + Vector3.up * (0.2f * (i / 3 - 1));
                var d = q - eyePos;
                if (!Physics.Raycast(eyePos, d.normalized, out var h, d.magnitude + 0.05f, ~0, QueryTriggerInteraction.Ignore)
                    || h.collider.attachedRigidbody != null || Vector3.Distance(h.point, q) > 0.01f || Vector3.Angle(h.normal, nrm) > 5f) return false;
            }
            return true;
        }
        bool found = false;
        Vector3 n = default, r = default, c = default;
        foreach (var dir in new[] { Vector3.forward, Vector3.right, Vector3.back, Vector3.left })
        {
            if (!Physics.Raycast(from, dir, out var h, 8f, ~0, QueryTriggerInteraction.Ignore) || h.collider.attachedRigidbody != null
                || Mathf.Abs(h.normal.y) > 0.1f || h.distance < 1f) continue;
            var right = Vector3.Cross(Vector3.up, -h.normal);
            for (int k = 0; k <= 16 && !found; k++)
            {
                var center = h.point + right * (0.3f * ((k + 1) / 2) * (k % 2 == 0 ? 1f : -1f)) - Vector3.up * 0.15f;
                if (Fits(center + Vector3.up * 0.15f + h.normal * 0.9f, center, h.normal, right)) { found = true; n = h.normal; r = right; c = center; }
            }
            if (found) break;
        }
        if (!found) return false;
        var hand = marker.transform;
        hand.GetLocalPositionAndRotation(out var lp, out var lr);
        var oldPos = eye.position;
        var oldRot = eye.rotation;
        eye.position = c + Vector3.up * 0.15f + n * 0.9f;
        void Line(Vector3 a, Vector3 b, bool release)
        {
            int steps = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(a, b) / 0.01f));
            for (int i = 0; i <= steps; i++)
            {
                eye.rotation = Quaternion.LookRotation(Vector3.Lerp(a, b, (float)i / steps) - eye.position);
                marker.Step(true);
            }
            if (release) marker.Step(false);
        }
        var tip = c + r * 0.3f;
        Line(c - r * 0.3f, tip, true);
        Line(tip, tip - r * 0.14f + Vector3.up * 0.12f, true);
        Line(tip, tip - r * 0.14f - Vector3.up * 0.12f, false);
        eye.rotation = Quaternion.LookRotation(c - eye.position);
        marker.PoseHand(1f);
        marks.Flush();
        shoot();
        marker.Step(false);
        marks.Flush();
        hand.SetLocalPositionAndRotation(lp, lr);
        eye.SetPositionAndRotation(oldPos, oldRot);
        return true;
    }
}
