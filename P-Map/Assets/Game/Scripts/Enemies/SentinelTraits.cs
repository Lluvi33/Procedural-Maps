using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Sentinel ("Guardián", de la guía: "armadura que únicamente se mueve cuando nadie la observa"; 2026-12-16, variante del
/// golem en acero). Va con <see cref="MonsterAI"/>: si algún jugador la tiene en pantalla, sin pared en medio y a menos de
/// <see cref="observeRange"/> m (más allá la niebla la tapa), se congela en el sitio (ni piensa, ni anda, ni golpea; la
/// animación se para). Si nadie la mira, va muy deprisa. Mirarla a oscuras también cuenta: es solo "tenerla en la vista".
/// </summary>
[RequireComponent(typeof(MonsterAI))]
public class SentinelTraits : MonoBehaviour
{
    [Tooltip("Hasta dónde cuenta que la miras (m). Por defecto el final de la niebla.")]
    public float observeRange = 18f;
    [Tooltip("Margen de la pantalla (0-0,5): en el borde de la vista no cuenta.")]
    public float screenMargin = 0.04f;

    MonsterAI _ai;
    MonsterRig _rig;
    Animator _anim;
    float _check;
    bool _observed;
    int _freezes;
    float _frozenTime;
    readonly List<Camera> _cams = new List<Camera>();
    float _camsAt = -10f;
    static readonly RaycastHit[] Hits = new RaycastHit[16];

    public bool Observed => _observed;

    void Awake()
    {
        _ai = GetComponent<MonsterAI>();
        _rig = GetComponent<MonsterRig>();
        _anim = GetComponentInChildren<Animator>();
        var fog = FindAnyObjectByType<DistanceFog>();
        if (fog != null) observeRange = fog.fogEndDistance;
    }

    void Update()
    {
        if (!Application.isPlaying || _ai.Current == MonsterAI.State.Dead) { if (_ai.Frozen) SetFrozen(false); return; }
        _check -= Time.deltaTime;
        if (_check <= 0f)
        {
            _check = 0.05f;
            bool o = IsObserved();
            if (o != _observed) SetFrozen(o);
        }
        if (_observed) _frozenTime += Time.deltaTime;
    }

    void SetFrozen(bool frozen)
    {
        _observed = frozen;
        _ai.Frozen = frozen;
        if (_rig != null) _rig.enabled = !frozen;
        if (_anim != null) _anim.speed = frozen ? 0f : 1f;
        if (frozen) _freezes++;
    }

    bool IsObserved()
    {
        if (Time.time - _camsAt > 1f)
        {
            _cams.Clear();
            foreach (var p in FindObjectsByType<FirstPersonController>(FindObjectsSortMode.None))
            {
                if (p.IsDead) continue;
                var c = p.GetComponentInChildren<Camera>();
                if (c != null) _cams.Add(c);
            }
            _camsAt = Time.time;
        }
        foreach (var cam in _cams)
        {
            if (cam == null) continue;
            // Pecho y cabeza: basta con ver uno.
            foreach (float h in new[] { 1.2f, 2.1f })
            {
                var p = transform.position + Vector3.up * h;
                var v = cam.WorldToViewportPoint(p);
                if (v.z <= 0f || v.z > observeRange) continue;
                if (v.x < screenMargin || v.x > 1f - screenMargin || v.y < screenMargin || v.y > 1f - screenMargin) continue;
                if (Clear(cam.transform.position, p, cam.transform.root)) return true;
            }
        }
        return false;
    }

    bool Clear(Vector3 from, Vector3 to, Transform viewer)
    {
        var d = to - from;
        int n = Physics.RaycastNonAlloc(from, d.normalized, Hits, d.magnitude, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            var t = Hits[i].collider.transform;
            if (t.IsChildOf(transform) || t.IsChildOf(viewer)) continue;
            var rb = Hits[i].collider.attachedRigidbody;
            if (rb != null && !rb.isKinematic && rb.mass < 20f) continue;   // lo pequeño suelto no tapa
            return false;
        }
        return true;
    }

    void OnDestroy()
    {
        if (Application.isPlaying && _freezes > 0)
            PlaytestLog.Write("MONSTRUO", $"{name.Replace("PG_", "")}: se ha quedado quieto {_freezes} veces ({_frozenTime:0} s en total) porque le mirabas.");
    }
}
