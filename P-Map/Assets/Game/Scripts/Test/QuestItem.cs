using UnityEngine;

/// <summary>
/// TESTEO: el objeto del encargo (un cáliz de oro pesado). No se coge con F: se lleva agarrado (mantén F), estilo R.E.P.O.
/// Brilla un poco para que se encuentre a oscuras. Se entrega dejándolo junto al cofre del gremio.
/// </summary>
public class QuestItem : MonoBehaviour
{
    public static QuestItem Create(Vector3 pos, Transform parent, Expedition exp)
    {
        var go = new GameObject("TEST_Chalice");
        go.transform.position = pos;
        go.transform.SetParent(parent, true);
        var t = go.transform;
        // Pie, tallo y copa (≈ 0,55 m de alto).
        Expedition.Part(t, PrimitiveType.Cylinder, new Vector3(0f, 0.03f, 0f), new Vector3(0.32f, 0.03f, 0.32f), exp.goldMaterial);
        Expedition.Part(t, PrimitiveType.Cylinder, new Vector3(0f, 0.2f, 0f), new Vector3(0.08f, 0.16f, 0.08f), exp.goldMaterial);
        Expedition.Part(t, PrimitiveType.Sphere, new Vector3(0f, 0.42f, 0f), new Vector3(0.36f, 0.28f, 0.36f), exp.goldMaterial);
        Expedition.Part(t, PrimitiveType.Cylinder, new Vector3(0f, 0.53f, 0f), new Vector3(0.34f, 0.02f, 0.34f), exp.goldMaterial);
        var col = go.AddComponent<BoxCollider>();
        col.center = new Vector3(0f, 0.28f, 0f);
        col.size = new Vector3(0.36f, 0.56f, 0.36f);
        var rb = go.AddComponent<Rigidbody>();
        rb.mass = exp.chaliceMass;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        go.AddComponent<Grabbable>();
        ImpactNoise.Ensure(go);
        // Destello dorado (sin sombras: barato).
        var lightGo = new GameObject("Glint");
        lightGo.transform.SetParent(t, false);
        lightGo.transform.localPosition = new Vector3(0f, 0.8f, 0f);
        var l = lightGo.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = new Color(1f, 0.8f, 0.35f);
        l.intensity = 0.8f;
        l.range = 2.5f;
        l.shadows = LightShadows.None;
        return go.AddComponent<QuestItem>();
    }
}
