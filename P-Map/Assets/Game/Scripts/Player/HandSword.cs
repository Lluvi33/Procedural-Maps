using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// La espada de la mano izquierda (hija de la cámara): clic izquierdo = espadazo rápido. Con barra (<see cref="SpellBar"/>,
/// 2026-12-16) es su primer hueco: el clic lo da la barra solo si está elegida, y si se elige un pergamino la espada baja.
/// Golpea lo que hay delante en un arco: daña lo que tiene vida (Slash), empuja objetos sueltos y abre puertas a golpes.
/// Es la parte del mundo (a qué afecta y cómo se mueve); daño, combos y mejoras son de la lógica de juego (Jordi):
/// <see cref="SwingRequest"/> y <see cref="HitDone"/> son los enganches.
/// Online: el cliente pide el espadazo (<see cref="SwingRequest"/>) y el host aplica <see cref="Swing"/>.
/// </summary>
public class HandSword : MonoBehaviour
{
    /// <summary>Qué pasa al pedir un espadazo. Por defecto: se aplica en local.</summary>
    public static Func<HandSword, bool> SwingRequest = s => s.Swing();

    /// <summary>Tras cada espadazo: cuántas cosas ha golpeado (para sonidos, enganches de la lógica de juego...).</summary>
    public event Action<HandSword, int> HitDone;

    [Header("Golpe")]
    public float damage = 20f;
    [Tooltip("Alcance desde los ojos (m).")]
    public float reach = 1.9f;
    [Tooltip("Mitad del ángulo del arco que barre (grados).")]
    public float arc = 55f;
    [Tooltip("Empuje a objetos sueltos (N·s).")]
    public float impulse = 7f;
    [Tooltip("Golpe a una puerta (N·s): la abre de un espadazo.")]
    public float doorImpulse = 70f;
    [Tooltip("Segundos entre espadazos.")]
    public float cooldown = 0.38f;
    [Tooltip("Cuándo golpea dentro del espadazo (s).")]
    public float hitTime = 0.09f;
    public float swingTime = 0.28f;

    [Header("Posición en pantalla (espacio de la cámara)")]
    public Vector3 restPosition = new Vector3(-0.36f, -0.5f, 0.6f);
    public Vector3 restEuler = new Vector3(40f, 0f, -15f);
    public Vector3 windEuler = new Vector3(15f, 0f, 60f);
    public Vector3 endEuler = new Vector3(75f, 0f, -80f);

    public bool IsSwinging => _t >= 0f;
    public float Cooldown => Mathf.Max(0f, _ready);
    public int LastHits { get; private set; }

    float _t = -1f;
    float _ready;
    bool _hit;
    Transform _eye;
    Transform _owner;
    Health _health;
    PhysicsGrabber _grabber;
    static readonly Collider[] Overlap = new Collider[64];
    static readonly HashSet<UnityEngine.Object> Done = new HashSet<UnityEngine.Object>();

    void Awake()
    {
        Init();
        transform.localPosition = restPosition;
        transform.localRotation = Quaternion.Euler(restEuler);
    }

    void Init()
    {
        if (_eye != null) return;
        _eye = transform.parent != null ? transform.parent : transform;
        _owner = transform.root;
        _health = GetComponentInParent<Health>();
        _grabber = _eye.GetComponent<PhysicsGrabber>();
        _bar = _eye.GetComponent<SpellBar>();
    }

    SpellBar _bar;
    float _away;   // 0 en la mano, 1 bajada (pergamino elegido en la barra)

    void Update()
    {
        var mouse = Mouse.current;
        bool alive = _health == null || (!_health.IsDead && !(_health.TryGetComponent<FirstPersonController>(out var fpc) && fpc.IsDown));
        bool grabbing = _grabber != null && _grabber.Held != null;   // con algo agarrado, el clic izquierdo lo lanza
        // Con barra, el clic lo gestiona ella (solo si la espada está elegida).
        if (_bar == null && alive && !grabbing && mouse != null && FirstPersonController.InputLocked && mouse.leftButton.wasPressedThisFrame)
            SwingRequest(this);
        _away = Mathf.MoveTowards(_away, _bar != null && !_bar.MeleeSelected && !IsSwinging ? 1f : 0f, Time.deltaTime * 5f);
        Step(Time.deltaTime);
    }

