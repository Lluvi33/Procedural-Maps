using UnityEngine;

/// <summary>
/// Un hechizo tirado por el mapa (pergamino que brilla): con F pasa a la barra del jugador.
/// Dónde y cuáles aparecen es del loot (lógica de juego); esto es solo el objeto del mundo.
/// </summary>
public class SpellPickup : MonoBehaviour, IPickup, IInteractHint
{
    public Spell spell;
    [Tooltip("Gira y flota para que se vea.")]
    public Transform visual;

    public string GetPrompt(Interactor who) => spell != null ? $"Aprender: {spell.displayName}" : null;

    public bool CanInteract(Interactor who)
    {
        var bar = who != null ? who.GetComponent<SpellBar>() : null;
        return spell != null && bar != null && !bar.Has(spell);
    }

    /// <summary>Sin este aviso, un pergamino repetido parecía que no se dejaba coger.</summary>
    public string GetHint(Interactor who)
    {
        var bar = who != null ? who.GetComponent<SpellBar>() : null;
        return spell != null && bar != null && bar.Has(spell) ? $"Ya conoces: {spell.displayName}" : null;
    }

    public void Interact(Interactor who) => GiveTo(who.GetComponent<SpellBar>());

    /// <summary>Lo mete en la barra y desaparece. Devuelve si cabía.</summary>
    public bool GiveTo(SpellBar bar)
    {
        if (bar == null || !bar.Add(spell)) return false;
        gameObject.SetActive(false);
        if (Application.isPlaying) Destroy(gameObject);
        return true;
    }

    void Update()
    {
        if (visual == null) return;
        visual.localRotation = Quaternion.Euler(0f, Time.time * 60f, 0f);
        visual.localPosition = new Vector3(0f, 0.9f + Mathf.Sin(Time.time * 2f) * 0.05f, 0f);
    }
}
