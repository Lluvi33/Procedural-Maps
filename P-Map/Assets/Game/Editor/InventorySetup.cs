using System.Collections.Generic;
using System.Linq;
using ProcGen;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Bolsa y objetos benditos/malditos de pruebas (2026-12-16): pone <see cref="Inventory"/> en el jugador de la escena (al
/// compilar y al abrirla). Menú Tools → ProcGen → 16. Prueba en Play: -executeMethod InventorySetup.PlayTest.
/// </summary>
[InitializeOnLoad]
public static class InventorySetup
{
    static InventorySetup()
    {
        EditorApplication.update -= PlayTick;
        EditorApplication.update += PlayTick;
        EditorApplication.delayCall += () =>
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || Application.isBatchMode) return;
            for (int i = 0; i < SceneManager.sceneCount; i++) AutoScene(SceneManager.GetSceneAt(i));
        };
    }

    [MenuItem("Tools/ProcGen/16. Bolsa y objetos benditos/malditos")]
    public static void Menu() { for (int i = 0; i < SceneManager.sceneCount; i++) AutoScene(SceneManager.GetSceneAt(i)); }

    static void AutoScene(Scene s)
    {
        if (!s.isLoaded) return;
        bool wasDirty = s.isDirty;
        if (!Apply(s)) return;
        EditorSceneManager.MarkSceneDirty(s);
        if (!wasDirty && !string.IsNullOrEmpty(s.path)) EditorSceneManager.SaveScene(s);
        Debug.Log("[Bolsa] Inventory añadido al jugador (I abre la bolsa).");
    }

    static bool Apply(Scene s)
    {
        bool any = false;
        foreach (var root in s.GetRootGameObjects())
            foreach (var b in root.GetComponentsInChildren<MapBuilder>(true))
                if (b.player != null && b.player.GetComponent<FirstPersonController>() != null && b.player.GetComponent<Inventory>() == null)
                {
                    b.player.gameObject.AddComponent<Inventory>();
                    any = true;
                }
        return any;
    }

    // ------------------------------------------------------------------ prueba en Play

    const string Key = "InventorySetup.PlayTest";
    static IEnumerator<float> _run;
    static float _wait, _deadline;
    static bool _ok = true;
    static readonly List<string> _log = new List<string>();

    public static void PlayTest()
    {
        var scene = EditorSceneManager.OpenScene(ProjectSetup.ScenePath, OpenSceneMode.Single);
        if (Apply(scene)) EditorSceneManager.SaveScene(scene);
        SessionState.SetInt(Key, 1);
        EditorApplication.EnterPlaymode();
    }

    static void PlayTick()
    {
        if (SessionState.GetInt(Key, 0) == 0 || !EditorApplication.isPlaying) return;
        if (_run == null) { _run = Scenario(); _wait = Time.time + 1.5f; _deadline = Time.realtimeSinceStartup + 200f; _ok = true; _log.Clear(); }
        bool done = false;
        try
        {
            if (Time.realtimeSinceStartup > _deadline) { Fail("se acabó el tiempo"); done = true; }
            else if (Time.time >= _wait) { if (_run.MoveNext()) _wait = Time.time + _run.Current; else done = true; }
        }
        catch (System.Exception e) { Debug.LogException(e); _ok = false; done = true; }
        if (!done) return;
        SessionState.EraseInt(Key);
        Debug.Log("[Test] Bolsa en Play: " + string.Join("; ", _log));
        Debug.Log(_ok ? "[Bolsa] PLAY OK" : "[Bolsa] PLAY FALLÓ");
        EditorApplication.Exit(_ok ? 0 : 1);
    }

    static void Fail(string m) { _ok = false; Debug.LogError("[Test] Bolsa: " + m); }

    static IEnumerator<float> Scenario()
    {
        var b = Object.FindFirstObjectByType<MapBuilder>();
        b.Generate(4242);
        yield return 1.5f;
        foreach (var m in MonsterAI.All.ToList()) if (m != null) m.gameObject.SetActive(false);
        var player = b.player;
        var inv = player.GetComponent<Inventory>();
        var who = player.GetComponentInChildren<Interactor>();
        var fpc = player.GetComponent<FirstPersonController>();
        var hp = player.GetComponent<Health>();
        var exp = Object.FindAnyObjectByType<Expedition>();
        if (inv == null || who == null) { Fail("falta Inventory o Interactor en el jugador"); yield break; }
        inv.Clear();
        var at = player.position + player.forward * 1.2f + Vector3.up * 0.3f;
        LootItem Make(string path, ItemEffect fx)
        {
            var go = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(path), at, Quaternion.identity);
            var li = go.GetComponent<LootItem>();
            li.effect = fx;
            li.effectRolled = true;
            return li;
        }

        // Coger: ocupa según su tamaño; el valor va a la bolsa de la expedición; lo maldito vale más.
        var gold = Make(LootSetup.GoldPath, ItemEffect.None);
        yield return 0.1f;
        int goldSize = Inventory.SizeOf(gold);
        gold.Interact(who);
        yield return 0.1f;
        if (inv.Items.Count != 1 || inv.Used != goldSize) Fail($"coger oro: {inv.Items.Count} objetos, {inv.Used} huecos");
        int plain = inv.Value;
        var cursed = Make(LootSetup.GemPath, ItemEffect.Pesadez);
        yield return 0.1f;
        cursed.Interact(who);
        yield return 0.1f;
        int gemValue = inv.Value - plain;
        if (exp != null && exp.BagValue != inv.Value) Fail($"la expedición no usa la bolsa ({exp.BagValue} / {inv.Value})");
        if (fpc.speedMultiplier > 0.85f) Fail($"Pesadez no frena (×{fpc.speedMultiplier:0.00})");
        _log.Add($"coge oro ({plain}) y una gema maldita de Pesadez ({gemValue} oro, velocidad ×{fpc.speedMultiplier:0.00})");

        // Soltar: vuelve al mundo y deja de frenar.
        int idx = inv.Items.ToList().FindIndex(e => e.effect == ItemEffect.Pesadez);
        var stored = inv.Items[idx].stored;
        if (!inv.Drop(idx) || !stored.activeInHierarchy || fpc.speedMultiplier < 0.99f) Fail("soltar la gema no la devuelve al mundo o sigue frenando");
        else _log.Add("la suelta delante y deja de frenar");
        Object.Destroy(stored);

        // Avaricia: no se suelta.
        var greedy = Make(LootSetup.CrownPath, ItemEffect.Avaricia);
        yield return 0.1f;
        greedy.Interact(who);
        yield return 0.1f;
        int gi = inv.Items.ToList().FindIndex(e => e.effect == ItemEffect.Avaricia);
        if (gi < 0 || inv.Drop(gi)) Fail("lo de Avaricia se puede soltar");
        else _log.Add("la corona de Avaricia no se suelta");

        // Fortaleza: −25 % de daño. Salvación: evita una muerte y se gasta.
        var strong = Make(LootSetup.PotionPath, ItemEffect.Fortaleza);
        yield return 0.1f;
        strong.itemId = "potion_test";   // que no se la beba la expedición
        strong.Interact(who);
        hp.Revive();
        float h0 = hp.Current;
        hp.Damage(new DamageInfo(20f, DamageType.Generic));
        float took = h0 - hp.Current;
        if (Mathf.Abs(took - 15f) > 0.5f) Fail($"Fortaleza: un golpe de 20 quita {took:0.0}");
        var ward = Make(LootSetup.SwordPath, ItemEffect.Salvacion);
        yield return 0.1f;
        ward.Interact(who);
        hp.Damage(new DamageInfo(1000f, DamageType.Generic));
        if (hp.IsDead || inv.Items.Any(e => e.effect == ItemEffect.Salvacion)) Fail($"Salvación no evita la muerte o no se gasta (muerto {hp.IsDead})");
        else _log.Add($"Fortaleza: un golpe de 20 quita {took:0}; Salvación evita la muerte (vida {hp.Current:0}) y se gasta");
        hp.Revive();

        // Stamina: 5 s corriendo la vacían (agotado); con un objeto de Vigor queda el 40 %.
        float Run5()
        {
            fpc.RegenStamina(1000f);
            for (int i = 0; i < 50; i++) fpc.SpendStamina(fpc.runCost * 0.1f);
            return fpc.Stamina;
        }
        yield return 2f;   // > regenDelay
        float without = Run5();
        bool exhausted = fpc.Exhausted;
        yield return 2f;
        fpc.RegenStamina(1000f);
        var vigor = Make(LootSetup.GemPath, ItemEffect.Vigor);
        yield return 0.1f;
        vigor.Interact(who);
        yield return 2f;
        float with = Run5();
        if (without > 0.5f || !exhausted || with < 35f) Fail($"stamina: tras 5 s corriendo queda {without:0} (agotado {exhausted}); con Vigor {with:0}");
        else _log.Add($"stamina: 5 s corriendo la vacían (agotado); con Vigor queda {with:0}");
        yield return 2f;
        fpc.RegenStamina(1000f);

        // Llena: lo que no cabe no se coge.
        var staffs = new List<LootItem>();
        int guard = 0;
        while (inv.Used + 4 <= inv.capacity && guard++ < 10)
        {
            var s = Make(LootSetup.StaffPath, ItemEffect.None);
            yield return 0.05f;
            s.Interact(who);
            yield return 0.05f;
        }
        var extra = Make(LootSetup.StaffPath, ItemEffect.None);
        yield return 0.05f;
        extra.Interact(who);
        yield return 0.05f;
        if (extra == null || !extra.gameObject.activeInHierarchy) Fail("con la bolsa llena se coge un báculo igualmente");
        else _log.Add($"bolsa llena ({inv.Used}/{inv.capacity}, {inv.Weight:0.0} kg, velocidad ×{fpc.speedMultiplier:0.00}): el báculo no se coge");
        if (extra != null) Object.Destroy(extra.gameObject);
        inv.Clear();

        // Tirada en el mapa: hay de las dos clases.
        int blessed = 0, cursedN = 0, all = 0;
        foreach (var li in Object.FindObjectsByType<LootItem>(FindObjectsSortMode.None))
        {
            all++;
            if (li.Blessed) blessed++;
            if (li.Cursed) cursedN++;
        }
        _log.Add($"en el mapa: {all} objetos sueltos, {blessed} benditos y {cursedN} malditos (brillan)");
    }
}
