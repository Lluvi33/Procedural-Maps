using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Superficie redonda en el suelo que arde: un charco de aceite (empieza apagado, prende con el fuego)
/// o brasas de un brasero caído (empiezan ardiendo). Mientras arde:
/// - contagia el fuego a lo que toque (otros charcos, antorchas en el suelo, barriles...) — eso lo hace su Flammable;
/// - hace daño de fuego a todo lo que tenga vida y esté encima (también a compañeros).
/// Se consume a los 'burnTime' segundos de su Flammable y desaparece.
/// El mapa solo avisa del daño (DamageInfo tipo Fire); qué le pasa al jugador (quemarse, etc.) es cosa del gameplay.
/// </summary>
[RequireComponent(typeof(Flammable))]
public class FirePatch : MonoBehaviour
{
    [Tooltip("Malla del charco o de las brasas (base de 1 m de radio, se escala).")]
    public Transform visual;
    [Tooltip("Punto del fuego; se escala en horizontal con el radio (la llama es su hija).")]
    public Transform firePoint;
    public float radius = 1f;
    public float damagePerSecond = 15f;
    [Tooltip("Altura hasta la que quema lo que hay encima.")]
    public float damageHeight = 1.6f;
    public float tickInterval = 0.5f;
    [Tooltip("Segundos en llamas (OnFire) para lo que tiene vida y está encima.")]
    public float catchFireSeconds = 3f;

    Flammable _fire;
    public Flammable Fire => _fire != null ? _fire : (_fire = GetComponent<Flammable>());
    public bool IsBurning => Fire.IsBurning;

    float _nextTick;
    static readonly Collider[] Overlap = new Collider[64];
    static readonly HashSet<Health> Done = new HashSet<Health>();

    void Awake() => Configure(radius);

    /// <summary>Ajusta el tamaño (malla, llama, luz y área de fuego).</summary>
    public void Configure(float r)
    {
        radius = Mathf.Max(0.1f, r);
        Fire.catchRadius = radius;
        Fire.flameHeight = 0.6f;
        if (visual != null) visual.localScale = new Vector3(radius, visual.localScale.y, radius);
        var fx = Fire.flame != null ? Fire.flame.GetComponent<OnFireFx>() : null;
        if (fx != null) fx.Fit(new Bounds(Vector3.zero, new Vector3(radius * 2f, 0.1f, radius * 2f)), false);
    }

    void Update()
    {
        if (!IsBurning || Time.time < _nextTick) return;
        _nextTick = Time.time + tickInterval;
        Burn(tickInterval);
    }

    /// <summary>Hace el daño de fuego de 'seconds' segundos a lo que hay encima. Devuelve a cuántos dañó.</summary>
    public int Burn(float seconds)
    {
        Vector3 a = transform.position + Vector3.up * 0.1f;
        Vector3 b = transform.position + Vector3.up * Mathf.Max(0.2f, damageHeight - radius);
        int n = Physics.OverlapCapsuleNonAlloc(a, b, radius, Overlap, ~0, QueryTriggerInteraction.Ignore);
        int hurt = 0;
        Done.Clear();
        for (int i = 0; i < n; i++)
        {
            var h = Overlap[i].GetComponentInParent<Health>();
            if (h == null || !Done.Add(h)) continue;
            if (h.Damage(new DamageInfo(damagePerSecond * seconds, DamageType.Fire, Overlap[i].bounds.center, Vector3.zero, gameObject))) hurt++;
            if (h != null && !h.IsDead) OnFire.ApplyRequest(h.gameObject, catchFireSeconds);   // quien pisa el fuego se prende
        }
        Done.Clear();
        return hurt;
    }

    /// <summary>Crea un charco o unas brasas en el suelo bajo 'from' (o donde esté 'from' si no encuentra suelo).</summary>
    public static FirePatch SpawnOnFloor(FirePatch prefab, Vector3 from, float r, bool burning, Transform parent = null, Transform ignore = null)
    {
        if (prefab == null) return null;
        Vector3 pos = from;
        var hits = Physics.RaycastAll(from + Vector3.up * 0.3f, Vector3.down, 4f, ~0, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue;
        foreach (var h in hits)
        {
            if (ignore != null && h.collider.transform.IsChildOf(ignore)) continue;
            var rb = h.collider.attachedRigidbody;
            if (rb != null && !rb.isKinematic) continue;   // no encima de objetos sueltos
            if (h.distance < best) { best = h.distance; pos = h.point; }
        }
        var p = Instantiate(prefab, pos + Vector3.up * 0.01f, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f), parent);
        p.Configure(r);
        if (burning) p.Fire.SetBurning(true, true);
        return p;
    }
}
