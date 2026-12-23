using System;
using System.Collections.Generic;
using ProcGen;
using UnityEngine;

/// <summary>
/// Mueble para registrar (2026-12-22, petición: "más cofres sin items en las salas, que el jugador tenga que buscar un poco;
/// algunos juntos u otro tipo de muebles que lo contengan"): armario y cómoda (se abren, <see cref="SearchSpot"/>) o caja de
/// madera (se rompe: espada, lanzarla, una explosión). Los construye <see cref="Templates"/> con primitivas en runtime y los
/// coloca <see cref="DungeonEvents"/> con las reglas del <see cref="PropPlacer"/> (pegados a la pared, sin cerrar el paso). Con
/// física y de madera: arden y sueltan lo que llevan.
/// </summary>
public partial class Furniture : MonoBehaviour, IPlacedProp, IInteractHint, IInteractable
{
    /// <summary>Se ha roto una caja (con lo que había, o null).</summary>
    public static event Action<Furniture, GameObject> Broken;

    public LootPool pool;
    [Tooltip("Es una caja: se rompe en vez de abrirse.")]
    public bool crate;
    [Range(0f, 1f)] public float crateChance = 0.1f;
    public float breakSpeed = 5f;

    GameObject _content;
    bool _broken;
    /// <summary>Lo que lleva la caja (null = nada). Se puede cambiar para esconder algo (la llave).</summary>
    public GameObject CrateContent { get => _content; set => _content = value; }

    public void OnPlaced(int seed)
    {
        var rng = new PcgRandom((ulong)(uint)seed ^ 0xF00D5ul);
        if (crate) _content = LootPool.Roll(pool, crateChance, rng, 0.45f);
        foreach (var s in GetComponentsInChildren<SearchSpot>()) s.Content = LootPool.Roll(pool, s.itemChance, rng, s.maxItemLength);
    }

    void Start()
    {
        var h = GetComponent<Health>();
        if (crate && h != null) h.Died += (_, d) => Break();
    }

    void OnCollisionEnter(Collision c)
    {
        if (!crate || _broken || c.relativeVelocity.magnitude < breakSpeed) return;
        var g = GetComponent<Grabbable>();
        if (g != null && g.IsHeld) return;
        Break();
    }

    /// <summary>La caja se rompe y suelta lo que lleva.</summary>
    public void Break()
    {
        if (_broken) return;
        _broken = true;
        var g = GetComponent<Grabbable>();
        if (g != null) g.ForceRelease();
        foreach (var c in GetComponentsInChildren<Collider>()) c.enabled = false;
        GameObject item = null;
        if (_content != null)
        {
            item = Instantiate(_content, transform.position + Vector3.up * 0.25f, Quaternion.Euler(0f, transform.eulerAngles.y, 0f), transform.parent);
            item.name = _content.name;
        }
        for (int i = 0; i < 14; i++)
            Motes.Emit(transform.position + Vector3.up * 0.25f + UnityEngine.Random.insideUnitSphere * 0.2f, UnityEngine.Random.insideUnitSphere * 2.5f + Vector3.up * 1.5f,
                       UnityEngine.Random.Range(0.4f, 0.8f), UnityEngine.Random.Range(0.04f, 0.09f), Templates.Wood, 9f);
        SoundFX.Play(SoundFX.Slam, transform.position, 0.5f, 1.7f, 20f);
        Noise.Emit(transform.position, 0.7f, NoiseKind.Impact, gameObject);
        Broken?.Invoke(this, item);
        Destroy(gameObject);
    }

    /// <summary>Se ha quemado: cae lo que llevaba (lo llama <see cref="BurnableWood"/> antes de quitarlo).</summary>
    public void SpillAll()
    {
        if (crate) { Break(); return; }
        foreach (var s in GetComponentsInChildren<SearchSpot>()) s.Spill();
    }

    // Todo el mueble responde a la F, no solo el cajón; la caja solo avisa (se agarra y se lanza como cualquier objeto).
    SearchSpot _spot;
    SearchSpot Spot => _spot != null ? _spot : crate ? null : (_spot = GetComponentInChildren<SearchSpot>());
    public string GetPrompt(Interactor who) => Spot != null ? Spot.GetPrompt(who) : null;
    public bool CanInteract(Interactor who) => Spot != null && Spot.CanInteract(who);
    public void Interact(Interactor who) { if (Spot != null) Spot.Interact(who); }
    public string GetHint(Interactor who) => crate ? "Caja: rómpela (lánzala o quémala)" : Spot != null ? Spot.GetHint(who) : null;
}
