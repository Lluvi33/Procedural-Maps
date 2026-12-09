using ProcGen;
using UnityEngine;

/// <summary>
/// Mesa del mapa: al colocarse (semilla) hay 'itemChance' de que tenga un objeto de 'pool' encima, en un sitio al azar del tablero.
/// Tiene física (Rigidbody + Grabbable): se empuja, la apartan las puertas, se vuelca.
/// Online: sale de la semilla, igual en todos.
/// </summary>
public class LootTable : MonoBehaviour, IPlacedProp
{
    public LootPool pool;
    [Range(0f, 1f)] public float itemChance = 0.25f;
    [Tooltip("Altura del tablero (m).")]
    public float topHeight = 0.8f;
    [Tooltip("Mitad del tablero donde puede caer el objeto (x, z), con margen.")]
    public Vector2 topHalfSize = new Vector2(0.55f, 0.28f);

    /// <summary>El objeto que hay encima (null = nada).</summary>
    public GameObject Item { get; private set; }

    public void OnPlaced(int seed)
    {
        if (Item != null) { if (Application.isPlaying) Destroy(Item); else DestroyImmediate(Item); }
        var rng = new PcgRandom((ulong)(uint)seed ^ 0x7AB1Eul);
        var prefab = LootPool.Roll(pool, itemChance, rng);
        if (prefab == null) return;
        var local = new Vector3(rng.Range(-100, 101) / 100f * topHalfSize.x, topHeight + 0.01f, rng.Range(-100, 101) / 100f * topHalfSize.y);
        // Cuelga del módulo, no de la mesa: los dos tienen física.
        Item = Instantiate(prefab, transform.TransformPoint(local), transform.rotation * Quaternion.Euler(0f, rng.Range(360), 0f), transform.parent);
        Item.name = prefab.name;
    }

    // Si se quita la mesa al recolocar (fuera de Play), se va también lo que tenía encima y nadie ha cogido.
    void OnDestroy()
    {
        if (Item != null && !Application.isPlaying) DestroyImmediate(Item);
    }
}
