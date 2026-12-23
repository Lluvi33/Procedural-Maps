using UnityEngine;

/// <summary>
/// Una poción en la barra de acción (2026-12-23, petición: "que haya pociones en la otra mano, no solo los pergaminos; que se guarden en
/// otro inventario que solo se ve en la barra de acción"). Va en la misma barra y se maneja igual (<see cref="SpellBar"/>): clic derecho la
/// saca, clic izquierdo la bebe. No necesita fuego y no ocupa sitio en la bolsa.
/// Otra poción nueva: otra clase o asset como este (Jordi).
/// </summary>
public class PotionSpell : Spell
{
    static PotionSpell _health;

    /// <summary>La de vida, la única de momento. Lo que cura lo dice la expedición (<see cref="Expedition.potionHeal"/>).</summary>
    public static PotionSpell Healing
    {
        get
        {
            if (_health != null) return _health;
            _health = CreateInstance<PotionSpell>();
            _health.name = "PotionHealing";
            _health.hideFlags = HideFlags.HideAndDontSave;
            _health.displayName = "Poción de vida";
            _health.color = new Color(0.9f, 0.16f, 0.2f);
            _health.cooldown = 0.3f;
            return _health;
        }
    }

    public float Heal => Expedition.Instance != null ? Expedition.Instance.potionHeal : 30f;

    public override bool NeedsFire => false;
    public override float UseTime => 0.75f;
    public override bool Quiet => true;
    public override string Verb => "beber";

    public override string WhyNot(Transform owner)
    {
        var h = owner != null ? owner.GetComponent<Health>() : null;
        return h != null && h.Current >= h.max - 0.5f ? "Ya tienes la vida llena" : null;
    }

    public override bool Cast(SpellCaster caster)
    {
        var h = caster.owner != null ? caster.owner.GetComponent<Health>() : null;
        if (h == null || h.IsDead) return false;
        float before = h.Current;
        h.Heal(Heal);
        var inv = caster.owner.GetComponent<Inventory>();
        if (inv != null) inv.Say($"+{h.Current - before:0} de vida", ItemIcons.Of(this));
        PlaytestLog.Write("POCIÓN", $"Vida {before:0} → {h.Current:0}.");
        return true;
    }
}
