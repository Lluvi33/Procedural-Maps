using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Controlador en primera persona sencillo (Input System).
/// WASD mover · Shift correr · Espacio saltar · ratón mirar · Esc soltar el ratón · clic para volver a capturarlo.
/// Se puede empujar (explosiones, golpes) y, si tiene Health y muere, deja de moverse y cae al suelo.
/// </summary>
[RequireComponent(typeof(CharacterController))]
public class FirstPersonController : MonoBehaviour, IPushable
{
    public Transform cameraPivot;
    public float walkSpeed = 4f;
    public float runSpeed = 7f;
    public float jumpHeight = 1.1f;
    public float gravity = -20f;
    public float mouseSensitivity = 0.1f;
    [Tooltip("Cuánto frena un empujón en el suelo (por segundo).")]
    public float pushDrag = 6f;
    [Tooltip("Si cae esto por debajo del último suelo que pisó, se le devuelve allí (se ha salido del mapa).")]
    public float rescueDrop = 25f;
    [Tooltip("Campo de visión vertical de la cámara (grados). 75 vertical ≈ 106 horizontal en 16:9. Se puede cambiar en Play.")]
    [Range(40f, 120f)] public float fieldOfView = 75f;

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
        ApplyFov();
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
            cameraPivot.localPosition = Vector3.Lerp(_pivotHeight, new Vector3(_pivotHeight.x, 0.3f, _pivotHeight.z), _deadBlend);
        }

        Vector2 input = Vector2.zero;
        if (!dead)
        {
            input = new Vector2(
                (kb.dKey.isPressed ? 1f : 0f) - (kb.aKey.isPressed ? 1f : 0f),
                (kb.wKey.isPressed ? 1f : 0f) - (kb.sKey.isPressed ? 1f : 0f));
            if (input.sqrMagnitude > 1f) input.Normalize();
        }
        float speed = kb.leftShiftKey.isPressed ? runSpeed : walkSpeed;
        Vector3 move = (transform.right * input.x + transform.forward * input.y) * speed;

        bool grounded = _cc.isGrounded;
        if (grounded)
        {
            if (_verticalSpeed < 0f) _verticalSpeed = -2f;
            if (!dead && kb.spaceKey.wasPressedThisFrame) _verticalSpeed = Mathf.Sqrt(jumpHeight * -2f * gravity);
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
}
