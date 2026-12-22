using UnityEngine;

/// <summary>
/// Screamer (2026-12-22, petición: "un monstruo que al verte de cerca grita muy fuerte y caen las puertas guillotina").
/// Débil (poca vida, golpe flojo) pero al verte a ≤ <see cref="screamRange"/> m se para, abre la boca (<see cref="windup"/>
/// s: es el aviso, puedes huir o golpearle) y grita:
/// - todas las guillotinas abiertas a ≤ <see cref="dropRadius"/> m caen (te cortan el camino… o a los monstruos);
/// - las batientes cercanas se cierran de golpe;
/// - ruido enorme: los monstruos que lo oyen van hacia ti.
/// Luego te persigue (flojo). Vuelve a poder gritar a los <see cref="cooldown"/> s. Hecho en runtime sobre el golem de prueba.
/// </summary>
[RequireComponent(typeof(MonsterAI))]
public class ScreamerTraits : MonoBehaviour
{
    public float screamRange = 7f;
    public float windup = 0.9f;
    public float hold = 1.1f;
    public float cooldown = 25f;
    public float dropRadius = 30f;
    public float slamRadius = 14f;

    MonsterAI _ai;
    Transform _mouth;
    Transform _victim;
    float _phaseStart = -1f, _ready;
    bool _screamed;

    public static void Setup(MonsterAI ai, Material mouth)
    {
        var s = ai.gameObject.AddComponent<ScreamerTraits>();
        ai.visionRange = 8f;
        ai.visionAngle = 150f;
        ai.attackDamage = 10f;
        ai.chaseSpeed = 3.8f;
        ai.maxChaseTime = 12f;
        if (ai.Health != null) ai.Health.max = 60f;
        var m = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Destroy(m.GetComponent<Collider>());
        if (mouth != null) m.GetComponent<MeshRenderer>().sharedMaterial = mouth;
        m.name = "ScreamMouth";
        m.transform.SetParent(ai.transform, false);
        m.transform.localPosition = new Vector3(0f, 1.45f, 0.44f)   /* la boca de MonsterLook */;
        m.transform.localScale = Vector3.zero;
        s._mouth = m.transform;
    }

    void Awake() => _ai = GetComponent<MonsterAI>();

    void Update()
    {
        if (_ai == null || _ai.Current == MonsterAI.State.Dead) { if (_ai != null) _ai.Frozen = false; return; }
        if (_ai.Held) { if (_phaseStart >= 0f) _phaseStart += Time.deltaTime; return; }   // congelado no grita: sigue al descongelarse
        if (_phaseStart < 0f)
        {
            if (Time.time < _ready) return;
            var p = DungeonEvents.Player;
            if (p == null) return;
            if (RoomArea.Flat(p.position - transform.position).magnitude > screamRange || !_ai.Hunting || _ai.Target != p || !_ai.CanSee(p)) return;   // tiene que haberte detectado
            _victim = p;
            _phaseStart = Time.time;
            _screamed = false;
            _ai.Frozen = true;
            PlaytestLog.Write("MONSTRUO", $"{name} ve a {p.name} a {RoomArea.Flat(p.position - transform.position).magnitude:0.0} m: va a gritar.");
            return;
        }
        float t = Time.time - _phaseStart;
        if (_victim != null)
        {
            var d = RoomArea.Flat(_victim.position - transform.position);
            if (d.sqrMagnitude > 0.01f) transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(d), 360f * Time.deltaTime);
        }
        float open = t < windup ? t / windup : t < windup + hold ? 1f : 1f - (t - windup - hold) / 0.3f;
        if (_mouth != null) _mouth.localScale = new Vector3(0.42f, 0.75f, 0.3f) * Mathf.Clamp01(open);
        if (!_screamed && t >= windup) { _screamed = true; Scream(); }
        if (t >= windup + hold + 0.3f)
        {
            _phaseStart = -1f;
            _ready = Time.time + cooldown;
            _ai.Frozen = false;
            if (_victim != null) _ai.StartChase(_victim);
        }
    }

    void Scream()
    {
        var pos = transform.position;
        SoundFX.Play(SoundFX.Scream, _ai.Eye, 1f, 1f, 70f);
        Noise.Emit(pos, 4f, NoiseKind.Other, gameObject, _victim);
        int drops = 0, slams = 0;
        var root = transform.parent != null ? transform.parent : transform.root;
        foreach (var g in root.GetComponentsInChildren<GuillotineDoor>())
            if (g != null && !g.IsFalling && !g.IsClosed && (g.transform.position - pos).magnitude <= dropRadius && GuillotineDoor.DropRequest(g)) drops++;
        foreach (var d in root.GetComponentsInChildren<SwingDoor>())
            if (d != null && d.enabled && d.IsOpen && (d.transform.position - pos).magnitude <= slamRadius && SwingDoor.SetTargetRequest(d, 0f, 500f))
            {
                slams++;
                SoundFX.Play(SoundFX.Slam, d.transform.position + Vector3.up * 1.2f, 0.6f, 1f, 25f);
            }
        foreach (var fpc in FindObjectsByType<FirstPersonController>(FindObjectsSortMode.None))
            if ((fpc.transform.position - pos).magnitude < 20f) fpc.Shake(0.5f);
        PlaytestLog.Write("MONSTRUO", $"{name} GRITA: caen {drops} guillotina(s), se cierran {slams} puerta(s).");
    }

    void OnDisable() { if (_ai != null) _ai.Frozen = false; }
}
