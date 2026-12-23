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

    /// <summary>
    /// Hay que quemarlo para soltar su poder (2026-12-23, el usuario: "quemar el pergamino para liberar su fuente de poder encaja con que
    /// se usen una vez y añade una mecánica extra: necesitas fuego"). Luz no: es la que te saca de la oscuridad.
    /// </summary>
    public virtual bool NeedsFire => true;
    /// <summary>Segundos del gesto de usarlo (al quemarlo, desde que la llama toca el papel).</summary>
    public virtual float UseTime => 0.45f;
    /// <summary>No hace ruido ni te descubre.</summary>
    public virtual bool Quiet => false;
    /// <summary>Lo que hace el clic izquierdo con él en la mano (para la pista).</summary>
    public virtual string Verb => NeedsFire ? "quemarlo" : "leerlo";
    /// <summary>Por qué no se puede usar ahora (null = se puede).</summary>
    public virtual string WhyNot(Transform owner) => null;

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
