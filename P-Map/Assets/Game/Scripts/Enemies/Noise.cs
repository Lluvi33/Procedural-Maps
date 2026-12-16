using System;
using UnityEngine;

/// <summary>Qué ha hecho el ruido (para el gameplay y los avisos).</summary>
public enum NoiseKind { Step, Attack, Impact, Explosion, Other }

/// <summary>
/// Ruido (2026-12-16, para los monstruos): quien hace ruido llama a <see cref="Emit"/> y los que escuchan (<see cref="Heard"/>)
/// deciden si les llega. Un monstruo oye un ruido si está a menos de su radio de audición × 'loudness' (1 = normal; una
/// explosión, 2,5). Esfera: atraviesa paredes.
/// Lo emiten: los pasos del jugador de pie (agachado no) y sus ataques (<see cref="PlayerNoise"/>), los objetos que caen o
/// chocan (<see cref="ImpactNoise"/>: botín, vasijas, barriles, jaulas...), las explosiones y la guillotina al caer.
/// Online: lo emite quien simula el objeto (el host); a los monstruos les basta con lo del host.
/// </summary>
public static class Noise
{
    public struct Event
    {
        public Vector3 position;
        public float loudness;
        public NoiseKind kind;
        /// <summary>Quién lo ha hecho (el jugador, el objeto...). Puede ser null.</summary>
        public GameObject source;
        /// <summary>El jugador responsable, si lo hay (pasos y ataques; también lo que acaba de lanzar).</summary>
        public Transform player;
    }

    public static event Action<Event> Heard;
    /// <summary>El último ruido (para depurar).</summary>
    public static Event Last { get; private set; }

    public static void Emit(Vector3 position, float loudness, NoiseKind kind, GameObject source = null, Transform player = null)
    {
        if (loudness <= 0f) return;
        var e = new Event { position = position, loudness = loudness, kind = kind, source = source, player = player };
        Last = e;
        Heard?.Invoke(e);
    }
}
