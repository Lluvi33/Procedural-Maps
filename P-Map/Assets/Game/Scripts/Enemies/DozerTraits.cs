using UnityEngine;

/// <summary>
/// Dozer (2026-12-22; documento: "Sonámbulo: deambula dormido y se vuelve agresivo al despertar"). Anda dormido, roncando: ni ve
/// ni persigue. El ruido cerca le va despertando (<see cref="Stir"/>): agachado no haces ninguno. A medias gruñe y se para (aviso);
/// si se despierta, corre más que tú y pega muy fuerte. También le despiertan un golpe, una explosión o chocar con él. Se vuelve
/// a dormir cuando lleva un rato sin nadie a quien perseguir.
/// </summary>
[RequireComponent(typeof(MonsterAI))]
public class DozerTraits : MonoBehaviour
{
    public float noiseRange = 16f;   // andar, ~6 m; correr, ~13 (los pasos son más flojos desde el 2026-12-22)
    [Tooltip("Lo que tiene que acumular para gruñir y para despertar.")]
    public float grumbleAt = 1.4f, wakeAt = 3f;
    [Tooltip("Lo que se le pasa por segundo.")]
    public float calmPerSecond = 0.3f;
    public float minAwake = 10f;

    public bool Awake_ { get; private set; }
    /// <summary>Cuánto le has molestado (0 = profundamente dormido, wakeAt = despierta).</summary>
    public float Stir { get; private set; }

    MonsterAI _ai;
    float _nextSnore, _awakeAt, _idle, _pauseUntil;
    bool _grumbled;
    Transform _noisy;

    public static void Setup(MonsterAI ai)
    {
        ai.wanderSpeed = 1.1f;
        ai.wanderRadius = 12f;
        ai.wanderPause = new Vector2(0.5f, 2f);
        ai.attackDamage = 40f;
        ai.maxChaseTime = 20f;
        ai.loseSightTime = 4f;
        if (ai.Health != null) ai.Health.max = 150f;
        ai.gameObject.AddComponent<DozerTraits>().Sleep(false);
    }

    void Awake() => _ai = GetComponent<MonsterAI>();
    void OnEnable() => Noise.Heard += OnNoise;
    void OnDisable() { Noise.Heard -= OnNoise; if (_ai != null) _ai.Frozen = false; }

    void Sleep(bool log)
    {
        Awake_ = false;
        Stir = 0f;
        _grumbled = false;
        _ai.visionRange = 0f;
        _ai.hearingRadius = 0f;
        _ai.chaseSpeed = 2f;
        if (log) { _ai.ResumeWander("se vuelve a dormir"); PlaytestLog.Write("MONSTRUO", $"{name} se vuelve a dormir."); }
    }

    void Wake(string why, Transform who)
    {
        if (Awake_ || _ai.Current == MonsterAI.State.Dead) return;
        Awake_ = true;
        _awakeAt = Time.time;
        _idle = 0f;
        _ai.Frozen = false;
        _ai.visionRange = 13f;
        _ai.visionAngle = 220f;
        _ai.hearingRadius = 18f;
        _ai.chaseSpeed = 7.4f;   // ×0,8 = 5,9: más que tú corriendo (5,4)
        SoundFX.Play(SoundFX.Scream, _ai.Eye, 1f, 0.55f, 50f);
        Noise.Emit(transform.position, 1.5f, NoiseKind.Other, gameObject);
        PlaytestLog.Write("MONSTRUO", $"¡{name} SE DESPIERTA! Por {why}.");
        if (who == null) who = DungeonEvents.Player;
        if (who != null && (who.position - transform.position).magnitude < 15f) _ai.StartChase(who);
    }

    void OnNoise(Noise.Event e)
    {
        if (Awake_ || _ai.Current == MonsterAI.State.Dead || (e.source != null && e.source.transform.IsChildOf(transform))) return;
        // Otros monstruos andando no cuentan (no hacen ruido de pasos); de otro piso, casi nada.
        float reach = noiseRange * e.loudness, d = (e.position - transform.position).magnitude;
        if (Mathf.Abs(e.position.y - transform.position.y) > 2.5f) d += 6f;
        if (d >= reach) return;
        Stir += (e.kind == NoiseKind.Step ? Mathf.Max(0.9f, e.loudness) : e.loudness) * (1f - d / reach) * (e.kind == NoiseKind.Explosion ? 1.6f : 0.6f);
        if (e.player != null) _noisy = e.player;
        if (Stir >= wakeAt) Wake($"el ruido ({e.kind})", _noisy);
    }

    void Update()
    {
        if (_ai.Current == MonsterAI.State.Dead) return;
        if (Awake_)
        {
            _idle = _ai.Hunting ? 0f : _idle + Time.deltaTime;
            if (_idle > 6f && Time.time - _awakeAt > minAwake) Sleep(true);
            return;
        }
        if (_ai.Hunting) { Wake("un golpe", _ai.Target); return; }   // MonsterAI va a por quien le hace daño
        Stir = Mathf.Max(0f, Stir - calmPerSecond * Time.deltaTime);
        var p = DungeonEvents.Player;
        if (p != null && RoomArea.Flat(p.position - transform.position).magnitude < 1.1f && Mathf.Abs(p.position.y - transform.position.y) < 2f)
        {
            Stir += 4f * Time.deltaTime;
            if (Stir >= wakeAt) { Wake("chocar con él", p); return; }
        }
        if (Stir >= grumbleAt && !_grumbled)
        {
            // Aviso: gruñe y se queda quieto un momento.
            _grumbled = true;
            _pauseUntil = Time.time + 2f;
            SoundFX.Play(SoundFX.Snore, _ai.Eye, 0.9f, 0.6f, 20f);
            PlaytestLog.Write("MONSTRUO", $"{name} gruñe dormido ({Stir:0.0}/{wakeAt}). Jugador a {(p != null ? Vector3.Distance(p.position, transform.position) : -1f):0.0} m.");
        }
        else if (Stir < grumbleAt * 0.4f) _grumbled = false;
        _ai.Frozen = Time.time < _pauseUntil;
        if (Time.time < _nextSnore) return;
        _nextSnore = Time.time + 3.2f;
        SoundFX.Play(SoundFX.Snore, _ai.Eye, 0.5f, 1f, 16f);
        for (int i = 0; i < 3; i++)
            Motes.Emit(_ai.Eye + Vector3.up * (0.4f + i * 0.12f), new Vector3(0.15f, 0.35f, 0f), 1.5f, 0.03f + i * 0.015f, Motes.gasMaterial);
    }
}
