using System;
using ProcGen;
using UnityEngine;

/// <summary>
/// Cofre del mapa. Al colocarse (semilla) decide si lleva algo: 'fillChance' de que salga un objeto de 'pool'.
/// Con F se abre la tapa y, si lleva algo, aparece dentro. Otra F lo coge, mirando al objeto o a cualquier parte del cofre:
/// no hay que acertar en algo de 6 cm. Abierto ya no se cierra.
/// Tiene física (Rigidbody + Grabbable): se empuja, lo apartan las puertas y las explosiones; abierto y vacío se puede agarrar
/// (manteniendo F).
/// Online: lo que lleva sale de la semilla (igual en todos); abrirlo pasa por <see cref="OpenRequest"/> (lo decide el host).
/// La posición la simula el host, como cualquier objeto físico.
/// </summary>
public class LootChest : MonoBehaviour, IInteractable, IInteractHint, IPlacedProp
{
    /// <summary>Qué pasa al pedir abrirlo. Por defecto: se abre en local.</summary>
    public static Func<LootChest, bool> OpenRequest = c => { c.Open(); return true; };
    /// <summary>Se ha abierto (con lo que había dentro, o null).</summary>
    public static event Action<LootChest, GameObject> Opened;

    public LootPool pool;
    [Tooltip("Probabilidad de llevar algo. 2026-12-23 (\"demasiados items\"): 0,3; antes 0,4 en 'itemChance' (renombrado: el prefab lo tenía guardado).")]
    [Range(0f, 1f)] public float fillChance = 0.3f;
    [Tooltip("Lo más largo que cabe dentro (m). Lo que mide más (el báculo) no sale en cofres.")]
    public float maxItemLength = 0.7f;
    [Tooltip("Tapa: gira en su X local (bisagra atrás).")]
    public Transform lid;
    public float openAngle = 105f;
    [Tooltip("Grados por segundo.")]
    public float openSpeed = 260f;
    [Tooltip("Dónde aparece lo de dentro.")]
    public Transform itemPoint;

    /// <summary>Lo que lleva (prefab), decidido al colocarlo. Null = vacío.</summary>
    public GameObject Content { get; private set; }
    public bool IsOpen { get; private set; }
    /// <summary>El objeto que ha salido al abrirlo.</summary>
    public GameObject Item { get; private set; }
    public float LidAngle { get; private set; }

    public void OnPlaced(int seed)
    {
        Content = LootPool.Roll(pool, fillChance, new PcgRandom((ulong)(uint)seed ^ 0xC0FFEEul), maxItemLength);
    }

    /// <summary>Lo que salió al abrirlo, si sigue dentro (nadie lo ha cogido ni se ha caído fuera).</summary>
    IInteractable ItemInside
    {
        get
        {
            if (!IsOpen || Item == null || !Item.activeInHierarchy) return null;
            var p = transform.InverseTransformPoint(Item.transform.position);
            bool inside = Mathf.Abs(p.x) < 0.45f && Mathf.Abs(p.z) < 0.3f && p.y > -0.05f && p.y < 0.6f;
            return inside ? Item.GetComponent<IInteractable>() : null;
        }
    }

    public string GetPrompt(Interactor who) => IsOpen ? ItemInside?.GetPrompt(who) : "Abrir cofre";
    public bool CanInteract(Interactor who) => !IsOpen || (ItemInside?.CanInteract(who) ?? false);
    public void Interact(Interactor who)
    {
        if (IsOpen) ItemInside?.Interact(who); else OpenRequest(this);
    }

    public string GetHint(Interactor who)
    {
        var item = ItemInside;
        return item != null ? (item as IInteractHint)?.GetHint(who) : IsOpen ? "Cofre vacío" : null;
    }

    public void Open()
    {
        if (IsOpen) return;
        IsOpen = true;
        // La tapa abierta no choca: empujaba lo de dentro al salir, daba contra la pared de detrás y tapaba la mira.
        if (lid != null) foreach (var c in lid.GetComponentsInChildren<Collider>()) c.enabled = false;
        if (Content != null)
        {
            var p = itemPoint != null ? itemPoint : transform;
            // No cuelga del cofre: el cofre tiene física y un Rigidbody dentro de otro se lleva mal. Cuelga del módulo.
            // Lo largo (espada) va recto, a lo largo del cofre; lo demás, algo girado.
            float yaw = LootPool.Length(Content) > 0.4f ? 0f : 30f;
            Item = Instantiate(Content, p.position, p.rotation * Quaternion.Euler(0f, yaw, 0f), transform.parent);
            Item.name = Content.name;
        }
        Opened?.Invoke(this, Item);
    }

    void Update() => Step(Time.deltaTime);

    /// <summary>Mueve la tapa (público para los tests).</summary>
    public void Step(float dt)
    {
        if (lid == null) return;
        float target = IsOpen ? openAngle : 0f;
        if (Mathf.Approximately(LidAngle, target)) return;
        LidAngle = Mathf.MoveTowards(LidAngle, target, openSpeed * dt);
        lid.localRotation = Quaternion.Euler(-LidAngle, 0f, 0f);
    }
}
