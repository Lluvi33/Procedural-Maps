using System.Collections.Generic;
using ProcGen;
using UnityEngine;
using UnityEngine.Rendering.Universal;

/// <summary>
/// La luz que rebota (2026-12-22, el usuario: "si enciendes una antorcha en una habitación o hay un brasero o quemas algo debería
/// iluminarse la sala entera"). Un fuego solo ilumina de verdad lo que tiene cerca (la luz cae con el cuadrado de la distancia);
/// en una sala cerrada, el resto lo ilumina lo que rebota en las paredes, y eso Unity no lo calcula en un mapa hecho en Play.
/// Aquí cada sala (o tramo de pasillo) con algo ardiendo lleva una luz más, alta y entre el fuego y el centro, más fuerte cuanto
/// más arde y cuanto mayor es la sala. Con sombras: no pasa las paredes, pero sale por las puertas.
/// Cuenta todo lo que arde sin casos especiales: <see cref="Flammable"/>, <see cref="OilSpill"/>, <see cref="Vine"/> y
/// <see cref="OnFire"/> (y el orbe del pergamino de Luz). Si algo se apaga, la sala se oscurece. Solo visual. Se añade solo.
/// </summary>
[DefaultExecutionOrder(50)]
public class RoomGlow : MonoBehaviour
{
    [Tooltip("Luz de una antorcha en una sala de 8 m (las mayores, más).")]
    public float intensity = 9f;
    public float range = 22f;
    [Tooltip("Como mucho, tantas salas iluminadas a la vez (las más cercanas).")]
    public int maxLights = 8;
    [Tooltip("Cuánto se acerca la luz al centro de la sala (0 = encima del fuego, 1 = en el centro).")]
    [Range(0f, 1f)] public float toCenter = 0.5f;

    /// <summary>Capa de luz de los techos: esta luz va pegada a ellos y haría un foco blanco; los demás fuegos sí los iluminan.</summary>
    const uint CeilingLayer = 2u;

    class Glow
    {
        public Light light;
        public Vector3 target;
        public float wanted, current, seed, distance;
        public Color color;
    }

    struct Heat { public Vector3 pos; public float weight; public Color color; }

    readonly Dictionary<long, Glow> _glows = new Dictionary<long, Glow>();
    readonly Dictionary<long, Heat> _heat = new Dictionary<long, Heat>();
    readonly Dictionary<int, RoomArea> _areas = new Dictionary<int, RoomArea>();
    readonly Dictionary<Flammable, (TorchFlame flame, float weight)> _kinds = new Dictionary<Flammable, (TorchFlame, float)>();
    readonly List<long> _keys = new List<long>();
    readonly List<Glow> _near = new List<Glow>();
    MapBuilder _builder;
    MapCulling _culling;
    Transform _root;
    float _next, _nextLayers;

    static readonly Color Warm = new Color(1f, 0.6f, 0.3f), Cold = new Color(0.72f, 0.84f, 1f);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void AutoAdd()
    {
        foreach (var b in FindObjectsByType<MapBuilder>(FindObjectsSortMode.None))
            if (b.GetComponent<RoomGlow>() == null) b.gameObject.AddComponent<RoomGlow>();
    }

    void OnEnable()
    {
        _builder = GetComponent<MapBuilder>();
        _culling = GetComponent<MapCulling>();
        if (_builder != null) _builder.Generated += OnGenerated;
    }

    void OnDisable()
    {
        if (_builder != null) _builder.Generated -= OnGenerated;
        if (_root != null) Destroy(_root.gameObject);
        _glows.Clear();
    }

    void OnGenerated(MapBuilder b)
    {
        _areas.Clear();
        _kinds.Clear();
        foreach (var g in _glows.Values) if (g.light != null) Destroy(g.light.gameObject);
        _glows.Clear();
        _nextLayers = 0f;
        _next = 0f;
        _ceilingsOf = null;
    }

    Transform _ceilingsOf;

