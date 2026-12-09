using System;
using ProcGen;
using UnityEngine;

/// <summary>
/// Cofre del mapa. Al colocarse (semilla) decide si lleva algo: 'itemChance' de que salga un objeto de 'pool'.
/// Con F se abre la tapa y, si lleva algo, aparece dentro (se coge con F). Abierto ya no se cierra.
/// Tiene física (Rigidbody + Grabbable): se empuja, lo apartan las puertas y las explosiones; abierto se puede agarrar.
/// Online: lo que lleva sale de la semilla (igual en todos); abrirlo pasa por <see cref="OpenRequest"/> (lo decide el host).
/// La posición la simula el host, como cualquier objeto físico.
/// </summary>
public class LootChest : MonoBehaviour, IInteractable, IPlacedProp
{
    /// <summary>Qué pasa al pedir abrirlo. Por defecto: se abre en local.</summary>
    public static Func<LootChest, bool> OpenRequest = c => { c.Open(); return true; };
    /// <summary>Se ha abierto (con lo que había dentro, o null).</summary>
    public static event Action<LootChest, GameObject> Opened;

    public LootPool pool;
    [Range(0f, 1f)] public float itemChance = 0.25f;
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
        Content = LootPool.Roll(pool, itemChance, new PcgRandom((ulong)(uint)seed ^ 0xC0FFEEul));
    }

    public string GetPrompt(Interactor who) => "Abrir cofre";
    public bool CanInteract(Interactor who) => !IsOpen;
    public void Interact(Interactor who) => OpenRequest(this);

    public void Open()
    {
        if (IsOpen) return;
        IsOpen = true;
        if (Content != null)
        {
            var p = itemPoint != null ? itemPoint : transform;
            // No cuelga del cofre: el cofre tiene física y un Rigidbody dentro de otro se lleva mal. Cuelga del módulo.
            Item = Instantiate(Content, p.position, p.rotation * Quaternion.Euler(0f, 30f, 0f), transform.parent);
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
