using System;
using UnityEngine;

/// <summary>
/// Puerta batiente en un hueco de 2 × 2,5 m. Con E se abre hacia el lado contrario a ti, o se cierra.
/// Se para si algo se lo impide (un jugador, un brasero...) y aparta los objetos sueltos.
/// Una explosión la abre de golpe hacia el lado contrario.
/// Online: el estado es un ángulo objetivo → lo decide el host. Sustituye <see cref="SetTargetRequest"/>
/// por una petición al host y aplica <see cref="SetTarget"/> en todos. <see cref="Id"/> = índice de la conexión (estable).
/// </summary>
public class SwingDoor : MonoBehaviour, IInteractable, IPushable
{
    /// <summary>Qué pasa al pedir abrir o cerrar. Por defecto: se aplica en local.</summary>
    public static Func<SwingDoor, float, float, bool> SetTargetRequest = (d, angle, speed) => { d.SetTarget(angle, speed); return true; };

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

    [Tooltip("Relleno sobre el marco (inactivo): se activa donde no hay pared encima del hueco (unión de dos pasillos).")]
    public Transform header;
    public float headerBottom = 2.58f;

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
    public bool IsOpen => Mathf.Abs(TargetAngle) > 1f;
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
    }

    public void Push(Vector3 impulse)
    {
        if (impulse.magnitude < blastImpulse) return;
        // Empuje hacia -Z → se abre con +θ.
        float sign = Vector3.Dot(impulse, transform.forward) <= 0f ? 1f : -1f;
        SetTargetRequest(this, sign * openAngle, speed * 4f);
    }

    void FixedUpdate() => Step(Time.fixedDeltaTime);

    /// <summary>Avanza el giro (público para los tests).</summary>
    public void Step(float dt)
    {
        if (Mathf.Approximately(Angle, TargetAngle)) { Blocked = false; return; }
        float next = Mathf.MoveTowards(Angle, TargetAngle, (_speed > 0f ? _speed : speed) * dt);
        Blocked = LeafHits(next);
        if (Blocked) return;
        Angle = next;
        var rot = transform.rotation * Quaternion.Euler(0f, Angle, 0f);
        if (Application.isPlaying && hingeBody != null) hingeBody.MoveRotation(rot);
        else hinge.rotation = rot;
    }

    /// <summary>¿La hoja, girada 'angle', choca con algo que no se aparta (todo menos objetos sueltos)?</summary>
    bool LeafHits(float angle)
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
            return true;
        }
        return false;
    }
}
