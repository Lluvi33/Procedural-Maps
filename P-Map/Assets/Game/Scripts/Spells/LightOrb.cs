using UnityEngine;

/// <summary>El orbe del pergamino de Luz: sigue al lanzador (arriba a la derecha), alumbra y se apaga parpadeando al final.</summary>
public class LightOrb : MonoBehaviour
{
    /// <summary>Orbes encendidos (el Gloom huye de ellos).</summary>
    public static readonly System.Collections.Generic.List<LightOrb> All = new System.Collections.Generic.List<LightOrb>();
    void OnEnable() { if (!All.Contains(this)) All.Add(this); }
    void OnDisable() => All.Remove(this);

    Transform _eye;
    Light _light;
    float _end, _intensity, _duration;
    /// <summary>1 = a tope, 0 = apagándose (la luz de la sala, RoomGlow).</summary>
    public float Level { get; private set; } = 1f;

    public static LightOrb Spawn(LightSpell spell, SpellCaster caster)
    {
        var go = new GameObject("LightOrb");
        go.transform.position = caster.eye.position + caster.eye.right * 0.6f + Vector3.up * 0.5f;
        var orb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Destroy(orb.GetComponent<Collider>());
        orb.transform.SetParent(go.transform, false);
        orb.transform.localScale = Vector3.one * 0.14f;
        var mr = orb.GetComponent<MeshRenderer>();
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        if (spell.orbMaterial != null) mr.sharedMaterial = spell.orbMaterial;
        var l = go.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = spell.lightColor;
        l.range = spell.range;
        l.intensity = spell.intensity;
        l.shadows = LightShadows.Soft;   // si no, atravesaría paredes
        var o = go.AddComponent<LightOrb>();
        o._eye = caster.eye;
        o._light = l;
        o._intensity = spell.intensity;
        o._duration = spell.duration;
        o._end = Time.time + spell.duration;
        return o;
    }

    void LateUpdate()
    {
        if (_eye == null || Time.time >= _end)
        {
            PlaytestLog.Write("PERGAMINO", "Luz: el orbe se apaga.");
            Destroy(gameObject);
            return;
        }
        // Flota a un lado y encima de la cabeza (no tapa la vista ni la antorcha).
        var target = _eye.position + _eye.right * 0.6f + Vector3.up * 0.5f + Vector3.up * Mathf.Sin(Time.time * 2f) * 0.05f;
        transform.position = Vector3.Lerp(transform.position, target, 1f - Mathf.Exp(-Time.deltaTime * 6f));
        float left = _end - Time.time;
        float k = left > 3f ? 1f : (Mathf.PerlinNoise(Time.time * 12f, 0f) > 0.4f ? left / 3f : 0.1f);   // parpadea al acabar
        _light.intensity = _intensity * k;
        Level = Mathf.Clamp01(left / 3f);
    }
}
