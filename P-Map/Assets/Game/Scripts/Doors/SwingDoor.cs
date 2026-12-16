using System;
using UnityEngine;

/// <summary>
/// Puerta batiente en un hueco de 2 × 2,5 m. Con E se abre hacia el lado contrario a ti, o se cierra (a motor).
/// También con físicas: al empujarla andando, al golpearla (objetos lanzados, espada: <see cref="Hit"/>) o con una explosión
/// gira libre con su inercia, frena por rozamiento y rebota un poco en los topes (±openAngle).
/// Se para si algo se lo impide (un jugador, un brasero...) y aparta los objetos sueltos.
/// Online: el estado es ángulo + velocidad angular → lo decide el host. Sustituye <see cref="SetTargetRequest"/> y
/// <see cref="HitRequest"/> por peticiones al host y aplica <see cref="SetTarget"/> / <see cref="ApplyHit"/> en todos.
/// <see cref="Id"/> = índice de la conexión (estable).
/// </summary>
public class SwingDoor : MonoBehaviour, IInteractable, IPushable
{
    /// <summary>Qué pasa al pedir abrir o cerrar. Por defecto: se aplica en local.</summary>
    public static Func<SwingDoor, float, float, bool> SetTargetRequest = (d, angle, speed) => { d.SetTarget(angle, speed); return true; };
    /// <summary>Qué pasa al golpearla o empujarla (punto, impulso en N·s). Por defecto: se aplica en local.</summary>
    public static Func<SwingDoor, Vector3, Vector3, bool> HitRequest = (d, point, impulse) => { d.ApplyHit(point, impulse); return true; };

    [Tooltip("Bisagra: gira en Y. La hoja es hija suya, hacia +X.")]
    public Transform hinge;
    public Rigidbody hingeBody;
    [Tooltip("Collider de la hoja, hija directa de la bisagra (para saber qué ocupa al girar).")]
    public BoxCollider leaf;
    public float openAngle = 90f;
    [Tooltip("Grados por segundo.")]
    public float speed = 160f;
    [Tooltip("Empuje mínimo de una explosión para abrirla.")]
    public float blastImpulse = 2f;

    [Header("Física")]
    [Tooltip("Masa de la hoja (kg): cuánto cuesta moverla de un golpe.")]
    public float mass = 35f;
    [Tooltip("Frenado proporcional a la velocidad (por segundo).")]
    public float damping = 1.6f;
    [Tooltip("Rozamiento de la bisagra (grados/s²).")]
    public float friction = 40f;
    [Tooltip("Rebote al llegar al tope (0-1).")]
    public float bounce = 0.25f;
    [Tooltip("Al empujarla andando, gira para que la hoja vaya a esta fracción de tu velocidad (algo más: sigue sola un poco).")]
    public float pushFollow = 1.25f;
    [Tooltip("Una explosión empuja la puerta esto más que a un objeto (la hoja es grande).")]
    public float blastScale = 150f;

    [Tooltip("Relleno sobre el marco (inactivo): se activa donde no hay pared encima del hueco (unión de dos pasillos).")]
    public Transform header;
    public float headerBottom = ProcGen.DoorSize.Height + 0.08f;

    public int Id { get; set; } = -1;

    /// <summary>Activa y estira el relleno hasta el techo si hace falta (si no, una puerta cerrada dejaría un hueco encima).</summary>
    public void FitHeader(bool needed, float ceiling)
    {
        if (header == null) return;
        header.gameObject.SetActive(needed);
        if (needed) DoorFitting.FitBox(header, headerBottom, ceiling);
    }
    public float Angle { get; private set; }
    public float TargetAngle { get; private set; }
    /// <summary>Velocidad angular (grados/s) cuando gira libre (tras un golpe o un empujón).</summary>
    public float AngularSpeed { get; private set; }
    /// <summary>True = gira libre por física; false = va a motor hacia <see cref="TargetAngle"/> (F).</summary>
    public bool Free { get; private set; }
    public bool IsOpen => Free ? Mathf.Abs(Angle) > 5f : Mathf.Abs(TargetAngle) > 1f;
    /// <summary>Último paso frenado por un obstáculo.</summary>
    public bool Blocked { get; private set; }

    float _speed;
    static readonly Collider[] Overlap = new Collider[16];

