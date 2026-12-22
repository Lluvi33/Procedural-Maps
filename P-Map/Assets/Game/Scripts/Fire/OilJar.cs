using System;
using UnityEngine;

/// <summary>
/// Vasija de aceite: se puede coger y lanzar (mantener F) o tirar de un empujón.
/// - Inclinada (tumbada, volcada o en la mano), vierte por la boca: el aceite cae y se extiende (OilSpill).
///   Vierte más deprisa cuanto más boca abajo está; si se mueve, el chorro va mojando por donde pasa.
/// - Se rompe con un golpe fuerte (lanzarla, que le caiga algo), con una explosión o aplastada:
///   derrama de golpe lo que le quede. Si se rompe por fuego o explosión, sale ya ardiendo.
/// Online: lo decide el host (<see cref="BreakRequest"/>, <see cref="PourRequest"/>).
/// </summary>
[RequireComponent(typeof(Rigidbody), typeof(Health))]
public class OilJar : MonoBehaviour
{
    public static Func<OilJar, bool, bool> BreakRequest = (j, burning) => { j.Break(burning); return true; };
    /// <summary>Verter 'amount' de aceite en 'pos' (la boca).</summary>
    public static Func<OilJar, Vector3, float, bool> PourRequest = (j, pos, amount) => { j.PourAt(pos, amount); return true; };

    public OilSpill spillPrefab;
    [Tooltip("Aceite que lleva (unidades de 0,08 l: 100 ≈ 8 litros, unos 5 m² de charco). 2026-12-16: 100 (antes 45; petición: \"aumenta x2 al menos el área del aceite de las vasijas\").")]
    public int spillLength = 100;
    [Tooltip("Velocidad de choque (m/s) a la que se rompe. Soltarla desde la mano no la rompe; lanzarla sí.")]
    public float breakSpeed = 6f;

    [Header("Verter")]
    [Tooltip("Boca de la vasija (local).")]
    public Vector3 mouth = new Vector3(0f, 0.62f, 0f);
    [Tooltip("Inclinación (grados) a partir de la que el aceite sale por la boca.")]
    public float pourAngle = 55f;
    [Tooltip("Aceite por segundo que sale recién pasada la inclinación / boca abajo. 2026-12-16: 2,5-8 (antes 3-14): con el doble de aceite, tumbada vierte ~25 s y boca abajo ~12 s (antes ~7 y ~3).")]
    public Vector2 pourRate = new Vector2(2.5f, 8f);

    public bool Broken { get; private set; }
    /// <summary>Aceite que le queda.</summary>
    public float Oil { get; private set; } = -1f;
    public bool IsPouring { get; private set; }

    Health _health;
    public Health Health => _health != null ? _health : (_health = GetComponent<Health>());
    OilSpill _pour;
    float _pending;

    void Awake() { if (Oil < 0f) Oil = spillLength; }
    void OnEnable() => Hook();
    void OnDisable() { if (_health != null) _health.Died -= OnDied; }

    /// <summary>Engancha la vida (los tests lo llaman fuera de Play).</summary>
    public void Hook()
    {
        if (Oil < 0f) Oil = spillLength;
        Health.Died -= OnDied;
        Health.Died += OnDied;
    }

    void OnDied(Health h, DamageInfo d) =>
        BreakRequest(this, d.type == DamageType.Fire || d.type == DamageType.Explosion);

    void OnCollisionEnter(Collision c)
    {
        if (Broken || c.relativeVelocity.magnitude < breakSpeed) return;
        var g = GetComponent<Grabbable>();
        if (g != null && g.IsHeld) return;
        BreakRequest(this, false);
    }

    void Update()
    {
        if (Application.isPlaying) Pour(Time.deltaTime);
    }

    /// <summary>
    /// Si está inclinada, vierte durante 'dt' segundos (público para los tests). El aceite sale a chorritos
    /// (cada ~2 trozos) en la boca: si la vasija no se ha movido, alarga el mismo derrame; si se ha movido, deja otro.
    /// Devuelve cuánto aceite ha salido.
    /// </summary>
    public float Pour(float dt)
    {
        if (Oil < 0f) Oil = spillLength;
        float angle = Vector3.Angle(transform.up, Vector3.up);
        IsPouring = !Broken && Oil > 0f && angle >= pourAngle;
        if (!IsPouring) return 0f;
        float rate = Mathf.Lerp(pourRate.x, pourRate.y, Mathf.InverseLerp(pourAngle, 180f, angle));
        float amount = Mathf.Min(Oil, rate * dt);
        Oil -= amount;
        _pending += amount;
        if (_pending >= 2f || Oil <= 0f)
        {
            PourRequest(this, transform.TransformPoint(mouth), _pending);
            _pending = 0f;
        }
        return amount;
    }

    /// <summary>Echa 'amount' de aceite bajo 'pos'.</summary>
    public void PourAt(Vector3 pos, float amount)
    {
        // Mientras caiga cerca de lo ya vertido, es el mismo derrame (el chorro moja donde cae y se une al charco).
        if (_pour != null && _pour.Covers(pos)) { _pour.AddOil(amount, pos); return; }
        _pour = SpillAt(spillPrefab, pos, Mathf.Max(1, Mathf.RoundToInt(amount)), false, transform.parent);
    }

    /// <summary>El último derrame que ha vertido (para tests).</summary>
    public OilSpill Poured => _pour;

    /// <summary>Se ha roto una vasija (para el sonido).</summary>
    public static event System.Action<OilJar, Vector3> AnyBroken;

    public void Break(bool burning)
    {
        if (Broken) return;
        Broken = true;
        AnyBroken?.Invoke(this, transform.position);
        if (Oil < 0f) Oil = spillLength;
        GetComponent<Grabbable>()?.ForceRelease();
        foreach (var c in GetComponentsInChildren<Collider>()) c.enabled = false;
        float left = Oil + _pending;
        Oil = 0f;
        // Vacía: solo se rompe (si el fuego la rompió junto a lo que ya vertió, ese aceite prende por su cuenta).
        var rb = GetComponent<Rigidbody>();
        var v = rb != null && !rb.isKinematic ? rb.linearVelocity : Vector3.zero;
        if (left >= 1f) Spill = SpillAt(spillPrefab, transform.position, Mathf.RoundToInt(left), burning, transform.parent, v);
        if (Application.isPlaying) Destroy(gameObject); else DestroyImmediate(gameObject);
    }

    /// <summary>El reguero que dejó al romperse (para tests).</summary>
    public OilSpill Spill { get; private set; }

    /// <summary>
    /// Derrama aceite en 'pos': en Play se ve correr; fuera de Play (tests, capturas) sale entero.
    /// La semilla sale de la posición: igual en todos los equipos si el host comparte dónde cayó.
    /// </summary>
    /// <param name="inertia">Velocidad con la que iba (las salpicaduras salen más hacia ahí).</param>
    public static OilSpill SpillAt(OilSpill prefab, Vector3 pos, int length, bool burning, Transform parent, Vector3 inertia = default)
    {
        if (prefab == null) return null;
        Physics.SyncTransforms();
        var s = Instantiate(prefab, pos, Quaternion.identity, parent);
        s.name = "OilSpill";
        int seed = Mathf.RoundToInt(pos.x * 100f) * 73856093 ^ Mathf.RoundToInt(pos.z * 100f) * 19349663 ^ Mathf.RoundToInt(pos.y * 100f) * 83492791;
        s.Begin(pos + Vector3.up * 0.2f, length, seed, !Application.isPlaying, false, inertia);
        if (burning) s.IgniteSource();
        return s;
    }
}
