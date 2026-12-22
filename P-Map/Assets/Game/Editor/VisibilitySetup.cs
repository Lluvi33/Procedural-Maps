using System.Collections.Generic;
using ProcGen;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Visibilidad estilo R.E.P.O. (2026-12-16): añade a la escena <see cref="DistanceFog"/> (en el MapBuilder) y
/// <see cref="TorchLighting"/> (en la mano con la antorcha). Se hace solo al compilar y al abrir una escena, una vez
/// (si luego se quitan, no vuelven solos). Menú Tools → ProcGen → 12 para hacerlo a mano.
/// </summary>
[InitializeOnLoad]
public static class VisibilitySetup
{
    public const string ShaderPath = "Assets/Game/Scripts/Visibility/DistanceFog.shader";
    const string DoneKey = "ProcGen.VisibilitySetup.Done.";

    static VisibilitySetup()
    {
        EditorApplication.update -= ShotsTick;
        EditorApplication.update += ShotsTick;
        EditorApplication.delayCall += () =>
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || Application.isBatchMode) return;
            Tune();
            for (int i = 0; i < SceneManager.sceneCount; i++) AutoScene(SceneManager.GetSceneAt(i), false);
            EditorSceneManager.sceneOpened -= OnOpened;
            EditorSceneManager.sceneOpened += OnOpened;
        };
    }

    static void OnOpened(Scene s, OpenSceneMode mode) => AutoScene(s, false);

    [MenuItem("Tools/ProcGen/12. Visibilidad estilo R.E.P.O. (antorcha + niebla)")]
    public static void Menu()
    {
        Tune();
        for (int i = 0; i < SceneManager.sceneCount; i++) AutoScene(SceneManager.GetSceneAt(i), true);
    }

    static void AutoScene(Scene s, bool force)
    {
        if (!s.isLoaded || string.IsNullOrEmpty(s.path)) return;
        string key = DoneKey + AssetDatabase.AssetPathToGUID(s.path);
        if (!force && EditorPrefs.GetBool(key, false)) return;
        var notes = ApplyScene(s);
        bool hasBuilder = false;
        foreach (var root in s.GetRootGameObjects())
            if (root.GetComponentInChildren<MapBuilder>(true) != null) hasBuilder = true;
        if (hasBuilder) EditorPrefs.SetBool(key, true);
        if (notes.Count == 0)
        {
            if (force) Debug.Log($"[Visibilidad] '{s.name}': ya estaba todo.");
            return;
        }
        bool wasDirty = s.isDirty;
        EditorSceneManager.MarkSceneDirty(s);
        if (!wasDirty) EditorSceneManager.SaveScene(s);
        Debug.Log($"[Visibilidad] '{s.name}': {string.Join(", ", notes)}" + (wasDirty ? " (guarda la escena con Ctrl+S)." : "."));
    }

    public static List<string> ApplyScene(Scene s)
    {
        var notes = new List<string>();
        var shader = AssetDatabase.LoadAssetAtPath<Shader>(ShaderPath);
        foreach (var root in s.GetRootGameObjects())
        {
            foreach (var b in root.GetComponentsInChildren<MapBuilder>(true))
            {
                var fog = b.GetComponent<DistanceFog>();
                if (fog == null)
                {
                    fog = Undo.AddComponent<DistanceFog>(b.gameObject);
                    notes.Add("niebla radial (DistanceFog) en " + b.name);
                }
                if (fog.fogShader == null && shader != null)
                {
                    fog.fogShader = shader;
                    EditorUtility.SetDirty(fog);
                }
            }
            foreach (var hand in root.GetComponentsInChildren<HandTorch>(true))
            {
                var tl = hand.GetComponent<TorchLighting>();
                if (tl != null && Mathf.Approximately(tl.torchIntensity, 4f) && Mathf.Approximately(tl.torchRange, 7f))
                {
                    tl.torchIntensity = 6f;   // 2026-12-22
                    tl.torchRange = 18f;
                    if (tl.ambientLighting <= 0.06f) tl.ambientLighting = 0.018f;
                    EditorUtility.SetDirty(tl);
                    notes.Add("antorcha 4/7 → 6/18 y ambiente algo más oscuro");
                }
                if (tl != null) continue;
                Undo.AddComponent<TorchLighting>(hand.gameObject);
                notes.Add("luz de antorcha (TorchLighting) en " + hand.name);
            }
        }
        return notes;
    }

    // ------------------------------------------------------------------ oscuridad de verdad (2026-12-16 tarde)

    /// <summary>
    /// Tras probarlo el usuario ("se ve casi todo y las antorchas no sirven; quizás las paredes blancas o gris claro no
    /// ayudan"): materiales de la mazmorra oscuros (piedra), y luces fijas cortas (TorchSetup / lámpara). Solo cambia lo que
    /// siga con los valores de antes (lo retocado a mano no se toca).
    /// </summary>
    public static void Tune()
    {
        var mats = new (string name, Color old, Color now)[]
        {
            ("M_Wall", new Color(0.92f, 0.90f, 0.86f), new Color(0.30f, 0.28f, 0.25f)),
            ("M_Floor", new Color(0.50f, 0.50f, 0.53f), new Color(0.21f, 0.20f, 0.19f)),
            ("M_Ceiling", new Color(0.68f, 0.68f, 0.72f), new Color(0.17f, 0.16f, 0.15f)),
            ("M_CorridorFloor", new Color(0.42f, 0.48f, 0.60f), new Color(0.19f, 0.19f, 0.21f)),
            ("M_DoorFrame", new Color(0.95f, 0.52f, 0.16f), new Color(0.32f, 0.20f, 0.11f)),
            ("M_Plug", new Color(0.78f, 0.40f, 0.40f), new Color(0.30f, 0.28f, 0.25f)),
            ("M_FountainStone", new Color(0.42f, 0.42f, 0.40f), new Color(0.27f, 0.26f, 0.24f)),
        };
        var changed = new List<string>();
        foreach (var (name, old, now) in mats)
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>($"{ProjectSetup.Root}/Materials/{name}.mat");
            if (m == null || !m.HasProperty("_BaseColor")) continue;
            var c = m.GetColor("_BaseColor");
            if (Mathf.Abs(c.r - old.r) + Mathf.Abs(c.g - old.g) + Mathf.Abs(c.b - old.b) > 0.03f) continue;
            m.SetColor("_BaseColor", now);
            if (m.HasProperty("_Color")) m.SetColor("_Color", now);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.08f);
            EditorUtility.SetDirty(m);
            changed.Add(name);
        }
        if (changed.Count > 0) { AssetDatabase.SaveAssets(); Debug.Log("[Visibilidad] Materiales oscuros: " + string.Join(", ", changed)); }
        StoneTextures();
        if (TorchSetup.LightsNeedUpgrade()) TorchSetup.UpgradeFlames();
        // Lámpara: 5,5/16 y 4/10 → la de ahora.
        var ch = AssetDatabase.LoadAssetAtPath<GameObject>(GameplaySetup.ChandelierPath);
        var tf = ch != null ? ch.GetComponentInChildren<TorchFlame>(true) : null;
        if (tf != null && tf.flameLight != null && ((Mathf.Approximately(tf.baseIntensity, 5.5f) && Mathf.Approximately(tf.flameLight.range, 16f)) ||
                                                    (Mathf.Approximately(tf.baseIntensity, 4f) && Mathf.Approximately(tf.flameLight.range, 10f))))
        {
            var root = PrefabUtility.LoadPrefabContents(GameplaySetup.ChandelierPath);
            var f = root.GetComponentInChildren<TorchFlame>(true);
            f.baseIntensity = GameplaySetup.ChandelierLight.x;
            f.flameLight.intensity = GameplaySetup.ChandelierLight.x;
            f.flameLight.range = GameplaySetup.ChandelierLight.y;
            PrefabUtility.SaveAsPrefabAsset(root, GameplaySetup.ChandelierPath);
            PrefabUtility.UnloadPrefabContents(root);
            Debug.Log("[Visibilidad] Lámpara: luz puesta al día.");
        }
    }

    /// <summary>
    /// Texturas de piedra que puso el usuario en Assets/ProcGen/Materials (2026-12-16: "a paredes, suelo y techo aplica el
    /// material de ladrillos que puse; elige los que consideres"): paredes y tapones rock-slab (losas grises oscuras), techo
    /// damp-block (bloque húmedo oscuro), suelo de salas stone-block (bloques) y de pasillos thick-mortar (mampostería).
    /// Color base, normales y oclusión; una repetición cada 2 m (la UV de las piezas es 1 = 1 m). Solo si el material aún
    /// lleva la rejilla de pruebas (o nada).
    /// </summary>
    static void StoneTextures()
    {
        const string dir = ProjectSetup.Root + "/Materials/";
        var sets = new (string mat, string folder, string prefix, string normal, string ao, Color tint)[]
        {
            ("M_Wall", "rock-slab-wall1-unity", "rock-slab-wall", "_normal-ogl", "_ao", new Color(0.85f, 0.85f, 0.85f)),
            ("M_Plug", "rock-slab-wall1-unity", "rock-slab-wall", "_normal-ogl", "_ao", new Color(0.85f, 0.85f, 0.85f)),
            ("M_Ceiling", "damp-block-wall-unity", "damp-block-wall", "_normal-ogl", "_ao", new Color(0.8f, 0.8f, 0.8f)),
            ("M_Floor", "stone-block-wall-unity", "stone-block-wall", "_normal-ogl", "_ao", new Color(0.7f, 0.7f, 0.7f)),
            ("M_CorridorFloor", "thick-mortar-stonework-unity", "thick-mortar-stonework", "_normal-ogl", "_ao", new Color(0.7f, 0.7f, 0.7f)),
        };
        var done = new List<string>();
        foreach (var (matName, folder, prefix, normal, ao, tint) in sets)
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(dir + matName + ".mat");
            if (m == null || !m.HasProperty("_BaseMap")) continue;
            var cur = m.GetTexture("_BaseMap");
            if (cur != null && !cur.name.StartsWith("T_Grid")) continue;   // ya tiene otra textura: no se toca
            var albedo = AssetDatabase.LoadAssetAtPath<Texture2D>($"{dir}{folder}/{prefix}_albedo.png");
            if (albedo == null) continue;
            string nPath = $"{dir}{folder}/{prefix}{normal}.png";
            if (AssetImporter.GetAtPath(nPath) is TextureImporter ti && ti.textureType != TextureImporterType.NormalMap)
            {
                ti.textureType = TextureImporterType.NormalMap;
                ti.SaveAndReimport();
            }
            var nrm = AssetDatabase.LoadAssetAtPath<Texture2D>(nPath);
            var occ = AssetDatabase.LoadAssetAtPath<Texture2D>($"{dir}{folder}/{prefix}{ao}.png");
            m.SetTexture("_BaseMap", albedo);
            if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", albedo);
            m.SetTextureScale("_BaseMap", Vector2.one * 0.5f);
            m.SetColor("_BaseColor", tint);
            if (m.HasProperty("_Color")) m.SetColor("_Color", tint);
            if (nrm != null) { m.SetTexture("_BumpMap", nrm); m.SetFloat("_BumpScale", 1f); m.EnableKeyword("_NORMALMAP"); }
            if (occ != null) { m.SetTexture("_OcclusionMap", occ); m.SetFloat("_OcclusionStrength", 1f); m.EnableKeyword("_OCCLUSIONMAP"); }
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.12f);
            EditorUtility.SetDirty(m);
            done.Add(matName + " ← " + folder);
        }
        if (done.Count > 0) { AssetDatabase.SaveAssets(); Debug.Log("[Visibilidad] Texturas de piedra: " + string.Join(", ", done)); }
    }

    // ------------------------------------------------------------------ capturas en Play

    const string ShotsKey = "VisibilitySetup.PlayShots";
    static IEnumerator<float> _shots;
    static float _shotsWait, _shotsDeadline;
    static string _shotsDir;

    /// <summary>-executeMethod VisibilitySetup.PlayShots -shotDir dir (sin -nographics): fotos en Play con la niebla y la antorcha.</summary>
    public static void PlayShots()
    {
        var args = System.Environment.GetCommandLineArgs();
        string dir = System.IO.Path.GetFullPath("Screenshots");
        for (int i = 0; i < args.Length - 1; i++) if (args[i] == "-shotDir") dir = args[i + 1];
        Tune();
        var scene = EditorSceneManager.OpenScene(ProjectSetup.ScenePath, OpenSceneMode.Single);
        if (ApplyScene(scene).Count > 0) EditorSceneManager.SaveScene(scene);
        SessionState.SetString(ShotsKey, dir);
        EditorApplication.EnterPlaymode();
    }

    static void ShotsTick()
    {
        string dir = SessionState.GetString(ShotsKey, "");
        if (dir == "" || !EditorApplication.isPlaying) return;
        if (_shots == null) { _shotsDir = dir; _shots = Shots(); _shotsWait = Time.time + 2f; _shotsDeadline = Time.realtimeSinceStartup + 180f; }
        bool done = false, ok = true;
        try
        {
            if (Time.realtimeSinceStartup > _shotsDeadline) { Debug.LogError("[Visibilidad] Se acabó el tiempo"); done = true; ok = false; }
            else if (Time.time >= _shotsWait) { if (_shots.MoveNext()) _shotsWait = Time.time + _shots.Current; else done = true; }
        }
        catch (System.Exception e) { Debug.LogException(e); done = true; ok = false; }
        if (!done) return;
        SessionState.EraseString(ShotsKey);
        Debug.Log(ok ? "[Visibilidad] SHOTS OK" : "[Visibilidad] SHOTS FALLÓ");
        EditorApplication.Exit(ok ? 0 : 1);
    }

    /// <summary>Foto con la cámara del jugador (niebla incluida) y cuánta pantalla se ve (luminancia sRGB > 0,08 y > 0,25).</summary>
    static string Shot(Camera cam, string name)
    {
        const int w = 1280, h = 720;
        foreach (var f in Object.FindObjectsByType<TorchFlame>(FindObjectsSortMode.None)) f.PlaceLight();
        var rt = new RenderTexture(w, h, 24);
        var old = cam.targetTexture;
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
        tex.Apply();
        cam.targetTexture = old;
        RenderTexture.active = null;
        System.IO.File.WriteAllBytes(System.IO.Path.Combine(_shotsDir, name + ".png"), tex.EncodeToPNG());
        int seen = 0, bright = 0;
        var px = tex.GetPixels32();
        foreach (var p in px)
        {
            float l = (0.2126f * p.r + 0.7152f * p.g + 0.0722f * p.b) / 255f;
            if (l > 0.08f) seen++;
            if (l > 0.25f) bright++;
        }
        Object.DestroyImmediate(rt);
        Object.DestroyImmediate(tex);
        return $"{name}: se ve el {100f * seen / px.Length:0}% de la pantalla (claro el {100f * bright / px.Length:0}%)";
    }

    static IEnumerator<float> Shots()
    {
        System.IO.Directory.CreateDirectory(_shotsDir);
        var b = Object.FindFirstObjectByType<MapBuilder>();
        b.Generate(4242);
        yield return 1.5f;
        var cam = Camera.main;
        var fpc = b.player.GetComponent<FirstPersonController>();
        var log = new List<string>();
        void Pose(Vector3 feet, Vector3 look)
        {
            fpc.Teleport(feet + Vector3.up * 0.05f);
            var d = look - feet; d.y = 0f;
            if (d.sqrMagnitude > 0.01f) b.player.rotation = Quaternion.LookRotation(d);
        }
        // 1. Sala inicial (antorchas de pared encendidas).
        var sp = b.GetSpawnPoint();
        Pose(sp.position, sp.position + sp.forward);
        yield return 0.3f;
        log.Add(Shot(cam, "vis_1_start"));
        // 2. Pasillo largo, mirando a lo largo (la niebla con la distancia).
        var layout = b.CurrentLayout;
        int best = -1; float bestLen = 0f;
        for (int m = 0; m < layout.modules.Count; m++)
        {
            var sh = b.Shapes[layout.modules[m].def];
            if (!sh.def.HasTag("Run")) continue;
            var bb = WallSpots.LocalBounds(sh);
            if (bb.size.z > bestLen) { bestLen = bb.size.z; best = m; }
        }
        if (best >= 0)
        {
            var root = b.Instances[best].transform;
            var bb = WallSpots.LocalBounds(b.Shapes[layout.modules[best].def]);
            var a = root.TransformPoint(new Vector3(bb.center.x, 0f, bb.min.z + 1.2f));
            var z = root.TransformPoint(new Vector3(bb.center.x, 0f, bb.max.z));
            Pose(a, z);
            yield return 0.3f;
            log.Add(Shot(cam, $"vis_2_corridor_{bestLen:0}m"));
        }
        // 3. Una sala sin fuegos encendidos, desde el centro hacia una pared; 4. lo mismo sin antorcha.
        int dark = -1;
        for (int m = 1; m < layout.modules.Count && dark < 0; m++)
        {
            if (!b.Shapes[layout.modules[m].def].def.HasTag("Room")) continue;
            bool fire = false;
            foreach (var f in Flammable.All) if (f != null && f.IsBurning && b.ModuleIndexAt(f.FirePosition) == m) fire = true;
            if (!fire) dark = m;
        }
        if (dark >= 0)
        {
            var root = b.Instances[dark].transform;
            var c = root.TransformPoint(WallSpots.LocalBounds(b.Shapes[layout.modules[dark].def]).center);
            Pose(c, c + root.forward);
            yield return 0.3f;
            log.Add(Shot(cam, "vis_3_dark_room_torch"));
            var hand = b.player.GetComponentInChildren<HandTorch>(true);
            var light = hand != null && hand.Current != null ? hand.Current.GetComponentInChildren<Light>(true) : null;
            if (light != null)
            {
                light.enabled = false;
                yield return 0.1f;
                log.Add(Shot(cam, "vis_4_dark_room_no_torch"));
                light.enabled = true;
            }
        }
        Debug.Log("[Visibilidad] " + string.Join(" · ", log));
    }
}