    // ---- IInteractable
    public string GetPrompt(Interactor who) => IsOpen ? "Cerrar puerta" : "Abrir puerta";
    public bool CanInteract(Interactor who) => true;
    public void Interact(Interactor who) => Toggle(who.Owner.position);

    /// <summary>Abre alejándose de 'from' o, si está abierta, la cierra.</summary>
    public void Toggle(Vector3 from)
    {
        if (IsOpen) SetTargetRequest(this, 0f, speed);
        else SetTargetRequest(this, OpenSignAwayFrom(from) * openAngle, speed);
    }

    /// <summary>Girar +θ en Y mueve la hoja hacia -Z: si 'from' está en +Z, abre con +θ.</summary>
    public float OpenSignAwayFrom(Vector3 from) =>
        Vector3.Dot(from - transform.position, transform.forward) >= 0f ? 1f : -1f;

    public void SetTarget(float angle, float degPerSecond)
    {
        TargetAngle = Mathf.Clamp(angle, -openAngle, openAngle);
        _speed = degPerSecond;
        Free = false;
        AngularSpeed = 0f;
    }

    /// <summary>Explosión (IPushable): golpe en el centro de la hoja.</summary>
    public void Push(Vector3 impulse)
    {
        if (impulse.magnitude < blastImpulse) return;
        Hit(LeafCenter, impulse * blastScale);
    }

    /// <summary>Golpe o empujón en 'point' con 'impulse' (N·s): objetos lanzados, espadazos, patadas... Pasa por <see cref="HitRequest"/>.</summary>
    public bool Hit(Vector3 point, Vector3 impulse) => HitRequest(this, point, impulse);

    /// <summary>Aplica un golpe: cambia la velocidad angular según el par que hace en la bisagra (ΔL = r × J).</summary>
    public void ApplyHit(Vector3 point, Vector3 impulse)
    {
        float dw = (Vector3.Cross(point - hinge.position, impulse).y / Inertia) * Mathf.Rad2Deg;
        if (Mathf.Abs(dw) < 1f) return;
        GoFree();
        AngularSpeed += dw;
    }

    /// <summary>
    /// Alguien la empuja andando en 'point' a velocidad 'velocity': gira lo justo para que la hoja vaya algo más rápida que él
    /// (no le frena) y sigue un poco por inercia.
    /// </summary>
    public void PushBy(Vector3 point, Vector3 velocity)
    {
        velocity.y = 0f;
        Vector3 r = point - hinge.position;
        r.y = 0f;
        float rm = r.magnitude;
        if (rm < 0.15f || velocity.sqrMagnitude < 0.04f) return;
        // Velocidad de un punto de la hoja al girar ω (rad/s) en Y: ω × r = ω·(r.z, 0, -r.x).
        Vector3 tangent = new Vector3(r.z, 0f, -r.x) / rm;
        float along = Vector3.Dot(velocity, tangent);
        if (Mathf.Abs(along) < 0.1f) return;
        float want = along * pushFollow / rm * Mathf.Rad2Deg;
        float now = Free ? AngularSpeed : 0f;
        if (Mathf.Sign(want) == Mathf.Sign(now) && Mathf.Abs(now) >= Mathf.Abs(want)) return;   // ya va más rápida
        Hit(point, tangent * ((want - now) * Mathf.Deg2Rad * Inertia / rm));
    }

    /// <summary>Momento de inercia de una hoja que gira por un canto: m·L²/3.</summary>
    float Inertia => mass * LeafWidth * LeafWidth / 3f;
    float LeafWidth => leaf != null ? leaf.size.x * leaf.transform.lossyScale.x : ProcGen.DoorSize.Width - 0.1f;
    Vector3 LeafCenter => leaf != null ? leaf.transform.TransformPoint(leaf.center) : hinge.position;

    void GoFree()
    {
        if (!Free) AngularSpeed = 0f;
        Free = true;
        TargetAngle = Angle;
    }

    void Awake()
    {
        // Los golpes de objetos llegan al cuerpo de la bisagra.
        if (hingeBody != null && hingeBody.GetComponent<SwingDoorContact>() == null)
            hingeBody.gameObject.AddComponent<SwingDoorContact>().door = this;
    }

    void FixedUpdate() => Step(Time.fixedDeltaTime);

