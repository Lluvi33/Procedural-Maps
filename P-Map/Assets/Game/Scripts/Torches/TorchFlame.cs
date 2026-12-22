using UnityEngine;

/// <summary>
/// Llama: crece al encenderse y parpadea (luz + malla, o fuego de partículas en 'fx'). Solo visual, no afecta al juego.
/// Luz natural cerca de paredes: una luz puntual pegada a una superficie hace un foco blanco (la luz sube con 1/d²);
/// una llama de verdad no. Por eso la luz se aparta de paredes y objetos hasta 'minSurfaceDistance' (la malla de la
/// llama y el punto de fuego del juego no se mueven). Lo que lleva el jugador o la propia antorcha no cuenta.
/// </summary>
public class TorchFlame : MonoBehaviour
{
    public Light flameLight;
    public Transform flameMesh;
    public float baseIntensity = 2.5f;
    [Range(0f, 1f)] public float flicker = 0.3f;
    public float flickerSpeed = 8f;
    [Tooltip("Segundos que tarda en crecer al encenderse.")]
    public float growTime = 0.5f;

    [Header("Luz natural cerca de paredes")]
    [Tooltip("La luz se mantiene al menos a esta distancia de paredes y objetos (m). 0 = como una bombilla.")]
    public float minSurfaceDistance = 0.6f;
    [Tooltip("Lo más que se aparta la luz de la llama (m).")]
    public float maxOffset = 0.7f;
    [Tooltip("Luz máxima sobre la superficie más cercana (intensidad / distancia²). Si se pasa, la llama baja: " +
             "pegada a una pared se ve naranja en vez de blanca. 0 = sin límite.")]
    public float maxSurfaceLight = 0f;
    [Tooltip("Lo más que puede bajar por ese tope (0 = hasta apagarse).")]
    [Range(0f, 1f)] public float minDim = 0.35f;

    [Header("Fuego de partículas")]
    [Tooltip("Fuego de partículas (paquete Vefects), en vez de la malla: se queda en la llama, siempre derecho " +
             "(el fuego sube aunque la antorcha se incline) y crece al encenderse. Simula en local: va con la llama " +
             "(en la mano no se queda atrás al andar) y su tamaño escala con la llama.")]
    public Transform fx;

    float _level;
    float _seed;
    Vector3 _meshScale = Vector3.one, _fxScale = Vector3.one;
    Vector3 _home, _meshHome, _fxHome, _offset, _target, _lastProbe;
    bool _homeSaved;
    float _probeTimer, _dim = 1f, _dimTarget = 1f;

    /// <summary>Cuánto ha bajado la luz por estar pegada a algo (1 = nada).</summary>
    public float Dim => _dim;

    static readonly Vector3[] Dirs = MakeDirs();
    static readonly RaycastHit[] Hits = new RaycastHit[8];

    void Awake()
    {
        _seed = Random.value * 100f;   // solo visual: no necesita ser determinista
        if (flameMesh != null) _meshScale = flameMesh.localScale;
        if (fx != null) _fxScale = fx.localScale;
        SaveHome();
    }

    void OnEnable()
    {
        _level = 0f;
        _probeTimer = 0f;
        PlaceLight();   // sin deslizarse al encender
    }

    /// <summary>Llama al máximo sin animación (antorchas que empiezan encendidas).</summary>
    public void SnapFull() => _level = 1f;

    void Update()
    {
        _level = Mathf.MoveTowards(_level, 1f, Time.deltaTime / Mathf.Max(0.01f, growTime));
        float t = Time.time * flickerSpeed;
        float n1 = Mathf.PerlinNoise(_seed, t);
        float n2 = Mathf.PerlinNoise(_seed + 17.3f, t * 1.7f);
        // Se vuelve a mirar si la llama se ha movido (antorcha en la mano, brasero que cae) o cada medio segundo (puertas).
        _probeTimer -= Time.deltaTime;
        if (_probeTimer <= 0f || (Home - _lastProbe).sqrMagnitude > 0.0004f) Probe();
        float k = 1f - Mathf.Exp(-Time.deltaTime * 12f);
        _offset = Vector3.Lerp(_offset, _target, k);
        _dim = Mathf.Lerp(_dim, _dimTarget, k);
        Apply();

        if (flameLight != null)
            flameLight.intensity = baseIntensity * _dim * _level * (1f - flicker + flicker * 2f * n1);
        if (flameMesh != null)
            flameMesh.localScale = new Vector3(_meshScale.x * (0.9f + 0.2f * n2), _meshScale.y * (0.8f + 0.4f * n1), _meshScale.z * (0.9f + 0.2f * n2)) * _level;
        if (fx != null) fx.localScale = _fxScale * Mathf.Max(0.05f, _level);   // las partículas ya parpadean solas
    }

    /// <summary>Coloca la luz ya mismo, sin suavizar ni parpadeo (al encender, y para capturas fuera de Play).</summary>
    public void PlaceLight()
    {
        SaveHome();
        Probe();
        _offset = _target;
        _dim = _dimTarget;
        Apply();
        if (!Application.isPlaying && flameLight != null) flameLight.intensity = baseIntensity * _dim;
    }

