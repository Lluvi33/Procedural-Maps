using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Algo que puede arder: antorchas (de pared y de mano), braseros, cuerdas, barriles...
/// Mientras arde, prende lo inflamable que tenga cerca (radio 'spreadRadius' alrededor de su fuego, sin pared en medio).
/// Lo que no arde necesita 'igniteTime' segundos de contacto para prenderse.
///
/// Online: el estado es dinámico → lo decide el host. Sustituye <see cref="IgniteRequest"/> por una petición al host
/// y aplica <see cref="SetBurning"/> en todos al recibir la respuesta.
/// Es [ExecuteAlways] solo para registrarse en <see cref="All"/> también fuera de Play (tests); el fuego solo avanza en Play.
/// </summary>
[ExecuteAlways]
public class Flammable : MonoBehaviour
{
    /// <summary>Todos los inflamables activos.</summary>
    public static readonly List<Flammable> All = new List<Flammable>();

    /// <summary>Se lanza cada vez que algo se enciende o se apaga.</summary>
    public static event Action<Flammable> BurningChanged;

    /// <summary>Qué pasa cuando el fuego alcanza algo. Por defecto: se enciende en local.</summary>
    public static Func<Flammable, bool> IgniteRequest = f => { f.SetBurning(true); return true; };

    [Tooltip("Objeto de la llama (malla + luz). Inactivo = apagado. Opcional.")]
    public GameObject flame;
    [Tooltip("Dónde está el fuego (distancias de contagio). Vacío = el propio objeto.")]
    public Transform firePoint;
    public bool startBurning;

    [Tooltip("Radio del área que arde, para cosas en el suelo (charco de aceite, brasas). 0 = un punto.")]
    public float catchRadius = 0f;

    [Header("Prenderse")]
    public bool canIgnite = true;
    [Tooltip("Segundos de contacto con un fuego para prenderse.")]
    public float igniteTime = 0.3f;

    [Header("Contagiar")]
    public bool spreadsFire = true;
    [Tooltip("Distancia (m) entre fuegos a la que contagia.")]
    public float spreadRadius = 0.5f;

    [Header("Consumirse")]
    [Tooltip("Segundos que arde antes de consumirse. Negativo = no se consume.")]
    public float burnTime = -1f;
    [Tooltip("Al consumirse: destruir el objeto (cuerdas...). Si no, solo se apaga.")]
    public bool destroyWhenBurnedOut;

    public event Action<Flammable> Ignited;
    public event Action<Flammable> Extinguished;
    public event Action<Flammable> BurnedOut;

    public bool IsBurning { get; private set; }
    public float BurningFor { get; private set; }

    /// <summary>Contacto acumulado con un fuego (segundos).</summary>
    [NonSerialized] public float contact;

    /// <summary>Colliders de esta jerarquía no tapan la línea de visión del fuego (p. ej. el jugador que la lleva).</summary>
    [NonSerialized] public Transform lineOfSightIgnore;

    // ---- objetos con volumen (muebles, objetos): el contacto se mide a su caja, no al centro
    [NonSerialized] public Transform contactSpace;
    [NonSerialized] public Bounds contactBox;
    /// <summary>Fuegos que ya tenía al lado al colocarlo: no lo prenden mientras siga ahí.</summary>
    [NonSerialized] public List<Flammable> harmless;

    /// <summary>El punto de este objeto más cercano a 'from'.</summary>
    public Vector3 ContactPoint(Vector3 from) => contactSpace == null ? FirePosition :
        contactSpace.TransformPoint(contactBox.ClosestPoint(contactSpace.InverseTransformPoint(from)));

    /// <summary>Distancia de un fuego (disco de radio 'ra' en 'from') a este objeto.</summary>
    public float GapTo(Vector3 from, float ra) =>
        contactSpace == null ? FireSystem.Gap(from, ra, FirePosition, catchRadius) : FireSystem.Gap(from, ra, ContactPoint(from), 0f);

    int _exposedFrame = -1;

    float _wetUntil;
    /// <summary>Mojado: no prende hasta que se seca (si no, el agua y un fuego de al lado lo apagaban y encendían sin parar).</summary>
    public bool IsWet => Application.isPlaying && Time.time < _wetUntil;
    public void Wet(float seconds) => _wetUntil = Mathf.Max(_wetUntil, Time.time + seconds);

    public Vector3 FirePosition => firePoint != null ? firePoint.position : transform.position;

    void Awake()
    {
        if (Application.isPlaying && startBurning && !IsBurning) SetBurning(true, true);
    }

    void OnEnable() { if (!All.Contains(this)) All.Add(this); }
    void OnDisable() => All.Remove(this);

    public void SetBurning(bool burning, bool instant = false)
    {
        bool changed = IsBurning != burning;
        IsBurning = burning;
        contact = 0f;
        if (burning && changed) BurningFor = 0f;
        if (flame != null)
        {
            if (flame.activeSelf != burning) flame.SetActive(burning);
            if (burning && instant) flame.GetComponent<TorchFlame>()?.SnapFull();
        }
        if (!changed) return;
        if (burning) Ignited?.Invoke(this); else Extinguished?.Invoke(this);
        BurningChanged?.Invoke(this);
    }

    /// <summary>Un fuego cercano le da 'dt' segundos de contacto. Devuelve true si con eso se pidió encenderlo.</summary>
    public bool Expose(float dt)
    {
        if (IsBurning || !canIgnite || IsWet) return false;
        _exposedFrame = Time.frameCount;
        contact += dt;
        return contact >= igniteTime && IgniteRequest(this);
    }

    void Update()
    {
        if (!IsBurning || !Application.isPlaying) return;
        float dt = Time.deltaTime;
        BurningFor += dt;
        if (spreadsFire) FireSystem.Spread(this, dt);
        if (burnTime >= 0f && BurningFor >= burnTime) BurnOut();
    }

    void LateUpdate()
    {
        // Sin fuego cerca este frame: el contacto se va perdiendo.
        if (Application.isPlaying && !IsBurning && contact > 0f && _exposedFrame != Time.frameCount)
            contact = Mathf.Max(0f, contact - Time.deltaTime);
    }

    public void BurnOut()
    {
        SetBurning(false);
        BurnedOut?.Invoke(this);
        if (destroyWhenBurnedOut)
        {
            if (Application.isPlaying) Destroy(gameObject); else DestroyImmediate(gameObject);
        }
    }
}
