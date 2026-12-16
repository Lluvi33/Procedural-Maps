using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Controlador en primera persona sencillo (Input System).
/// WASD mover · Shift correr · Ctrl agacharse · Espacio saltar · ratón mirar · Esc soltar el ratón · clic para volver a capturarlo.
/// Se puede empujar (explosiones, golpes) y, si tiene Health y muere, deja de moverse y cae al suelo.
/// </summary>
[RequireComponent(typeof(CharacterController))]
public class FirstPersonController : MonoBehaviour, IPushable
{
    public Transform cameraPivot;
    public float walkSpeed = 4f;
    public float runSpeed = 7f;
    [Tooltip("Lo pone el inventario (peso, Ligereza, Pesadez). 1 = normal.")]
    public float speedMultiplier = 1f;
    [Tooltip("Controles invertidos (maldición Confusión).")]
    public bool invertMovement;

    [Header("Stamina (2026-12-16, petición: \"stamina limitada\")")]
    [Min(1f)] public float maxStamina = 100f;
    [Tooltip("Gasto por segundo corriendo (100 / 20 = 5 s de carrera seguida).")]
    public float runCost = 20f;
    public float jumpCost = 12f;
    [Tooltip("Recuperación por segundo sin correr.")]
    public float staminaRegen = 18f;
    [Tooltip("Segundos sin correr antes de empezar a recuperar.")]
    public float regenDelay = 0.8f;
    [Tooltip("Al vaciarla no se puede correr hasta tener esto.")]
    public float recoverTo = 30f;
    [Tooltip("Lo pone el inventario (bendición Vigor: ×0,6 por objeto).")]
    public float staminaCostMultiplier = 1f;
    [Tooltip("Lo pone el inventario (Vigor: ×1,25 por objeto).")]
    public float staminaRegenMultiplier = 1f;

    float _stamina = -1f, _regenAt;
    /// <summary>Stamina actual (0 - maxStamina).</summary>
    public float Stamina { get { if (_stamina < 0f) _stamina = maxStamina; return _stamina; } }
    /// <summary>Se ha vaciado y aún no ha recuperado 'recoverTo': no puede correr.</summary>
    public bool Exhausted { get; private set; }
    public bool IsRunning { get; private set; }

    /// <summary>Gasta stamina (correr, saltar; público para los tests). Devuelve si había.</summary>
    public bool SpendStamina(float amount)
    {
        float cost = amount * staminaCostMultiplier;
        if (Stamina <= 0f || Exhausted) return false;
        _stamina = Mathf.Max(0f, Stamina - cost);
        _regenAt = Time.time + regenDelay;
        if (_stamina <= 0f) Exhausted = true;
        return true;
    }

    /// <summary>Recupera stamina durante 'dt' (público para los tests).</summary>
    public void RegenStamina(float dt)
    {
        if (Time.time < _regenAt) return;
        _stamina = Mathf.Min(maxStamina, Stamina + staminaRegen * staminaRegenMultiplier * dt);
        if (Exhausted && _stamina >= recoverTo) Exhausted = false;
    }
    public float jumpHeight = 1.1f;
    public float gravity = -20f;
    public float mouseSensitivity = 0.1f;
    [Tooltip("Cuánto frena un empujón en el suelo (por segundo).")]
    public float pushDrag = 6f;
    [Tooltip("Si cae esto por debajo del último suelo que pisó, se le devuelve allí (se ha salido del mapa).")]
    public float rescueDrop = 25f;
    [Tooltip("Campo de visión vertical de la cámara (grados). 75 vertical ≈ 106 horizontal en 16:9. Se puede cambiar en Play.")]
    [Range(40f, 120f)] public float fieldOfView = 75f;

