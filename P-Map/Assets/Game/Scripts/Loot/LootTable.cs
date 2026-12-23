using ProcGen;
using UnityEngine;

/// <summary>
/// Mesa del mapa: al colocarse (semilla) hay 'fillChance' de que tenga un objeto de 'pool' encima, en un sitio al azar del tablero.
/// Tiene física (Rigidbody + Grabbable): se empuja, la apartan las puertas, se vuelca.
/// Online: sale de la semilla, igual en todos.
/// </summary>
public class LootTable : MonoBehaviour, IPlacedProp
{
    public LootPool pool;
    [Tooltip("Probabilidad de tener algo encima. 2026-12-23 (el usuario: \"demasiados items en general\"): 0,12; antes 0,35 en 'itemChance' (renombrado: el prefab lo tenía guardado).")]
    [Range(0f, 1f)] public float fillChance = 0.12f;
    [Tooltip("Debajo se puede uno esconder (una estantería, no).")]
    public bool hideUnder = true;
    [Tooltip("Lo más largo que cabe encima (m).")]
    public float maxItemLength = 1.36f;
    [Tooltip("Altura del tablero (m).")]
    public float topHeight = 0.8f;
    [Tooltip("Mitad del tablero donde puede caer el objeto (x, z), con margen.")]
    public Vector2 topHalfSize = new Vector2(0.55f, 0.28f);

    /// <summary>El objeto que hay encima (null = nada).</summary>
    public GameObject Item { get; private set; }

    // Debajo caben un jugador tumbado y los monstruos lo saben (2026-12-22).
    void Start()
    {
        if (!Application.isPlaying || !hideUnder || GetComponent<HidingSpot>() != null) return;
        HidingSpot.Add(gameObject, "mesa", new Bounds(new Vector3(0f, 0.4f, 0f), new Vector3(1.4f, 0.8f, 0.8f)), 0.7f, new Vector3(1.4f, topHeight, 0.8f));
    }

    public void OnPlaced(int seed)
    {
        if (Item != null) { if (Application.isPlaying) Destroy(Item); else DestroyImmediate(Item); }
        var rng = new PcgRandom((ulong)(uint)seed ^ 0x7AB1Eul);
        var prefab = LootPool.Roll(pool, fillChance, rng, maxItemLength);
        if (prefab == null) return;
        float sx = rng.Range(-100, 101) / 100f, sz = rng.Range(-100, 101) / 100f;
        int angle = rng.Range(360);
        // Lo largo (espada, báculo) va a lo largo del tablero y sin salirse; lo demás, en cualquier sitio y giro.
        float half = LootPool.Length(prefab) / 2f;
        float hx = topHalfSize.x, hz = topHalfSize.y;
        if (half > 0.25f)
        {
            hx = Mathf.Max(0f, topHalfSize.x + 0.15f - half);
            angle = (angle < 180 ? 0 : 180) + (angle % 20) - 10;
        }
        var local = new Vector3(sx * hx, topHeight + 0.01f, sz * hz);
        // Cuelga del módulo, no de la mesa: los dos tienen física.
        Item = Instantiate(prefab, transform.TransformPoint(local), transform.rotation * Quaternion.Euler(0f, angle, 0f), transform.parent);
        Item.name = prefab.name;
    }

    // Si se quita la mesa al recolocar (fuera de Play), se va también lo que tenía encima y nadie ha cogido.
    void OnDestroy()
    {
        if (Item != null && !Application.isPlaying) DestroyImmediate(Item);
    }
}
