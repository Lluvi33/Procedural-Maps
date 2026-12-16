using UnityEngine;

/// <summary>
/// Pergamino de prueba (2026-12-16, petición: "un pergamino que lance un rayo durante 3 s"): Rayo. Un rayo continuo
/// desde los ojos hacia donde miras durante <see cref="duration"/> s: daña lo que tenga vida (también compañeros: fuego
/// amigo), empuja un poco lo suelto, prende lo inflamable donde pega (aceite, antorchas, barriles...) y hace ruido.
/// </summary>
[CreateAssetMenu(menuName = "ProcGen/Hechizos/Rayo")]
public class LightningSpell : Spell
{
    public float duration = 3f;
    public float range = 20f;
    [Tooltip("Daño por segundo a lo que toca.")]
    public float damagePerSecond = 30f;
    [Tooltip("Empuje por segundo a lo suelto (N·s).")]
    public float pushPerSecond = 4f;
    [Tooltip("Radio en el que prende lo inflamable donde pega.")]
    public float igniteRadius = 0.35f;
    public Color beamColor = new Color(0.65f, 0.8f, 1f);
    public Material beamMaterial;

    void Reset()
    {
        displayName = "Rayo";
        color = new Color(0.5f, 0.7f, 1f);
        cooldown = 3f;
    }

    public override bool Cast(SpellCaster caster)
    {
        LightningBeam.Spawn(this, caster);
        return true;
    }
}