    /// <summary>Los techos solo reciben las luces "de verdad" (ver CeilingLayer); esas tienen que incluir su capa.</summary>
    void Layers()
    {
        if (_builder.MapRoot != null && _ceilingsOf != _builder.MapRoot)
        {
            _ceilingsOf = _builder.MapRoot;
            foreach (var r in _builder.MapRoot.GetComponentsInChildren<MeshRenderer>(true))
                if (r.sharedMaterial != null && r.sharedMaterial.name.StartsWith("M_Ceiling")) r.renderingLayerMask = CeilingLayer;
        }
        foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
        {
            if (_root != null && l.transform.IsChildOf(_root)) continue;
            var d = l.GetUniversalAdditionalLightData();
            LowShadows(l, d);
            if (d != null && ((uint)d.renderingLayers & CeilingLayer) == 0u) d.renderingLayers = (uint)d.renderingLayers | CeilingLayer;
        }
    }

    static readonly System.Reflection.FieldInfo Tier = typeof(UniversalAdditionalLightData).GetField("m_AdditionalLightsShadowResolutionTier",
        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

    /// <summary>
    /// Una luz creada en Play nace con sombras de 1024 (× 6 caras): con unas pocas no cabían en el atlas y Unity las reducía todas
    /// (playtest 7: 1400 avisos). A 256, como las antorchas de pared. URP no deja cambiarlo por código si no es así.
    /// </summary>
    static void LowShadows(Light l, UniversalAdditionalLightData d)
    {
        if (Tier == null || d == null || l.shadows == LightShadows.None || l.type != LightType.Point) return;
        if (d.additionalLightsShadowResolutionTier == UniversalAdditionalLightData.AdditionalLightsShadowResolutionTierHigh)
            Tier.SetValue(d, UniversalAdditionalLightData.AdditionalLightsShadowResolutionTierLow);
    }

    void LateUpdate()
    {
        if (_builder == null || _builder.CurrentLayout == null || _builder.Instances.Count == 0) return;
        if (Time.time >= _nextLayers) { _nextLayers = Time.time + 0.5f; Layers(); }
        if (Time.time >= _next) { _next = Time.time + 0.1f; Collect(); }

        float k = 1f - Mathf.Exp(-Time.deltaTime * 5f);
        _keys.Clear();
        foreach (var kv in _glows)
        {
            var g = kv.Value;
            g.current = Mathf.Lerp(g.current, g.wanted, k);
            if (g.wanted <= 0f && g.current < 0.03f) { _keys.Add(kv.Key); continue; }
            var t = g.light.transform;
            t.position = Vector3.Lerp(t.position, g.target, k);
            g.light.color = Color.Lerp(g.light.color, g.color, k);
            g.light.intensity = g.current * (0.88f + 0.24f * Mathf.PerlinNoise(g.seed, Time.time * 2.2f));
        }
        foreach (var key in _keys) { Destroy(_glows[key].light.gameObject); _glows.Remove(key); }
    }

    // ------------------------------------------------------------------ qué arde y dónde

    void Collect()
    {
        _heat.Clear();
        foreach (var f in Flammable.All)
        {
            if (f == null || !f.IsBurning) continue;
            var (flame, weight) = Kind(f);
            if (flame != null) weight = flame.baseIntensity / 3.5f;   // antorcha 1, brasero 1,7; con gas cerca, brilla más
            bool held = f.lineOfSightIgnore != null && f.GetComponent<TorchItem>() != null;
            if (weight > 0f) Add(f.FirePosition, weight, Warm, held);
        }
        foreach (var s in OilSpill.All) if (s != null && s.AnyBurning) Add(s.BurningCenter, Mathf.Min(2.2f, 0.3f + s.BurningCount / 450f), Warm);
        foreach (var v in Vine.All) if (v != null && v.IsBurning) Add(v.BurningCenter, Mathf.Min(1.2f, 0.25f + v.LastBurning * 0.05f), Warm);
        foreach (var o in OnFire.All) if (o != null) Add(o.transform.position + Vector3.up * 0.6f, 1.2f, Warm);
        foreach (var o in LightOrb.All) if (o != null) Add(o.transform.position, 1.2f * o.Level, Cold, true);

        var cam = Camera.main;
        var eye = cam != null ? cam.transform.position : transform.position;
        foreach (var g in _glows.Values) g.wanted = 0f;
        _near.Clear();
        foreach (var kv in _heat)
        {
            int m = (int)(kv.Key >> 8);
            if (_culling != null && _culling.isActiveAndEnabled && !_culling.IsVisible(m)) continue;
            var h = kv.Value;
            Place(m, h.pos / h.weight, out var at, out float size);
            if (!_glows.TryGetValue(kv.Key, out var g))
            {
                g = new Glow { light = Make(at), seed = Random.value * 100f };
                g.light.color = h.color / h.weight;
                _glows[kv.Key] = g;
            }
            g.target = at;
            g.color = h.color / h.weight;
            g.wanted = Mathf.Min(24f, intensity * size * Mathf.Sqrt(Mathf.Min(h.weight, 5f)));
            g.distance = (at - eye).sqrMagnitude;
            _near.Add(g);
        }
        if (_near.Count <= maxLights) return;
        _near.Sort((a, b) => a.distance.CompareTo(b.distance));
        for (int i = maxLights; i < _near.Count; i++) _near[i].wanted = 0f;
    }

    /// <summary>Cuánto cuenta un inflamable sin llama propia. La madera y los barriles los cuenta ya su <see cref="OnFire"/>.</summary>
    (TorchFlame flame, float weight) Kind(Flammable f)
    {
        if (_kinds.TryGetValue(f, out var k)) return k;
        var flame = f.flame != null ? f.flame.GetComponentInChildren<TorchFlame>(true) : null;
        float w = f.GetComponent<Ember>() != null ? 0.1f : f.GetComponentInParent<BurnableWood>() != null ? 0f : f.GetComponent<FirePatch>() != null ? 1f : 0.25f;
        k = (flame != null && flame.flameLight != null ? flame : null, w);
        _kinds[f] = k;
        return k;
    }

    void Add(Vector3 p, float weight, Color color, bool own = false)
    {
        if (weight <= 0f) return;
        int m = _builder.ModuleIndexAt(p);
        if (m < 0) m = _builder.ModuleIndexAt(p + Vector3.up * 0.5f);
        if (m < 0 || m >= _builder.Instances.Count) return;
        // Un pasillo largo se ilumina por tramos de 9 m. Lo que lleva un jugador va aparte: se mueve con él.
        var a = Area(m);
        float along = a.bounds.size.x > a.bounds.size.z ? p.x - a.bounds.min.x : p.z - a.bounds.min.z;
        int part = own ? 200 : Mathf.Max(a.bounds.size.x, a.bounds.size.z) > 14f ? Mathf.Clamp((int)(along / 9f), 0, 100) : 0;
        long key = ((long)m << 8) | (uint)part;
        _heat.TryGetValue(key, out var h);
        h.pos += p * weight;
        h.color += color * weight;
        h.weight += weight;
        _heat[key] = h;
    }

    RoomArea Area(int m)
    {
        if (!_areas.TryGetValue(m, out var a)) _areas[m] = a = RoomArea.Of(_builder, m);
        return a;
    }

    void Place(int m, Vector3 fire, out Vector3 at, out float size)
    {
        var a = Area(m);
        at = fire + Vector3.up * 0.6f;
        size = 0.7f;
        if (a.shape.Floors > 1) return;   // escalera: junto al fuego
        var b = a.bounds;
        for (int i = 0; i < 3; i += 2)
        {
            if (b.size[i] <= 14f) at[i] = Mathf.Lerp(fire[i], b.center[i], b.size[i] < 5f ? 0.85f : toCenter);
            at[i] = b.size[i] < 2.4f ? b.center[i] : Mathf.Clamp(at[i], b.min[i] + 1.1f, b.max[i] - 1.1f);
        }
        // Por encima de las cabezas y sin tocar el techo (4,6 m en salas; 3,6 en pasillos).
        at.y = a.floorY + (a.shape.isCorridor ? 2.7f : 3.3f);
        float half = Mathf.Min(7f, Mathf.Max(b.extents.x, b.extents.z));
        size = a.shape.isCorridor ? 0.7f : Mathf.Clamp(Mathf.Pow(half / 3.8f, 1.3f), 0.6f, 2f);
    }

    Light Make(Vector3 at)
    {
        if (_root == null) _root = new GameObject("RoomGlow").transform;
        var go = new GameObject("Glow");
        go.transform.SetParent(_root, false);
        go.transform.position = at;
        var l = go.AddComponent<Light>();
        l.type = LightType.Point;
        l.range = range;
        l.intensity = 0f;
        l.shadows = LightShadows.Soft;   // sin sombras atravesaría las paredes
        l.shadowStrength = 1f;
        l.shadowNearPlane = 0.15f;
        LowShadows(l, l.GetUniversalAdditionalLightData());
        return l;
    }
}
