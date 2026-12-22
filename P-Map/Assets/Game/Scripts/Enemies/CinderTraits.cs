using UnityEngine;

/// <summary>
/// Cinder ("Incendiario", de la guía; 2026-12-16, prueba: el golem duplicado en naranja). Va con <see cref="MonsterAI"/>:
/// - inmune al fuego (Health.immuneToFire) y siempre en llamas (OnFire sin daño): prende el aceite que pisa;
/// - prende lo inflamable que roza (antorchas de pared, barriles, aceite, enredaderas, cuerdas, tu antorcha...);
/// - su golpe deja en llamas a quien toca;
/// - da luz naranja propia: se le ve venir a oscuras (y alumbra lo que pisa).
/// </summary>
[RequireComponent(typeof(MonsterAI))]
public class CinderTraits : MonoBehaviour
{
    [Tooltip("Cada cuánto prende lo que roza (s).")]
    public float igniteInterval = 0.4f;
    [Tooltip("Radio a la altura de los pies (aceite, barriles, brasas).")]
    public float feetRadius = 0.8f;
    [Tooltip("Radio a la altura del cuerpo (antorchas de pared, cuerdas, lo que lleves en la mano).")]
    public float bodyRadius = 0.9f;
    [Tooltip("Segundos en llamas para quien golpea.")]
    public float burnOnHit = 3f;
    public Color glowColor = new Color(1f, 0.45f, 0.12f);
    public float glowIntensity = 3.5f;
    public float glowRange = 10f;
    [Header("Agua")]
    [Tooltip("Segundos apagado al mojarse (ni prende cosas ni está en llamas).")]
    public float dousedTime = 8f;
    [Tooltip("Daño al mojarse (una vez por mojada).")]
    public float waterDamage = 25f;

    MonsterAI _ai;
    Health _health;
    Light _glow;
    float _next, _flames, _dousedUntil;
    int _ignited;

    public int Ignited => _ignited;
    public bool IsDoused => Time.time < _dousedUntil;

    /// <summary>Agua: se apaga un rato y, si estaba encendido, le duele. Devuelve si estaba encendido.</summary>
    public bool Douse(GameObject source)
    {
        if (_ai.Current == MonsterAI.State.Dead) return false;
        bool wasLit = !IsDoused;
        _dousedUntil = Time.time + dousedTime;
        var of = GetComponent<OnFire>(); if (of != null) of.Extinguish();
        if (wasLit)
        {
            _health.Damage(new DamageInfo(waterDamage, DamageType.Generic, transform.position + Vector3.up, Vector3.zero, source));
            PlaytestLog.Write("MONSTRUO", $"{name.Replace("PG_", "")} se moja: apagado {dousedTime:0} s y {waterDamage:0} de daño (vida {_health.Current:0}).");
        }
        return wasLit;
    }

    void Awake()
    {
        _ai = GetComponent<MonsterAI>();
        _health = GetComponent<Health>();
        _health.immuneToFire = true;
        var lg = new GameObject("CinderGlow");
        lg.transform.SetParent(transform, false);
        lg.transform.localPosition = new Vector3(0f, 1.6f, 0f);
        _glow = lg.AddComponent<Light>();
        _glow.type = LightType.Point;
        _glow.color = glowColor;
        _glow.intensity = glowIntensity;
        _glow.range = glowRange;
        _glow.shadows = LightShadows.Soft;   // sin sombras se vería a través de las paredes
    }

    void OnEnable() => _ai.Struck += OnStruck;
    void OnDisable() => _ai.Struck -= OnStruck;

    void OnStruck(MonsterAI ai, Health target)
    {
        if (target == null || target.IsDead || IsDoused) return;
        OnFire.ApplyRequest(target.gameObject, burnOnHit);
        PlaytestLog.Write("MONSTRUO", $"{name.Replace("PG_", "")} deja en llamas a {target.name} ({burnOnHit:0} s).");
    }

    void Update()
    {
        if (!Application.isPlaying) return;
        bool dead = _ai.Current == MonsterAI.State.Dead;
        bool off = dead || IsDoused;
        _glow.intensity = off ? Mathf.MoveTowards(_glow.intensity, dead ? 0f : glowIntensity * 0.15f, Time.deltaTime * 3f)
                              : glowIntensity * (0.85f + 0.3f * Mathf.PerlinNoise(Time.time * 6f, 3.1f));
        if (off) return;
        // Siempre en llamas (sin daño: es inmune; así además prende el aceite que pisa).
        _flames -= Time.deltaTime;
        if (_flames <= 0f)
        {
            _flames = 1f;
            var f = OnFire.Apply(gameObject, 1.6f);
            if (f != null) f.damagePerSecond = 0f;
        }
        _next -= Time.deltaTime;
        if (_next > 0f) return;
        _next = igniteInterval;
        int n = FireSystem.Burst(transform.position + Vector3.up * 0.25f, feetRadius)
              + FireSystem.Burst(transform.position + Vector3.up * 1.5f + transform.forward * 0.4f, bodyRadius);
        if (n > 0)
        {
            _ignited += n;
            PlaytestLog.Write("MONSTRUO", $"{name.Replace("PG_", "")} prende {n} cosa(s) al pasar (total {_ignited}) en {transform.position:F0}, estado {_ai.Current}.");
        }
    }
}