    [Header("Agacharse (Ctrl)")]
    [Tooltip("Alto del jugador agachado (m). De pie, el del CharacterController (1,8). 2026-12-16, petición: \"que el personaje se agache con Ctrl\".")]
    public float crouchHeight = 1.1f;
    [Tooltip("Velocidad agachado (m/s). No se corre ni se salta.")]
    public float crouchSpeed = 2f;
    [Tooltip("Lo que tarda en agacharse o levantarse (s).")]
    public float crouchTime = 0.18f;

    CharacterController _cc;
    Health _health;
    float _pitch;
    float _verticalSpeed;
    Vector3 _push;
    float _deadBlend;
    Vector3 _pivotHeight;
    Vector3 _safePos;
    bool _hasSafe;
    float _safeTimer;
    float _standHeight;
    Vector3 _standCenter;
    float _crouch;   // 0 de pie, 1 agachado

    /// <summary>Se ha salido del mapa y se le ha devuelto al último suelo (para tests y avisos).</summary>
    public event System.Action<Vector3> Rescued;

    /// <summary>Mueve al jugador (el CharacterController no deja cambiar la posición directamente).</summary>
    public void Teleport(Vector3 pos)
    {
        bool on = _cc.enabled;
        _cc.enabled = false;
        transform.position = pos;
        _cc.enabled = on;
        _verticalSpeed = 0f;
        _push = Vector3.zero;
        _safePos = pos;
        _hasSafe = true;
    }

    /// <summary>Velocidad actual (la usa la antorcha al lanzarla).</summary>
    public Vector3 Velocity { get; private set; }
    public bool IsDead => _health != null && _health.IsDead;
    public static bool InputLocked => Cursor.lockState == CursorLockMode.Locked;

    void Awake()
    {
        _cc = GetComponent<CharacterController>();
        _health = GetComponent<Health>();
        if (cameraPivot != null) _pivotHeight = cameraPivot.localPosition;
        _standHeight = _cc.height;
        _standCenter = _cc.center;
        ApplyFov();
    }

    /// <summary>Agachado (o sin sitio para levantarse). Para el gameplay: ruido, sigilo...</summary>
    public bool IsCrouching { get; private set; }
    /// <summary>Lo que ha bajado la cabeza al agacharse (m).</summary>
    public float CrouchDrop => _cc != null ? _standHeight - _cc.height : 0f;

    /// <summary>
    /// Agacharse o levantarse ('want'), poco a poco: encoge el CharacterController por arriba (los pies no se mueven) y
    /// baja la cámara lo mismo. Si no hay sitio encima, sigue agachado aunque se suelte el Ctrl. Público para los tests.
    /// </summary>
    public void UpdateCrouch(bool want, float dt)
    {
        if (_cc == null) _cc = GetComponent<CharacterController>();
        if (_cc == null) return;
        if (_standHeight <= 0f) { _standHeight = _cc.height; _standCenter = _cc.center; }
        if (!want && _crouch > 0f && !CanStand()) want = true;   // techo bajo: sigue agachado
        IsCrouching = want;
        _crouch = Mathf.MoveTowards(_crouch, want ? 1f : 0f, dt / Mathf.Max(0.01f, crouchTime));
        float low = Mathf.Max(crouchHeight, _cc.radius * 2f + 0.05f);
        float h = Mathf.Lerp(_standHeight, low, _crouch);
        if (Mathf.Abs(h - _cc.height) < 1e-4f) return;
        _cc.height = h;
        _cc.center = _standCenter - Vector3.up * ((_standHeight - h) / 2f);
    }

    static readonly Collider[] StandHits = new Collider[16];

