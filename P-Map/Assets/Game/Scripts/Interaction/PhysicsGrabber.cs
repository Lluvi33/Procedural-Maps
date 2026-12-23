using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// En la cámara del jugador. Agarre físico al estilo R.E.P.O.:
/// mantén F ('holdToGrab' s) sobre un Grabbable para sujetarlo delante (choca con todo, pesa según su masa),
/// rueda del ratón para acercarlo/alejarlo, clic izquierdo para lanzarlo, suelta la F para dejarlo caer.
/// Un toque corto de F es solo para usar o coger (Interactor): si lo que miras se usa con F, o esa pulsación ya ha abierto o
/// cogido algo, no se agarra nada.
/// </summary>
public class PhysicsGrabber : MonoBehaviour
{
    public float reach = 2.5f;
    [Tooltip("Raíz del jugador (sus colliders no cuentan). Vacío = la raíz de la jerarquía.")]
    public Transform owner;

    [Header("Sujetar")]
    [Tooltip("Segundos manteniendo F para agarrar (así un toque nunca agarra).")]
    public float holdToGrab = 0.2f;
    public float minHoldDistance = 0.9f;
    [Tooltip("Rapidez con la que el objeto va al punto de agarre.")]
    public float followStrength = 12f;
    public float maxFollowSpeed = 10f;
    [Tooltip("Hasta esta masa se mueve con soltura; más pesado va más lento.")]
    public float comfortableMass = 5f;
    [Tooltip("Masa máxima que se puede levantar.")]
    public float maxMass = 60f;
    [Tooltip("Si se aleja más de esto del punto de agarre (atascado), se suelta.")]
    public float breakDistance = 1.6f;
    [Tooltip("...y sigue así estos segundos (un roce con una esquina no lo suelta).")]
    public float breakTime = 0.8f;
    float _far;
    bool _ghost;

    [Header("Lanzar")]
    public float throwSpeed = 10f;

    public Grabbable Held { get; private set; }
    public Grabbable LookingAt { get; private set; }
    /// <summary>Lo que pesa en las manos lo que llevas (0 nada o ligero, 1 ≥ 'heavyMass'): el cuerpo lo nota (FirstPersonController).</summary>
    public float HeldWeight => Held == null || Held.Body == null ? 0f : Mathf.InverseLerp(comfortableMass, heavyMass, Held.Body.mass);
    [Tooltip("Desde esta masa (kg) llevarlo se nota del todo: cuesta girarse, arrancar y frenar.")]
    public float heavyMass = 35f;
    RigidbodyInterpolation _oldInterpolation;
    /// <summary>Por qué se soltó lo último (registro: distinguir soltarlo de que se atasque).</summary>
    public string LastRelease { get; private set; } = "-";
    public Transform Owner => owner != null ? owner : transform.root;

    Vector3 _localAnchor;
    FirstPersonController _walker;
    float _distance;
    bool _hadGravity;
    float _oldAngularDamping;
    GUIStyle _style;
    Interactor _user;
    Grabbable _pressed;   // sobre qué se empezó a pulsar la F
    float _pressTime;

    void Awake() => _user = GetComponent<Interactor>();

    void Update()
    {
        var mouse = Mouse.current;
        var kb = Keyboard.current;
        var player = Owner.GetComponent<FirstPersonController>();
        bool can = mouse != null && kb != null && FirstPersonController.InputLocked && (player == null || player.CanAct);

        LookingAt = null;
        RaycastHit hit = default;
        if (Held == null && Interactor.Nearest(transform.position, transform.forward, reach, Owner, out hit))
        {
            var g = hit.collider.GetComponentInParent<Grabbable>();
            bool usesF = _user != null && (_user.Current != null || _user.PressUsed);
            if (g != null && CanGrab(g) && !usesF) LookingAt = g;
        }
        if (!can || LookingAt == null || !kb.fKey.isPressed) _pressed = null;
        else if (kb.fKey.wasPressedThisFrame) { _pressed = LookingAt; _pressTime = 0f; }
        else if (_pressed == LookingAt && (_pressTime += Time.deltaTime) >= holdToGrab)
        {
            _pressed = null;
            Grab(LookingAt, hit.point, hit.distance);
        }

        if (Held == null) return;
        if (!can || !kb.fKey.isPressed) { LastRelease = can ? "suelta la F" : "no puede sujetarlo (muerto, tirado o ratón libre)"; Release(); return; }
        if (mouse.leftButton.wasPressedThisFrame) { Throw(); return; }
        float scroll = mouse.scroll.ReadValue().y;
        if (Mathf.Abs(scroll) > 0.01f) _distance = Mathf.Clamp(_distance + Mathf.Sign(scroll) * 0.15f, minHoldDistance, reach);
    }

    bool CanGrab(Grabbable g) =>
        g.canGrab && !g.IsHeld && !g.Body.isKinematic && g.Body.mass <= maxMass;

