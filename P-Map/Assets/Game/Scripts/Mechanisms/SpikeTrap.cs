using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Pinchos del suelo (2026-12-16): un cuadro de agujeros oscuros. Al activarse avisan (asoman y hacen ruido,
/// <see cref="warning"/> s), salen de golpe y dañan una vez a todo lo que tiene vida encima (jugadores, monstruos, barriles:
/// revientan), lanzan hacia arriba lo suelto, se quedan fuera <see cref="stayUp"/> s y vuelven a bajar.
/// Escondidos no se dibujan (si no, asomarían por el techo de la sala de abajo).
/// </summary>
public class SpikeTrap : MonoBehaviour, IMechanism
{
    public Vector2 area = new Vector2(1.8f, 1.8f);
    public float warning = 0.35f;
    public float height = 0.6f;
    public float damage = 25f;   // 35 hasta el playtest 4
    public float stayUp = 1.2f;
    public float retract = 0.5f;

    public string Describe => "pinchos";
    public int Hits { get; private set; }

    Transform _spikes;
    Renderer[] _renderers;
    float _t = -1f;
    GameObject _by;
    readonly HashSet<Object> _hit = new HashSet<Object>();
    static readonly Collider[] Overlap = new Collider[48];

    public static SpikeTrap Create(Vector3 pos, Quaternion rot, Transform parent, Material holes, Material iron, float size = 1.8f)
    {
        var go = new GameObject("TrapSpikes");
        go.transform.SetPositionAndRotation(pos, rot);
        go.transform.SetParent(parent, true);
        var s = go.AddComponent<SpikeTrap>();
        s.area = new Vector2(size, size);
        // Rejilla de agujeros: una losa oscura a ras de suelo.
        Prims.Part(go.transform, PrimitiveType.Cube, new Vector3(0f, 0.003f, 0f), new Vector3(s.area.x, 0.004f, s.area.y), holes, false, default, false);
        s._spikes = new GameObject("Spikes").transform;
        s._spikes.SetParent(go.transform, false);
        int nx = Mathf.RoundToInt(size / 0.36f), nz = nx;
        for (int i = 0; i < nx; i++)
            for (int j = 0; j < nz; j++)
            {
                var p = new Vector3((i + 0.5f) / nx - 0.5f, 0f, (j + 0.5f) / nz - 0.5f);
                p.x *= s.area.x; p.z *= s.area.y;
                // Pincho = cubo fino girado 45° (se ve como una punta de lanza).
                Prims.Part(s._spikes, PrimitiveType.Cube, p + Vector3.up * (s.height * 0.5f), new Vector3(0.05f, s.height, 0.05f), iron, false, new Vector3(0f, 45f, 0f));
            }
        s._renderers = s._spikes.GetComponentsInChildren<Renderer>();
        s.SetSpikes(-s.height - 0.05f);
        return s;
    }

    void SetSpikes(float y)
    {
        _spikes.localPosition = new Vector3(0f, y, 0f);
        bool show = y > -height;
        foreach (var r in _renderers) r.enabled = show;
    }

    public void Activate(GameObject by)
    {
        if (_t >= 0f) return;   // ya en marcha
        _t = 0f;
        _by = by;
        _hit.Clear();
        Noise.Emit(transform.position, 0.6f, NoiseKind.Other, gameObject);
    }

    void Update()
    {
        if (_t < 0f) return;
        _t += Time.deltaTime;
        float up = warning + 0.08f, down = up + stayUp, end = down + retract;
        float y;
        if (_t < warning) y = -height + 0.04f;                                     // asoman
        else if (_t < up) y = Mathf.Lerp(-height + 0.04f, 0f, (_t - warning) / 0.08f);   // ¡fuera!
        else if (_t < down) y = 0f;
        else y = Mathf.Lerp(0f, -height - 0.05f, (_t - down) / retract);
        SetSpikes(y);
        if (_t >= warning && _t < down) Stab();
        if (_t >= end) { _t = -1f; SetSpikes(-height - 0.05f); }
    }

    void Stab()
    {
        var center = transform.position + Vector3.up * (height * 0.5f);
        int n = Physics.OverlapBoxNonAlloc(center, new Vector3(area.x * 0.5f, height * 0.5f, area.y * 0.5f), Overlap, transform.rotation, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            var c = Overlap[i];
            var h = c.GetComponentInParent<Health>();
            var rb = c.attachedRigidbody;
            Object key = h != null ? h : rb;
            if (key == null || !_hit.Add(key)) continue;
            if (h != null)
            {
                Hazards.Hit(c, new DamageInfo(damage, DamageType.Pierce, c.bounds.center, Vector3.up * 3f, gameObject));
                Hits++;
                PlaytestLog.Write("TRAMPA", $"Pinchos dan a {Prims.Who(h.gameObject)} ({damage:0}). Vida {h.Current:0}. Los activó {Prims.Who(_by)}.");
            }
            else if (!rb.isKinematic) rb.AddForce(Vector3.up * Mathf.Min(rb.mass, 30f) * 3f, ForceMode.Impulse);
        }
    }
}