    /// <summary>¿Cabe de pie? Mira el hueco entre la cabeza de ahora y la de pie (sin contarse a sí mismo ni lo que lleva agarrado).</summary>
    public bool CanStand()
    {
        if (_cc == null) _cc = GetComponent<CharacterController>();
        if (_cc == null) return true;
        float r = _cc.radius * 0.95f;
        var topNow = transform.TransformPoint(_cc.center + Vector3.up * (_cc.height / 2f - _cc.radius));
        var topStand = transform.TransformPoint(_standCenter + Vector3.up * (_standHeight / 2f - _cc.radius + 0.02f));
        if ((topStand - topNow).sqrMagnitude < 1e-6f) return true;
        int n = Physics.OverlapCapsuleNonAlloc(topNow, topStand, r, StandHits, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            var c = StandHits[i];
            if (c == null || c == _cc || c.transform.IsChildOf(transform)) continue;
            var g = c.GetComponentInParent<Grabbable>();
            if (g != null && g.IsHeld) continue;
            return false;
        }
        return true;
    }

    Camera _cam;

    /// <summary>Pone el FOV en la cámara del jugador (en el CameraPivot).</summary>
    public void ApplyFov()
    {
        if (_cam == null && cameraPivot != null) _cam = cameraPivot.GetComponent<Camera>();
        if (_cam != null && !Mathf.Approximately(_cam.fieldOfView, fieldOfView)) _cam.fieldOfView = fieldOfView;
    }

    void OnValidate() => ApplyFov();

    void OnEnable() => SetCursorLocked(true);

    float _shake;

    /// <summary>Temblor de cámara (0-1), p. ej. por una explosión cercana.</summary>
    public void Shake(float amount) => _shake = Mathf.Max(_shake, Mathf.Clamp01(amount));

    public void Push(Vector3 impulse)
    {
        // Masa del jugador ~ 1: el impulso es cambio de velocidad.
        _push += new Vector3(impulse.x, 0f, impulse.z);
        if (impulse.y > 0f) _verticalSpeed = Mathf.Max(_verticalSpeed, 0f) + impulse.y;
    }

    void Update()
    {
        ApplyFov();
        var kb = Keyboard.current;
        var mouse = Mouse.current;
        if (kb == null || mouse == null) return;

        if (kb.escapeKey.wasPressedThisFrame) SetCursorLocked(false);
        else if (mouse.leftButton.wasPressedThisFrame && Cursor.lockState != CursorLockMode.Locked) SetCursorLocked(true);

        bool dead = IsDead;
        UpdateCrouch(!dead && (kb.leftCtrlKey.isPressed || kb.rightCtrlKey.isPressed), Time.deltaTime);
        if (InputLocked)
        {
            Vector2 look = mouse.delta.ReadValue() * mouseSensitivity;
            transform.Rotate(0f, look.x, 0f);
            _pitch = Mathf.Clamp(_pitch - look.y, -85f, 85f);
        }

        // Muerto: la cámara cae al suelo y se ladea (hasta que haya fantasmas).
        _deadBlend = Mathf.MoveTowards(_deadBlend, dead ? 1f : 0f, Time.deltaTime * 2.5f);
        if (cameraPivot != null)
        {
            _shake = Mathf.MoveTowards(_shake, 0f, Time.deltaTime * 1.8f);
            float sx = (Mathf.PerlinNoise(Time.time * 25f, 0f) - 0.5f) * 6f * _shake * _shake;
            float sy = (Mathf.PerlinNoise(0f, Time.time * 25f) - 0.5f) * 6f * _shake * _shake;
            cameraPivot.localRotation = Quaternion.Euler(_pitch + sx, sy, 35f * _deadBlend);
            var standing = _pivotHeight + Vector3.down * CrouchDrop;   // agachado, la cámara baja lo mismo que la cabeza
            cameraPivot.localPosition = Vector3.Lerp(standing, new Vector3(_pivotHeight.x, 0.3f, _pivotHeight.z), _deadBlend);
        }

        Vector2 input = Vector2.zero;
        if (!dead)
        {
            input = new Vector2(
                (kb.dKey.isPressed ? 1f : 0f) - (kb.aKey.isPressed ? 1f : 0f),
                (kb.wKey.isPressed ? 1f : 0f) - (kb.sKey.isPressed ? 1f : 0f));
            if (input.sqrMagnitude > 1f) input.Normalize();
            if (invertMovement) input = -input;
        }
        // Correr gasta stamina; sin ella (o agotado) se anda.
        IsRunning = !dead && !IsCrouching && kb.leftShiftKey.isPressed && input.sqrMagnitude > 0.01f && !Exhausted && Stamina > 0f;
        if (IsRunning) SpendStamina(runCost * Time.deltaTime);
        else RegenStamina(Time.deltaTime);
        float speed = (IsCrouching ? crouchSpeed : IsRunning ? runSpeed : walkSpeed) * speedMultiplier;
        Vector3 move = (transform.right * input.x + transform.forward * input.y) * speed;

        bool grounded = _cc.isGrounded;
        if (grounded)
        {
            if (_verticalSpeed < 0f) _verticalSpeed = -2f;
            if (!dead && !IsCrouching && kb.spaceKey.wasPressedThisFrame && Stamina >= jumpCost * staminaCostMultiplier && !Exhausted)
            {
                SpendStamina(jumpCost);
                _verticalSpeed = Mathf.Sqrt(jumpHeight * -2f * gravity);
            }
        }
        _verticalSpeed += gravity * Time.deltaTime;

        move += _push;
        _push = Vector3.MoveTowards(_push, Vector3.zero, pushDrag * (grounded ? 1f : 0.3f) * Time.deltaTime * Mathf.Max(1f, _push.magnitude));
        move.y = _verticalSpeed;

        Velocity = move;
        // Pegado al suelo al bajar escaleras y rampas (si no, baja a saltitos y no responde al salto).
        if (grounded && _verticalSpeed <= 0f) move.y -= SlopeStick(move, _cc.slopeLimit);
        if (_cc.enabled) _cc.Move(move * Time.deltaTime);
        CheckFallOut(grounded);
    }

