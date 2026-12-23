using System.Collections.Generic;
using ProcGen;
using UnityEngine;

/// <summary>
/// Reglas comunes del fuego: contagio por cercanía, estallidos (explosiones) y línea de visión.
/// Un inflamable puede ser un punto (antorcha, barril) o un área redonda en el suelo (charco de aceite, brasas):
/// su <see cref="Flammable.catchRadius"/>. Las distancias se miden entre los bordes de las áreas.
/// </summary>
public static class FireSystem
{
    static readonly RaycastHit[] Hits = new RaycastHit[32];

    /// <summary>Un fuego que arde contagia a los inflamables cercanos (lo llama Flammable cada frame).</summary>
    public static int Spread(Flammable source, float dt)
    {
        if (source.flameHeight <= 0f) return Expose(source.FirePosition, source.spreadRadius, dt, Flammable.All, source);
        float r = source.catchRadius;
        return ExposeFlames(new Bounds(source.FirePosition + Vector3.up * source.flameHeight * 0.5f, new Vector3(r * 1.7f, source.flameHeight, r * 1.7f)),
                            source.spreadRadius, dt, source, source);
    }

    /// <summary>Lo que suben las llamas por encima de algo que arde: por arriba el fuego llega mucho más lejos que por los lados.</summary>
    public static float FlameRise(float height) => Mathf.Clamp(0.35f + height * 0.4f, 0.35f, 0.9f);

    /// <summary>
    /// Contagio de un fuego con volumen (un mueble, una puerta, alguien en llamas, un charco): todo lo que arde a ≤ 'radius' de sus
    /// llamas ('flames', caja en el mundo) se va calentando, más deprisa cuanto más cerca. Regla base, vale para todos:
    /// 2026-12-23 (el usuario: "la cuerda de las jaulas se quema con la antorcha, pero con el fuego de la mesa no"): el fuego de
    /// un mueble contaba como un punto en su centro y las cuerdas como otro punto, así que no se alcanzaban.
    /// </summary>
    /// <param name="heat">Lo que calienta a lo macizo (muebles, cuerdas): un fuego recién prendido, poco.</param>
    /// <param name="emitter">Lo que arde (sus colliders no tapan su propio fuego).</param>
    public static int ExposeFlames(Bounds flames, float radius, float dt, Component emitter, Flammable source = null, OilSpill fromSpill = null, float heat = 1f)
    {
        int lit = 0;
        var foot = new Vector3(flames.center.x, flames.min.y + Mathf.Min(0.3f, flames.extents.y), flames.center.z);
        float disk = Mathf.Min(flames.extents.x, flames.extents.z);
        for (int s = OilSpill.All.Count - 1; s >= 0; s--)
            if (s < OilSpill.All.Count && OilSpill.All[s] != null) lit += OilSpill.All[s].Expose(foot, disk, radius, dt, fromSpill, emitter, true);
        for (int s = Vine.All.Count - 1; s >= 0; s--)
            if (s < Vine.All.Count && Vine.All[s] != null) lit += Vine.All[s].Expose(flames, radius, dt, emitter);
        var all = Flammable.All;
        for (int i = all.Count - 1; i >= 0; i--)
        {
            if (i >= all.Count) continue;
            var t = all[i];
            if (t == null || t == source || t.IsBurning || !t.canIgnite || t.IsWet) continue;
            var p = t.ContactPoint(flames.center);
            if (flames.SqrDistance(p) > (radius + t.catchRadius + 3f) * (radius + t.catchRadius + 3f)) { t.harmless?.Remove(source); continue; }
            // Los dos puntos más cercanos entre las llamas y el objeto.
            var from = flames.ClosestPoint(p);
            for (int k = 0; k < 3; k++) { p = t.ContactPoint(from); from = flames.ClosestPoint(p); }
            float gap = Mathf.Max(0f, (p - from).magnitude - t.catchRadius);
            if (gap > radius || (source != null && t.harmless != null && t.harmless.Contains(source))) continue;
            if (!Clear(from, p, emitter, t)) continue;
            float h = t.contactSpace != null || t.strands != null ? heat : 1f;
            if (t.Expose(dt * h * Mathf.Lerp(1f, 0.25f, gap / radius), p)) lit++;
        }
        return lit;
    }

    /// <summary>Los fuegos del mapa que algo ya tenía al lado al colocarlo no lo prenden (ardería nada más empezar); cualquier otro sí.</summary>
    public static void IgnoreMapFires(Flammable f)
    {
        var map = Time.time - Matter.MapTime < 2f ? Object.FindAnyObjectByType<MapBuilder>() : null;
        if (map == null || map.MapRoot == null) return;
        foreach (var o in Flammable.All)
            if (o != null && o != f && WallSpots.IsMapFire(o, map.MapRoot) && f.GapTo(o.FirePosition, o.catchRadius) < o.spreadRadius + 0.6f)
                (f.harmless ??= new List<Flammable>()).Add(o);
    }

