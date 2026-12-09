using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Laboratorio de fuego (solo capturas, para ajustar cómo se ve): escena vacía con suelo y pared de piedra, luz base
/// y el postproceso del juego. Fotografía los fuegos del paquete Vefects y los del juego (aceite, objeto en llamas,
/// charco, carbones). No guarda la escena ni toca nada del usuario.
/// Uso (Unity cerrado, sin -nographics): -executeMethod FireLab.BatchCapture -shotDir &lt;carpeta&gt;
/// </summary>
public static class FireLab
{
    public static void BatchCapture()
    {
        var args = System.Environment.GetCommandLineArgs();
        int i = System.Array.IndexOf(args, "-shotDir");
        string dir = i >= 0 && i + 1 < args.Length ? args[i + 1] : "Screenshots/firelab";
        bool ok = true;
        try
        {
            HazardSetup.CreatePatches(false);
            TorchSetup.CreateParts(false);
            DoorSetup.CreateParts(false);
            HazardSetup.CreateParts(false);
            Capture(dir);
        }
        catch (System.Exception e) { Debug.LogException(e); ok = false; }
        EditorApplication.Exit(ok ? 0 : 1);
    }

    static readonly List<GameObject> Temp = new List<GameObject>();

    public static void Capture(string dir)
    {
        System.IO.Directory.CreateDirectory(dir);
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        Temp.Clear();

        // Suelo y pared con los materiales de piedra de la sala inicial (solo se usan, no se tocan).
        var room = AssetDatabase.FindAssets("Room_Start t:Prefab").Select(g => AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(g))).FirstOrDefault(g => g != null);
        Material floorMat = null, wallMat = null;
        if (room != null)
        {
            var rs = room.GetComponentsInChildren<MeshRenderer>(true);
            floorMat = rs.FirstOrDefault(r => r.name.Contains("Floor"))?.sharedMaterial;
            wallMat = rs.FirstOrDefault(r => r.name.Contains("Wall"))?.sharedMaterial;
        }
        Box(new Vector3(0f, -0.1f, 0f), new Vector3(16f, 0.2f, 10f), floorMat);
        Box(new Vector3(0f, 2f, 3f), new Vector3(16f, 4f, 0.2f), wallMat);

        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = (new Color(0.8f, 0.87f, 1f) * 0.05f).gamma;
        RenderSettings.reflectionIntensity = 0f;
        RenderSettings.fog = false;
        RenderSettings.skybox = null;

        var vol = new GameObject("Postproceso").AddComponent<Volume>();
        vol.isGlobal = true;
        vol.sharedProfile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(TorchSetup.PostProfilePath);
        Temp.Add(vol.gameObject);
        var cam = new GameObject("LabCam").AddComponent<Camera>();
        Temp.Add(cam.gameObject);
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = Color.black;
        cam.fieldOfView = 60f;
        cam.nearClipPlane = 0.05f;
        cam.GetUniversalAdditionalCameraData().renderPostProcessing = true;

