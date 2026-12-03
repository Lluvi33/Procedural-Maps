using System.Collections.Generic;
using UnityEngine;

/// <summary>Reglas comunes del fuego: contagio por cercanía, estallidos (explosiones) y línea de visión.</summary>
public static class FireSystem
{
    static readonly RaycastHit[] Hits = new RaycastHit[32];

    /// <summary>Un fuego que arde contagia a los inflamables cercanos (lo llama Flammable cada frame).</summary>
    public static int Spread(Flammable source, float dt) =>
        Expose(source.FirePosition, source.spreadRadius, dt, Flammable.All, source);

    /// <summary>
    /// Da 'dt' segundos de contacto a los inflamables a ≤ 'radius' de 'firePos' sin pared en medio.
    /// Devuelve cuántos se pidieron encender. Se recorre al revés: encender algo puede destruir otra cosa (un barril).
    /// </summary>
    public static int Expose(Vector3 firePos, float radius, float dt, IList<Flammable> targets, Flammable source = null, bool lineOfSight = true)
    {
        int lit = 0;
        float r2 = radius * radius;
        for (int i = targets.Count - 1; i >= 0; i--)
        {
            if (i >= targets.Count) continue;
            var t = targets[i];
            if (t == null || t == source || t.IsBurning || !t.canIgnite) continue;
            var p = t.FirePosition;
            if ((p - firePos).sqrMagnitude > r2) continue;
            if (lineOfSight && !Clear(firePos, p, source, t)) continue;
            if (t.Expose(dt)) lit++;
        }
        return lit;
    }

    /// <summary>Enciende al momento lo inflamable a ≤ 'radius' (explosiones, bola de fuego...).</summary>
    public static int Burst(Vector3 center, float radius, IList<Flammable> targets = null, Flammable source = null)
    {
        targets = targets ?? Flammable.All;
        int lit = 0;
        float r2 = radius * radius;
        for (int i = targets.Count - 1; i >= 0; i--)
        {
            if (i >= targets.Count) continue;
            var t = targets[i];
            if (t == null || t == source || t.IsBurning || !t.canIgnite) continue;
            var p = t.FirePosition;
            if ((p - center).sqrMagnitude > r2 || !Clear(center, p, source, t)) continue;
            if (Flammable.IgniteRequest(t)) lit++;
        }
        return lit;
    }

    /// <summary>True si no hay nada sólido entre a y b (ignora los colliders de los dos extremos).</summary>
    public static bool Clear(Vector3 a, Vector3 b, Component ignoreA = null, Component ignoreB = null)
    {
        Vector3 d = b - a;
        float len = d.magnitude;
        if (len < 1e-4f) return true;
        int n = Physics.RaycastNonAlloc(a, d / len, Hits, len, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            var tr = Hits[i].collider.transform;
            if (Belongs(tr, ignoreA) || Belongs(tr, ignoreB)) continue;
            return false;
        }
        return true;
    }

    static bool Belongs(Transform tr, Component c)
    {
        if (c == null) return false;
        if (tr.IsChildOf(c.transform)) return true;
        return c is Flammable f && f.lineOfSightIgnore != null && tr.IsChildOf(f.lineOfSightIgnore);
    }
}
