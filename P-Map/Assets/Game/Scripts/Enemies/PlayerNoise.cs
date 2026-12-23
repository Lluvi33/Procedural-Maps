using UnityEngine;

/// <summary>
/// Ruido que hace el jugador (2026-12-16): al andar o correr de pie, un paso cada <see cref="stepInterval"/> (corriendo, más
/// seguidos); agachado, ninguno. También al caer de un salto, al dar un espadazo y al leer un pergamino. Va en la raíz del
/// jugador (junto al FirstPersonController).
/// </summary>
[RequireComponent(typeof(FirstPersonController))]
public class PlayerNoise : MonoBehaviour
{
    [Tooltip("Segundos entre pasos andando (corriendo, la mitad... aprox.: depende de la velocidad).")]
    public float stepInterval = 0.5f;
    [Tooltip("Velocidad mínima (m/s) para que suenen los pasos.")]
    public float minSpeed = 1f;
    public float stepLoudness = 1f;
    /// <summary>Lo que suena un paso andando y corriendo (× el oído del monstruo, 15 m: ~6 y ~13 m; antes los dos se oían a 15).</summary>
    public const float WalkLoudness = 0.4f, RunLoudness = 0.85f;
    public float attackLoudness = 1f;
    [Tooltip("Caer al suelo desde al menos esta velocidad (m/s) hace ruido.")]
    public float landSpeed = 4f;

    FirstPersonController _fpc;
    CharacterController _cc;
    HandSword _sword;
    SpellBar _bar;
    float _step;
    bool _wasGrounded = true;
    float _fall;

    void Awake()
    {
        _fpc = GetComponent<FirstPersonController>();
        _cc = GetComponent<CharacterController>();
    }

    void OnEnable()
    {
        _sword = GetComponentInChildren<HandSword>(true);
        _bar = GetComponentInChildren<SpellBar>(true);
        if (_sword != null) _sword.HitDone += OnSwing;
        if (_bar != null) _bar.Casted += OnCast;
    }

    void OnDisable()
    {
        if (_sword != null) _sword.HitDone -= OnSwing;
        if (_bar != null) _bar.Casted -= OnCast;
    }

    [Tooltip("Lo pone el inventario (Sigilo ×0,5, Atracción ×2). 1 = normal.")]
    public float loudnessMultiplier = 1f;

    void OnSwing(HandSword s, int hits) => Noise.Emit(transform.position + Vector3.up, attackLoudness * loudnessMultiplier, NoiseKind.Attack, gameObject, transform);
    void OnCast(SpellBar b, Spell s) { if (s == null || !s.Quiet) Noise.Emit(transform.position + Vector3.up, attackLoudness * loudnessMultiplier, NoiseKind.Attack, gameObject, transform); }

    void Update()
    {
        if (_fpc.IsDead) return;
        Tick(Time.deltaTime, _fpc.Velocity, _cc.isGrounded, _fpc.IsCrouching && !_fpc.IsSliding);   // deslizarse suena como correr
    }

    /// <summary>Pasos y caídas durante 'dt' (público para los tests).</summary>
    public void Tick(float dt, Vector3 v, bool grounded, bool crouching)
    {
        if (_fpc == null) _fpc = GetComponent<FirstPersonController>();
        float speed = new Vector2(v.x, v.z).magnitude;
        if (grounded && !crouching && speed >= minSpeed)
        {
            _step -= dt * Mathf.Max(1f, speed / Mathf.Max(0.1f, _fpc.walkSpeed));
            if (_step <= 0f)
            {
                _step = stepInterval;
                Noise.Emit(transform.position, (speed > _fpc.walkSpeed * 1.25f ? RunLoudness : WalkLoudness) * stepLoudness * loudnessMultiplier, NoiseKind.Step, gameObject, transform);
            }
        }
        else if (!grounded) _fall = Mathf.Max(_fall, -v.y);
        if (grounded && !_wasGrounded && _fall >= landSpeed)
            Noise.Emit(transform.position, Mathf.Lerp(0.5f, 1f, (_fall - landSpeed) / 6f) * stepLoudness * loudnessMultiplier, NoiseKind.Step, gameObject, transform);
        if (grounded) _fall = 0f;
        _wasGrounded = grounded;
    }
}
