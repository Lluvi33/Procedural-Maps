using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Agua que conduce (2026-12-22, el usuario al jugar: "rayo no afecta a agua"). Si el rayo da en agua, la electrifica: todo lo que
/// tiene vida y la toca recibe daño (también quien lo lanza, si está dentro) y los monstruos se quedan paralizados. Agua es una sala
/// que se inunda, un charco (<see cref="WaterPuddle"/>) o el pilón de una fuente (<see cref="WaterZone"/>). Helada no conduce.
/// </summary>
public static class Electric
{
    /// <summary>Parte del daño del rayo que hace el agua: a los monstruos y a los jugadores (algo menos: es fuego amigo).</summary>
    public const float MonsterShare = 0.7f, PlayerShare = 0.4f;
    public const float StunTime = 0.6f;

    static readonly List<Health> Hurt = new List<Health>();

    /// <summary>
    /// El rayo va de 'from' a 'to'. Si antes toca agua, 'to' pasa a ser donde la toca, se electrifica y devuelve true.
    /// 'damage' = daño del rayo en este tramo de tiempo (0 = solo mirar dónde toca).
    /// </summary>
    public static bool Conduct(Vector3 from, ref Vector3 to, float damage, GameObject source, Material spark)
    {
        var ev = DungeonEvents.Current;
        if (ev != null)
            foreach (var t in ev.Traps)
            {
                if (t == null || !t.Conducts) continue;
                var b = t.Room.bounds;
                float y = t.WaterY;
                bool In(Vector3 p) => p.x > b.min.x && p.x < b.max.x && p.z > b.min.z && p.z < b.max.z && p.y > b.min.y - 0.5f;
                Vector3 at;
                if (from.y < y && In(from)) at = from + (to - from).normalized * Mathf.Min(0.6f, (to - from).magnitude);   // ya debajo del agua
                else if (from.y >= y && to.y < y) { at = Vector3.Lerp(from, to, (from.y - y) / (from.y - to.y)); if (!In(at)) continue; }
                else continue;
                to = at;
                if (damage > 0f) Shock(p => In(p) && p.y < y, damage, source, () => new Vector3(Random.Range(b.min.x, b.max.x), y, Random.Range(b.min.z, b.max.z)), 10, spark);
                return true;
            }
        foreach (var w in WaterPuddle.All)
        {
            if (w == null) continue;
            var c = w.transform.position;
            float r = w.Radius;
            if (Mathf.Abs(to.y - c.y) > 0.35f || RoomArea.Flat(to - c).magnitude > r) continue;
            if (damage > 0f) Shock(p => RoomArea.Flat(p - c).magnitude < r + 0.35f && Mathf.Abs(p.y - c.y) < 0.7f, damage, source, () => { var o = Random.insideUnitCircle * r; return c + new Vector3(o.x, 0f, o.y); }, 3, spark);
            return true;
        }
        foreach (var z in WaterZone.All)
        {
            if (z == null) continue;
            var b = z.zone;
            var d = to - from;
            if (!b.Contains(to) && !(b.IntersectRay(new Ray(from, d.normalized), out float at) && at <= d.magnitude)) continue;
            if (damage > 0f) { var near = b; near.Expand(0.6f); Shock(p => near.Contains(p), damage, source, () => new Vector3(Random.Range(b.min.x, b.max.x), b.max.y - 0.4f, Random.Range(b.min.z, b.max.z)), 3, spark); }
            return true;
        }
        return false;
    }

    /// <summary>Metal (reja, jaula, armadura): el rayo pasa a todo lo que lo toca.</summary>
    public static bool ThroughMetal(Collider hit, float damage, GameObject source, Material spark)
    {
        if (hit == null) return false;
        var body = hit.attachedRigidbody != null ? hit.attachedRigidbody.gameObject : hit.gameObject;
        if (body.GetComponentInParent<MonsterAI>() != null || !Matter.Get(Matter.Of(body)).conducts) return false;
        var b = hit.bounds;
        foreach (var c in body.GetComponentsInChildren<Collider>()) if (c.enabled && !c.isTrigger) b.Encapsulate(c.bounds);
        b.Expand(0.9f);
        Shock(p => b.Contains(p) || b.Contains(p + Vector3.up), damage, source,
              () => new Vector3(Random.Range(b.min.x, b.max.x), Random.Range(b.min.y, b.max.y), Random.Range(b.min.z, b.max.z)), 3, spark);
        return true;
    }

    static void Shock(System.Func<Vector3, bool> wet, float damage, GameObject source, System.Func<Vector3> point, int sparks, Material spark)
    {
        for (int i = 0; i < sparks; i++)
            Motes.Emit(point(), Random.insideUnitSphere * 1.5f + Vector3.up * 1.4f, Random.Range(0.1f, 0.3f), Random.Range(0.02f, 0.045f), spark, 5f);
        Hurt.Clear();
        foreach (var m in MonsterAI.All)
            if (m != null && m.Current != MonsterAI.State.Dead && (wet(m.transform.position) || wet(m.transform.position + Vector3.up * 0.1f))) { m.Stun(StunTime); if (m.Health != null) Hurt.Add(m.Health); }
        foreach (var h in Hurt) h.Damage(new DamageInfo(damage * MonsterShare, DamageType.Magic, h.transform.position + Vector3.up * 0.3f, Vector3.zero, source));
        var p = DungeonEvents.Player;
        if (p == null || !(wet(p.position) || wet(p.position + Vector3.up * 0.1f))) return;
        p.GetComponent<Health>()?.Damage(new DamageInfo(damage * PlayerShare, DamageType.Magic, p.position, Vector3.zero, source));
        p.GetComponent<FirstPersonController>()?.Shake(0.25f);
    }
}
