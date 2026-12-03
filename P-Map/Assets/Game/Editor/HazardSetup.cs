using System.Collections.Generic;
using System.Linq;
using ProcGen;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Barril de pólvora: prefab, colocación en la escena y test. Es una pieza, no un módulo.</summary>
public static class HazardSetup
{
    public const string BarrelPath = "Assets/ProcGen/Prefabs/Parts/PG_PowderBarrel.prefab";

    public static void CreateParts(bool rebuild)
    {
        if (!rebuild && AssetDatabase.LoadAssetAtPath<GameObject>(BarrelPath) != null) return;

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
        var fuseFlame = TorchSetup.Flame(tip, flameMat, 1.5f, 4f, new Vector3(0.05f, 0.09f, 0.05f), 0);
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
        var placer = builder.GetComponent<BarrelPlacer>();
        if (placer == null) placer = builder.gameObject.AddComponent<BarrelPlacer>();
        placer.barrelPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(BarrelPath).GetComponent<PowderBarrel>();
    }

    // ------------------------------------------------------------------ test

    public static bool TestInScene(string scenePath)
    {
        var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
        var builder = Object.FindFirstObjectByType<MapBuilder>();
        var placer = builder.GetComponent<BarrelPlacer>();
        bool ok = true;
        void Fail(string m) { ok = false; Debug.LogError("[Test] Barril: " + m); }

        // ---- Colocación.
        builder.Generate(4242);
        int count = placer.Barrels.Count;
        int max = placer.barrels + (placer.oneInStartRoom ? 1 : 0);
        if (count == 0 || count > max) Fail($"barriles {count}, esperados entre 1 y {max}");
        if (placer.Barrels.Any(x => x.FuseLit)) Fail("alguno empieza con la mecha encendida");
        var pos = placer.Barrels.Select(x => x.transform.position).ToList();
        builder.Generate(4242);
        if (placer.Barrels.Count != count || placer.Barrels.Where((x, i) => (x.transform.position - pos[i]).sqrMagnitude > 1e-6f).Any())
            Fail("no deterministas");
        var spawn = builder.GetSpawnPoint().position;
        if (placer.oneInStartRoom && placer.Barrels.Any(x => (x.transform.position - spawn).sqrMagnitude < 2.4f * 2.4f)) Fail("uno encima del spawn");
        builder.Clear();

        // ---- Mecha, explosión y cadena (lejos del mapa).
        var o = new Vector3(1020f, 0f, 0f);
        var a = Object.Instantiate(placer.barrelPrefab, o, Quaternion.identity);
        var b = Object.Instantiate(placer.barrelPrefab, o + Vector3.right * 2f, Quaternion.identity);
        var far = Object.Instantiate(placer.barrelPrefab, o + Vector3.right * 9f, Quaternion.identity);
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
        Debug.Log($"[Test] Barril: {count} en el mapa; mecha por cercanía, explosión (vida a 2,5 m: {hurt}), prende fuego y cadena " + (ok ? "OK" : "con fallos"));
        EditorSceneManager.SaveScene(scene);
        return ok;
    }
}
