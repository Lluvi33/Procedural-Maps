using ProcGen;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// La mano derecha, que lleva la antorcha (hija de la cámara). Mueve el <see cref="TorchItem"/> que sujeta:
/// mantén clic derecho para alzarla (contra una pared o el suelo cercano dibuja: <see cref="TorchMarker"/>), Q lanzarla, G soltarla, R guardarla/sacarla (guardada se apaga).
/// (La mano izquierda lleva la espada, clic izquierdo; E lanza hechizos; F usa y agarra.)
/// El encendido de otras antorchas lo hace el fuego de la propia antorcha (Flammable): basta con acercarla.
/// Se retira sola si va a atravesar una pared. Al morir, la antorcha cae al suelo.
/// </summary>
public class HandTorch : MonoBehaviour
{
    [Tooltip("Antorcha con la que empieza el jugador (hija de esta mano en la escena).")]
    public TorchItem startingTorch;
    public bool startLit = true;
    [Tooltip("Al generarse un mapa nuevo, recupera su antorcha encendida (para pruebas).")]
    public bool recoverOnNewMap = true;

    [Header("Posición en pantalla (espacio de la cámara)")]
    public Vector3 restPosition = new Vector3(0.40f, -0.74f, 0.62f);
    public Vector3 restEuler = new Vector3(18f, 0f, 10f);
    public Vector3 raisedPosition = new Vector3(0.18f, -0.46f, 0.88f);
    public Vector3 raisedEuler = new Vector3(42f, 0f, 6f);
    public float raiseSpeed = 6f;
    public float bobAmount = 0.015f;

    [Header("Lanzar y soltar")]
    public float throwSpeed = 9f;
    public float dropSpeed = 1f;

    [Header("Paredes")]
    [Tooltip("Radio de la comprobación para que no atraviese paredes.")]
    public float wallProbeRadius = 0.06f;

    /// <summary>La antorcha de este jugador (en la mano o guardada). Null si la ha soltado.</summary>
    public TorchItem Current { get; private set; }
    public bool IsHolding => Current != null && Current.CurrentState == TorchItem.State.Held;
    public bool IsStored => Current != null && Current.CurrentState == TorchItem.State.Stored;
    /// <summary>Se mantiene el clic derecho para alzarla (lo usa <see cref="TorchMarker"/>: alzada contra algo, dibuja).</summary>
    public bool RaiseHeld { get; private set; }

    /// <summary>La última antorcha que tuvo (para recuperarla en un mapa nuevo).</summary>
    TorchItem _owned;
    public TorchItem Owned => _owned;
    static readonly RaycastHit[] Hits = new RaycastHit[16];
    float _raise;
    Vector3 _lastPos;
    bool _hasLastPos;
    Health _health;
    PhysicsGrabber _grabber;
    MapBuilder _builder;

    void Awake()
    {
        _health = GetComponentInParent<Health>();
        _grabber = GetComponentInParent<PhysicsGrabber>();
        if (_grabber == null && transform.parent != null) _grabber = transform.parent.GetComponent<PhysicsGrabber>();
        if (startingTorch != null) Equip(startingTorch, startLit);
        transform.localPosition = restPosition;
        transform.localRotation = Quaternion.Euler(restEuler);
    }

    void OnEnable()
    {
        if (_health != null) _health.Died += OnDied;
        _builder = FindFirstObjectByType<MapBuilder>();
        if (_builder != null) _builder.Generated += OnNewMap;
    }

    void OnDisable()
    {
        if (_health != null) _health.Died -= OnDied;
        if (_builder != null) _builder.Generated -= OnNewMap;
    }

    void OnDied(Health h, DamageInfo d) { if (IsHolding) Drop(); }

    void OnNewMap(MapBuilder b)
    {
        if (!recoverOnNewMap || _owned == null) return;
        if (_owned.Holder != null && _owned.Holder != this) return;   // la tiene otro jugador
        Equip(_owned, true);
    }

    /// <summary>Coge una antorcha. Si ya llevaba una en la mano, la suelta; si tenía una guardada, la deja caer.</summary>
    public void Equip(TorchItem t, bool lit = false)
    {
        if (t == null) return;
        if (Current != null && Current != t)
        {
            if (IsStored) Release(Current, Vector3.zero);
            else Drop();
        }
        bool wasLit = t.IsLit;
        t.SetHeld(this);
        if (lit && !wasLit) t.Fire.SetBurning(true, true);
        Current = t;
        _owned = t;
    }

