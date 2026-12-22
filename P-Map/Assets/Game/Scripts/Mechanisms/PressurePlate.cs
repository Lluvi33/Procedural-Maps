using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Placa de presión (2026-12-16; guía: "activan trampas o mecanismos al detectar peso de jugadores, o al levantar el pie;
/// también afecta a monstruos u objetos"). Losa algo más clara que el suelo, 1,5 cm levantada.
/// Peso encima: objetos con física (su masa; lo que llevas agarrado no cuenta), jugadores (<see cref="PlayerWeight"/>) y
/// monstruos (<see cref="MonsterWeight"/>). Con ≥ <see cref="minWeight"/> está pisada.
/// - <see cref="Mode.Press"/>: dispara al pisarla.
/// - <see cref="Mode.Release"/>: al pisarla hace clic y se arma; dispara al quitar el peso (un barril encima la deja armada
///   sin disparar: se puede "desactivar" dejando algo pesado).
/// Online: <see cref="TriggerRequest"/> (lo decide el host).
/// </summary>
public class PressurePlate : MonoBehaviour
{
    public enum Mode { Press, Release }

    public static Func<PressurePlate, GameObject, bool> TriggerRequest = (p, by) => { p.Trigger(by); return true; };
    public static event Action<PressurePlate, GameObject> AnyTriggered;
    /// <summary>Placas activas (para que los monstruos no aparezcan encima).</summary>
    public static readonly List<PressurePlate> All = new List<PressurePlate>();
    void OnEnable() { if (!All.Contains(this)) All.Add(this); }
    void OnDisable() => All.Remove(this);
    public const float PlayerWeight = 80f, MonsterWeight = 250f;

    public Mode mode = Mode.Press;
    public float minWeight = 15f;
    public Vector2 size = new Vector2(0.9f, 0.9f);
    [Tooltip("Segundos tras disparar hasta poder volver a hacerlo.")]
    public float rearm = 2.5f;
    public float sink = 0.012f;

    public readonly List<IMechanism> Targets = new List<IMechanism>();
    public bool Pressed { get; private set; }
    public bool Armed { get; private set; }
    public float Weight { get; private set; }
    public int Triggers { get; private set; }

    Transform _plate;
    float _plateY, _check, _ready;
    GameObject _heaviest;
    float _armedWeight;
    static readonly Collider[] Overlap = new Collider[48];
    static readonly HashSet<UnityEngine.Object> Seen = new HashSet<UnityEngine.Object>();

    public static PressurePlate Create(Vector3 pos, Quaternion rot, Transform parent, Material stone, Mode mode)
    {
        var go = new GameObject("TrapPlate");
        go.transform.SetPositionAndRotation(pos, rot);
        go.transform.SetParent(parent, true);
        var p = go.AddComponent<PressurePlate>();
        p.mode = mode;
        p._plate = Prims.Part(go.transform, PrimitiveType.Cube, new Vector3(0f, 0.0075f, 0f), new Vector3(p.size.x, 0.03f, p.size.y), stone).transform;
        p._plateY = p._plate.localPosition.y;
        return p;
    }

    void Update()
    {
        // Hundida mientras está pisada.
        if (_plate != null)
        {
            var lp = _plate.localPosition;
            lp.y = Mathf.MoveTowards(lp.y, Pressed ? _plateY - sink : _plateY, Time.deltaTime * 0.2f);
            _plate.localPosition = lp;
        }
        _check -= Time.deltaTime;
        if (_check > 0f) return;
        _check = 0.1f;
        Weight = Measure(out _heaviest);
        bool pressed = Weight >= minWeight;
        if (pressed == Pressed) return;
        Pressed = pressed;
        Noise.Emit(transform.position, 0.35f, NoiseKind.Other, gameObject);
        if (mode == Mode.Press)
        {
            if (pressed && Time.time >= _ready) TriggerRequest(this, _heaviest);
        }
        else if (pressed)
        {
            Armed = true;
            _armedWeight = Weight;
            PlaytestLog.Write("TRAMPA", $"Placa (al soltar) armada por {Prims.Who(_heaviest)} ({Weight:0} kg) en {transform.position:F1}.");
        }
        else if (Armed && Time.time >= _ready)
        {
            Armed = false;
            Weight = _armedWeight;   // para el registro: el peso que la armó
            TriggerRequest(this, _last);
        }
        if (pressed) _last = _heaviest;
    }

    GameObject _last;

    /// <summary>Peso encima (kg) y lo más pesado que hay.</summary>
    float Measure(out GameObject heaviest)
    {
        heaviest = null;
        float best = 0f, sum = 0f;
        var center = transform.position + Vector3.up * 0.55f;
        int n = Physics.OverlapBoxNonAlloc(center, new Vector3(size.x * 0.5f, 0.5f, size.y * 0.5f), Overlap, transform.rotation, ~0, QueryTriggerInteraction.Ignore);
        Seen.Clear();
        for (int i = 0; i < n; i++)
        {
            var c = Overlap[i];
            float w = 0f;
            UnityEngine.Object key;
            GameObject who;
            var mon = c.GetComponentInParent<MonsterAI>();
            if (mon != null) { key = mon; who = mon.gameObject; w = mon.Hunting ? MonsterWeight : 0f; }   // merodeando las esquiva
            else if (c is CharacterController) { key = c; who = c.gameObject; w = PlayerWeight; }
            else
            {
                var rb = c.attachedRigidbody;
                if (rb == null || rb.isKinematic) continue;
                var g = rb.GetComponent<Grabbable>();
                if (g != null && g.IsHeld) continue;   // en la mano no pesa sobre la placa
                key = rb; who = rb.gameObject; w = rb.mass;
            }
            if (!Seen.Add(key)) continue;
            sum += w;
            if (w > best) { best = w; heaviest = who; }
        }
        Seen.Clear();
        return sum;
    }

    /// <summary>Dispara sus mecanismos.</summary>
    public void Trigger(GameObject by)
    {
        _ready = Time.time + rearm;
        Triggers++;
        var what = new List<string>();
        foreach (var t in Targets) { if (t == null) continue; t.Activate(by); what.Add(t.Describe); }
        PlaytestLog.Write("TRAMPA", $"Placa ({(mode == Mode.Press ? "al pisar" : "al soltar")}) disparada por {Prims.Who(by)} ({Weight:0} kg) → {string.Join(", ", what)}.");
        AnyTriggered?.Invoke(this, by);
    }
}