    /// <summary>
    /// Da 'dt' segundos de contacto a los inflamables a ≤ 'radius' del fuego en 'firePos' (o del borde del área de
    /// 'source') sin pared en medio. Devuelve cuántos se pidieron encender.
    /// Se recorre al revés: encender algo puede destruir otra cosa (un barril).
    /// </summary>
    /// <param name="sourceArea">Radio del fuego que contagia (si es un trozo de reguero, por ejemplo). Negativo = el de 'source'.</param>
    /// <param name="fromSpill">Reguero desde el que se contagia (dentro de él no se mira la línea de visión).</param>
    /// <param name="fromVine">Enredadera desde la que se contagia (ella misma avanza sola, no se expone).</param>
    public static int Expose(Vector3 firePos, float radius, float dt, IList<Flammable> targets, Flammable source = null, bool lineOfSight = true,
                             float sourceArea = -1f, OilSpill fromSpill = null, Vine fromVine = null)
    {
        int lit = 0;
        float ra = sourceArea >= 0f ? sourceArea : source != null ? source.catchRadius : 0f;
        // Los regueros de aceite no son Flammable (son muchos trozos): se exponen aparte.
        if (ReferenceEquals(targets, Flammable.All))
            for (int s = OilSpill.All.Count - 1; s >= 0; s--)
            {
                if (s >= OilSpill.All.Count) continue;
                var sp = OilSpill.All[s];
                if (sp != null) lit += sp.Expose(firePos, ra, radius, dt, fromSpill, source, lineOfSight);
            }
        // Las enredaderas tampoco (son muchos nudos).
        if (ReferenceEquals(targets, Flammable.All))
            for (int s = Vine.All.Count - 1; s >= 0; s--)
            {
                if (s >= Vine.All.Count) continue;
                var v = Vine.All[s];
                if (v != null && v != fromVine) lit += v.Expose(firePos, ra, radius, dt, source, lineOfSight);
            }
        bool held = source != null && source.contactSpace == null && source.lineOfSightIgnore != null;   // la antorcha de un jugador
        var hand = held ? source.GetComponentInParent<HandTorch>() : null;
        // En la mano sin alzarla no prende muebles (2026-12-23: te escondías bajo una mesa y ardía). Para quemar algo, se la acercas.
        bool careful = hand != null && !hand.RaiseHeld;
        for (int i = targets.Count - 1; i >= 0; i--)
        {
            if (i >= targets.Count) continue;
            var t = targets[i];
            if (t == null || t == source || t.IsBurning || !t.canIgnite || t.IsWet) continue;
            if (careful && t.contactSpace != null) continue;
            float gap = t.GapTo(firePos, ra);
            // Un mueble no prende por pasar al lado con la antorcha: hay que acercársela (30 cm).
            if (gap > (held && t.contactSpace != null ? radius * 0.6f : radius))
            {
                if (t.harmless != null && source != null && gap > radius + 1f) t.harmless.Remove(source);   // se ha apartado de él
                continue;
            }
            if (t.harmless != null && source != null && t.harmless.Contains(source)) continue;
            var p = t.ContactPoint(firePos);
            if (lineOfSight && !Clear(Toward(firePos, ra, p), t.contactSpace != null ? p : Toward(p, t.catchRadius, firePos), source, t)) continue;
            if (t.Expose(dt, p)) lit++;
        }
        return lit;
    }

    /// <summary>Enciende al momento lo inflamable a ≤ 'radius' (explosiones, bola de fuego...).</summary>
    public static int Burst(Vector3 center, float radius, IList<Flammable> targets = null, Flammable source = null)
    {
        targets = targets ?? Flammable.All;
        int lit = 0;
        if (ReferenceEquals(targets, Flammable.All))
            for (int s = OilSpill.All.Count - 1; s >= 0; s--)
            {
                if (s >= OilSpill.All.Count) continue;
                if (OilSpill.All[s] != null) lit += OilSpill.All[s].Burst(center, radius);
            }
        if (ReferenceEquals(targets, Flammable.All))
            for (int s = Vine.All.Count - 1; s >= 0; s--)
            {
                if (s >= Vine.All.Count) continue;
                if (Vine.All[s] != null) lit += Vine.All[s].Burst(center, radius);
            }
        for (int i = targets.Count - 1; i >= 0; i--)
        {
            if (i >= targets.Count) continue;
            var t = targets[i];
            if (t == null || t == source || t.IsBurning || !t.canIgnite || t.IsWet) continue;
            if (t.GapTo(center, 0f) > radius) continue;
            var p = t.ContactPoint(center);
            if (!Clear(center, t.contactSpace != null ? p : Toward(p, t.catchRadius, center), source, t)) continue;
            t.TouchedAt(p);
            if (Flammable.IgniteRequest(t)) lit++;
        }
        return lit;
    }

    /// <summary>
    /// Distancia entre dos fuegos: puntos (radio 0) o discos horizontales de radio ra / rb.
    /// En horizontal cuenta desde los bordes; en vertical, la diferencia de altura entera.
    /// </summary>
    public static float Gap(Vector3 a, float ra, Vector3 b, float rb)
    {
        Vector3 d = b - a;
        float dy = Mathf.Abs(d.y);
        d.y = 0f;
        float h = Mathf.Max(0f, d.magnitude - ra - rb);
        return Mathf.Sqrt(h * h + dy * dy);
    }

    /// <summary>Punto del disco (centro, radio r) más cercano a 'other', un poco por encima del suelo.</summary>
    public static Vector3 Toward(Vector3 center, float r, Vector3 other)
    {
        if (r <= 0f) return center;
        Vector3 d = other - center;
        d.y = 0f;
        float m = d.magnitude;
        Vector3 p = m < 1e-4f ? center : center + d / m * Mathf.Min(r, m);
        return p + Vector3.up * 0.15f;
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