    public void Throw()
    {
        if (!IsHolding) return;
        var cam = transform.parent != null ? transform.parent : transform;
        var player = GetComponentInParent<FirstPersonController>();
        Vector3 v = cam.forward * throwSpeed + Vector3.up * 1.5f + (player != null ? player.Velocity : Vector3.zero);
        Vector3 spin = cam.right * 8f;
        Release(Current, v, spin);
    }

    public void Drop()
    {
        if (!IsHolding) return;
        var cam = transform.parent != null ? transform.parent : transform;
        Release(Current, cam.forward * dropSpeed);
    }

    /// <summary>Guarda la antorcha (se apaga) o la saca (apagada: hay que volver a encenderla en un fuego).</summary>
    public void ToggleStore()
    {
        if (Current == null) return;
        if (IsHolding) Current.SetStored(this);
        else if (IsStored) Current.SetHeld(this);
    }

    void Release(TorchItem t, Vector3 velocity, Vector3 spin = default)
    {
        // Que no aparezca dentro de una pared: se suelta desde la posición ya corregida por AvoidWalls.
        t.Release(velocity, spin, transform.root);
        if (Current == t) Current = null;
    }

    void Update()
    {
        var kb = Keyboard.current;
        var mouse = Mouse.current;
        bool alive = _health == null || !_health.IsDead;
        bool input = alive && FirstPersonController.InputLocked && kb != null;
        if (input)
        {
            if (kb.qKey.wasPressedThisFrame) Throw();
            else if (kb.gKey.wasPressedThisFrame) Drop();
            else if (kb.rKey.wasPressedThisFrame) ToggleStore();
        }

        bool grabbing = _grabber != null && _grabber.Held != null;
        bool hold = input && !grabbing && mouse != null && mouse.rightButton.isPressed;
        RaiseHeld = hold;
        _raise = Mathf.MoveTowards(_raise, hold ? 1f : 0f, Time.deltaTime * raiseSpeed);
        float k = Mathf.SmoothStep(0f, 1f, _raise);

        // Balanceo suave al andar.
        var parent = transform.parent;
        float speed = 0f;
        if (parent != null)
        {
            if (_hasLastPos) speed = (parent.position - _lastPos).magnitude / Mathf.Max(Time.deltaTime, 1e-4f);
            _lastPos = parent.position;
            _hasLastPos = true;
        }
        float bob = Mathf.Sin(Time.time * 9f) * bobAmount * Mathf.Clamp01(speed / 4f);

        transform.localPosition = Vector3.Lerp(restPosition, raisedPosition, k) + new Vector3(0f, bob, 0f);
        transform.localRotation = Quaternion.Slerp(Quaternion.Euler(restEuler), Quaternion.Euler(raisedEuler), k);
        AvoidWalls(parent);
    }

    /// <summary>Si entre la cámara y el fuego hay una pared, retira la mano hacia la cámara.</summary>
    void AvoidWalls(Transform cam)
    {
        if (cam == null || !IsHolding) return;
        Vector3 from = cam.position, to = Current.Fire.FirePosition;
        Vector3 dir = to - from;
        float dist = dir.magnitude;
        if (dist < 1e-3f) return;
        dir /= dist;
        int n = Physics.SphereCastNonAlloc(from, wallProbeRadius, dir, Hits, dist + wallProbeRadius, ~0, QueryTriggerInteraction.Ignore);
        float nearest = float.MaxValue;
        for (int i = 0; i < n; i++)
        {
            var h = Hits[i];
            if (h.collider.transform.IsChildOf(transform.root)) continue;           // el propio jugador
            var rb = h.collider.attachedRigidbody;
            if (rb != null && !rb.isKinematic) continue;                             // objetos sueltos: se apartan solos
            if (h.distance > 0f && h.distance < nearest) nearest = h.distance;
        }
        if (nearest < float.MaxValue)
            transform.position -= dir * (dist + wallProbeRadius - nearest);
    }
}