    /// <summary>
    /// Guarda dónde pisaba firme (cada 0,25 s) y, si cae muy por debajo (se ha colado por un hueco del mapa),
    /// lo devuelve allí en vez de dejarle cayendo para siempre.
    /// </summary>
    void CheckFallOut(bool grounded)
    {
        _safeTimer -= Time.deltaTime;
        if (grounded && _cc.isGrounded && _safeTimer <= 0f)
        {
            _safeTimer = 0.25f;
            _safePos = transform.position;
            _hasSafe = true;
        }
        if (!_hasSafe || transform.position.y > _safePos.y - rescueDrop) return;
        var from = transform.position;
        Debug.LogWarning($"[Jugador] Se ha salido del mapa en {from}: vuelve a {_safePos}.");
        Teleport(_safePos + Vector3.up * 0.1f);
        Rescued?.Invoke(from);
    }

    /// <summary>Velocidad hacia abajo que hace falta para no despegarse de la rampa más empinada que se puede pisar.</summary>
    public static float SlopeStick(Vector3 move, float slopeLimit) =>
        new Vector2(move.x, move.z).magnitude * Mathf.Tan(slopeLimit * Mathf.Deg2Rad);

    static void SetCursorLocked(bool locked)
    {
        Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !locked;
    }

    /// <summary>Barra de stamina encima de la barra de objetos (solo si no está llena; roja si está agotado).</summary>
    void OnGUI()
    {
        if (!InputLocked || IsDead || Stamina >= maxStamina - 0.01f) return;
        float w = 260f, x = (Screen.width - w) * 0.5f, y = Screen.height - 96f;
        var old = GUI.color;
        GUI.color = new Color(0f, 0f, 0f, 0.6f);
        GUI.DrawTexture(new Rect(x - 1f, y - 1f, w + 2f, 8f), Texture2D.whiteTexture);
        GUI.color = Exhausted ? new Color(0.85f, 0.2f, 0.15f, 0.9f) : new Color(0.85f, 0.85f, 0.35f, 0.9f);
        GUI.DrawTexture(new Rect(x, y, w * Stamina / maxStamina, 6f), Texture2D.whiteTexture);
        GUI.color = old;
    }
}
