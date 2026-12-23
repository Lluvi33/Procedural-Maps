using ProcGen;
using UnityEngine;

/// <summary>
/// Botín suelto por el suelo (2026-12-16, petición: "coloca algunos items más"). Lo pone el PropPlacer (entrada "Loot")
/// arrimado a una pared; al colocarse (semilla) saca un objeto de 'pool' y lo deja aquí, tumbado. Lo largo (espada,
/// báculo) va a lo largo de la pared para no meterse en ella. Sin collider propio: no estorba.
/// Online: sale de la semilla, igual en todos (cogerlo pasa por LootItem/SpellPickup, como el de cofres y mesas).
/// </summary>
public class LootSpot : MonoBehaviour, IPlacedProp
{
    public LootPool pool;
    [Tooltip("2026-12-23 (\"demasiados items\"): 0,2; antes siempre (1 en 'itemChance', renombrado: el prefab lo tenía guardado).")]
    [Range(0f, 1f)] public float fillChance = 0.2f;

    /// <summary>El objeto que ha salido (null = nada, o ya lo han cogido).</summary>
    public GameObject Item { get; private set; }

    public void OnPlaced(int seed)
    {
        if (Item != null) { if (Application.isPlaying) Destroy(Item); else DestroyImmediate(Item); }
        var rng = new PcgRandom((ulong)(uint)seed ^ 0x5B07ul);
        var prefab = LootPool.Roll(pool, fillChance, rng);
        if (prefab == null) return;
        int angle = rng.Range(360);
        // El sitio mira a la sala (+Z) con su X a lo largo de la pared; los objetos largos están tumbados a lo largo de su X.
        if (LootPool.Length(prefab) > 0.5f) angle = (angle < 180 ? 0 : 180) + (angle % 16) - 8;
        // Hijo del sitio (que no tiene física): al recolocar el mapa se va con él.
        Item = Instantiate(prefab, transform.position + Vector3.up * 0.01f, transform.rotation * Quaternion.Euler(0f, angle, 0f), transform);
        Item.name = prefab.name;
    }
}
