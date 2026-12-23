using UnityEngine;

/// <summary>
/// Guardián del objeto del encargo (2026-12-22, petición: "coger el objeto debería alertar al monstruo que lo custodia y
/// hacer aggro"). Ronda por su zona, lejos de la sala del tesoro (<see cref="DungeonEvents.treasureDistance"/>), hasta que alguien
/// coge el objeto: entonces ruge (se oye de lejos), va a la sala del tesoro y, mientras se lo lleven, cada <see cref="trailEvery"/> s vuelve a
/// notar por dónde va. 2026-12-23: antes vigilaba al lado del altar y sabía siempre dónde estabas ("siempre es encuentro 100 %");
/// ahora hay tiempo para irse, y si te escondes o rodeas puedes no verle.
/// </summary>
[RequireComponent(typeof(MonsterAI))]
public class GuardianTraits : MonoBehaviour
{
    public QuestItem quest;
    public Vector3 home;
    public float leash = 11f;
    public float angryChaseTime = 40f;
    [Tooltip("Velocidad enfadado (× MonsterAI.SpeedScale = 2,6 m/s): más rápido que tú andando con el objeto (2-2,4), más lento que tú corriendo con él " +
             "(3,3-4). Guardar stamina para ese momento es lo que te salva.")]
    public float angrySpeed = 3.2f;
    [Tooltip("Cada cuánto nota por dónde va quien se lleva el objeto (s). Entre medias tiene que verle u oírle.")]
    public float trailEvery = 11f;

    [Tooltip("Oído (m) mientras vigila: no se va a investigar ruidos de lejos (playtest 3: a los 50 s ya estaba en otra sala).")]
    public float guardHearing = 7f;

    public bool Angry { get; private set; }
    float _hearing;
    MonsterAI _ai;
    float _next, _nextTrail;

    void Awake()
    {
        _ai = GetComponent<MonsterAI>();
        _hearing = _ai.hearingRadius;
        _ai.hearingRadius = guardHearing;
        _ai.wanderRadius = 8f;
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
                _ai.investigateSpeed = angrySpeed;
                _ai.hearingRadius = _hearing;
                _ai.wanderRadius = 18f;
                SoundFX.Play(SoundFX.Scream, _ai.Eye, 0.9f, 0.45f, 50f);
                Noise.Emit(transform.position, 2f, NoiseKind.Other, gameObject, carrier);
                PlaytestLog.Write("MONSTRUO", $"El guardián ({name}) se enfada: {carrier.name} ha cogido {quest.displayName}, a {(carrier.position - transform.position).magnitude:0} m.");
                _nextTrail = Time.time + trailEvery;
                if (!_ai.Hunting) _ai.Investigate(carrier.position, carrier);   // va a la sala del tesoro
            }
            else if (Time.time >= _nextTrail)
            {
                // Vuelve a notar por dónde va; llegar hasta él y verle ya es cosa suya.
                _nextTrail = Time.time + trailEvery;
                if (!_ai.Hunting) _ai.Investigate(carrier.position, carrier);
            }
            return;
        }
        // Sin enfadar: no se aleja de su zona.
        if (!Angry && _ai.Current == MonsterAI.State.Wander && RoomArea.Flat(transform.position - home).magnitude > leash)
        {
            _next = Time.time + 2f;
            _ai.MoveTo(home, _ai.investigateSpeed);   // vuelve deprisa a su puesto
        }
    }
}
