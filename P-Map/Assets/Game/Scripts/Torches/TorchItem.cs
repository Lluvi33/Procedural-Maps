using UnityEngine;

/// <summary>
/// Antorcha como objeto: se puede llevar en la mano, guardar (se apaga), soltar, lanzar y recoger (E).
/// Suelta es un objeto físico normal (Grabbable): se puede agarrar con clic derecho y sigue ardiendo.
/// El fuego lo lleva su <see cref="Flammable"/>: se vuelve a encender acercándola a otro fuego.
/// </summary>
[RequireComponent(typeof(Flammable), typeof(Rigidbody))]
public class TorchItem : MonoBehaviour, IInteractable
{
    public enum State { World, Held, Stored }

    [Tooltip("Si sigue encendida al lanzarla o soltarla (pendiente de validar en el diseño).")]
    public bool staysLitWhenThrown = true;

    public State CurrentState { get; private set; } = State.World;
    public HandTorch Holder { get; private set; }
    /// <summary>Último jugador que la tuvo en la mano.</summary>
    public HandTorch LastHolder { get; private set; }

    Flammable _fire;
    Rigidbody _rb;
    Collider[] _cols;
    Grabbable _grab;
    public Flammable Fire => _fire != null ? _fire : (_fire = GetComponent<Flammable>());
    public Rigidbody Body => _rb != null ? _rb : (_rb = GetComponent<Rigidbody>());
    Collider[] Cols => _cols ?? (_cols = GetComponentsInChildren<Collider>(true));
    Grabbable Grab => _grab != null ? _grab : (_grab = GetComponent<Grabbable>());

    public bool IsLit => Fire.IsBurning;

    // ---- IInteractable
    public string GetPrompt(Interactor who) => IsLit ? "Coger antorcha" : "Coger antorcha (apagada)";
    public bool CanInteract(Interactor who) => CurrentState == State.World && who.Hand != null;
    public void Interact(Interactor who) => who.Hand.Equip(this);

    /// <summary>En la mano: sin física ni colisión, pegada al punto de agarre.</summary>
    internal void SetHeld(HandTorch hand)
    {
        if (Grab != null) Grab.ForceRelease();
        Holder = hand;
        LastHolder = hand;
        if (!gameObject.activeSelf) gameObject.SetActive(true);
        SetPhysics(false);
        transform.SetParent(hand.transform, false);
        transform.localPosition = Vector3.zero;
        transform.localRotation = Quaternion.identity;
        Fire.lineOfSightIgnore = hand.transform.root;
        CurrentState = State.Held;
    }

    /// <summary>Guardada: se apaga y desaparece hasta sacarla.</summary>
    internal void SetStored(HandTorch hand)
    {
        Fire.SetBurning(false);
        SetHeld(hand);
        CurrentState = State.Stored;
        gameObject.SetActive(false);
    }

    /// <summary>Suelta en el mundo con una velocidad.</summary>
    internal void Release(Vector3 velocity, Vector3 angularVelocity, Transform thrower)
    {
        Holder = null;
        transform.SetParent(null, true);
        if (!gameObject.activeSelf) gameObject.SetActive(true);
        SetPhysics(true);
        Body.linearVelocity = velocity;
        Body.angularVelocity = angularVelocity;
        Fire.lineOfSightIgnore = null;
        if (!staysLitWhenThrown) Fire.SetBurning(false);
        if (Grab != null && thrower != null) Grab.MarkThrown(thrower);
        CurrentState = State.World;
    }

    void SetPhysics(bool on)
    {
        Body.isKinematic = !on;
        Body.interpolation = on ? RigidbodyInterpolation.Interpolate : RigidbodyInterpolation.None;
        foreach (var c in Cols) c.enabled = on;
    }
}