    /// <summary>Empieza un espadazo si no está en espera. Devuelve si ha empezado.</summary>
    public bool Swing()
    {
        if (_ready > 0f) return false;
        Init();
        _t = 0f;
        _hit = false;
        _ready = cooldown;
        return true;
    }

    /// <summary>Avanza el espadazo (público para los tests).</summary>
    public void Step(float dt)
    {
        _ready -= dt;
        if (_t < 0f) { Pose(0f); return; }
        _t += dt;
        if (!_hit && _t >= hitTime)
        {
            _hit = true;
            LastHits = Strike();
            HitDone?.Invoke(this, LastHits);
        }
        if (_t >= swingTime) _t = -1f;
        Pose(_t < 0f ? 0f : _t / swingTime);
    }

    /// <summary>Mano: preparación rápida, barrido de izquierda a derecha y vuelta.</summary>
    void Pose(float k)
    {
        Quaternion rest = Quaternion.Euler(restEuler), wind = Quaternion.Euler(windEuler), end = Quaternion.Euler(endEuler);
        float w = hitTime / swingTime;
        Quaternion r = k <= 0f ? rest
            : k < w * 0.6f ? Quaternion.Slerp(rest, wind, k / (w * 0.6f))
            : k < w * 1.6f ? Quaternion.Slerp(wind, end, (k - w * 0.6f) / w)
            : Quaternion.Slerp(end, rest, Mathf.SmoothStep(0f, 1f, (k - w * 1.6f) / (1f - w * 1.6f)));
        transform.localRotation = r;
        transform.localPosition = restPosition + new Vector3(0.12f, 0.05f, 0.12f) * Mathf.Sin(Mathf.Clamp01(k) * Mathf.PI)
                                  + new Vector3(-0.05f, -0.45f, -0.15f) * Mathf.SmoothStep(0f, 1f, _away);
    }

    /// <summary>Golpea todo lo que hay en el arco delante de los ojos, una vez por objeto. Devuelve cuántos.</summary>
    public int Strike()
    {
        Init();
        Vector3 eye = _eye.position, fwd = _eye.forward;
        int n = Physics.OverlapSphereNonAlloc(eye + fwd * reach * 0.5f, reach * 0.6f, Overlap, ~0, QueryTriggerInteraction.Ignore);
        int hits = 0;
        float minDot = Mathf.Cos(arc * Mathf.Deg2Rad);
        Done.Clear();
        for (int i = 0; i < n; i++)
        {
            var c = Overlap[i];
            if (c == null || c.transform.IsChildOf(_owner)) continue;
            Vector3 p = c.ClosestPoint(eye);
            if ((p - eye).sqrMagnitude < 1e-6f) p = c.bounds.center;
            Vector3 to = p - eye;
            float d = to.magnitude;
            if (d > reach || (d > 0.05f && Vector3.Dot(to / d, fwd) < minDot)) continue;
            if (!FireSystem.Clear(eye, p, null, c)) continue;   // nada de golpear a través de paredes

            var rb = c.attachedRigidbody;
            var h = c.GetComponentInParent<Health>();
            var door = c.GetComponentInParent<SwingDoor>();
            UnityEngine.Object key = door != null ? door : h != null ? h : rb != null ? rb : c;
            if (!Done.Add(key)) continue;

            // Barre de izquierda a derecha: empuja hacia delante y algo a la derecha.
            Vector3 dir = (fwd + _eye.right * 0.35f).normalized;
            bool any = false;
            if (door != null) any |= door.Hit(p, dir * doorImpulse);
            if (h != null && h.Damage(new DamageInfo(damage, DamageType.Slash, p, dir * impulse, _owner.gameObject))) any = true;
            if (c == null) { hits++; continue; }   // el golpe lo ha roto (una vasija)
            if (rb != null && !rb.isKinematic) { rb.AddForceAtPosition(dir * impulse, p, ForceMode.Impulse); any = true; }
            else if (door == null)
            {
                var push = c.GetComponentInParent<IPushable>();
                if (push != null) { push.Push(dir * impulse * 0.3f); any = true; }
            }
            if (any) hits++;
        }
        Done.Clear();
        return hits;
    }
}
