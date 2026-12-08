using System;
using UnityEngine;

/// <summary>
/// Barril de pólvora: se puede agarrar y llevar (pesa: va lento), y explota con el fuego.
/// - Si le acercas un fuego (antorcha, brasero, una cuerda ardiendo...) se enciende la mecha: explota a los 'fuse' segundos
///   (el tiempo de arder de su Flammable). Mientras, se puede seguir moviendo: ponerlo como trampa, lanzarlo...
/// - Si le alcanza una explosión (otro barril), revienta casi al momento: reacción en cadena.
/// La explosión daña y empuja todo lo que ve (también a compañeros), prende fuego cerca, abre puertas
/// y puede quemar las cuerdas de una guillotina.
/// Online: lo decide el host. Sustituye <see cref="ExplodeRequest"/> por una petición al host.
/// </summary>
[RequireComponent(typeof(Flammable), typeof(Health), typeof(Rigidbody))]
public class PowderBarrel : MonoBehaviour
{
    public static Func<PowderBarrel, bool> ExplodeRequest = b => { b.Explode(); return true; };

    [Header("Explosión")]
    public float radius = 4.5f;
    public float damage = 90f;
    public float force = 12f;
    [Tooltip("Radio en el que prende fuego (antorchas, cuerdas, otros barriles).")]
    public float fireRadius = 2.5f;
    [Tooltip("Segundos hasta reventar si le alcanza otra explosión.")]
    public float chainDelay = 0.15f;

    [Header("Efecto (solo visual)")]
    public Material fxMaterial;
    public Color fxLightColor = new Color(1f, 0.6f, 0.25f);

    public bool Exploded { get; private set; }
    /// <summary>Va a reventar (le alcanzó una explosión).</summary>
    public bool IsPrimed => _explodeAt >= 0f;
    public bool FuseLit => Fire.IsBurning;

    Flammable _fire;
    Health _health;
    float _explodeAt = -1f;
    public Flammable Fire => _fire != null ? _fire : (_fire = GetComponent<Flammable>());
    public Health Health => _health != null ? _health : (_health = GetComponent<Health>());

    void OnEnable() => Hook();

    void OnDisable()
    {
        if (_fire != null) { _fire.BurnedOut -= OnFuseDone; _fire.Ignited -= OnFuseLit; }
        if (_health != null) _health.Died -= OnDied;
    }

    /// <summary>Engancha mecha y vida (los tests lo llaman fuera de Play).</summary>
    public void Hook()
    {
        Fire.BurnedOut -= OnFuseDone;
        Fire.BurnedOut += OnFuseDone;
        Fire.Ignited -= OnFuseLit;
        Fire.Ignited += OnFuseLit;
        Health.Died -= OnDied;
        Health.Died += OnDied;
    }

    void OnFuseDone(Flammable f) => ExplodeRequest(this);

    /// <summary>Con la mecha encendida, el barril se ve en llamas (aviso de que va a explotar).</summary>
    void OnFuseLit(Flammable f)
    {
        var fire = OnFire.Apply(gameObject, Fire.burnTime + 1f);
        if (fire != null) fire.damagePerSecond = 0f;   // revienta por la mecha, no por quemarse
    }

    void OnDied(Health h, DamageInfo d)
    {
        if (Exploded || IsPrimed) return;
        _explodeAt = Time.time + chainDelay;
    }

    void Update()
    {
        if (IsPrimed && Time.time >= _explodeAt) ExplodeRequest(this);
    }

    public void Explode()
    {
        if (Exploded) return;
        Exploded = true;
        _explodeAt = -1f;
        var center = Fire.FirePosition;   // centro del barril
        GetComponent<Grabbable>()?.ForceRelease();
        // Fuera del mundo físico antes de la explosión: que su propio collider no tape nada.
        foreach (var c in GetComponentsInChildren<Collider>()) c.enabled = false;
        Fire.SetBurning(false);
        Physics.SyncTransforms();

        Hazards.Explosion(center, radius, damage, force, gameObject, fireRadius);
        ShakePlayers(center);
        if (Application.isPlaying)
        {
            ExplosionFx.Spawn(center, radius, fxMaterial, fxLightColor);
            Destroy(gameObject);
        }
        else DestroyImmediate(gameObject);
    }

    void ShakePlayers(Vector3 center)
    {
        if (!Application.isPlaying) return;
        foreach (var p in FindObjectsByType<FirstPersonController>(FindObjectsSortMode.None))
        {
            float d = Vector3.Distance(p.transform.position, center);
            float k = 1f - Mathf.Clamp01(d / (radius * 3f));
            if (k > 0f) p.Shake(k);
        }
    }
}
