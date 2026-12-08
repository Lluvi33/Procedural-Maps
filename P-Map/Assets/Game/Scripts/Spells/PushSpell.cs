using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Hechizo de prueba: empujón en cono. Lanza objetos sueltos, abre puertas de golpe, tumba braseros y empuja a otros jugadores.
/// No hace daño (el golpe de lo que salga volando, sí).
/// </summary>
[CreateAssetMenu(menuName = "ProcGen/Hechizos/Empujón")]
public class PushSpell : Spell
{
    public float range = 4.5f;
    [Tooltip("Mitad del ángulo del cono (grados).")]
    public float angle = 35f;
    [Tooltip("Empuje a 1 kg de cerca (cambio de velocidad, m/s); baja con la distancia.")]
    public float speedChange = 9f;
    [Tooltip("Golpe a una puerta (N·s).")]
    public float doorImpulse = 160f;

    static readonly Collider[] Overlap = new Collider[128];
    static readonly HashSet<Object> Done = new HashSet<Object>();

    void Reset()
    {
        displayName = "Empujón";
        color = new Color(0.55f, 0.8f, 1f);
        cooldown = 1.2f;
    }

    public override bool Cast(SpellCaster caster)
    {
        Push(caster.eye.position, caster.Forward, caster.owner);
        return true;
    }

    /// <summary>Empuja lo que hay en el cono. Devuelve cuántas cosas ha movido.</summary>
    public int Push(Vector3 from, Vector3 dir, Transform owner)
    {
        int n = Physics.OverlapSphereNonAlloc(from, range, Overlap, ~0, QueryTriggerInteraction.Ignore);
        float minDot = Mathf.Cos(angle * Mathf.Deg2Rad);
        int moved = 0;
        Done.Clear();
        for (int i = 0; i < n; i++)
        {
            var c = Overlap[i];
            if (c == null || (owner != null && c.transform.IsChildOf(owner))) continue;
            Vector3 p = c.ClosestPoint(from);
            if ((p - from).sqrMagnitude < 1e-6f) p = c.bounds.center;
            Vector3 to = p - from;
            float d = to.magnitude;
            if (d > range || (d > 0.05f && Vector3.Dot(to / d, dir) < minDot)) continue;
            if (!FireSystem.Clear(from, p, null, c)) continue;
            float k = 1f - 0.6f * d / range;
            var rb = c.attachedRigidbody;
            var door = c.GetComponentInParent<SwingDoor>();
            Object key = door != null ? door : rb != null ? rb : c.GetComponentInParent<IPushable>() as Object;
            if (key == null || !Done.Add(key)) continue;
            Vector3 push = (dir + Vector3.up * 0.15f).normalized;
            if (door != null) { if (door.Hit(p, dir * doorImpulse * k)) moved++; continue; }
            if (rb != null && !rb.isKinematic)
            {
                // Lo ligero sale volando; lo pesado apenas se mueve (cambio de velocidad repartido por la masa, con tope).
                float dv = speedChange * k * Mathf.Clamp(3f / Mathf.Max(rb.mass, 0.5f), 0.15f, 1f);
                rb.AddForceAtPosition(push * dv * rb.mass, p, ForceMode.Impulse);
                moved++;
                continue;
            }
            var pushable = c.GetComponentInParent<IPushable>();
            if (pushable != null) { pushable.Push(push * speedChange * k * 0.6f); moved++; }
        }
        Done.Clear();
        return moved;
    }
}
