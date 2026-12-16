using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Daño ambiental común: golpes, explosiones y empujones. Afecta a todo por igual (jugadores, monstruos, objetos):
/// el fuego amigo es intencionado.
/// </summary>
public static class Hazards
{
    static readonly Collider[] Overlap = new Collider[128];

    /// <summary>
    /// Se lanza en cada explosión, después de dañar y empujar (centro, radio, daño, fuerza, origen).
    /// Lo usan los suelos frágiles (FragileFloor); vale para efectos futuros (polvo, sonido, red...).
    /// </summary>
    public static event System.Action<Vector3, float, float, float, GameObject> Exploded;
    static readonly HashSet<Object> Done = new HashSet<Object>();

    /// <summary>Daña la Health del objeto del collider (si tiene) y le aplica el empuje. Devuelve la Health dañada.</summary>
    public static Health Hit(Collider target, DamageInfo info)
    {
        if (target == null) return null;
        var h = target.GetComponentInParent<Health>();
        if (h != null) h.Damage(info);
        if (info.force != Vector3.zero) Push(target, info.force);
        return h;
    }

    /// <summary>Empuja un collider: Rigidbody si lo tiene, si no IPushable (el jugador).</summary>
    public static void Push(Collider target, Vector3 impulse)
    {
        var rb = target.attachedRigidbody;
        if (rb != null && !rb.isKinematic) { rb.AddForce(impulse, ForceMode.Impulse); return; }
        var p = target.GetComponentInParent<IPushable>();
        p?.Push(impulse);
    }

    /// <summary>
    /// Explosión: daño y empuje que bajan con la distancia, solo a lo que se ve desde el centro (las paredes protegen),
    /// y prende lo inflamable en 'fireRadius'. Devuelve cuántas cosas con vida dañó.
    /// </summary>
    public static int Explosion(Vector3 center, float radius, float damage, float force, GameObject source = null, float fireRadius = -1f)
    {
        Noise.Emit(center, 2.5f, NoiseKind.Explosion, source);   // los monstruos la oyen a 2,5 veces su radio de audición
        if (fireRadius < 0f) fireRadius = radius * 0.6f;
        int n = Physics.OverlapSphereNonAlloc(center, radius, Overlap, ~0, QueryTriggerInteraction.Ignore);
        int hurt = 0;
        Done.Clear();
        for (int i = 0; i < n; i++)
        {
            var c = Overlap[i];
            if (c == null) continue;
            if (source != null && c.transform.IsChildOf(source.transform)) continue;
            Vector3 p = c.ClosestPoint(center);
            if ((p - center).sqrMagnitude < 1e-6f) p = c.bounds.center;
            float d = Vector3.Distance(center, p);
            float k = 1f - Mathf.Clamp01(d / radius);
            if (k <= 0f || !FireSystem.Clear(center, p, null, c)) continue;
            Vector3 dir = (c.bounds.center - center);
            dir = dir.sqrMagnitude > 1e-6f ? dir.normalized : Vector3.up;
            dir = (dir + Vector3.up * 0.4f).normalized;

            // Un objeto con varios colliders solo recibe una vez.
            var rb = c.attachedRigidbody;
            var h = c.GetComponentInParent<Health>();
            var pushable = c.GetComponentInParent<IPushable>() as Object;
            Object key = h != null ? h : rb != null ? rb : pushable != null ? pushable : c;
            if (!Done.Add(key)) continue;

            if (h != null && h.Damage(new DamageInfo(damage * k, DamageType.Explosion, p, dir * force * k, source))) hurt++;
            if (c == null) continue;   // el daño lo ha roto (una vasija) o hecho explotar
            if (h != null && !h.IsDead && d <= fireRadius) OnFire.ApplyRequest(h.gameObject, 4f);   // cerca de la explosión, en llamas
            if (rb != null && !rb.isKinematic) rb.AddExplosionForce(force, center, radius, 0.4f, ForceMode.Impulse);
            else c.GetComponentInParent<IPushable>()?.Push(dir * force * k);   // jugador, puertas...
        }
        Done.Clear();
        FireSystem.Burst(center, fireRadius);
        Exploded?.Invoke(center, radius, damage, force, source);
        return hurt;
    }
}
