using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Brutus (2026-12-22; documento: "Embestidor: carga en línea recta, arrollando personajes y objetos"). Al verte a media
/// distancia se planta, bufa y patea el suelo (<see cref="windup"/> s: el aviso, apártate de su línea) y carga recto: tira al
/// suelo a quien pilla y rompe todo lo que se rompe: muebles, cofres, vasijas, puertas de madera y selladas (2026-12-23: los muebles que
/// haya en medio ya no le frenan). Lo que no se rompe sale volando, también otros monstruos. Si se estrella contra
/// una pared se queda aturdido <see cref="stunTime"/> s: es el momento de pegarle o huir. Entre cargas te sigue despacio.
/// </summary>
[RequireComponent(typeof(MonsterAI))]
public class BrutusTraits : MonoBehaviour
{
    public float windup = 1f;
    public float chargeSpeed = 9.5f;
    public float maxCharge = 15f;
    public float stunTime = 2.6f;
    public float cooldown = 3.5f;
    public Vector2 chargeRange = new Vector2(3f, 13f);
    public float chargeDamage = 35f;
    [Tooltip("Daño de la carga a las cosas (puertas, muebles, cofres...): de sobra para romperlas.")]
    public float smashDamage = 400f;

    enum Phase { None, Windup, Charge, Stun }
    MonsterAI _ai;
    Phase _phase;
    float _since, _ready, _run, _blocked;
    Vector3 _dir;
    readonly HashSet<Object> _hit = new HashSet<Object>();
    static readonly Collider[] Overlap = new Collider[48];
    int _smashed;

    public static void Setup(MonsterAI ai)
    {
        ai.visionRange = 12f;
        ai.visionAngle = 150f;
        ai.chaseSpeed = 3.8f;
        ai.attackDamage = 20f;
        ai.maxChaseTime = 25f;
        ai.loseSightTime = 5f;
        if (ai.Health != null) ai.Health.max = 160f;
        ai.gameObject.AddComponent<BrutusTraits>();
    }

    void Awake() => _ai = GetComponent<MonsterAI>();

    void Go(Phase p) { _phase = p; _since = Time.time; }

    void End()
    {
        Go(Phase.None);
        _ai.Frozen = false;
        _ai.VelocityOverride = null;
        _ready = Time.time + cooldown;
    }