    /// <summary>Avanza el giro (público para los tests).</summary>
    public void Step(float dt)
    {
        if (Free) { StepFree(dt); return; }
        if (Mathf.Approximately(Angle, TargetAngle)) { Blocked = false; return; }
        float next = Mathf.MoveTowards(Angle, TargetAngle, (_speed > 0f ? _speed : speed) * dt);
        Blocked = LeafHits(next, next - Angle);
        if (Blocked) return;
        SetAngle(next);
    }

    void StepFree(float dt)
    {
        float w = AngularSpeed;
        w *= Mathf.Exp(-damping * dt);
        w = Mathf.MoveTowards(w, 0f, friction * dt);
        if (Mathf.Abs(w) < 0.5f) { AngularSpeed = 0f; Blocked = false; return; }
        float next = Angle + w * dt;
        if (Mathf.Abs(next) > openAngle)
        {
            next = Mathf.Sign(next) * openAngle;
            w = -w * bounce;   // tope: rebota un poco
        }
        Blocked = LeafHits(next, next - Angle);
        if (Blocked) { AngularSpeed = -w * bounce * 0.5f; return; }   // choca con algo: se para casi en seco
        AngularSpeed = w;
        SetAngle(next);
        TargetAngle = Angle;
    }

    void SetAngle(float a)
    {
        Angle = a;
        var rot = transform.rotation * Quaternion.Euler(0f, Angle, 0f);
        if (Application.isPlaying && hingeBody != null) hingeBody.MoveRotation(rot);
        else hinge.rotation = rot;
    }

    /// <summary>
    /// ¿La hoja, girada 'angle', choca con algo que no se aparta (todo menos objetos sueltos)?
    /// No cuenta lo que queda detrás de la hoja según gira ('delta'): quien la empuja no la frena.
    /// </summary>
    bool LeafHits(float angle, float delta)
    {
        if (leaf == null) return false;
        var rot = transform.rotation * Quaternion.Euler(0f, angle, 0f);
        // Centro de la hoja con la bisagra girada.
        Vector3 local = hinge.InverseTransformPoint(leaf.transform.TransformPoint(leaf.center));
        Vector3 center = hinge.position + rot * local;
        Vector3 half = Vector3.Scale(leaf.size, leaf.transform.lossyScale) * 0.5f;
        half = new Vector3(half.x * 0.96f, half.y * 0.96f, half.z);
        int n = Physics.OverlapBoxNonAlloc(center, half, Overlap, rot * leaf.transform.localRotation, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            var c = Overlap[i];
            if (c.transform.IsChildOf(transform)) continue;
            var rb = c.attachedRigidbody;
            if (rb != null && !rb.isKinematic) continue;   // objetos sueltos: la puerta los aparta
            if (Behind(c, delta)) continue;
            return true;
        }
        return false;
    }

    /// <summary>¿'c' está en la cara de la hoja de la que se aleja al girar 'delta'? (girar +θ lleva la hoja hacia su -Z).</summary>
    bool Behind(Collider c, float delta)
    {
        if (Mathf.Abs(delta) < 1e-4f) return false;
        Vector3 n = hinge.forward;
        float side = Vector3.Dot(c.bounds.center - LeafCenter, n);
        return delta > 0f ? side > 0f : side < 0f;
    }
}

/// <summary>Va en el cuerpo de la bisagra: los objetos que chocan con la hoja la empujan.</summary>
public class SwingDoorContact : MonoBehaviour
{
    public SwingDoor door;

    void OnCollisionEnter(Collision c)
    {
        var rb = c.rigidbody;
        if (door == null || rb == null || rb.isKinematic || c.contactCount == 0) return;
        var p = c.GetContact(0).point;
        Vector3 n = door.hinge.forward;
        float side = Mathf.Sign(Vector3.Dot(rb.worldCenterOfMass - p, n));
        // Solo lo que viene contra la hoja por sí mismo (lanzado, rodando). Si es la puerta la que llega a algo quieto
        // (un cofre detrás), no rebota: lo empuja y sigue (nunca se queda atrancada).
        float hitSpeed = Vector3.Dot(rb.linearVelocity, -side * n);
        if (hitSpeed < 0.5f) return;
        // Empuja la hoja hacia el lado contrario al del objeto, con su cantidad de movimiento (algo de rebote).
        door.Hit(p, -side * n * rb.mass * hitSpeed * 1.3f);
    }
}
