using UnityEngine;

/// <summary>
/// Hechizo de prueba: bola de fuego que vuela recta y al chocar prende lo inflamable cerca (aceite, antorchas, cuerdas, barriles...)
/// y pone en llamas lo que tenga vida. Solo enseña cómo un hechizo toca el mundo; sus números son de la lógica de juego.
/// </summary>
[CreateAssetMenu(menuName = "ProcGen/Hechizos/Bola de fuego")]
public class FireboltSpell : Spell
{
    public float speed = 18f;
    public float range = 30f;
    [Tooltip("Radio en el que prende lo inflamable al chocar.")]
    public float fireRadius = 0.7f;
    public float damage = 10f;
    [Tooltip("Segundos en llamas para lo que tiene vida.")]
    public float burnSeconds = 3f;
    public Material material;

    void Reset()
    {
        displayName = "Bola de fuego";
        color = new Color(1f, 0.45f, 0.1f);
        cooldown = 0.8f;
    }

    public override bool Cast(SpellCaster caster)
    {
        Firebolt.Launch(this, caster);
        return true;
    }
}
