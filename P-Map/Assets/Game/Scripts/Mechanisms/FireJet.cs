using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Chorro de fuego de pared (2026-12-16): una boquilla de hierro. Al activarse chisporrotea <see cref="warning"/> s y echa
/// fuego <see cref="duration"/> s en línea recta (<see cref="length"/> m): quema y deja en llamas lo que tiene vida, y prende lo
/// inflamable (aceite, barriles, enredaderas, antorchas, madera). El Cinder es inmune.
/// </summary>
public class FireJet : MonoBehaviour, IMechanism
{
    public float length = 3.5f;
    public float warning = 0.4f;
    public float duration = 2.5f;
    public float damagePerSecond = 20f;
    public float burnSeconds = 3f;
    public GameObject fireFx;
    [Tooltip("Escala del fuego de partículas (el ancho mide ~1,1 m a escala 1).")]
    public float fxScale = 0.5f;

    public string Describe => "chorro de fuego";
    float _t = -1f, _tick;
    GameObject _by;
    Light _light;
    readonly List<GameObject> _fx = new List<GameObject>();
    static readonly Collider[] Overlap = new Collider[48];

    public static FireJet Create(Vector3 wallPoint, Vector3 wallNormal, float length, Transform parent, Material iron, GameObject fireFx)
    {
        var go = new GameObject("TrapFireJet");
        go.transform.SetPositionAndRotation(wallPoint, Quaternion.LookRotation(wallNormal, Vector3.up));
        go.transform.SetParent(parent, true);
        var j = go.AddComponent<FireJet>();
        j.length = length;
        j.fireFx = fireFx;
        Prims.Part(go.transform, PrimitiveType.Cylinder, new Vector3(0f, 0f, 0.06f), new Vector3(0.14f, 0.06f, 0.14f), iron, false, new Vector3(90f, 0f, 0f));
        Prims.Part(go.transform, PrimitiveType.Cube, new Vector3(0f, 0f, 0.01f), new Vector3(0.3f, 0.3f, 0.02f), iron);
        var lg = new GameObject("JetLight");
        lg.transform.SetParent(go.transform, false);
        lg.transform.localPosition = new Vector3(0f, 0f, length * 0.5f);
        j._light = lg.AddComponent<Light>();
        j._light.type = LightType.Point;
        j._light.color = new Color(1f, 0.5f, 0.15f);
        j._light.range = length + 8f;
        j._light.intensity = 0f;
        j._light.shadows = LightShadows.Soft;
        j._light.enabled = false;
        return j;
    }

    public void Activate(GameObject by)
    {
        if (_t >= 0f) return;
        _t = 0f;
        _by = by;
        Noise.Emit(transform.position, 0.7f, NoiseKind.Other, gameObject);
    }

    void Update()
    {
        if (_t < 0f) return;
        _t += Time.deltaTime;
        bool on = _t >= warning && _t < warning + duration;
        if (on && _fx.Count == 0) StartFire();
        _light.enabled = _t < warning + duration + 0.3f;
        _light.intensity = on ? 6f + 2f * Random.value : (_t < warning ? 0.6f * Random.value : Mathf.MoveTowards(_light.intensity, 0f, Time.deltaTime * 10f));
        if (on)
        {
            _tick -= Time.deltaTime;
            if (_tick <= 0f) { _tick = 0.2f; Burn(0.2f); }
        }
        if (_t >= warning + duration && _fx.Count > 0) StopFire();
        if (_t >= warning + duration + 0.4f) { _t = -1f; _light.enabled = false; }
    }

    void StartFire()
    {
        if (fireFx == null) return;
        int n = Mathf.Max(2, Mathf.CeilToInt(length / 0.55f));
        for (int i = 0; i < n; i++)
        {
            float d = 0.3f + (length - 0.3f) * i / (n - 1);
            var fx = Instantiate(fireFx, transform.position + transform.forward * d - Vector3.up * 0.15f, Quaternion.identity, transform);
            fx.transform.localScale = Vector3.one * fxScale * Mathf.Lerp(0.7f, 1.1f, i / (float)(n - 1));
            _fx.Add(fx);
        }
    }

    void StopFire()
    {
        foreach (var f in _fx) if (f != null) Destroy(f);
        _fx.Clear();
    }

    void Burn(float dt)
    {
        for (float d = 0.4f; d <= length; d += 0.6f) FireSystem.Burst(transform.position + transform.forward * d, 0.45f);
        var a = transform.position + transform.forward * 0.3f;
        var b = transform.position + transform.forward * length;
        int n = Physics.OverlapCapsuleNonAlloc(a, b, 0.45f, Overlap, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            var h = Overlap[i].GetComponentInParent<Health>();
            if (h == null || h.IsDead) continue;
            bool before = h.Current > 0f;
            h.Damage(new DamageInfo(damagePerSecond * dt, DamageType.Fire, Overlap[i].bounds.center, Vector3.zero, gameObject));
            if (!OnFire.IsOnFire(h.gameObject) && before)
                PlaytestLog.Write("TRAMPA", $"Chorro de fuego prende a {Prims.Who(h.gameObject)}. Vida {h.Current:0}. Lo activó {Prims.Who(_by)}.");
            OnFire.ApplyRequest(h.gameObject, burnSeconds);
        }
    }
}