    void Update()
    {
        if (_ai.Current == MonsterAI.State.Dead || _ai.Held) { if (_phase != Phase.None) End(); return; }
        float t = Time.time - _since;
        switch (_phase)
        {
            case Phase.None:
                if (Time.time < _ready || _ai.Current != MonsterAI.State.Chase || _ai.Target == null) return;
                var to = RoomArea.Flat(_ai.Target.position - transform.position);
                if (to.magnitude < chargeRange.x || to.magnitude > chargeRange.y || Mathf.Abs(_ai.Target.position.y - transform.position.y) > 1.2f) return;
                if (!_ai.CanSee(_ai.Target) || !OpenLane(to)) return;
                Go(Phase.Windup);
                _ai.Frozen = true;
                SoundFX.Play(SoundFX.Scream, _ai.Eye, 0.7f, 0.35f, 35f);
                PlaytestLog.Write("MONSTRUO", $"{name} se prepara para cargar contra {_ai.Target.name}, a {to.magnitude:0.0} m.");
                break;

            case Phase.Windup:
                // Apunta hasta poco antes de salir: después ya no corrige.
                if (t < windup * 0.7f && _ai.Target != null) _dir = RoomArea.Flat(_ai.Target.position - transform.position).normalized;
                if (_dir.sqrMagnitude > 0.1f) transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(_dir), 360f * Time.deltaTime);
                if (Random.value < 0.5f) Motes.Emit(transform.position + Random.insideUnitSphere * 0.4f, -_dir * 2f + Vector3.up * Random.Range(0.3f, 1.2f), 0.5f, 0.05f, Motes.dustMaterial, 3f);
                if (t < windup) return;
                Go(Phase.Charge);
                _run = _blocked = 0f;
                _hit.Clear();
                _smashed = 0;
                Noise.Emit(transform.position, 1.2f, NoiseKind.Attack, gameObject);
                break;

            case Phase.Charge:
                float step = chargeSpeed * Mathf.Clamp01(0.4f + t * 3f) * Time.deltaTime;
                _ai.VelocityOverride = _dir * chargeSpeed;
                Smash();
                var before = transform.position;
                _ai.Agent.Move(_dir * step);
                float moved = Vector3.Dot(transform.position - before, _dir);
                _run += Mathf.Max(0f, moved);
                _blocked = moved < step * 0.35f ? _blocked + Time.deltaTime : 0f;
                if (Random.value < 0.6f) Motes.Emit(transform.position + Vector3.up * 0.1f, Random.insideUnitSphere + Vector3.up, 0.5f, 0.05f, Motes.dustMaterial, 3f);
                if (_blocked > 0.06f) Crash();
                else if (_run >= maxCharge || t > 3f)
                {
                    PlaytestLog.Write("MONSTRUO", $"{name} termina la carga: {_run:0} m, arrolla {_smashed} cosa(s).");
                    End();
                }
                break;

            case Phase.Stun:
                transform.rotation *= Quaternion.Euler(0f, Mathf.Sin(Time.time * 6f) * 25f * Time.deltaTime, 0f);
                if (Random.value < 0.15f) Motes.Sparks(_ai.Eye + Vector3.up * 0.4f, 1);
                if (t >= stunTime) End();
                break;
        }
    }

    static readonly RaycastHit[] Lane = new RaycastHit[32];

    /// <summary>¿Puede cargar en línea recta? Solo le paran las paredes y los agujeros; lo que se rompe o se aparta, no.</summary>
    bool OpenLane(Vector3 to)
    {
        float len = to.magnitude;
        var dir = to / Mathf.Max(0.01f, len);
        int n = Physics.SphereCastNonAlloc(transform.position + Vector3.up * 0.9f, 0.4f, dir, Lane, len, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            var c = Lane[i].collider;
            if (c.transform.IsChildOf(transform) || c is CharacterController || c.GetComponentInParent<Health>() != null || c.GetComponentInParent<SwingDoor>() != null) continue;
            if (c.attachedRigidbody != null && !c.attachedRigidbody.isKinematic) continue;
            return false;
        }
        for (float d = 1f; d < len; d += 1f)
            if (!NavMesh.SamplePosition(transform.position + dir * d, out _, 1.6f, NavMesh.AllAreas)) return false;
        return true;
    }

    /// <summary>Contra una pared (o algo que no cede): rompe la puerta sellada que tenga delante y se queda aturdido.</summary>
    void Crash()
    {
        _ai.VelocityOverride = null;
        SealedDoor broken = null;
        foreach (var d in SealedDoor.All)
            if (d != null && !d.IsOpen && RoomArea.Flat(d.DoorPos - transform.position).magnitude < 2.6f && Vector3.Dot(RoomArea.Flat(d.DoorPos - transform.position), _dir) > 0f) broken = d;
        if (broken != null) broken.Smash("la carga del Brutus");
        SoundFX.Play(SoundFX.Slam, transform.position + Vector3.up, 1f, 0.7f, 40f);
        Noise.Emit(transform.position, 1.8f, NoiseKind.Impact, gameObject);
        foreach (var p in FindObjectsByType<FirstPersonController>(FindObjectsSortMode.None))
            if ((p.transform.position - transform.position).magnitude < 12f) p.Shake(0.4f);
        PlaytestLog.Write("MONSTRUO", $"{name} se estrella tras {_run:0} m{(broken != null ? " y rompe una puerta sellada" : "")}: aturdido {stunTime:0.0} s. Arrolla {_smashed} cosa(s).");
        Go(Phase.Stun);
    }

    void Smash()
    {
        var center = transform.position + Vector3.up * 1f + _dir * 0.9f;
        int n = Physics.OverlapBoxNonAlloc(center, new Vector3(0.85f, 0.95f, 0.8f), Overlap, Quaternion.LookRotation(_dir), ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            var c = Overlap[i];
            if (c == null || c.transform.IsChildOf(transform)) continue;
            var door = c.GetComponentInParent<SwingDoor>();
            if (door != null)
            {
                if (!_hit.Add(door)) continue;
                _smashed++;
                var wood = door.GetComponentInParent<Health>();
                if (wood == null) wood = door.GetComponentInChildren<Health>();
                door.Hit(door.leaf != null ? door.leaf.bounds.center : c.bounds.center, _dir * 350f);
                if (wood != null) wood.Damage(new DamageInfo(smashDamage, DamageType.Impact, c.bounds.center, _dir * 6f, gameObject));   // astillas
                continue;
            }
            var h = c.GetComponentInParent<Health>();
            var rb = c.attachedRigidbody;
            Object key = h != null ? h : rb;
            if (key == null || !_hit.Add(key) || c.GetComponentInParent<SealedDoor>() != null) continue;
            _smashed++;
            var side = Vector3.Cross(Vector3.up, _dir) * (Vector3.Dot(c.bounds.center - transform.position, Vector3.Cross(Vector3.up, _dir)) >= 0f ? 1f : -1f);
            var fpc = c.GetComponentInParent<FirstPersonController>();
            var mon = c.GetComponentInParent<MonsterAI>();
            if (fpc != null)
            {
                h.Damage(new DamageInfo(chargeDamage, DamageType.Impact, c.bounds.center, Vector3.zero, gameObject));
                fpc.Push(_dir * 9f + side * 3f + Vector3.up * 3.5f);   // al suelo
                continue;
            }
            if (mon != null) { mon.Push((_dir + side) * 14f); h.Damage(new DamageInfo(15f, DamageType.Impact, c.bounds.center, Vector3.zero, gameObject)); continue; }
            if (h != null) h.Damage(new DamageInfo(smashDamage, DamageType.Impact, c.bounds.center, Vector3.zero, gameObject));   // cajas, vasijas, barriles...
            if (rb != null && !rb.isKinematic) rb.AddForceAtPosition((_dir * 6f + side * 2f + Vector3.up * 2f) * Mathf.Min(rb.mass, 60f), c.bounds.center + Vector3.up * 0.2f, ForceMode.Impulse);
        }
    }

    void OnDisable() { if (_ai != null) { _ai.Frozen = false; _ai.VelocityOverride = null; } }
}
