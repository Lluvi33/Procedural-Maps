using System;
using UnityEngine;

/// <summary>
/// Un sitio donde mirar: las puertas de un armario o un cajón de una cómoda (2026-12-22, petición: "que el jugador tenga que
/// buscar un poco"). F lo abre; si había algo, aparece dentro y otra F lo coge. Casi siempre está vacío. Hace algo de ruido.
/// Online: lo que lleva sale de la semilla; abrirlo pasa por <see cref="OpenRequest"/>.
/// </summary>
public class SearchSpot : MonoBehaviour, IInteractable, IInteractHint
{
    public static Func<SearchSpot, bool> OpenRequest = s => { s.Open(); return true; };
    /// <summary>Se ha registrado (con lo que había, o null).</summary>
    public static event Action<SearchSpot, GameObject> Opened;

    public string label = "cajón";
    public string verb = "Abrir";
    [Tooltip("Armario en el que además te puedes esconder: las puertas las mueve él.")]
    public Closet closet;
    [Tooltip("Lo que se aplasta al registrarlo (un saco que se vacía).")]
    public Transform squash;
    [Range(0f, 1f)] public float itemChance = 0.1f;
    public float maxItemLength = 0.7f;
    [Tooltip("Puertas que giran al abrir (en Y local) y cuánto cada una.")]
    public Transform[] doors = new Transform[0];
    public float[] doorAngles = new float[0];
    [Tooltip("Lo que sale el cajón hacia fuera (m). 0 = no es un cajón.")]
    public float slide;
    public Transform itemPoint;

    /// <summary>Lo que lleva (prefab). Null = vacío.</summary>
    public GameObject Content { get; set; }
    public GameObject Item { get; private set; }
    public bool IsOpen { get; private set; }
    float _t;
    bool _done;
    Vector3 _closed;

    void Awake() => _closed = transform.localPosition;

    IInteractable ItemInside => _done && Item != null && Item.activeInHierarchy && itemPoint != null &&
                                (Item.transform.position - itemPoint.position).sqrMagnitude < 0.25f ? Item.GetComponent<IInteractable>() : null;

    /// <summary>Lo de dentro, si se puede coger ahora. En el armario hay que mirarlo: si no, la F es para esconderse.</summary>
    IInteractable Takeable(Interactor who)
    {
        var item = ItemInside;
        if (item == null || !item.CanInteract(who)) return null;
        if (closet != null && Vector3.Cross(who.transform.forward, Item.transform.position - who.transform.position).magnitude > 0.35f) return null;
        return item;
    }

    public string GetPrompt(Interactor who)
    {
        if (closet != null && closet.Holds(who)) return closet.IsOpen ? "Cerrar el armario" : "Salir del armario";
        if (!IsOpen) return $"{verb} {label}";
        return Takeable(who)?.GetPrompt(who) ?? (closet != null ? "Esconderte en el armario" : null);
    }

    public bool CanInteract(Interactor who) => !IsOpen || Takeable(who) != null || (closet != null && _done && closet.Free(who));

    public void Interact(Interactor who)
    {
        if (closet != null && closet.Holds(who)) { if (closet.IsOpen) closet.Shut(); else closet.Open(false); return; }
        if (!IsOpen) { OpenRequest(this); return; }
        var item = Takeable(who);
        if (item != null) item.Interact(who);
        else if (closet != null) closet.Enter(who);
    }

    public string GetHint(Interactor who)
    {
        if (!_done) return null;
        if (closet != null) return closet.Free(who) ? null : "Ya hay alguien dentro";
        var item = ItemInside;
        return item != null ? (item as IInteractHint)?.GetHint(who) : "Vacío";
    }

    public void Open()
    {
        if (IsOpen) return;
        IsOpen = true;
        if (closet != null) { closet.Open(false); return; }
        // Las puertas abiertas no chocan (como la tapa del cofre): taparían la mira y empujarían al que mira.
        foreach (var d in doors) if (d != null) foreach (var c in d.GetComponentsInChildren<Collider>()) c.enabled = false;
        SoundFX.Play(SoundFX.StoneClick, transform.position, 0.35f, slide > 0f ? 1.5f : 0.8f, 12f);
        Noise.Emit(transform.position, 0.3f, NoiseKind.Other, gameObject);
    }

    void Update()
    {
        if (closet != null && closet.IsOpen) IsOpen = true;   // también si lo abre un monstruo
        if (!IsOpen || _done) return;
        _t = Mathf.MoveTowards(_t, 1f, Time.deltaTime / 0.35f);
        float k = 1f - (1f - _t) * (1f - _t);
        for (int i = 0; i < doors.Length && i < doorAngles.Length; i++) if (doors[i] != null) doors[i].localRotation = Quaternion.Euler(0f, doorAngles[i] * k, 0f);
        if (slide > 0f) transform.localPosition = _closed + Vector3.forward * slide * k;
        if (squash != null) squash.localScale = new Vector3(1f + 0.12f * k, 1f - 0.45f * k, 1f + 0.12f * k);
        if (_t < 1f) return;
        _done = true;
        if (Content != null) Item = Put(itemPoint != null ? itemPoint.position : transform.position);
        Opened?.Invoke(this, Item);
    }

    GameObject Put(Vector3 at)
    {
        var root = GetComponentInParent<Furniture>();
        var parent = root != null ? root.transform.parent : transform.parent;   // del módulo, no del mueble (los dos tienen física)
        var item = Instantiate(Content, at, itemPoint != null ? itemPoint.rotation : transform.rotation, parent);
        item.name = Content.name;
        return item;
    }

    /// <summary>El mueble se rompe (arde): lo que quedaba dentro cae.</summary>
    public void Spill()
    {
        if (_done || Content == null) return;
        _done = IsOpen = true;
        Item = Put(transform.position + Vector3.up * 0.2f);
    }
}
