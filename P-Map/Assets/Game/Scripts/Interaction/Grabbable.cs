using System;
using UnityEngine;

/// <summary>
/// Objeto físico que se puede agarrar y lanzar (mantener F, ver PhysicsGrabber): antorchas sueltas, barriles, cofres...
/// Si choca fuerte contra algo con Health, le hace daño (también a compañeros).
/// Online: lo simula el host; el cliente pediría agarrarlo y el host movería el Rigidbody.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class Grabbable : MonoBehaviour
{
    public bool canGrab = true;
    [Tooltip("Masa con la que lo mueve la mano al sujetarlo (0 = la del Rigidbody). El objeto del encargo pesa mucho para el mundo, pero se sigue a la mano sin quedarse atrás: lo lento es el jugador (FirstPersonController.carrySpeedMultiplier).")]
    public float handlingMass;

    [Header("Golpes")]
    [Tooltip("Velocidad de choque (m/s) a partir de la que hace daño.")]
    public float minImpactSpeed = 6f;
    [Tooltip("Daño por cada m/s por encima del mínimo y por kg.")]
    public float damagePerSpeedPerKg = 1.5f;
    public float maxImpactDamage = 40f;

    /// <summary>Quién lo tiene agarrado (null = nadie).</summary>
    public PhysicsGrabber HeldBy { get; internal set; }
    public bool IsHeld => HeldBy != null;
    public event Action<Grabbable> Released;

    Rigidbody _rb;
    public Rigidbody Body => _rb != null ? _rb : (_rb = GetComponent<Rigidbody>());

    void Awake()
    {
        ImpactNoise.Ensure(gameObject);   // suena al caer (monstruos, 2026-12-16)
        Body.maxDepenetrationVelocity = 3f;   // si algo lo pilla encajado, sale despacio: que no se dispare contra nadie
    }

    Transform _thrower;
    float _ignoreThrowerUntil;
    float _nextDamageTime;

    /// <summary>Durante un momento no daña a quien lo lanzó.</summary>
    public void MarkThrown(Transform thrower, float seconds = 0.4f)
    {
        _thrower = thrower;
        _ignoreThrowerUntil = Time.time + seconds;
    }

    /// <summary>Lo suelta quien lo tenga (p. ej. al guardarlo o destruirlo).</summary>
    public void ForceRelease()
    {
        if (HeldBy != null) HeldBy.Release();
    }

    internal void NotifyReleased() => Released?.Invoke(this);

    void OnDisable() => ForceRelease();

    float _speed;
    void FixedUpdate() => _speed = Body.isKinematic ? 0f : Body.linearVelocity.magnitude;   // la de antes del choque

    void OnCollisionEnter(Collision c)
    {
        if (IsHeld || Body.isKinematic || Time.time < _nextDamageTime) return;
        // Cuenta lo que se mueve el objeto, no tú: correr contra algo quieto no es un golpe.
        float speed = Mathf.Min(c.relativeVelocity.magnitude, _speed);
        if (speed < minImpactSpeed) return;
        var h = c.collider.GetComponentInParent<Health>();
        if (h == null) return;
        if (_thrower != null && Time.time < _ignoreThrowerUntil && h.transform.IsChildOf(_thrower)) return;
        float dmg = Mathf.Min(maxImpactDamage, (speed - minImpactSpeed) * damagePerSpeedPerKg * Body.mass);
        if (dmg <= 0f) return;
        var point = c.contactCount > 0 ? c.GetContact(0).point : transform.position;
        var push = -c.relativeVelocity * Mathf.Min(1f, 0.15f * Body.mass);
        Hazards.Hit(c.collider, new DamageInfo(dmg, DamageType.Impact, point, push, _thrower != null ? _thrower.gameObject : null));
        if (h.GetComponent<FirstPersonController>() != null) PlaytestLog.Write("JUGADOR", $"Le golpea {name} ({Body.mass:0.#} kg) a {speed:0.0} m/s.");
        _nextDamageTime = Time.time + 0.3f;
    }
}
