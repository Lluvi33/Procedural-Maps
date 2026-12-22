using UnityEngine;

/// <summary>
/// Llamitas animadas (solo visual): varias llamas pequeñas que suben, parpadean y vuelven a nacer, y una luz naranja.
/// Con <see cref="particles"/>, cada llama es un fuego de partículas (paquete Vefects) quieto en su sitio: se anima solo.
/// Entonces se usan pocas y grandes según el tamaño (muchas pequeñas parecían pelillos): 1 en lo pequeño, 2-3 alrededor
/// de lo grande, ~1 por cada 0,5 m² de charco. Las que sobran se apagan.
/// Se usan para "en llamas" (repartidas alrededor del objeto, prefab Resources/OnFireFx)
/// y para los charcos y brasas ardiendo (repartidas por toda la superficie, <see cref="fillArea"/>).
/// </summary>
public class OnFireFx : MonoBehaviour
{
    public Transform[] flames = new Transform[0];
    public Light flameLight;
    public float baseIntensity = 2f;
    [Tooltip("Repartir las llamas por toda la superficie (charco) en vez de alrededor del objeto.")]
    public bool fillArea;
    [Tooltip("Las llamas son fuegos de partículas (escala 1 ≈ 1 m de llama): no se mueven ni encogen por código.")]
    public bool particles;

    /// <summary>Llamas encendidas tras el último Fit (con partículas puede ser menos que 'flames').</summary>
    public int ActiveFlames { get; private set; }

    Vector3[] _base;
    float[] _phase;
    float _size = 0.2f;
    float _height = 0.5f;

    /// <summary>Coloca las llamas según la caja (en espacio local del padre).</summary>
    public void Fit(Bounds local, bool hideFlames)
    {
        transform.localPosition = Vector3.zero;
        transform.localRotation = Quaternion.identity;
        transform.localScale = Vector3.one;
        _base = new Vector3[flames.Length];
        _phase = new float[flames.Length];
        float ex = Mathf.Max(0.05f, local.extents.x), ez = Mathf.Max(0.05f, local.extents.z);
        if (particles) { FitParticles(local, ex, ez, hideFlames); return; }
        ActiveFlames = flames.Length;
        if (fillArea)
        {
            _size = Mathf.Clamp(Mathf.Sqrt(ex * ez * 4f / Mathf.Max(1, flames.Length)) * 0.55f, 0.1f, 0.35f);
            _height = 0.6f;
        }
        else
        {
            _size = Mathf.Clamp(Mathf.Min(ex, ez) * 0.5f, 0.06f, 0.22f);
            _height = Mathf.Max(0.2f, local.size.y * 0.6f);
        }
        for (int i = 0; i < flames.Length; i++)
        {
            if (fillArea)
            {
                // Reparto uniforme en el disco (ángulo áureo).
                float rr = Mathf.Sqrt((i + 0.5f) / flames.Length) * 0.85f;
                float ang = i * 2.39996f;
                _base[i] = new Vector3(local.center.x + Mathf.Cos(ang) * ex * rr, local.min.y, local.center.z + Mathf.Sin(ang) * ez * rr);
            }
            else
            {
                float ang = i * Mathf.PI * 2f / flames.Length;
                _base[i] = new Vector3(local.center.x + Mathf.Cos(ang) * ex * 0.85f,
                                       local.min.y + local.size.y * (0.15f + 0.3f * ((i * 37) % 10) / 10f),
                                       local.center.z + Mathf.Sin(ang) * ez * 0.85f);
            }
            _phase[i] = i * 0.37f;
            flames[i].localPosition = _base[i];
            flames[i].localScale = new Vector3(_size, _size * 1.7f, _size);
            // El propio jugador no ve sus llamas (taparían la cámara).
            foreach (var r in flames[i].GetComponentsInChildren<Renderer>(true)) r.enabled = !hideFlames;
        }
        FitLight(local, ex, ez);
    }

