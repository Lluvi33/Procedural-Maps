using ProcGen;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// En Play deja como única luz la del fuego (antorchas y cualquier Flammable):
/// - quita las luces que traigan los módulos en el mapa generado (las copias; los prefabs no se tocan),
/// - apaga las demás luces de la escena (p. ej. la direccional),
/// - deja una luz base muy tenue ('baseLight') para que donde no llega ningún fuego no sea negro total,
/// - quita los reflejos del cielo.
/// Fuera de Play no hace nada, para poder editar con luz.
/// </summary>
[RequireComponent(typeof(MapBuilder))]
public class TorchOnlyLighting : MonoBehaviour, IGeneratedOrder
{
    /// <summary>Tras las antorchas y antes de lo demás: solo quita las luces que traen los módulos.</summary>
    public int GeneratedOrder => 20;

    public bool removeModuleLights = true;
    public bool disableOtherSceneLights = true;
    [Tooltip("Luz base donde no llega ningún fuego: 0 = negro total, 0,05 = 5 %. 2026-12-16: 0,12 (antes 0,05; petición: \"reduce la oscuridad general\").")]
    [Range(0f, 0.3f)] public float baseLight = 0.12f;
    [Tooltip("Color de la luz base (un poco frío: penumbra).")]
    public Color baseTint = new Color(0.8f, 0.87f, 1f);
    [Range(0f, 1f)] public float skyReflections = 0f;

    /// <summary>Color para RenderSettings.ambientLight. Unity lo pasa a lineal, así el render ve tinte × baseLight
    /// de luz de verdad (5 % de la energía, no un 5 % de gris en pantalla).</summary>
    public Color Ambient => (baseTint * baseLight).gamma;

    MapBuilder _builder;

    void OnEnable()
    {
        _builder = GetComponent<MapBuilder>();
        _builder.Generated += OnGenerated;
        ApplyEnvironment();
        if (_builder.MapRoot != null) StripModuleLights(_builder);
    }

    void OnDisable()
    {
        if (_builder != null) _builder.Generated -= OnGenerated;
    }

    void Start()
    {
        if (disableOtherSceneLights) DisableSceneLights(_builder);
    }

    void OnGenerated(MapBuilder b)
    {
        if (removeModuleLights) StripModuleLights(b);
    }

    public void ApplyEnvironment()
    {
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = Ambient;
        RenderSettings.reflectionIntensity = skyReflections;
    }

    /// <summary>Quita del mapa instanciado las luces que no son de antorcha. Devuelve cuántas quitó.</summary>
    public static int StripModuleLights(MapBuilder b)
    {
        if (b.MapRoot == null) return 0;
        int n = 0;
        foreach (var l in b.MapRoot.GetComponentsInChildren<Light>(true))
        {
            if (IsTorchLight(l)) continue;
            l.enabled = false;
            // URP añade UniversalAdditionalLightData, que depende de la Light: hay que quitarlo antes.
            // DestroyImmediate también en Play: con Destroy diferido Unity no deja quitar la Light en el mismo frame.
            var data = l.GetComponent<UniversalAdditionalLightData>();
            if (data != null) DestroyImmediate(data);
            DestroyImmediate(l);
            n++;
        }
        return n;
    }

    /// <summary>Apaga las luces de la escena que no son del mapa ni de antorchas (la direccional, por ejemplo).</summary>
    public static int DisableSceneLights(MapBuilder b)
    {
        int n = 0;
        foreach (var l in FindObjectsByType<Light>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (IsTorchLight(l) || (b != null && b.MapRoot != null && l.transform.IsChildOf(b.MapRoot))) continue;
            if (!l.enabled) continue;
            l.enabled = false;
            n++;
        }
        return n;
    }

    /// <summary>Luz de un fuego del juego (antorchas, braseros... cualquier Flammable) o de la mano del jugador.</summary>
    public static bool IsTorchLight(Light l) =>
        l.GetComponentInParent<Flammable>(true) != null || l.GetComponentInParent<HandTorch>(true) != null;
}
