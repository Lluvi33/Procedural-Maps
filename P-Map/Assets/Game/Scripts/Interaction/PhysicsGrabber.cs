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

    [Header("Lanzar")]
    public float throwSpeed = 10f;

    public Grabbable Held { get; private set; }
    public Grabbable LookingAt { get; private set; }
    /// <summary>Por qué se soltó lo último (registro: distinguir soltarlo de que se atasque).</summary>
    public string LastRelease { get; private set; } = "-";
    public Transform Owner => owner != null ? owner : transform.root;

    Vector3 _localAnchor;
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
        var rb = g.Body;
        _localAnchor = rb.transform.InverseTransformPoint(point);
        _distance = Mathf.Clamp(distance, minHoldDistance, reach);
        _hadGravity = rb.useGravity;
        _oldAngularDamping = rb.angularDamping;
        rb.useGravity = false;
        rb.angularDamping = 5f;
    }

    public void Release()
    {
        var g = Held;
        if (g == null) return;
        Held = null;
        g.HeldBy = null;
        var rb = g.Body;
        if (rb != null)
        {
            rb.useGravity = _hadGravity;
            rb.angularDamping = _oldAngularDamping;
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
        if (delta.magnitude > breakDistance) { LastRelease = $"SE ATASCA (a {delta.magnitude:0.0} m de la mano)"; Release(); return; }
        float k = Mathf.Clamp(comfortableMass / (g.handlingMass > 0f ? g.handlingMass : rb.mass), 0.15f, 1f);
        Vector3 wanted = Vector3.ClampMagnitude(delta * followStrength * k, maxFollowSpeed * k);
        rb.linearVelocity = Vector3.Lerp(rb.linearVelocity, wanted, 1f - Mathf.Exp(-20f * Time.fixedDeltaTime));
        // Lo pesado cuelga: algo de gravedad residual.
        if (k < 1f) rb.AddForce(Physics.gravity * (1f - k) * 0.5f, ForceMode.Acceleration);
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
        var r = new Rect(Screen.width * 0.5f - 300f, Screen.height * 0.5f + 42f, 600f, 22f);
        _style.normal.textColor = Color.black;
        GUI.Label(new Rect(r.x + 1, r.y + 1, r.width, r.height), text, _style);
        _style.normal.textColor = new Color(0.85f, 0.85f, 0.85f);
        GUI.Label(r, text, _style);
    }
}
