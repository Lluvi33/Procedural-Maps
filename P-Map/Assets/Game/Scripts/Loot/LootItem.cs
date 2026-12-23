using System;
using UnityEngine;

/// <summary>
/// Objeto de botín de relleno (bolsa de oro, gema, poción...): con F se coge.
/// Qué hace al cogerlo (inventario, valor, efectos) es de la lógica de juego (Jordi): <see cref="PickupRequest"/> y <see cref="PickedUp"/>.
/// Por defecto solo lo avisa en la consola y desaparece.
/// Online: el cliente pide cogerlo y el host decide quién se lo lleva.
/// </summary>
public class LootItem : MonoBehaviour, IPickup
{
    /// <summary>Qué pasa al pedir cogerlo. Por defecto: se coge en local.</summary>
    public static Func<LootItem, Interactor, bool> PickupRequest = (item, who) => { item.Take(who); return true; };
    /// <summary>Alguien lo ha cogido (para el inventario).</summary>
    public static event Action<LootItem, Interactor> PickedUp;

    public string displayName = "Objeto";
    [Tooltip("Identificador para la lógica de juego (p. ej. \"gold\", \"gem\").")]
    public string itemId = "item";

    [Header("Bendito / maldito (2026-12-16, pruebas)")]
    [Tooltip("Efecto mientras está en la bolsa (Inventory). None = neutro. Si no se ha tirado, se tira al aparecer en Play.")]
    public ItemEffect effect = ItemEffect.None;
    [Tooltip("Ya se ha decidido si es bendito o maldito (las copias no se vuelven a tirar).")]
    public bool effectRolled;
    [Range(0f, 1f)] public static float blessedChance = 0.12f;
    [Range(0f, 1f)] public static float cursedChance = 0.12f;

    public bool Blessed => ItemEffects.IsBlessing(effect);
    public bool Cursed => ItemEffects.IsCurse(effect);
    /// <summary>Lo que vale de más por estar maldito (la guía: Pesadez +50 %, Avaricia +150 %...).</summary>
    public float ValueMultiplier => 1f + ItemEffects.ValueBonus(effect);

    void Awake() => ImpactNoise.Ensure(gameObject);   // suena al caer (monstruos, 2026-12-16)

    void Start()
    {
        if (!Application.isPlaying) return;
        if (!effectRolled)
        {
            effectRolled = true;
            // De la posición: igual en todos los equipos (online) para el mismo sitio.
            var p = transform.position;
            uint h = (uint)(Mathf.RoundToInt(p.x * 100f) * 73856093 ^ Mathf.RoundToInt(p.z * 100f) * 19349663 ^ Mathf.RoundToInt(p.y * 100f) * 83492791 ^ itemId.GetHashCode());
            h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15;
            if (itemId != "potion") effect = ItemEffects.Roll(h, blessedChance, cursedChance);   // va a la barra, no a la bolsa: no haría nada
        }
        if (GetComponentInParent<Inventory>(true) == null) Matter.Apply(gameObject, BurnableWood.Kind.Item);   // el báculo es de madera: arde
        if (effect != ItemEffect.None) ItemEffects.AddGlow(this);
    }

    public string GetPrompt(Interactor who) => effect == ItemEffect.None ? $"Coger {displayName}" : $"Coger {displayName} (brilla {(Blessed ? "dorado" : "violeta")})";
    public bool CanInteract(Interactor who) => true;
    /// <summary>La bolsa (Inventory) dice si cabe; si no, no se coge.</summary>
    public static Func<LootItem, Interactor, bool> CanTake = (item, who) => true;
    public void Interact(Interactor who) { if (CanTake(this, who)) PickupRequest(this, who); }

    /// <summary>Se lo lleva 'who' (null en los tests).</summary>
    public void Take(Interactor who)
    {
        Debug.Log($"[Loot] Cogido: {displayName} ({itemId})");
        PickedUp?.Invoke(this, who);
        gameObject.SetActive(false);
        if (Application.isPlaying) Destroy(gameObject);
    }
}
