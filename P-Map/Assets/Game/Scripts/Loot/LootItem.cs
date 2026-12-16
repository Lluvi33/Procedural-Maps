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

    void Awake() => ImpactNoise.Ensure(gameObject);   // suena al caer (monstruos, 2026-12-16)

    public string GetPrompt(Interactor who) => $"Coger {displayName}";
    public bool CanInteract(Interactor who) => true;
    public void Interact(Interactor who) => PickupRequest(this, who);

    /// <summary>Se lo lleva 'who' (null en los tests).</summary>
    public void Take(Interactor who)
    {
        Debug.Log($"[Loot] Cogido: {displayName} ({itemId})");
        PickedUp?.Invoke(this, who);
        gameObject.SetActive(false);
        if (Application.isPlaying) Destroy(gameObject);
    }
}
