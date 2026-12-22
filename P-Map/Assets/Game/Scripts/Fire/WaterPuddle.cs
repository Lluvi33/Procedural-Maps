using UnityEngine;

/// <summary>Charco de agua: mientras dura apaga lo que arde encima (y lo que entra ardiendo). Se seca encogiendo.</summary>
public class WaterPuddle : MonoBehaviour
{
    float _radius, _end, _duration, _tick;
    Vector3 _scale;
    public static readonly System.Collections.Generic.List<WaterPuddle> All = new System.Collections.Generic.List<WaterPuddle>();
    /// <summary>Radio ahora mismo (encoge al secarse).</summary>
    public float Radius => transform.localScale.x * 0.5f;
    void OnEnable() => All.Add(this);
    void OnDisable() => All.Remove(this);

    public static WaterPuddle Spawn(Vector3 at, float radius, float seconds, Material mat, Transform parent)
    {
        // Al suelo que haya debajo.
        if (Physics.Raycast(at + Vector3.up * 0.5f, Vector3.down, out var hit, 6f, ~0, QueryTriggerInteraction.Ignore)) at = hit.point;
        var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        go.name = "WaterPuddle";
        Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(parent, true);
        go.transform.position = at + Vector3.up * 0.006f;
        go.transform.localScale = new Vector3(radius * 2f, 0.002f, radius * 2f);
        var mr = go.GetComponent<MeshRenderer>();
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        if (mat != null) mr.sharedMaterial = mat;
        var p = go.AddComponent<WaterPuddle>();
        p._radius = radius;
        p._duration = seconds;
        p._end = Time.time + seconds;
        p._scale = go.transform.localScale;
        return p;
    }

    void Update()
    {
        float left = _end - Time.time;
        if (left <= 0f) { Destroy(gameObject); return; }
        float k = Mathf.Clamp01(left / Mathf.Min(5f, _duration));   // los últimos 5 s se seca
        transform.localScale = new Vector3(_scale.x * k, _scale.y, _scale.z * k);
        _tick -= Time.deltaTime;
        if (_tick > 0f) return;
        _tick = 0.25f;
        Water.Douse(transform.position + Vector3.up * 0.2f, _radius * k, gameObject);
    }
}
