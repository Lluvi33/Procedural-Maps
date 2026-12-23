using UnityEngine;

/// <summary>
/// Visibilidad estilo R.E.P.O., parte 1 (luz): la antorcha del jugador es una luz puntual omnidireccional, cálida,
/// con sombras y alcance corto; y la luz ambiente es casi negra.
/// Va en la mano (el objeto con <see cref="HandTorch"/>). Ajusta la luz de la antorcha que lleva (en la mano o guardada)
/// y, al soltarla, le devuelve sus valores (una antorcha tirada vuelve a ser una antorcha normal).
///
/// 2026-12-22 (el usuario: "la luz de las antorchas es casi inútil, deberían iluminar hasta mucho más lejos"): 4/7 → 6/18, y
/// el tope junto a superficies ya no la apaga: con 2, el suelo a 1,2 m la bajaba siempre y una pared a 0,5 m la dejaba al 12 %.
/// La distancia de visión NO depende de esto: la marca la niebla (<see cref="DistanceFog"/>).
/// Solo actúa en Play.
/// </summary>
[DisallowMultipleComponent]
public class TorchLighting : MonoBehaviour
{
    [Tooltip("Mano del jugador. Vacío = la de este objeto (o la primera de sus hijos/padres).")]
    public HandTorch hand;

    [Header("Antorcha del jugador (Point Light)")]
    [Tooltip("Torch Intensity: intensidad de la luz (antes del parpadeo).")]
    [Min(0f)] public float torchIntensity = 6f;
    [Tooltip("Torch Range (m): donde la luz llega a 0. Además, la sala entera se ilumina: RoomGlow.")]
    [Min(0.5f)] public float torchRange = 18f;
    [Tooltip("Torch Color: cálido / anaranjado.")]
    public Color torchColor = new Color(1f, 0.58f, 0.28f);
    [Tooltip("Torch Shadow Strength: 1 = sombras negras, 0 = sin sombra (la luz atravesaría paredes: no bajar mucho).")]
    [Range(0f, 1f)] public float torchShadowStrength = 1f;

    [Tooltip("Luz máxima sobre lo más cercano (TorchFlame.maxSurfaceLight) y lo más que puede bajar por estar pegada a algo.")]
    public float surfaceLight = 5f;
    [Range(0f, 1f)] public float minDim = 0.35f;

    [Header("Oscuridad ambiental")]
    [Tooltip("Ambient Lighting: luz donde no llega ningún fuego (energía lineal). 0,06 ≈ 6-8 % de una pared a 2 m de la antorcha. " +
             "Se escribe en TorchOnlyLighting.baseLight. 0 = negro total.")]
    [Range(0f, 0.3f)] public float ambientLighting = 0.018f;   // 2026-12-22: algo más oscuro (antes 0,03): los fuegos iluminan mucho más
    [Tooltip("La misma luz cuando al jugador no le llega NINGUNA fuente (ni suya ni del mapa): los ojos se acostumbran. 2026-12-23, petición: " +
             "\"cuando no hay ninguna fuente de luz es demasiado oscura; súbela un 2 %, identificar el entorno pero con mucha dificultad\". " +
             "Con antorcha o cerca de un fuego no cambia nada.")]
    [Range(0f, 0.3f)] public float darkLighting = 0.09f;   // medido en pantalla: +2 % de brillo (0,038 no se notaba)
    [Tooltip("Segundos en acostumbrarse a la oscuridad.")]
    [Min(0f)] public float adaptTime = 1.5f;
    [Tooltip("Si se desmarca, no toca la luz ambiente (la deja a TorchOnlyLighting).")]
    public bool controlAmbient = true;

    [Header("Lo pone el inventario (Visión / Oscuridad)")]
    [Tooltip("Metros de más (o de menos) de alcance de la antorcha.")]
    public float rangeBonus;
    [Tooltip("Multiplica la luz ambiente.")]
    public float ambientMultiplier = 1f;
    [Tooltip("Lo pone el entorno (2026-12-22: en una sala con gas la antorcha brilla algo más, aviso sutil). 1 = normal.")]
    public float intensityMultiplier = 1f;

    /// <summary>Lo pone una corriente de aire (<see cref="WindVent"/>): la llama tiembla antes de apagarse. 1 = normal.</summary>
    [System.NonSerialized] public float airMultiplier = 1f;

