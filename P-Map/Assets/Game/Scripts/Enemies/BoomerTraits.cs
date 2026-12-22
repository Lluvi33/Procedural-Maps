using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Boomer (2026-12-22; documento: "Pulso: genera ondas expansivas que empujan personajes y objetos"). Cerca de ti se hincha
/// (<see cref="windup"/> s, zumba: el aviso) y suelta una onda: de cerca te tira al suelo y todo lo suelto sale volando (vasijas
/// que se rompen, braseros que vuelcan, cajas, otros monstruos). La onda apenas hace daño: el peligro es lo que mueve. Las
/// paredes la paran. Al morir suelta la última.
/// </summary>
[RequireComponent(typeof(MonsterAI))]
public class BoomerTraits : MonoBehaviour
{
    public float windup = 1f;
    public float radius = 7f;
    [Tooltip("A menos de esto te tira al suelo.")]
    public float knockRadius = 3.6f;
    public float cooldown = 6f;
    public float damage = 8f;

    MonsterAI _ai;
    float _start = -1f, _ready;
    Vector3 _scale;
    bool _last;
    static readonly Collider[] Overlap = new Collider[128];
    static readonly HashSet<Object> Done = new HashSet<Object>();

    public static void Setup(MonsterAI ai)
    {
        ai.visionRange = 9f;
        ai.visionAngle = 180f;
        ai.chaseSpeed = 4f;
        ai.attackDamage = 12f;
        ai.maxChaseTime = 18f;
        if (ai.Health != null) ai.Health.max = 90f;
        ai.gameObject.AddComponent<BoomerTraits>();
    }

    void Awake()
    {
        _ai = GetComponent<MonsterAI>();
        _scale = transform.localScale;
    }

    void Update()
    {
        if (_ai.Current == MonsterAI.State.Dead)
        {
            if (!_last) { _last = true; transform.localScale = _scale; Pulse(); }
            return;
        }
        if (_ai.Held) { if (_start >= 0f) Stop(); return; }
        if (_start < 0f)
        {
            if (Time.time < _ready || !_ai.Hunting || _ai.Target == null) return;
            if ((_ai.Target.position - transform.position).magnitude > radius * 0.75f || !_ai.CanSee(_ai.Target)) return;
            _start = Time.time;
            _ai.Frozen = true;
            SoundFX.Play(SoundFX.Hum, _ai.Eye, 0.9f, 1.4f, 25f);
            return;
        }
        float k = (Time.time - _start) / windup;
        transform.localScale = _scale * (1f + 0.22f * k * k + 0.02f * Mathf.Sin(Time.time * 40f) * k);
        if (k < 1f) return;
        Pulse();
        Stop();
    }

    void Stop()
    {
        _start = -1f;
        _ready = Time.time + cooldown;
        _ai.Frozen = false;
        transform.localScale = _scale;
    }

    void Pulse()
    {
        var c0 = transform.position + Vector3.up * 1f;
        SoundFX.Play(SoundFX.Slam, c0, 1f, 0.45f, 45f);
        Noise.Emit(c0, 1.6f, NoiseKind.Attack, gameObject);
        for (int i = 0; i < 40; i++)
        {
            var d = Quaternion.Euler(0f, i * 9f, 0f) * Vector3.forward;
            Motes.Emit(c0 + d * 0.6f - Vector3.up * 0.7f, d * 11f + Vector3.up * 0.5f, 0.55f, 0.06f, Motes.dustMaterial);
        }
        int n = Physics.OverlapSphereNonAlloc(c0, radius, Overlap, ~0, QueryTriggerInteraction.Ignore);
        int moved = 0;
        bool player = false;
        Done.Clear();
        for (int i = 0; i < n; i++)
        {
            var c = Overlap[i];
            if (c == null || c.transform.IsChildOf(transform)) continue;
            var fpc = c.GetComponentInParent<FirstPersonController>();
            var mon = c.GetComponentInParent<MonsterAI>();
            var door = c.GetComponentInParent<SwingDoor>();
            var rb = c.attachedRigidbody;
            Object key = fpc != null ? fpc : mon != null ? mon : door != null ? door : rb;
            if (key == null || Done.Contains(key)) continue;
            var at = c.bounds.center;
            if (!FireSystem.Clear(c0, at, this, c)) continue;
            Done.Add(key);
            var dir = RoomArea.Flat(at - c0);
            float dist = dir.magnitude, k = 1f - Mathf.Clamp01(dist / radius);
            dir = dist > 0.05f ? dir / dist : transform.forward;
            if (fpc != null)
            {
                player = true;
                bool close = dist < knockRadius;
                fpc.Push(close ? dir * 9.5f + Vector3.up * 3.5f : dir * Mathf.Min(8f, 3f + 8f * k));
                fpc.GetComponent<Health>()?.Damage(new DamageInfo(damage * (close ? 1f : 0.4f), DamageType.Impact, at, Vector3.zero, gameObject));
            }
            else if (mon != null) mon.Push(dir * 22f * (0.4f + k));
            else if (door != null) door.Hit(door.leaf != null ? door.leaf.bounds.center : at, dir * 160f * (0.4f + k));
            else if (!rb.isKinematic) rb.AddForceAtPosition((dir + Vector3.up * 0.35f) * Mathf.Min(9f, 90f / Mathf.Max(1f, rb.mass)) * (0.35f + k) * rb.mass, at + Vector3.up * 0.25f, ForceMode.Impulse);
            else continue;
            moved++;
        }
        Done.Clear();
        PlaytestLog.Write("MONSTRUO", $"{name} suelta una onda{(_last ? " al morir" : "")}: mueve {moved} cosa(s), {(player ? "le da al jugador" : "no le da al jugador")}.");
    }

    void OnDisable() { if (_ai != null) _ai.Frozen = false; }
}
