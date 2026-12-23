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
    public float walkSpeed = 3.2f;   // 4 hasta el 2026-12-22 (petición: "haz más lento el jugador")
    public float runSpeed = 5.4f;    // antes 7
    [Tooltip("Lo pone el inventario (peso, Ligereza, Pesadez). 1 = normal.")]
    public float speedMultiplier = 1f;
    [Tooltip("Lo pone el objeto del encargo mientras lo llevas en brazos (2026-12-22). 1 = normal. Se multiplica con speedMultiplier.")]
    public float carrySpeedMultiplier = 1f;
    [Tooltip("Con el objeto del encargo en brazos se corre (más despacio), pero no se salta ni se desliza.")]
    public bool carryHeavy;
    [Tooltip("Lo pone el entorno (agua de una sala que se inunda, 2026-12-22). 1 = normal.")]
    public float envSpeedMultiplier = 1f;
    [Tooltip("Controles invertidos (maldición Confusión).")]
    public bool invertMovement;

    [Header("Stamina (2026-12-16, petición: \"stamina limitada\")")]
    [Min(1f)] public float maxStamina = 100f;
    [Tooltip("Gasto por segundo corriendo (100 / 20 = 5 s de carrera seguida).")]
    public float runCost = 20f;
    public float jumpCost = 15f;
    [Tooltip("Recuperación por segundo sin correr, con la barra vacía y con la barra llena. Entre medias crece de forma exponencial: cuanta " +
             "más te queda, más rápido se recarga (2026-12-23, petición: \"así castigas gastarla toda y beneficias al que la mantiene alta\"). " +
             "Con 2,5 y 25: de vacía a la mitad, 12 s; de la mitad a llena, 4 s.")]
    public float regenEmpty = 2.5f, regenFull = 25f;
    [Tooltip("Segundos sin correr antes de empezar a recuperar.")]
    public float regenDelay = 1.5f;
    [Tooltip("Lo pone el inventario (bendición Vigor: ×0,6 por objeto).")]
    public float staminaCostMultiplier = 1f;
    [Tooltip("Lo pone el inventario (Vigor: ×1,25 por objeto).")]
    public float staminaRegenMultiplier = 1f;

    float _stamina = -1f, _regenAt;
    /// <summary>Stamina actual (0 - maxStamina).</summary>
    public float Stamina { get { if (_stamina < 0f) _stamina = maxStamina; return _stamina; } }
    /// <summary>Barra vacía. No bloquea nada: en cuanto recupera algo se puede volver a correr.</summary>
    public bool OutOfStamina => Stamina <= 0.01f;
    /// <summary>Lo que recupera ahora por segundo: exponencial con lo llena que está la barra.</summary>
    public float RegenRate => regenEmpty * Mathf.Pow(regenFull / Mathf.Max(0.01f, regenEmpty), Mathf.Clamp01(Stamina / maxStamina)) * staminaRegenMultiplier;
    public bool IsRunning { get; private set; }
    bool _mustRelease;   // al vaciarla con Shift pulsado hay que volver a pulsarlo: si no, daría tirones corriendo un instante cada vez

    /// <summary>Gasta stamina (correr, saltar; público para los tests). Devuelve si había.</summary>
    public bool SpendStamina(float amount)
    {
        float cost = amount * staminaCostMultiplier;
        if (OutOfStamina) return false;
        _stamina = Mathf.Max(0f, Stamina - cost);
        _regenAt = Time.time + regenDelay;
        return true;
    }

    /// <summary>Recupera stamina durante 'dt' (público para los tests).</summary>
    public void RegenStamina(float dt)
    {
        if (Time.time < _regenAt) return;
        while (dt > 0f && Stamina < maxStamina)
        {
            float step = Mathf.Min(dt, 0.05f);   // a trozos: con un 'dt' grande sale lo mismo que fotograma a fotograma
            _stamina = Mathf.Min(maxStamina, Stamina + RegenRate * step);
            dt -= step;
        }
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
    public float crouchSpeed = 1.6f;
    [Tooltip("Lo que tarda en agacharse o levantarse (s).")]
    public float crouchTime = 0.18f;

    [Header("Tumbarse (C, o agachado contra un hueco bajo; 2026-12-22)")]
    [Tooltip("Alto y radio tumbado: cabe debajo de una mesa o una cama.")]
    public float proneHeight = 0.5f;
    public float proneRadius = 0.24f;
    public float proneSpeed = 0.9f;
    public float proneTime = 0.3f;
    float _prone, _standRadius, _standStep, _squeezeUntil;
    bool _wantProne;
    Vector3 _wish;
    /// <summary>Tumbado (o debajo de algo donde no cabe agachado).</summary>
    public bool IsProne { get; private set; }

    [Header("Cuerpo (2026-12-22, petición: \"como en R.E.P.O., la sensación de que el personaje soy yo\")")]
    [Tooltip("Cuánto se mueve la cabeza al andar, frenar, aterrizar... (0 = cámara quieta, 1 = normal). Bájalo si marea.")]
    [Range(0f, 1.5f)] public float cameraMotion = 1f;
    [Tooltip("Suavizado del ratón (s): con las manos vacías y con algo muy pesado agarrado (cuesta girarse).")]
    public float lookSmooth = 0.012f, heavyLookSmooth = 0.075f;
    [Tooltip("Andar hacia atrás y de lado es más lento (×).")]
    public float backSpeed = 0.82f, sideSpeed = 0.94f;
    [Tooltip("FOV extra a toda carrera (grados).")]
    public float runFov = 6f;
    [Tooltip("La caída pesa más que la subida (×), y soltar Espacio pronto da un salto corto (×).")]
    public float fallGravity = 1.25f, shortJumpGravity = 2.2f;
    [Tooltip("Margen para saltar: justo después de dejar un borde y justo antes de tocar el suelo (s).")]
    public float jumpGrace = 0.12f;
    [Tooltip("Agacharse corriendo: te deslizas. Frenada (m/s²; 0 = no hay deslizamiento) y stamina que cuesta.")]
    public float slideDrag = 5.5f, slideCost = 8f;

    /// <summary>Cabeza, manos, pisadas y respiración.</summary>
    public BodyMotion Body { get; private set; }
    /// <summary>Cada apoyo: pie (0 izquierdo, 1 derecho) y fuerza (1 = andando; corriendo ~2). Para sonidos y efectos.</summary>
    public event System.Action<int, float> Footstep;
    /// <summary>Al aterrizar, con la velocidad de caída (m/s).</summary>
    public event System.Action<float> Landed;
    /// <summary>Respiración audible al cansarse: true = coge aire; fuerza 0-1.</summary>
    public event System.Action<bool, float> Breathed;
    /// <summary>Empieza a deslizarse.</summary>
    public event System.Action SlideStarted;
    /// <summary>Deslizándose por el suelo (agacharse corriendo).</summary>
    public bool IsSliding { get; private set; }

    /// <summary>Golpe de cámara (grados: arriba, derecha) que vuelve solo: espadazos, golpes recibidos...</summary>
    public void Kick(float up, float right) => Body?.Kick(up, right);

    BodySlip _slip;
    Vector3 _moveVel;              // velocidad horizontal con la que anda (sin empujones)
    Vector2 _look;                 // giro del ratón que falta por aplicar
    float _yawRate, _pitchRate, _fov, _slope, _fallSpeed;
    float _groundedAt = -10f, _jumpAt = -10f;
    bool _jumping, _onGround = true, _wasCtrl;
    PhysicsGrabber _grabber;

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
        _push = _moveVel = Vector3.zero;
        IsSliding = false;
        _fallSpeed = 0f;
        Body?.Reset();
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
        _standRadius = _cc.radius;
        _standStep = _cc.stepOffset;
        _grabber = GetComponentInChildren<PhysicsGrabber>(true);
        Body = new BodyMotion();
        Body.Contact += (foot, k) => Footstep?.Invoke(foot, k);
        Body.Breath += (inhale, k) => Breathed?.Invoke(inhale, k);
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
    public void UpdateCrouch(bool want, float dt, bool prone = false)
    {
        if (_cc == null) _cc = GetComponent<CharacterController>();
        if (_cc == null) return;
        if (_standHeight <= 0f || _standRadius <= 0f) { _standHeight = _cc.height; _standCenter = _cc.center; _standRadius = _cc.radius; _standStep = _cc.stepOffset; }
        float low = Mathf.Max(crouchHeight, _standRadius * 2f + 0.05f);
        if (!prone && _prone > 0f && !CanRise(low)) prone = true;        // sigue debajo de la mesa
        IsProne = prone;
        if (prone) want = true;
        if (!want && _crouch > 0f && !CanStand()) want = true;   // techo bajo: sigue agachado
        IsCrouching = want;
        _crouch = Mathf.MoveTowards(_crouch, want ? 1f : 0f, dt / Mathf.Max(0.01f, crouchTime));
        _prone = Mathf.MoveTowards(_prone, prone ? 1f : 0f, dt / Mathf.Max(0.01f, proneTime));
        float h = Mathf.Lerp(Mathf.Lerp(_standHeight, low, _crouch), proneHeight, _prone);
        if (Mathf.Abs(h - _cc.height) < 1e-4f) return;
        _cc.stepOffset = Mathf.Lerp(_standStep, Mathf.Min(_standStep, 0.15f), _prone);
        _cc.radius = Mathf.Lerp(_standRadius, proneRadius, _prone);
        _cc.height = h;
        _cc.center = _standCenter - Vector3.up * ((_standHeight - h) / 2f);
    }

    static readonly Collider[] StandHits = new Collider[16];

    /// <summary>¿Cabe de pie? Mira el hueco entre la cabeza de ahora y la de pie (sin contarse a sí mismo ni lo que lleva agarrado).</summary>
    public bool CanStand() => CanRise(_standHeight > 0f ? _standHeight : 1.8f);

    bool CanRise(float height)
    {
        if (_cc == null) _cc = GetComponent<CharacterController>();
        if (_cc == null) return true;
        float full = _standRadius > 0f ? _standRadius : _cc.radius, r = full * 0.95f;
        float feet = _cc.center.y - _cc.height / 2f;
        float top = feet + height - full + 0.02f, now = _cc.center.y + _cc.height / 2f - _cc.radius;
        if (top - now < 1e-3f) return true;
        now = Mathf.Min(top, Mathf.Max(now, feet + r + 0.12f));   // sin tocar el suelo (tumbado, la cabeza está casi en él)
        return Free(new Vector3(_cc.center.x, now, _cc.center.z), new Vector3(_cc.center.x, top, _cc.center.z), r);
    }

    /// <summary>¿Está libre esa cápsula (local)?</summary>
    bool Free(Vector3 a, Vector3 b, float r)
    {
        int n = Physics.OverlapCapsuleNonAlloc(transform.TransformPoint(a), transform.TransformPoint(b), r, StandHits, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            var c = StandHits[i];
            if (c == null || c == _cc || c.transform.IsChildOf(transform)) continue;
            var g = c.GetComponentInParent<Grabbable>();
            if (g != null && g.IsHeld) continue;
            if (c.GetComponentInParent<MonsterAI>() != null) continue;   // con un monstruo encima no podías levantarte (playtest 7)
            return false;
        }
        return true;
    }

    /// <summary>Agachado y andando hacia un hueco en el que solo cabe tumbado (debajo de una mesa): se tumba solo.</summary>
    bool LowGapAhead()
    {
        if (!IsCrouching || _wish.sqrMagnitude < 0.01f) return false;
        var ahead = transform.InverseTransformVector(_wish.normalized * 0.5f);
        float feet = _cc.center.y - _cc.height / 2f;
        return Free(ahead + Vector3.up * (feet + 0.34f), ahead + Vector3.up * (feet + 0.44f), proneRadius)
               && !Free(ahead + Vector3.up * (feet + 0.5f), ahead + Vector3.up * (feet + crouchHeight - _standRadius), _standRadius * 0.95f);
    }

    Camera _cam;

    /// <summary>Pone el FOV en la cámara del jugador (en el CameraPivot).</summary>
    public void ApplyFov()
    {
        if (_cam == null && cameraPivot != null) _cam = cameraPivot.GetComponent<Camera>();
        if (_cam != null && !Mathf.Approximately(_cam.fieldOfView, fieldOfView + _fov)) _cam.fieldOfView = fieldOfView + _fov;
    }

    void OnValidate() => ApplyFov();

    void OnEnable()
    {
        SetCursorLocked(true);
        if (_health != null) _health.Damaged += OnDamaged;
    }

    void OnDisable() { if (_health != null) _health.Damaged -= OnDamaged; }

    /// <summary>Un golpe te gira la cabeza hacia el otro lado (el fuego, que va a gotas, casi no).</summary>
    void OnDamaged(Health h, DamageInfo d)
    {
        float k = Mathf.Clamp01(d.amount / 40f);
        if (k < 0.08f || cameraPivot == null || (d.type == DamageType.Fire && d.amount < 8f)) return;
        // De dónde viene: quien lo ha hecho (el punto del golpe suele ser el centro del propio jugador).
        Vector3 from = (d.source != null ? d.source.transform.position : d.point) - cameraPivot.position;
        from.y = 0f;
        float side = from.sqrMagnitude > 1e-4f ? Vector3.Dot(from.normalized, transform.right) : 0f;
        Kick(3f + 5f * k, -side * 7f * k);
        Shake(0.2f + 0.35f * k);
    }

    float _shake;

    /// <summary>Temblor de cámara (0-1), p. ej. por una explosión cercana.</summary>
    public void Shake(float amount) => _shake = Mathf.Max(_shake, Mathf.Clamp01(amount));

    [Header("Caídas (2026-12-22; documento: \"knock-up: te pueden tirar al suelo rebotando\")")]
    [Tooltip("Un empujón de al menos esto (m/s) te tira al suelo: explosiones cercanas, la carga del Brutus, el Boomer.")]
    public float knockDownAt = 9f;
    public float knockDownTime = 1.3f;
    float _downUntil, _downSpin;
    /// <summary>Tirado en el suelo: no anda, no golpea ni agarra; se levanta solo.</summary>
    public bool IsDown => !IsDead && Time.time < _downUntil;
    /// <summary>¿Puede actuar? (ni muerto ni tirado).</summary>
    public bool CanAct => !IsDead && !IsDown;
    public event System.Action<FirstPersonController> KnockedDown;

    public void KnockDown(float seconds)
    {
        if (IsDead) return;
        bool was = IsDown;
        _downUntil = Mathf.Max(_downUntil, Time.time + seconds);
        if (was) return;
        _downSpin = 1f;
        Shake(0.6f);
        KnockedDown?.Invoke(this);
    }

    public void Push(Vector3 impulse)
    {
        if (impulse.magnitude >= knockDownAt) KnockDown(knockDownTime);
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

        if (UiOpen) { }   // con la bolsa abierta el ratón es suyo
        else if (kb.escapeKey.wasPressedThisFrame) SetCursorLocked(false);
        else if (mouse.leftButton.wasPressedThisFrame && Cursor.lockState != CursorLockMode.Locked) SetCursorLocked(true);

        bool dead = IsDead || IsDown;   // tirado en el suelo: como muerto, pero se levanta
        bool ctrl = kb.leftCtrlKey.isPressed || kb.rightCtrlKey.isPressed;
        if (kb.cKey.wasPressedThisFrame && !ctrl) _wantProne = !_wantProne;
        if (dead || kb.spaceKey.wasPressedThisFrame || kb.leftShiftKey.wasPressedThisFrame) _wantProne = false;
        if (LowGapAhead()) _squeezeUntil = Time.time + 0.5f;
        UpdateCrouch(!dead && ctrl, Time.deltaTime, !dead && (_wantProne || Time.time < _squeezeUntil));
        float dt = Time.deltaTime;
        float load = _grabber != null ? _grabber.HeldWeight : 0f;
        Look(mouse, load, dt);

        Vector2 input = Vector2.zero;
        if (!dead)
        {
            input = new Vector2(
                (kb.dKey.isPressed ? 1f : 0f) - (kb.aKey.isPressed ? 1f : 0f),
                (kb.wKey.isPressed ? 1f : 0f) - (kb.sKey.isPressed ? 1f : 0f));
            if (input.sqrMagnitude > 1f) input.Normalize();
            if (invertMovement) input = -input;
        }
        // Correr gasta stamina; sin ella se anda. Vaciarla no castiga: solo tarda más en volver (RegenRate).
        if (!kb.leftShiftKey.isPressed) _mustRelease = false;
        else if (OutOfStamina) _mustRelease = true;
        IsRunning = !_mustRelease && !dead && !IsCrouching && kb.leftShiftKey.isPressed && input.sqrMagnitude > 0.01f && !OutOfStamina;
        if (IsRunning) SpendStamina(runCost * Time.deltaTime);
        else RegenStamina(Time.deltaTime);
        _wish = transform.right * input.x + transform.forward * input.y;
        float speed = (IsProne ? proneSpeed : IsCrouching ? crouchSpeed : IsRunning ? runSpeed : walkSpeed) * speedMultiplier * carrySpeedMultiplier * envSpeedMultiplier;
        speed *= 1f - (1f - backSpeed) * Mathf.Max(0f, -input.y) - (1f - sideSpeed) * Mathf.Abs(input.x) * (1f - Mathf.Abs(input.y));

        bool grounded = _cc.isGrounded;
        if (grounded) { _groundedAt = Time.time; if (_verticalSpeed <= 0f) _jumping = false; }
        if (kb.spaceKey.wasPressedThisFrame) _jumpAt = Time.time;

        // Deslizarse: agacharse a la carrera.
        bool ducked = ctrl && !_wasCtrl;
        _wasCtrl = ctrl;
        if (ducked && !dead && grounded && !IsSliding && !carryHeavy && slideDrag > 0f && !IsProne
            && _moveVel.magnitude > walkSpeed * 1.2f && SpendStamina(slideCost))
        {
            IsSliding = true;
            _moveVel = _moveVel.normalized * Mathf.Max(_moveVel.magnitude, runSpeed * 1.08f * speedMultiplier);
            SlideStarted?.Invoke();
        }
        if (IsSliding)
        {
            // Frena solo y casi no se puede girar; se acaba al ir despacio, al levantarse o al caer.
            float left = _moveVel.magnitude - slideDrag * dt;
            var dir = Vector3.Slerp(_moveVel.normalized, _wish.sqrMagnitude > 0.01f ? _wish.normalized : _moveVel.normalized, 1f - Mathf.Exp(-1.2f * dt));
            dir.y = 0f;
            _moveVel = dir.normalized * Mathf.Max(0f, left);
            if (dead || !IsCrouching || left <= crouchSpeed * 1.15f || Time.time - _groundedAt > 0.2f) IsSliding = false;
        }
        else _moveVel = BodyMotion.Accelerate(_moveVel, _wish * speed, grounded, load, walkSpeed, dt);

        if (grounded && _verticalSpeed < 0f) _verticalSpeed = -2f;
        if (Time.time - _jumpAt <= jumpGrace && Time.time - _groundedAt <= jumpGrace && !_jumping
            && !dead && !IsCrouching && !carryHeavy && Stamina >= jumpCost * staminaCostMultiplier)
        {
            SpendStamina(jumpCost);
            _verticalSpeed = Mathf.Sqrt(jumpHeight * -2f * gravity);
            _jumping = true;
            _jumpAt = -10f;
            Body?.Jump();
        }
        float pull = grounded ? 1f : _verticalSpeed <= 0f ? fallGravity : _jumping && !kb.spaceKey.isPressed ? shortJumpGravity : 1f;
        _verticalSpeed += gravity * pull * dt;

        Vector3 move = _moveVel * (Body != null && !IsSliding ? Body.Surge : 1f) + _push;
        if (_slip == null && !TryGetComponent(out _slip)) _slip = gameObject.AddComponent<BodySlip>();
        if (!dead) move = _slip.Steer(new Vector3(move.x, 0f, move.z), dt);   // los monstruos se rodean, no encierran
        _push = Vector3.MoveTowards(_push, Vector3.zero, pushDrag * (grounded ? 1f : 0.3f) * dt * Mathf.Max(1f, _push.magnitude));
        move.y = _verticalSpeed;

        Velocity = move;
        // Pegado al suelo al bajar escaleras y rampas (si no, baja a saltitos y no responde al salto).
        if (grounded && _verticalSpeed <= 0f) move.y -= SlopeStick(move, _cc.slopeLimit);
        var before = transform.position;
        if (_cc.enabled && (_cc.Move(move * dt) & CollisionFlags.Above) != 0 && _verticalSpeed > 0f) _verticalSpeed = 0f;   // en el techo no te quedas pegado
        Feel(transform.position - before, grounded, dead, load, dt);
        CheckFallOut(grounded);
    }

    /// <summary>
    /// Ratón: gira el cuerpo y la vista con un suavizado mínimo (no se nota como retraso, quita el temblor del sensor); con
    /// algo pesado en las manos cuesta más girarse.
    /// </summary>
    void Look(Mouse mouse, float load, float dt)
    {
        if (InputLocked && dt > 0f) _look += mouse.delta.ReadValue() * mouseSensitivity;
        else _look = Vector2.zero;
        float smooth = Mathf.Lerp(lookSmooth, heavyLookSmooth, load);
        Vector2 now = smooth > 1e-4f ? _look * (1f - Mathf.Exp(-dt / smooth)) : _look;
        _look -= now;
        transform.Rotate(0f, now.x, 0f);
        float old = _pitch;
        _pitch = Mathf.Clamp(_pitch - now.y, -85f, 85f);
        if (dt <= 0f) return;
        _yawRate = Mathf.Clamp(now.x / dt, -900f, 900f);
        _pitchRate = Mathf.Clamp((old - _pitch) / dt, -900f, 900f);
    }

    /// <summary>Lo que ha pasado de verdad al moverse ('moved') → cuerpo (<see cref="BodyMotion"/>) → cámara.</summary>
    void Feel(Vector3 moved, bool wasGrounded, bool dead, float load, float dt)
    {
        if (Body == null || cameraPivot == null || dt <= 0f) return;
        bool grounded = _cc.isGrounded;
        var flat = new Vector3(moved.x, 0f, moved.z);
        float dist = flat.magnitude;

        // Un escalón (sube o baja más de lo que daría una rampa): los ojos no pegan un salto.
        if (grounded && wasGrounded && Mathf.Abs(moved.y) > dist * 1.2f + 0.03f) Body.StepUp(moved.y);
        if (dist > 1e-4f && grounded) _slope = Mathf.Lerp(_slope, Mathf.Clamp(moved.y / dist, -1f, 1f), 1f - Mathf.Exp(-8f * dt));

        // Aterrizar: las piernas absorben y se pierde algo de carrera.
        if (!grounded) { _fallSpeed = Mathf.Max(_fallSpeed, -_verticalSpeed); _onGround = false; }
        else if (!_onGround)
        {
            _onGround = true;
            if (_fallSpeed > 3.5f)   // bajar un bordillo no cuenta
            {
                _moveVel *= Body.Land(_fallSpeed);
                Landed?.Invoke(_fallSpeed);
            }
            _fallSpeed = 0f;
        }

        Body.walkSpeed = walkSpeed;
        Body.runSpeed = runSpeed;
        Body.Tick(dt, new BodyMotion.Sense
        {
            velocity = flat / dt,
            right = transform.right,
            forward = transform.forward,
            walk = dead ? 0f : Mathf.Min(dist / dt, _moveVel.magnitude),   // contra una pared no se dan pasos; empujado, tampoco
            verticalSpeed = _verticalSpeed,
            grounded = grounded,
            sliding = IsSliding,
            crouch = _crouch,
            prone = _prone,
            load = load,
            tired = 1f - Stamina / Mathf.Max(1f, maxStamina),
            yawRate = _yawRate,
            pitchRate = _pitchRate,
            slope = _slope,
            eyeDrop = CrouchDrop,
        });

        // Correr abre la vista (según lo que corres de verdad, no según la tecla).
        float fast = Mathf.InverseLerp(walkSpeed * 1.05f, runSpeed, _moveVel.magnitude);
        _fov = Mathf.Lerp(_fov, runFov * fast * cameraMotion, 1f - Mathf.Exp(-dt * 5f));
        ApplyFov();

        // Muerto o tirado: la cámara cae al suelo y se ladea.
        _deadBlend = Mathf.MoveTowards(_deadBlend, dead ? 1f : 0f, dt * (IsDown ? 5f : 2.5f));
        _downSpin = Mathf.MoveTowards(_downSpin, 0f, dt * 1.4f);
        _shake = Mathf.MoveTowards(_shake, 0f, dt * 1.8f);
        float sx = (Mathf.PerlinNoise(Time.time * 25f, 0f) - 0.5f) * 6f * _shake * _shake;
        float sy = (Mathf.PerlinNoise(0f, Time.time * 25f) - 0.5f) * 6f * _shake * _shake;
        float k = cameraMotion * (1f - _deadBlend);
        Vector3 tilt = Body.HeadEuler * k;
        cameraPivot.localRotation = Quaternion.Euler(
            Mathf.Clamp(_pitch + tilt.x, -89f, 89f) + sx + 40f * _downSpin * Mathf.Sin(_downSpin * 9f),
            sy + tilt.y,
            tilt.z + 35f * _deadBlend + 70f * _downSpin * _downSpin);
        var eye = _pivotHeight + Vector3.down * Body.EyeDrop + Body.HeadPosition * k;
        // Nunca por debajo del suelo ni metida en lo que haya encima (una mesa). Solo si hay algo: al agacharse, la cabeza
        // baja con su muelle, algo por detrás del cuerpo; recortarla siempre la dejaba a velocidad fija.
        float feet = _cc.center.y - _cc.height * 0.5f, top = feet + _cc.height - 0.1f;
        if (eye.y > top && !Free(new Vector3(eye.x, top, eye.z), new Vector3(eye.x, eye.y + 0.02f, eye.z), 0.09f)) eye.y = top;
        eye.y = Mathf.Max(eye.y, feet + 0.18f);
        cameraPivot.localPosition = Vector3.Lerp(eye, new Vector3(_pivotHeight.x, 0.3f, _pivotHeight.z), _deadBlend);
    }

    /// <summary>Contra una pared se pierde la carrera que iba hacia ella (si no, al soltarse saldría disparado) y se nota el golpe.</summary>
    void OnControllerColliderHit(ControllerColliderHit hit)
    {
        if (Mathf.Abs(hit.normal.y) > 0.5f || Mathf.Abs(hit.moveDirection.y) > 0.5f) return;   // suelo, techo o el canto de un escalón al pisarlo
        var rb = hit.collider.attachedRigidbody;
        if (rb != null && (!rb.isKinematic || hit.collider.GetComponentInParent<SwingDoor>() != null)) return;   // lo que se empuja (BodyPusher)
        var n = new Vector3(hit.normal.x, 0f, hit.normal.z);
        if (n.sqrMagnitude < 1e-4f) return;
        n.Normalize();
        float into = -Vector3.Dot(_moveVel, n);
        if (into <= 0f) return;
        _moveVel += n * into;
        if (into > 2.4f) Body?.Bump(transform.InverseTransformDirection(-n), into);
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

    /// <summary>Hay una pantalla abierta que usa el ratón (<see cref="BagScreen"/>): un clic no lo vuelve a capturar.</summary>
    public static bool UiOpen;

    public static void SetCursorLocked(bool locked)
    {
        Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !locked;
    }

    /// <summary>Barra de stamina encima de la barra de objetos (solo si no está llena). El color dice lo rápido que se recarga: roja lento, verde rápido.</summary>
    void OnGUI()
    {
        if (!InputLocked || IsDead || Stamina >= maxStamina - 0.01f) return;
        float w = 260f * Ui.S, x = (Screen.width - w) * 0.5f, y = Screen.height - 118f * Ui.S;
        var old = GUI.color;
        GUI.color = new Color(0f, 0f, 0f, 0.6f);
        GUI.DrawTexture(new Rect(x - 1f, y - 1f, w + 2f, 8f), Texture2D.whiteTexture);
        float fill = Stamina / maxStamina;
        var low = new Color(0.85f, 0.25f, 0.15f, 0.9f);
        var mid = new Color(0.88f, 0.8f, 0.3f, 0.9f);
        var high = new Color(0.45f, 0.85f, 0.4f, 0.9f);
        GUI.color = fill < 0.5f ? Color.Lerp(low, mid, fill * 2f) : Color.Lerp(mid, high, fill * 2f - 1f);
        GUI.DrawTexture(new Rect(x, y, w * fill, 6f), Texture2D.whiteTexture);
        GUI.color = old;
    }
}
