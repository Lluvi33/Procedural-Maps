using UnityEngine;

/// <summary>Efecto de explosión muy simple (grey-box): bola que crece y se encoge + destello de luz. Solo visual.</summary>
public class ExplosionFx : MonoBehaviour
{
    public float duration = 0.45f;
    float _t;
    float _size;
    Light _light;
    Transform _ball;
    float _intensity;

    public static ExplosionFx Spawn(Vector3 pos, float radius, Material mat, Color lightColor)
    {
        var go = new GameObject("ExplosionFx");
        go.transform.position = pos;
        var fx = go.AddComponent<ExplosionFx>();
        fx._size = radius * 0.7f;
        var ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Destroy(ball.GetComponent<Collider>());
        ball.transform.SetParent(go.transform, false);
        ball.transform.localScale = Vector3.zero;
        var mr = ball.GetComponent<MeshRenderer>();
        if (mat != null) mr.sharedMaterial = mat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        fx._ball = ball.transform;
        fx._light = go.AddComponent<Light>();
        fx._light.type = LightType.Point;
        fx._light.color = lightColor;
        fx._light.range = radius * 5f;
        fx._intensity = 30f;
        fx._light.shadows = LightShadows.Soft;
        fx._light.intensity = fx._intensity;
        return fx;
    }

    void Update()
    {
        _t += Time.deltaTime / duration;
        if (_t >= 1f) { Destroy(gameObject); return; }
        // Crece rápido y se encoge.
        float s = _t < 0.3f ? _t / 0.3f : 1f - (_t - 0.3f) / 0.7f;
        _ball.localScale = Vector3.one * _size * Mathf.Max(0f, s);
        _light.intensity = _intensity * (1f - _t) * (1f - _t);
    }
}
