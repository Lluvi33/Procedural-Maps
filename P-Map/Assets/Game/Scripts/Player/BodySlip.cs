using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Escurrirse junto a los monstruos (2026-12-23, el usuario: "los monstruos hacen bodyblock; deberías poder pasar siempre deslizándote
/// por su lado o algo si te arrinconan"). Los monstruos no son una pared para el jugador, sino un bulto que se rodea:
/// - al andar contra uno, el paso se desvía hacia el lado con más sitio y el monstruo cede un poco hacia el otro;
/// - si no hay sitio a ningún lado (una esquina, una puerta), pasas apretado contra él, más despacio;
/// - nunca te quedas encajado. Sus golpes no cambian: escurrirse no quita que te pueda dar.
/// Los colliders siguen ahí para todo lo demás (rayos, hechizos, aire). Lo usa <see cref="FirstPersonController"/> antes de moverse.
/// </summary>
[RequireComponent(typeof(CharacterController))]
public class BodySlip : MonoBehaviour
{
    [Tooltip("Velocidad al rodearlo y al pasar apretado (× la que llevabas).")]
    public float slideSpeed = 0.85f, squeezeSpeed = 0.55f;
    [Tooltip("Lo que se aparta el monstruo mientras te escurres (m/s).")]
    public float yieldSpeed = 1.3f;
    [Tooltip("Lo que te separa de él si os solapáis (m/s).")]
    public float partSpeed = 1.6f;

    /// <summary>Escurriéndose junto a un monstruo ahora mismo.</summary>
    public bool Slipping { get; private set; }
    /// <summary>Sin sitio a los lados: pasando apretado.</summary>
    public bool Squeezing { get; private set; }

    class Body { public Collider[] cols; public float radius; public int side; public bool squeeze; }
    readonly Dictionary<MonsterAI, Body> _bodies = new Dictionary<MonsterAI, Body>();
    readonly List<MonsterAI> _gone = new List<MonsterAI>();
    CharacterController _cc;
    float _next;
    static readonly RaycastHit[] Hits = new RaycastHit[16];

    void Awake() => _cc = GetComponent<CharacterController>();

    /// <summary>Quita el choque con los monstruos cercanos (se repite: Unity lo olvida al apagar y encender un collider).</summary>
    void Refresh()
    {
        if (Time.time < _next) return;
        _next = Time.time + 0.2f;
        _gone.Clear();
        foreach (var k in _bodies.Keys) if (k == null) _gone.Add(k);
        foreach (var k in _gone) _bodies.Remove(k);
        foreach (var m in MonsterAI.All)
        {
            if (m == null || (m.transform.position - transform.position).sqrMagnitude > 64f) continue;
            if (!_bodies.TryGetValue(m, out var b)) _bodies[m] = b = new Body { cols = m.GetComponentsInChildren<Collider>(true) };
            float r = 0f;
            foreach (var c in b.cols)
            {
                if (c == null || c.isTrigger || !c.enabled || !c.gameObject.activeInHierarchy) continue;
                Physics.IgnoreCollision(_cc, c, true);
                var e = c.bounds.extents;
                r = Mathf.Max(r, Mathf.Min(e.x, e.z));
            }
            b.radius = r;
        }
    }

    /// <summary>Velocidad horizontal corregida para rodear a los monstruos que haya en medio.</summary>
    public Vector3 Steer(Vector3 v, float dt)
    {
        Refresh();
        Slipping = Squeezing = false;
        foreach (var kv in _bodies)
        {
            var m = kv.Key;
            var b = kv.Value;
            if (m == null || b.radius <= 0f || m.Current == MonsterAI.State.Dead) continue;
            var d = transform.position - m.transform.position;
            if (Mathf.Abs(d.y) > 1.6f) continue;
            d.y = 0f;
            float dist = d.magnitude, reach = b.radius + _cc.radius;
            if (dist >= reach + 0.12f) { b.side = 0; b.squeeze = false; continue; }
            float speed = v.magnitude;
            var n = dist > 0.02f ? d / dist : speed > 0.01f ? v / speed : m.transform.forward;
            float into = -Vector3.Dot(v, n);
            if (into > 0.05f)
            {
                Slipping = true;
                var side = Vector3.Cross(Vector3.up, n);
                // ¿Cabes entre él y lo que tenga a cada lado?
                float left = Gap(m.transform.position, side, b.radius), right = Gap(m.transform.position, -side, b.radius), need = _cc.radius * 2f + 0.05f;
                float lean = Vector3.Dot(v, side);
                // Por donde ya ibas; si ibas de frente, por donde haya más sitio. Una vez elegido, no cambia de lado.
                if (b.side == 0) b.side = Mathf.Abs(lean) > speed * 0.2f ? (lean > 0f ? 1 : -1) : left >= right ? 1 : -1;
                if ((b.side > 0 ? left : right) < need && (b.side > 0 ? right : left) >= need) b.side = -b.side;
                if (Mathf.Max(left, right) < need) b.squeeze = true;   // y así hasta salir: a medio camino no se cambia de idea
                Vector3 give;
                if (b.squeeze)
                {
                    Squeezing = true;
                    v *= squeezeSpeed;
                    give = -n;
                }
                else
                {
                    var along = side * b.side;
                    v = (v + n * into + along * into).normalized * speed * slideSpeed;
                    give = (-n - along).normalized;
                }
                // Cede (dormido, aturdido o en plena carga, no).
                if (!m.Frozen && !m.Held && m.VelocityOverride == null && m.Agent.enabled && m.Agent.isOnNavMesh) m.Agent.Move(give * yieldSpeed * dt);
            }
            // Solapados: se separan, siempre más despacio de lo que andas (no te encierra).
            if (dist < reach && !b.squeeze) v += n * (partSpeed * (1f - dist / reach));
        }
        return v;
    }

    /// <summary>Metros libres al lado del monstruo hacia 'dir' (de 0 a 1,5), sin contar monstruos, lo que llevas ni lo que se empuja.</summary>
    float Gap(Vector3 monster, Vector3 dir, float radius)
    {
        float best = radius + 1.5f;
        var from = new Vector3(monster.x, transform.TransformPoint(_cc.center).y, monster.z);
        int n = Physics.SphereCastNonAlloc(from, 0.12f, dir, Hits, best, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            var c = Hits[i].collider;
            if (c.transform.IsChildOf(transform) || c.GetComponentInParent<MonsterAI>() != null) continue;
            if (c.attachedRigidbody != null && !c.attachedRigidbody.isKinematic && c.attachedRigidbody.mass < 15f) continue;
            best = Mathf.Min(best, Hits[i].distance);
        }
        return Mathf.Max(0f, best - radius);
    }
}
