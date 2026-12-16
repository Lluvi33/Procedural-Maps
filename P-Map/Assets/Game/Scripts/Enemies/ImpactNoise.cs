using UnityEngine;

/// <summary>
/// Un objeto que suena al caer o chocar (2026-12-16): avisa a los monstruos (<see cref="Noise"/>) si choca a más de
/// <see cref="minSpeed"/> m/s. Se pone solo en lo que se agarra o se coge (Grabbable, botín, pergaminos) y en la jaula
/// colgada (<see cref="Ensure"/>). Lo que acaba de lanzar un jugador cuenta como suyo (el monstruo va a donde cae, no a él).
/// No suena el primer segundo (al generarse el mapa todo se asienta).
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class ImpactNoise : MonoBehaviour
{
    public float minSpeed = 2.2f;
    [Tooltip("Ruido a minSpeed; crece con la velocidad y el peso hasta maxLoudness.")]
    public float loudness = 1f;
    public float maxLoudness = 1.6f;
    [Tooltip("Segundos mínimos entre dos ruidos (rebotes).")]
    public float interval = 0.35f;

    float _next;
    Rigidbody _rb;

    /// <summary>Añade el componente si no lo tiene (con Rigidbody). Devuelve el que haya.</summary>
    public static ImpactNoise Ensure(GameObject go, float loudness = 1f)
    {
        if (go == null || go.GetComponent<Rigidbody>() == null) return null;
        var n = go.GetComponent<ImpactNoise>();
        if (n == null) { n = go.AddComponent<ImpactNoise>(); n.loudness = loudness; n.maxLoudness = Mathf.Max(n.maxLoudness, loudness * 1.3f); }
        return n;
    }

    void Awake()
    {
        _rb = GetComponent<Rigidbody>();
        _next = Time.time + 1f;
    }

    void OnCollisionEnter(Collision c)
    {
        if (!Application.isPlaying || Time.time < _next) return;
        float v = c.relativeVelocity.magnitude;
        if (v < minSpeed) return;
        // Lo que lleva un jugador en la mano no suena (lo arrastra él).
        var g = GetComponent<Grabbable>();
        if (g != null && g.IsHeld) return;
        _next = Time.time + interval;
        float mass = _rb != null ? _rb.mass : 1f;
        float loud = Mathf.Min(maxLoudness, loudness * (1f + 0.08f * (v - minSpeed)) * Mathf.Clamp(0.8f + mass / 30f, 0.8f, 1.3f));
        var p = c.contactCount > 0 ? c.GetContact(0).point : transform.position;
        Noise.Emit(p, loud, NoiseKind.Impact, gameObject);
    }
}
