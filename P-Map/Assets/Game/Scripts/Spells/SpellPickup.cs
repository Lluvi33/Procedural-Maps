using UnityEngine;

/// <summary>
/// Un pergamino tirado por el mapa: con F se suma a su montón de la barra del jugador (<see cref="SpellBar"/>). Es de un
/// solo uso (2026-12-16; antes se aprendía el hechizo para siempre y uno repetido no se cogía).
/// Dónde y cuáles aparecen es del loot (lógica de juego); esto es solo el objeto del mundo.
/// </summary>
public class SpellPickup : MonoBehaviour, IPickup, IInteractHint
{
    public Spell spell;
    [Tooltip("Gira y flota para que se vea.")]
    public Transform visual;

    public string GetPrompt(Interactor who) => spell != null ? $"Coger pergamino: {spell.displayName}" : null;

    public bool CanInteract(Interactor who)
    {
        var bar = who != null ? who.GetComponent<SpellBar>() : null;
        return spell != null && bar != null && bar.CanAdd(spell);
    }

    /// <summary>Barra llena de tipos distintos: si no, parecería que no se deja coger.</summary>
    public string GetHint(Interactor who)
    {
        var bar = who != null ? who.GetComponent<SpellBar>() : null;
        return spell != null && bar != null && !bar.CanAdd(spell) ? "No caben más tipos de pergamino" : null;
    }

    void Awake() => ImpactNoise.Ensure(gameObject);
    void Start() => Matter.Apply(gameObject, BurnableWood.Kind.Item);   // papel: arde

    public void Interact(Interactor who) => GiveTo(who.GetComponent<SpellBar>());

    /// <summary>Lo mete en la barra y desaparece. Devuelve si cabía.</summary>
    public bool GiveTo(SpellBar bar)
    {
        if (bar == null || !bar.Add(spell)) return false;
        PlaytestLog.Write("PERGAMINO", $"Coge {spell.displayName}{(transform.parent != null && transform.parent.name == "DungeonEvents" ? " (de la biblioteca)" : "")}. Tiene {bar.Total(spell)}.");
        var inv = bar.Owner.GetComponent<Inventory>();
        if (inv != null) inv.Say(spell.displayName, ItemIcons.Of(spell), spell.NeedsFire ? "Clic der. sacarlo · clic izq. quemarlo con la antorcha" : "Clic der. sacarlo · clic izq. leerlo (sin fuego)");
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
