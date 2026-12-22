using UnityEngine;

/// <summary>
/// Guardián del objeto del encargo (2026-12-22, petición: "coger el objeto debería alertar al monstruo que lo custodia y
/// hacer aggro"). Un monstruo normal que no se aleja de su sitio (vuelve si se aparta más de <see cref="leash"/> m) hasta
/// que alguien coge el objeto: entonces va a por quien lo lleva, persigue más tiempo y no se rinde mientras lo lleve.
/// </summary>
[RequireComponent(typeof(MonsterAI))]
public class GuardianTraits : MonoBehaviour
{
    public QuestItem quest;
    public Vector3 home;
    public float leash = 5f;
    public float angryChaseTime = 40f;
    [Tooltip("Velocidad enfadado: (× MonsterAI.SpeedScale = 2,6 m/s) más rápido que tú con el objeto en brazos (2-2,4), más lento que tú sin él (3,2). Se le deja " +
             "atrás soltando el objeto un momento, cerrándole el paso o entre varios.")]
    public float angrySpeed = 3.2f;

    [Tooltip("Oído (m) mientras vigila: no se va a investigar ruidos de lejos (playtest 3: a los 50 s ya estaba en otra sala).")]
    public float guardHearing = 6f;

    public bool Angry { get; private set; }
    float _hearing;
    MonsterAI _ai;
    float _next;

    void Awake()
    {
        _ai = GetComponent<MonsterAI>();
        _hearing = _ai.hearingRadius;
        _ai.hearingRadius = guardHearing;
        _ai.wanderRadius = 4f;
    }

    void Update()
    {
        if (_ai == null || _ai.Current == MonsterAI.State.Dead || Time.time < _next) return;
        _next = Time.time + 0.5f;
        bool carried = quest != null && quest.IsCarried;
        if (carried)
        {
            var carrier = quest.Carrier.transform;
            if (!Angry)
            {
                Angry = true;
                _ai.maxChaseTime = angryChaseTime;
                _ai.loseSightTime = 6f;
                _ai.chaseSpeed = angrySpeed;
                _ai.hearingRadius = _hearing;
                SoundFX.Play(SoundFX.Scream, _ai.Eye, 0.9f, 0.45f, 50f);
                Noise.Emit(transform.position, 2f, NoiseKind.Other, gameObject, carrier);
                PlaytestLog.Write("MONSTRUO", $"El guardián ({name}) se enfada: {carrier.name} ha cogido {quest.displayName}.");
            }
            // Mientras lo lleve, siempre sabe por dónde va.
            if (_ai.Current != MonsterAI.State.Chase && _ai.Current != MonsterAI.State.Attack) _ai.StartChase(carrier);
            return;
        }
        // Sin enfadar: no se aleja del objeto.
        if (!Angry && _ai.Current == MonsterAI.State.Wander && RoomArea.Flat(transform.position - home).magnitude > leash)
        {
            _next = Time.time + 2f;
            _ai.MoveTo(home, _ai.investigateSpeed);   // vuelve deprisa a su puesto
        }
    }
}