        // Los fuegos del juego.
        var ours = new GameObject("Ours");
        Temp.Add(ours);
        // Aceite: el derrame de una vasija, ardiendo entero.
        var spillPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(HazardSetup.SpillPath).GetComponent<OilSpill>();
        var spill = Object.Instantiate(spillPrefab, ours.transform);
        Physics.SyncTransforms();
        spill.Begin(new Vector3(-4f, 0.2f, 0.3f), 45, 102, true);
        spill.IgniteSource();
        for (int k = 0; k < 18; k++) spill.Tick(0.1f);
        // En llamas: barril (2 llamas), vasija (1) y mesa (3).
        GameObject Put(string path, Vector3 at)
        {
            var g = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(path), ours.transform);
            g.transform.position = at;
            Physics.SyncTransforms();   // OnFire mide el objeto por sus colliders
            OnFire.Apply(g, 5f);
            return g;
        }
        Put(HazardSetup.BarrelPath, new Vector3(-1f, 0f, 0.8f));
        Put(HazardSetup.JarPath, new Vector3(0.1f, 0f, 0.6f));
        var table = AssetDatabase.FindAssets("PG_Table t:Prefab").Select(AssetDatabase.GUIDToAssetPath).FirstOrDefault();
        if (table != null) Put(table, new Vector3(0.9f, 0f, 2f));
        // Charco ardiendo.
        var puddle = AssetDatabase.LoadAssetAtPath<GameObject>(HazardSetup.PuddlePath).GetComponent<FirePatch>();
        Physics.SyncTransforms();
        FirePatch.SpawnOnFloor(puddle, new Vector3(2.4f, 0.2f, 0.6f), 0.7f, true, ours.transform);
        // Carbones esparcidos (tamaños como los del brasero: solo los grandes llevan llama).
        var emberPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(HazardSetup.EmberPath).GetComponent<Ember>();
        var rng = new ProcGen.PcgRandom(7);
        float R(float a, float b) => a + (b - a) * rng.Range(10001) / 10000f;
        int withFlame = 0;
        for (int k = 0; k < 16; k++)
        {
            float ang = R(0f, 6.283f), d = Mathf.Sqrt(R(0f, 1f)) * 0.9f;
            var e = Object.Instantiate(emberPrefab, new Vector3(5f + Mathf.Cos(ang) * d * 1.3f, 0.03f, 0.6f + Mathf.Sin(ang) * d), Quaternion.Euler(0f, R(0f, 360f), 0f), ours.transform);
            bool round = rng.Range(100) < 40;
            float size = R(0.7f, 1.35f);
            e.SetShape(round, size, 0.12f * size * size * size);
            e.Body.isKinematic = true;
            e.Fire.SetBurning(true, true);
            e.Refresh();
            if (e.flame != null) withFlame++;
        }
        Lamp(new Vector3(5f, 0f, 0.6f), ours.transform);
        int systems = ours.GetComponentsInChildren<ParticleSystem>().Count(p => p.GetComponent<ParticleSystemRenderer>().enabled);
        Debug.Log($"[FireLab] carbones con llama: {withFlame}/16; sistemas de partículas que dibujan: {systems}");
        Shot(cam, new Vector3(0.5f, 2.2f, -6f), new Vector3(0.5f, 0.4f, 0.7f), dir, "lab_ours");
        Shot(cam, new Vector3(-4f, 1.6f, -2f), new Vector3(-4f, 0.2f, 0.6f), dir, "lab_ours_oil");
        Shot(cam, new Vector3(0f, 1.6f, -1.8f), new Vector3(0f, 0.4f, 1f), dir, "lab_ours_onfire");
        Shot(cam, new Vector3(3.6f, 1.6f, -1.6f), new Vector3(3.6f, 0.2f, 0.6f), dir, "lab_ours_puddle_embers");

        foreach (var g in Temp) if (g != null) Object.DestroyImmediate(g);
        Temp.Clear();
        Debug.Log("[FireLab] Capturas en " + dir);
    }

    static void Box(Vector3 c, Vector3 size, Material m)
    {
        var b = GameObject.CreatePrimitive(PrimitiveType.Cube);
        b.transform.position = c;
        b.transform.localScale = size;
        if (m != null) b.GetComponent<MeshRenderer>().sharedMaterial = m;
        Temp.Add(b);
    }

    /// <summary>Luz de fuego como la del juego (charco, en llamas) para ver el suelo alrededor.</summary>
    static void Lamp(Vector3 at, Transform parent)
    {
        var l = new GameObject("Lamp").AddComponent<Light>();
        l.transform.SetParent(parent, false);
        l.transform.position = at + Vector3.up * 0.7f;
        l.type = LightType.Point;
        l.color = new Color(1f, 0.55f, 0.2f);
        l.intensity = 2.2f;
        l.range = 4f;
    }

    static void Shot(Camera cam, Vector3 from, Vector3 at, string dir, string name)
    {
        cam.transform.SetPositionAndRotation(from, Quaternion.LookRotation(at - from));
        foreach (var ps in Object.FindObjectsByType<ParticleSystem>(FindObjectsSortMode.None))
            if (ps.gameObject.activeInHierarchy && (ps.transform.parent == null || ps.transform.parent.GetComponentInParent<ParticleSystem>() == null))
                ps.Simulate(1.5f, true, true);
        var rt = new RenderTexture(1280, 720, 24);
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
        tex.Apply();
        System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, name + ".png"), tex.EncodeToPNG());
        cam.targetTexture = null;
        RenderTexture.active = null;
        Object.DestroyImmediate(rt);
        Object.DestroyImmediate(tex);
    }
}