    TorchItem _applied;
    TorchFlame _flame;
    Light _light;
    float _oldIntensity, _oldRange, _oldStrength, _oldSurface, _oldMinDim;
    Color _oldColor;
    LightShadows _oldShadows;
    float _appliedAmbient = -1f, _dark;
    PlayerVisibility _seen;
    TorchOnlyLighting _only;
    float Ambient => Mathf.Lerp(ambientLighting, Mathf.Max(ambientLighting, darkLighting), Mathf.SmoothStep(0f, 1f, _dark)) * ambientMultiplier;

    void Awake()
    {
        if (hand == null) hand = GetComponent<HandTorch>();
        if (hand == null) hand = GetComponentInChildren<HandTorch>(true);
        if (hand == null) hand = GetComponentInParent<HandTorch>(true);
    }

    void OnDisable()
    {
        Restore();
        _appliedAmbient = -1f;
    }

    void OnValidate() => _appliedAmbient = -1f;   // vuelve a aplicar la luz ambiente al tocarla en el Inspector

    void LateUpdate()
    {
        var t = hand != null ? hand.Current : null;
        if (t != _applied)
        {
            Restore();
            Capture(t);
        }
        if (_light != null)
        {
            if (_flame != null)
            {
                _flame.baseIntensity = torchIntensity * intensityMultiplier * airMultiplier;   // TorchFlame hace el parpadeo sobre esto
                _flame.maxSurfaceLight = surfaceLight;
                _flame.minDim = minDim;
            }
            else _light.intensity = torchIntensity * intensityMultiplier * airMultiplier;
            _light.range = Mathf.Max(1f, torchRange + rangeBonus);
            _light.color = torchColor;
            if (_light.shadows == LightShadows.None) _light.shadows = LightShadows.Soft;
            _light.shadowStrength = torchShadowStrength;
        }
        if (!controlAmbient) return;
        if (_seen == null && hand != null) _seen = PlayerVisibility.Of(hand.GetComponentInParent<FirstPersonController>());
        bool dark = _seen != null && !_seen.Glowing && _seen.Light <= StealthSettings.Current.darkness + 0.01f;
        _dark = Mathf.MoveTowards(_dark, dark ? 1f : 0f, Time.deltaTime / Mathf.Max(0.05f, dark ? adaptTime : 0.4f));
        if (!Mathf.Approximately(_appliedAmbient, Ambient)) ApplyAmbient();
    }

    void Capture(TorchItem t)
    {
        _applied = t;
        _flame = null;
        _light = null;
        if (t == null) return;
        _flame = t.GetComponentInChildren<TorchFlame>(true);
        _light = _flame != null && _flame.flameLight != null ? _flame.flameLight : t.GetComponentInChildren<Light>(true);
        if (_light == null) return;
        _oldIntensity = _flame != null ? _flame.baseIntensity : _light.intensity;
        _oldSurface = _flame != null ? _flame.maxSurfaceLight : 0f;
        _oldMinDim = _flame != null ? _flame.minDim : 0f;
        _oldRange = _light.range;
        _oldColor = _light.color;
        _oldStrength = _light.shadowStrength;
        _oldShadows = _light.shadows;
    }

    /// <summary>Devuelve a la antorcha soltada sus valores de antes.</summary>
    void Restore()
    {
        if (_light != null)
        {
            if (_flame != null) { _flame.baseIntensity = _oldIntensity; _flame.maxSurfaceLight = _oldSurface; _flame.minDim = _oldMinDim; }
            else _light.intensity = _oldIntensity;
            _light.range = _oldRange;
            _light.color = _oldColor;
            _light.shadowStrength = _oldStrength;
            _light.shadows = _oldShadows;
        }
        _applied = null;
        _flame = null;
        _light = null;
    }

    void ApplyAmbient()
    {
        float amb = Ambient;
        _appliedAmbient = amb;
        if (_only == null) _only = FindAnyObjectByType<TorchOnlyLighting>();
        var only = _only;
        if (only != null)
        {
            only.baseLight = amb;
            only.ApplyEnvironment();
        }
        else
        {
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = (new Color(0.8f, 0.87f, 1f) * amb).gamma;
            RenderSettings.reflectionIntensity = 0f;
        }
    }
}
