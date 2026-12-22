using UnityEngine;

/// <summary>
/// Pergamino de Agua (2026-12-22, petición: "si hay hechizo de agua también que se pueda [apagar la mecha]"): un chorro que
/// sale hacia donde miras durante <see cref="duration"/> s y cae un poco con la distancia. No hace daño: moja. Lo que apaga lo
/// decide <see cref="Water.Douse"/> (mechas, antorchas, braseros, aceite, enredaderas, alguien en llamas, el Cinder...).
/// </summary>
[CreateAssetMenu(menuName = "ProcGen/Hechizos/Agua")]
public class WaterSpell : Spell
{
    public float duration = 3f;
    [Tooltip("Velocidad de salida (m/s): con la gravedad, da el alcance (~10 m apuntando recto).")]
    public float speed = 15f;
    [Tooltip("Lo más lejos que llega (m).")]
    public float range = 12f;
    [Tooltip("Radio que moja donde da.")]
    public float splashRadius = 0.8f;
    [Tooltip("Radio que moja a lo largo del chorro.")]
    public float streamRadius = 0.35f;
    [Tooltip("Empuje por segundo a lo suelto que toca (N·s): poco, es agua.")]
    public float pushPerSecond = 5f;
    [Tooltip("Charcos que deja: radio y segundos.")]
    public float puddleRadius = 0.8f;
    public float puddleSeconds = 10f;
    public Color waterColor = new Color(0.45f, 0.7f, 1f, 1f);
    public Material waterMaterial;
    public Material puddleMaterial;

    void Reset()
    {
        displayName = "Agua";
        color = new Color(0.25f, 0.55f, 0.95f);
        cooldown = 3f;
    }

    public override bool Cast(SpellCaster caster)
    {
        WaterJet.Spawn(this, caster);
        return true;
    }
}
