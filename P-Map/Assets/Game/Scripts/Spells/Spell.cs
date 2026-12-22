using UnityEngine;

/// <summary>
/// Un hechizo de la barra (<see cref="SpellBar"/>). Es un asset: cada hechizo que se encuentra por el mapa es uno.
/// Qué hechizos hay, cuánto cuestan y cómo mejoran es lógica de juego (Jordi): basta con heredar de aquí.
/// Los de prueba (<see cref="FireboltSpell"/>, <see cref="LightSpell"/>) solo enseñan cómo tocan el mundo.
/// </summary>
public abstract class Spell : ScriptableObject
{
    public string displayName = "Hechizo";
    [Tooltip("Color de la ranura y del efecto.")]
    public Color color = Color.white;
    [Tooltip("Segundos hasta poder lanzarlo otra vez.")]
    public float cooldown = 1f;

    /// <summary>Lanza el hechizo desde los ojos del lanzador hacia donde mira. Devuelve si se ha lanzado.</summary>
    public abstract bool Cast(SpellCaster caster);
}

/// <summary>Quién lanza y desde dónde (lo que necesita un hechizo para actuar en el mundo).</summary>
public struct SpellCaster
{
    /// <summary>Ojos (cámara): posición y dirección del lanzamiento.</summary>
    public Transform eye;
    /// <summary>Raíz del jugador (sus colliders no cuentan).</summary>
    public Transform owner;
    public Vector3 velocity;

    public Vector3 Origin => eye.position + eye.forward * 0.4f;
    public Vector3 Forward => eye.forward;
}
