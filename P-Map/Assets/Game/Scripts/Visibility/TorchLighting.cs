using UnityEngine;

/// <summary>
/// Visibilidad estilo R.E.P.O., parte 1 (luz): la antorcha del jugador es una luz puntual omnidireccional, cálida,
/// con sombras y alcance corto; y la luz ambiente es casi negra.
/// Va en la mano (el objeto con <see cref="HandTorch"/>). Ajusta la luz de la antorcha que lleva (en la mano o guardada)
/// y, al soltarla, le devuelve sus valores (una antorcha tirada vuelve a ser una antorcha normal).
///
/// Alcance (URP: 1/d² con caída suave hasta 'torchRange'). Con intensidad 4 y alcance 7 m:
///   0-3 m fuerte · 3-5 m se distinguen detalles · 5-7 m se apaga hasta 0.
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
    [Min(0f)] public float torchIntensity = 4f;
    [Tooltip("Torch Range (m): donde la luz llega a 0. Radio útil ≈ 6 m con 7.")]
    [Min(0.5f)] public float torchRange = 7f;
    [Tooltip("Torch Color: cálido / anaranjado.")]
    public Color torchColor = new Color(1f, 0.58f, 0.28f);
    [Tooltip("Torch Shadow Strength: 1 = sombras negras, 0 = sin sombra (la luz atravesaría paredes: no bajar mucho).")]
    [Range(0f, 1f)] public float torchShadowStrength = 1f;

    [Header("Oscuridad ambiental")]
    [Tooltip("Ambient Lighting: luz donde no llega ningún fuego (energía lineal). 0,06 ≈ 6-8 % de una pared a 2 m de la antorcha. " +
             "Se escribe en TorchOnlyLighting.baseLight. 0 = negro total.")]
    [Range(0f, 0.3f)] public float ambientLighting = 0.03f;   // 2026-12-16 tarde: 0,03 (con 0,06 y paredes blancas se veía casi todo)
    [Tooltip("Si se desmarca, no toca la luz ambiente (la deja a TorchOnlyLighting).")]
    public bool controlAmbient = true;

    [Header("Lo pone el inventario (Visión / Oscuridad)")]
    [Tooltip("Metros de más (o de menos) de alcance de la antorcha.")]
    public float rangeBonus;
    [Tooltip("Multiplica la luz ambiente.")]
    public float ambientMultiplier = 1f;
    [Tooltip("Lo pone el entorno (2026-12-22: en una sala con gas la antorcha brilla algo más, aviso sutil). 1 = normal.")]
    public float intensityMultiplier = 1f;

    TorchItem _applied;
    TorchFlame _flame;
    Light _light;
    float _oldIntensity, _oldRange, _oldStrength;
    Color _oldColor;
    LightShadows _oldShadows;
    float _appliedAmbient = -1f;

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
            if (_flame != null) _flame.baseIntensity = torchIntensity * intensityMultiplier;   // TorchFlame hace el parpadeo sobre esto
            else _light.intensity = torchIntensity * intensityMultiplier;
            _light.range = Mathf.Max(1f, torchRange + rangeBonus);
            _light.color = torchColor;
            if (_light.shadows == LightShadows.None) _light.shadows = LightShadows.Soft;
            _light.shadowStrength = torchShadowStrength;
        }
        if (controlAmbient && !Mathf.Approximately(_appliedAmbient, ambientLighting * ambientMultiplier)) ApplyAmbient();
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
            if (_flame != null) _flame.baseIntensity = _oldIntensity;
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
        float amb = ambientLighting * ambientMultiplier;
        _appliedAmbient = amb;
        var only = FindAnyObjectByType<TorchOnlyLighting>();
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