    public void Grab(Grabbable g, Vector3 point, float distance)
    {
        if (g == null || !CanGrab(g)) return;
        Held = g;
        g.HeldBy = this;
        _walker = Owner.GetComponent<FirstPersonController>();
        _far = 0f;
        var rb = g.Body;
        _localAnchor = rb.transform.InverseTransformPoint(point);
        _distance = Mathf.Clamp(distance, minHoldDistance, reach);
        _hadGravity = rb.useGravity;
        _oldAngularDamping = rb.angularDamping;
        rb.useGravity = false;
        rb.angularDamping = 5f;
        // La física va a 50 Hz y la cámara a los FPS de la pantalla: sin interpolar, lo que llevas tiembla al andar.
        _oldInterpolation = rb.interpolation;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
    }

    public void Release()
    {
        var g = Held;
        if (g == null) return;
        Held = null;
        g.HeldBy = null;
        var rb = g.Body;
        Ghost(rb, false);
        if (rb != null)
        {
            rb.useGravity = _hadGravity;
            rb.angularDamping = _oldAngularDamping;
            rb.interpolation = _oldInterpolation;
        }
        g.NotifyReleased();
    }

    public void Throw()
    {
        var g = Held;
        if (g == null) return;
        LastRelease = "lo lanza";
        Release();
        float k = Mathf.Clamp(comfortableMass / g.Body.mass, 0.15f, 1f);
        g.Body.linearVelocity = transform.forward * throwSpeed * k + Vector3.up * 1f;
        g.MarkThrown(Owner);
    }

    void FixedUpdate()
    {
        var g = Held;
        if (g == null) return;
        var rb = g.Body;
        if (rb == null || rb.isKinematic) { Release(); return; }
        Vector3 target = transform.position + transform.forward * _distance;
        Vector3 anchor = rb.transform.TransformPoint(_localAnchor);
        Vector3 delta = target - anchor;
        // Enganchado en algo: tira un poco hacia arriba para sacarlo y solo se suelta si no hay manera.
        _far = delta.magnitude > breakDistance ? _far + Time.fixedDeltaTime : 0f;
        // El objeto del encargo no se queda en el marco de una puerta o en un peldaño: si tu mano está a la vista, pasa (playtest 11).
        if (g.handlingMass > 0f)
        {
            if (!_ghost && (_far > 0.25f || delta.magnitude > breakDistance * 1.6f) && HandInView(target, rb)) Ghost(rb, true);
            else if (_ghost && (delta.magnitude < 0.35f || !HandInView(target, rb))) Ghost(rb, false);
            if (_ghost) { rb.linearVelocity = Vector3.ClampMagnitude(delta * 12f, 12f) + (_walker != null ? _walker.Velocity : Vector3.zero); return; }
        }
        if (_far > breakTime || delta.magnitude > breakDistance * 2.2f) { LastRelease = $"SE ATASCA (a {delta.magnitude:0.0} m de la mano)"; Release(); return; }
        float k = Mathf.Clamp(comfortableMass / (g.handlingMass > 0f ? g.handlingMass : rb.mass), 0.15f, 1f);
        Vector3 wanted = Vector3.ClampMagnitude(delta * followStrength * k, maxFollowSpeed * k);
        // El objeto del encargo va contigo (2026-12-23: al poder correr con él, se quedaba atrás, chocaba con tu cuerpo y te frenaba).
        if (g.handlingMass > 0f && _walker != null) wanted += new Vector3(_walker.Velocity.x, 0f, _walker.Velocity.z);
        if (_far > 0.15f) wanted += Vector3.up * 1.5f;
        rb.linearVelocity = Vector3.Lerp(rb.linearVelocity, wanted, 1f - Mathf.Exp(-20f * Time.fixedDeltaTime));
        // Lo pesado cuelga: algo de gravedad residual.
        if (k < 1f) rb.AddForce(Physics.gravity * (1f - k) * 0.5f, ForceMode.Acceleration);
    }

    void Ghost(Rigidbody rb, bool on)
    {
        if (_ghost == on) return;
        _ghost = on;
        if (rb != null) rb.detectCollisions = !on;
        if (on) _far = 0f;
    }

    /// <summary>¿Hay sitio libre entre la cámara y el punto donde lo llevas?</summary>
    bool HandInView(Vector3 target, Rigidbody held)
    {
        var d = target - transform.position;
        foreach (var h in Physics.SphereCastAll(transform.position, 0.2f, d.normalized, d.magnitude, ~0, QueryTriggerInteraction.Ignore))
            if (h.collider.attachedRigidbody != held && !h.collider.transform.IsChildOf(Owner)) return false;
        return true;
    }

    void OnDisable() => Release();

    void OnGUI()
    {
        if (!FirstPersonController.InputLocked) return;
        string text = Held != null ? "[Clic izq.] Lanzar · [Rueda] Acercar/alejar · Suelta [F] para dejarlo"
                    : LookingAt != null ? "Mantén [F] para agarrar" : null;
        if (text == null) return;
        if (_style == null)
        {
            _style = new GUIStyle(GUI.skin.label) { fontSize = 14, alignment = TextAnchor.MiddleCenter };
        }
        _style.fontSize = Ui.Font(13f);
        var r = new Rect(0f, Screen.height * 0.5f + 40f * Ui.S, Screen.width, 22f * Ui.S);
        _style.normal.textColor = Color.black;
        GUI.Label(new Rect(r.x + 1, r.y + 1, r.width, r.height), text, _style);
        _style.normal.textColor = new Color(0.85f, 0.85f, 0.85f);
        GUI.Label(r, text, _style);
    }
}