    /// <summary>Cuánto se ha apartado la luz de la llama (m).</summary>
    public float LightOffset => _offset.magnitude;

    void SaveHome()
    {
        if (_homeSaved) return;
        _homeSaved = true;
        _home = transform.localPosition;
        if (flameMesh != null) _meshHome = flameMesh.localPosition;
        if (fx != null) _fxHome = fx.localPosition;
    }

    /// <summary>Donde está la llama (la luz sin apartar).</summary>
    Vector3 Home => transform.parent != null ? transform.parent.TransformPoint(_home) : _home;

    void Apply()
    {
        transform.localPosition = _home + (transform.parent != null ? transform.parent.InverseTransformVector(_offset) : _offset);
        if (flameMesh != null) flameMesh.localPosition = _meshHome - transform.InverseTransformVector(_offset);   // la malla, quieta en la llama
        if (fx != null)
        {
            fx.localPosition = _fxHome - transform.InverseTransformVector(_offset);
            fx.rotation = Quaternion.identity;   // el fuego siempre sube
        }
    }

    /// <summary>
    /// Aparta la luz de lo que tenga a menos de 'minSurfaceDistance' (hasta 3 veces, por las esquinas) y,
    /// con 'maxSurfaceLight', la baja si aun así ilumina demasiado lo más cercano.
    /// </summary>
    void Probe()
    {
        _probeTimer = 0.5f;
        Vector3 home = Home;
        _lastProbe = home;
        Transform own = OwnRoot(), holder = HolderRoot();
        Vector3 p = home;
        for (int it = 0; it < 3 && minSurfaceDistance > 0f; it++)
        {
            if (!Nearest(p, minSurfaceDistance, own, holder, out float d, out Vector3 n)) break;
            float step = minSurfaceDistance - d + 0.01f;
            // Sin atravesar nada al apartarse.
            if (Nearest(p, n, step + 0.05f, own, holder, out float free)) step = Mathf.Max(0f, free - 0.05f);
            if (step <= 1e-3f) break;
            p += n * step;
        }
        _target = Vector3.ClampMagnitude(p - home, maxOffset);

        // Tope de luz sobre lo más cercano: intensidad ≤ maxSurfaceLight · d².
        _dimTarget = 1f;
        if (maxSurfaceLight > 0f && baseIntensity > 0f)
        {
            float reach = Mathf.Sqrt(baseIntensity / maxSurfaceLight);
            if (Nearest(home + _target, reach, own, holder, out float dl, out _))
                _dimTarget = Mathf.Clamp(maxSurfaceLight * dl * dl / baseIntensity, minDim, 1f);
        }
    }

    Transform OwnRoot()
    {
        var f = GetComponentInParent<Flammable>();
        return f != null ? f.transform : transform;
    }

    Transform HolderRoot()
    {
        var hand = GetComponentInParent<HandTorch>();
        return hand != null ? hand.transform.root : null;
    }

    static bool Ignored(Collider c, Transform own, Transform holder) =>
        c.transform.IsChildOf(own) || (holder != null && c.transform.IsChildOf(holder));

    /// <summary>La superficie más cercana en 14 direcciones: distancia y su normal.</summary>
    static bool Nearest(Vector3 p, float reach, Transform own, Transform holder, out float dist, out Vector3 normal)
    {
        dist = float.MaxValue;
        normal = Vector3.zero;
        foreach (var dir in Dirs)
            if (Nearest(p, dir, reach, own, holder, out float d, out Vector3 n) && d < dist) { dist = d; normal = n; }
        return dist < float.MaxValue;
    }

    static bool Nearest(Vector3 p, Vector3 dir, float reach, Transform own, Transform holder, out float dist) =>
        Nearest(p, dir, reach, own, holder, out dist, out _);

    static bool Nearest(Vector3 p, Vector3 dir, float reach, Transform own, Transform holder, out float dist, out Vector3 normal)
    {
        dist = float.MaxValue;
        normal = Vector3.zero;
        int n = Physics.RaycastNonAlloc(p, dir, Hits, reach, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            if (Ignored(Hits[i].collider, own, holder) || Hits[i].distance >= dist) continue;
            dist = Hits[i].distance;
            normal = Hits[i].normal;
        }
        return dist < float.MaxValue;
    }

    static Vector3[] MakeDirs()
    {
        var d = new Vector3[14];
        int k = 0;
        for (int a = 0; a < 3; a++)
            for (int s = -1; s <= 1; s += 2)
            {
                var v = Vector3.zero;
                v[a] = s;
                d[k++] = v;
            }
        for (int x = -1; x <= 1; x += 2)
            for (int y = -1; y <= 1; y += 2)
                for (int z = -1; z <= 1; z += 2)
                    d[k++] = new Vector3(x, y, z).normalized;
        return d;
    }
}