    /// <summary>
    /// Fuegos de partículas (escala 1 ≈ 1,1 m de alto y 45 cm de ancho): pocos y grandes.
    /// - Objeto: ~1 por cada 70 cm de contorno (máx. las que haya), pegados a su superficie y desde 1/4 de su altura
    ///   (más abajo o más dentro, el propio objeto las tapa). Uno solo (lo pequeño) va en el centro, desde media
    ///   altura, y asoma por encima. Alto ≈ 0,6 × el del objeto + 20 cm (35 cm-1 m).
    /// - Charco: ~1 por cada 0,5 m², repartidos por el disco, de tamaño según el trozo que le toca.
    /// </summary>
    void FitParticles(Bounds local, float ex, float ez, bool hideFlames)
    {
        int n;
        if (fillArea) n = Mathf.Clamp(Mathf.RoundToInt(Mathf.PI * ex * ez / 0.5f), 1, flames.Length);
        else n = Mathf.Clamp(Mathf.RoundToInt(2f * Mathf.PI * Mathf.Sqrt((ex * ex + ez * ez) * 0.5f) / 0.7f), 1, flames.Length);
        ActiveFlames = n;
        float patch = Mathf.Sqrt(Mathf.PI * ex * ez / n);   // lado del trozo de charco de cada llama
        float tall = Mathf.Clamp(local.size.y * 0.6f + 0.2f, 0.35f, 1f);
        for (int i = 0; i < flames.Length; i++)
        {
            var f = flames[i];
            bool on = i < n;
            if (f.gameObject.activeSelf != on) f.gameObject.SetActive(on);
            if (!on) continue;
            float jitter = 0.85f + 0.3f * ((i * 53) % 10) / 10f;
            Vector3 at;
            float scale;
            if (fillArea)
            {
                // Reparto uniforme en el disco (ángulo áureo); con una sola, en el centro.
                float rr = n == 1 ? 0f : Mathf.Sqrt((i + 0.5f) / n) * 0.7f;
                float ang = (i + 0.15f) * 2.39996f;
                at = new Vector3(local.center.x + Mathf.Cos(ang) * ex * rr, local.min.y, local.center.z + Mathf.Sin(ang) * ez * rr);
                scale = Mathf.Clamp(patch * 0.9f, 0.3f, 0.9f) * jitter;
            }
            else
            {
                float ang = (i + 0.15f) * Mathf.PI * 2f / n;
                float rr = n == 1 ? 0f : 0.85f;
                at = new Vector3(local.center.x + Mathf.Cos(ang) * ex * rr, local.min.y + local.size.y * (n == 1 ? 0.4f : 0.25f),
                                 local.center.z + Mathf.Sin(ang) * ez * rr);
                scale = tall * jitter * (n == 1 ? 1.15f : 1f);
            }
            _base[i] = at;
            f.localPosition = at;
            f.localScale = Vector3.one * scale;
            // El propio jugador no ve sus llamas (taparían la cámara).
            foreach (var r in f.GetComponentsInChildren<Renderer>(true)) r.enabled = !hideFlames;
        }
        FitLight(local, ex, ez);
    }

    float _boost = 1f;

    void FitLight(Bounds local, float ex, float ez)
    {
        if (flameLight != null)
        {
            // La luz algo por encima: pegada al suelo apenas ilumina.
            flameLight.transform.localPosition = local.center + Vector3.up * Mathf.Max(0.6f, local.extents.y);
            flameLight.range = 8f + Mathf.Max(ex, ez) * 3f;   // 2026-12-22: 3 + … apenas se notaba
            _boost = 1.8f;
        }
    }

    void Update()
    {
        if (_base == null) return;
        float t = Time.time;
        for (int i = 0; i < flames.Length && particles; i++)
            flames[i].rotation = Quaternion.identity;   // el fuego sube aunque el objeto ruede (un barril)
        for (int i = 0; i < flames.Length && !particles; i++)
        {
            float k = Mathf.Repeat(t * 1.6f + _phase[i], 1f);
            float s = _size * Mathf.Sin(k * Mathf.PI) * (0.8f + 0.4f * Mathf.PerlinNoise(i * 3.1f, t * 5f));
            flames[i].localPosition = _base[i] + Vector3.up * k * _height * 0.5f;
            flames[i].localScale = new Vector3(s, s * 1.7f, s);
        }
        if (flameLight != null) flameLight.intensity = baseIntensity * _boost * (0.75f + 0.5f * Mathf.PerlinNoise(t * 7f, 3.3f));
    }
}
