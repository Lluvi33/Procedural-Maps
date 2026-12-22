using System.Collections.Generic;
using System.Linq;
using ProcGen;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

/// <summary>
/// Monstros de luz y sonido de la guía (2026-12-16, el usuario: "mete alguna cosa más del documento que tenga sentido, sin
/// progresión"): Gloom (huye de la luz, ataca a oscuras), Snuffer (apaga los fuegos) y Listener (ciego: solo oye). Variantes
/// del golem (como el Cinder y el Sentinel); se añaden a MonsterSpawner.extraPrefabs (uno de cada por mapa; F11 los trae
/// uno tras otro). Menú Tools → ProcGen → 15. Prueba en Play: -executeMethod MonstersSetup.PlayTest.
/// </summary>
[InitializeOnLoad]
public static class MonstersSetup
{
    public const string GloomPath = "Assets/Game/Enemies/PG_Gloom.prefab";
    public const string SnufferPath = "Assets/Game/Enemies/PG_Snuffer.prefab";
    public const string ListenerPath = "Assets/Game/Enemies/PG_Listener.prefab";

    static MonstersSetup()
    {
        EditorApplication.update -= PlayTick;
        EditorApplication.update += PlayTick;
        EditorApplication.delayCall += () =>
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || Application.isBatchMode) return;
            ApplyAssets();
            for (int i = 0; i < SceneManager.sceneCount; i++) AutoScene(SceneManager.GetSceneAt(i));
        };
    }

    [MenuItem("Tools/ProcGen/15. Monstruos de luz y sonido (Gloom, Snuffer, Listener)")]
    public static void Menu()
    {
        ApplyAssets();
        for (int i = 0; i < SceneManager.sceneCount; i++) AutoScene(SceneManager.GetSceneAt(i));
    }

    public static void ApplyAssets()
    {
        if (AssetDatabase.LoadAssetAtPath<GameObject>(GameplaySetup.GolemPath) == null) return;
        if (AssetDatabase.LoadAssetAtPath<GameObject>(GloomPath) == null) Build(GloomPath, "PG_Gloom", new Color(0.05f, 0.05f, 0.06f), new Color(0.75f, 0.9f, 1f), Gloom);
        if (AssetDatabase.LoadAssetAtPath<GameObject>(SnufferPath) == null) Build(SnufferPath, "PG_Snuffer", new Color(0.32f, 0.38f, 0.45f), new Color(0.3f, 0.6f, 1f), Snuffer);
        if (AssetDatabase.LoadAssetAtPath<GameObject>(ListenerPath) == null) Build(ListenerPath, "PG_Listener", new Color(0.55f, 0.47f, 0.4f), Color.black, Listener);
    }

    static void Gloom(GameObject g)
    {
        g.transform.localScale = Vector3.one * 0.8f;   // más bajo: 1,6 m
        var ai = g.GetComponent<MonsterAI>();
        ai.visionRange = 9f;        // a oscuras ve bien
        ai.visionAngle = 200f;
        ai.wanderSpeed = 2f;
        ai.investigateSpeed = 3.5f;
        ai.chaseSpeed = 5.2f;
        ai.attackDamage = 20f;
        ai.maxChaseTime = 20f;
        ai.loseSightTime = 4f;
        g.GetComponent<Health>().max = 70f;
        g.AddComponent<GloomTraits>();
    }

    static void Snuffer(GameObject g)
    {
        var ai = g.GetComponent<MonsterAI>();
        ai.wanderSpeed = 1.6f;
        ai.chaseSpeed = 4f;
        ai.attackDamage = 10f;
        ai.hearingRadius = 10f;
        g.GetComponent<Health>().max = 90f;
        g.AddComponent<SnufferTraits>();
    }

    static void Listener(GameObject g)
    {
        var ai = g.GetComponent<MonsterAI>();
        ai.visionRange = 0f;        // ciego
        ai.hearingIsSight = true;   // te persigue mientras te oiga
        ai.touchRange = 1.3f;       // si te choca, te nota
        ai.hearingRadius = 16f;   // 22 hasta el playtest 4: cruzaba medio mapa hacia tus pasos
        ai.investigateSpeed = 3.8f;
        ai.chaseSpeed = 5f;
        ai.loseSightTime = 2.5f;
        ai.attackDamage = 20f;   // 30 hasta el playtest 4
        g.GetComponent<Health>().max = 100f;   // 140 hasta el playtest 4 (7 espadazos)
    }

    /// <summary>Variante del golem: otro color de cuerpo y de ojos (negro = sin ojos) y sus ajustes.</summary>
    static void Build(string path, string name, Color body, Color eyes, System.Action<GameObject> setup)
    {
        var golem = AssetDatabase.LoadAssetAtPath<GameObject>(GameplaySetup.GolemPath);
        var bodyMat = ProjectSetup.Mat("M_" + name.Replace("PG_", "") + "Body", body, null);
        var eyeMat = ProjectSetup.Mat("M_" + name.Replace("PG_", "") + "Eyes", eyes, null);
        if (eyes.maxColorComponent > 0.01f) TorchSetup.Glow(eyeMat, eyes * 1.5f);
        AssetDatabase.SaveAssets();
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(golem);
        inst.name = name;
        foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
        {
            var mats = r.sharedMaterials;
            bool changed = false;
            for (int i = 0; i < mats.Length; i++)
            {
                if (mats[i] == null) continue;
                if (mats[i].name == "M_GolemBody") { mats[i] = bodyMat; changed = true; }
                else if (mats[i].name == "M_GolemEyes") { mats[i] = eyeMat; changed = true; }
            }
            if (changed) r.sharedMaterials = mats;
        }
        setup(inst);
        PrefabUtility.SaveAsPrefabAsset(inst, path);
        Object.DestroyImmediate(inst);
        Debug.Log($"[Monstruos] {name} creado (variante del golem).");
    }

    static void AutoScene(Scene s)
    {
        if (!s.isLoaded) return;
        foreach (var root in s.GetRootGameObjects())
            foreach (var spawner in root.GetComponentsInChildren<MonsterSpawner>(true))
            {
                bool wasDirty = s.isDirty;
                if (!AddToSpawner(spawner)) continue;
                EditorSceneManager.MarkSceneDirty(s);
                if (!wasDirty && !string.IsNullOrEmpty(s.path)) EditorSceneManager.SaveScene(s);
                Debug.Log("[Monstruos] Gloom, Snuffer y Listener añadidos al MonsterSpawner (uno de cada por mapa; F11 los trae).");
            }
    }

    static bool AddToSpawner(MonsterSpawner spawner)
    {
        bool added = false;
        foreach (var p in new[] { GloomPath, SnufferPath, ListenerPath })
        {
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(p);
            if (go == null || spawner.extraPrefabs.Any(x => x != null && x.gameObject == go)) continue;
            spawner.extraPrefabs.Add(go.GetComponent<MonsterAI>());
            added = true;
        }
        if (added) EditorUtility.SetDirty(spawner);
        return added;
    }

    // ------------------------------------------------------------------ prueba en Play

    const string Key = "MonstersSetup.PlayTest";
    static IEnumerator<float> _run;
    static float _wait, _deadline;
    static bool _ok = true;
    static readonly List<string> _log = new List<string>();

    public static void PlayTest()
    {
        ApplyAssets();
        var scene = EditorSceneManager.OpenScene(ProjectSetup.ScenePath, OpenSceneMode.Single);
        var sp = Object.FindFirstObjectByType<MonsterSpawner>();
        if (sp != null && AddToSpawner(sp)) EditorSceneManager.SaveScene(scene);
        SessionState.SetInt(Key, 1);
        EditorApplication.EnterPlaymode();
    }

    static void PlayTick()
    {
        if (SessionState.GetInt(Key, 0) == 0 || !EditorApplication.isPlaying) return;
        if (_run == null) { _run = Scenario(); _wait = Time.time + 1.5f; _deadline = Time.realtimeSinceStartup + 300f; _ok = true; _log.Clear(); }
        bool done = false;
        try
        {
            if (Time.realtimeSinceStartup > _deadline) { Fail("se acabó el tiempo"); done = true; }
            else if (Time.time >= _wait) { if (_run.MoveNext()) _wait = Time.time + _run.Current; else done = true; }
        }
        catch (System.Exception e) { Debug.LogException(e); _ok = false; done = true; }
        if (!done) return;
        SessionState.EraseInt(Key);
        Debug.Log("[Test] Monstruos en Play: " + string.Join("; ", _log));
        Debug.Log(_ok ? "[Monstruos] PLAY OK" : "[Monstruos] PLAY FALLÓ");
        EditorApplication.Exit(_ok ? 0 : 1);
    }

    static void Fail(string m) { _ok = false; Debug.LogError("[Test] Monstruos: " + m); }

    static Vector3 Near(Vector3 from, float dist)
    {
        for (int i = 0; i < 36; i++)
        {
            float a = i * 10f * Mathf.Deg2Rad;
            var p = from + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * dist;
            if (!NavMesh.SamplePosition(p, out var hit, 1.2f, NavMesh.AllAreas) || Mathf.Abs(hit.position.y - from.y) > 1f) continue;
            var path = new NavMeshPath();
            if (NavMesh.CalculatePath(from, hit.position, NavMesh.AllAreas, path) && path.status == NavMeshPathStatus.PathComplete) return hit.position;
        }
        return from;
    }

    /// <summary>Centro de una sala sin ningún fuego encendido a menos de 10 m.</summary>
    static Vector3 DarkSpot(MapBuilder b)
    {
        var layout = b.CurrentLayout;
        for (int m = layout.modules.Count - 1; m > 0; m--)
        {
            var shape = b.Shapes[layout.modules[m].def];
            if (!shape.def.HasTag("Room") || shape.Floors != 1) continue;
            var c = b.Instances[m].transform.TransformPoint(WallSpots.LocalBounds(shape).center);
            if (!NavMesh.SamplePosition(c, out var hit, 3f, NavMesh.AllAreas)) continue;
            bool lit = false;
            foreach (var f in Flammable.All) if (f != null && f.IsBurning && Vector3.Distance(f.FirePosition, hit.position) < 10f) lit = true;
            if (!lit) return hit.position;
        }
        return b.GetSpawnPoint().position;
    }

    static MonsterAI Spawn(string path, Vector3 at, Vector3 lookAt, Transform parent)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponent<MonsterAI>();
        var d = lookAt - at; d.y = 0f;
        var m = Object.Instantiate(prefab, at, d.sqrMagnitude > 0.01f ? Quaternion.LookRotation(d) : Quaternion.identity, parent);
        m.Place(at);
        return m;
    }

    static IEnumerator<float> Scenario()
    {
        var b = Object.FindFirstObjectByType<MapBuilder>();
        b.Generate(4242);
        yield return 1.5f;
        // Solo los de la prueba: fuera los demás.
        foreach (var m in MonsterAI.All.ToList()) if (m != null) m.gameObject.SetActive(false);
        var player = b.player;
        var fpc = player.GetComponent<FirstPersonController>();
        var hp = player.GetComponent<Health>();
        var hand = player.GetComponentInChildren<HandTorch>();
        var spawn = b.GetSpawnPoint().position;
        float t;

        // ---- Snuffer: va a una antorcha de pared encendida y la apaga.
        var wt = b.MapRoot.GetComponentsInChildren<WallTorch>().Select(w => w.GetComponentInChildren<Flammable>())
            .Where(f => f != null).OrderByDescending(f => Vector3.Distance(f.FirePosition, spawn)).FirstOrDefault();
        if (wt == null) Fail("no hay antorchas de pared");
        else
        {
            wt.SetBurning(true, true);
            var floor = wt.FirePosition; floor.y = wt.transform.position.y - 1.6f;
            var at = Near(floor, 6f);
            var sn = Spawn(SnufferPath, at, floor, b.MapRoot);
            var st = sn.GetComponent<SnufferTraits>();
            t = 0f;
            while (t < 25f && wt.IsBurning && st.Snuffed == 0) { t += 0.25f; yield return 0.25f; }
            if (st.Snuffed == 0) Fail($"el Snuffer no apaga nada en 25 s con una antorcha encendida a 6 m (estado {sn.Current})");
            else _log.Add($"el Snuffer apaga un fuego en {t:0.0} s (la antorcha de al lado: {(!wt.IsBurning ? "sí" : "otro más cerca")})");
            Object.Destroy(sn.gameObject);
        }

        // ---- Gloom: huye de una antorcha tirada; a oscuras ataca; con la antorcha encendida no.
        var torchPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(TorchSetup.TorchPath);
        var room = DarkSpot(b);
        fpc.Teleport(Near(room, 10f) + Vector3.up * 0.05f);
        if (hand != null && hand.Current != null) hand.Current.Fire.SetBurning(false);
        var lt = Object.Instantiate(torchPrefab, room + Vector3.up * 0.2f, Quaternion.Euler(0f, 0f, 90f));
        lt.GetComponent<Flammable>().SetBurning(true, true);
        var gpos = Near(room, 2.5f);
        var gl = Spawn(GloomPath, gpos, room, b.MapRoot);
        yield return 3f;
        float away = Vector3.Distance(gl.transform.position, room);
        if (away < 4.5f) Fail($"el Gloom no huye de una antorcha tirada (sigue a {away:0.0} m)");
        else _log.Add($"el Gloom huye de una antorcha tirada (a {away:0.0} m en 3 s)");
        Object.Destroy(lt);
        yield return 1.5f;
        hp.Revive();
        float h0 = hp.Current;
        // Delante de él (su cono es de 200°: a la espalda no te ve).
        var front = gl.transform.position + gl.transform.forward * 3.5f;
        if (!NavMesh.SamplePosition(front, out var fh, 1.5f, NavMesh.AllAreas)) front = Near(gl.transform.position, 3.5f); else front = fh.position;
        fpc.Teleport(front + Vector3.up * 0.05f);
        var look = player.position - gl.transform.position; look.y = 0f;
        if (look.sqrMagnitude > 0.01f) gl.transform.rotation = Quaternion.LookRotation(look);
        t = 0f;
        while (t < 8f && hp.Current >= h0) { t += 0.25f; yield return 0.25f; }
        if (hp.Current >= h0) Fail($"a oscuras el Gloom no ataca (estado {gl.Current})");
        else _log.Add($"a oscuras el Gloom ataca en {t:0.0} s");
        if (hand != null && hand.Current != null)
        {
            hand.Current.Fire.SetBurning(true, true);
            hp.Revive();
            h0 = hp.Current;
            yield return 0.6f;
            bool fled = gl.GetComponent<GloomTraits>().Fleeing;
            yield return 3f;
            float dist = Vector3.Distance(gl.transform.position, player.position);
            if (!fled || hp.Current < h0) Fail($"con la antorcha encendida el Gloom no se aparta o ataca (huye {fled}, a {dist:0.0} m, vida {h0:0} → {hp.Current:0})");
            else _log.Add($"con la antorcha encendida huye y no ataca en 3 s (a {dist:0.0} m)");
        }
        Object.Destroy(gl.gameObject);

        // ---- Listener: a 5 m delante y en silencio no te nota; con pasos, te encuentra y golpea.
        hp.Revive();
        fpc.Teleport(spawn + Vector3.up * 0.05f);
        yield return 0.3f;
        var lpos = Near(spawn, 5f);
        var li = Spawn(ListenerPath, lpos, spawn, b.MapRoot);
        yield return 2f;
        if (li.Current == MonsterAI.State.Chase || li.Current == MonsterAI.State.Attack) Fail("el Listener nota al jugador quieto y callado");
        h0 = hp.Current;
        t = 0f;
        while (t < 8f && hp.Current >= h0)
        {
            Noise.Emit(player.position, 1f, NoiseKind.Step, player.gameObject, player);
            t += 0.5f;
            yield return 0.5f;
        }
        if (hp.Current >= h0) Fail($"el Listener no encuentra al jugador por sus pasos (estado {li.Current})");
        else _log.Add($"el Listener no ve al jugador quieto, pero con pasos le golpea en {t:0.0} s");
    }
}
