using UnityEngine;

/// <summary>
/// Pergamino de prueba (2026-12-16): Luz. Un orbe flota junto al lanzador y alumbra durante <see cref="duration"/> s.
/// Sirve si pierdes o lanzas la antorcha. Luz fría (se distingue de la del fuego).
/// </summary>
[CreateAssetMenu(menuName = "ProcGen/Hechizos/Luz")]
public class LightSpell : Spell
{
    public float duration = 30f;
    public float intensity = 5f;
    public float range = 16f;
    public Color lightColor = new Color(0.75f, 0.85f, 1f);
    public Material orbMaterial;

    void Reset()
    {
        displayName = "Luz";
        color = new Color(0.8f, 0.9f, 1f);
        cooldown = 1f;
    }

    public override bool NeedsFire => false;   // funciona siempre: sirve justo cuando te quedas sin fuego

    public override bool Cast(SpellCaster caster)
    {
        LightOrb.Spawn(this, caster);
        PlaytestLog.Write("PERGAMINO", $"Luz: orbe {duration:0} s, {range:0} m de alcance.");
        return true;
    }
}
