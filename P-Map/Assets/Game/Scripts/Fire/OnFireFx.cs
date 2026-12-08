using UnityEngine;

/// <summary>
/// Llamitas animadas (solo visual): varias llamas pequeñas que suben, parpadean y vuelven a nacer, y una luz naranja.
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
            var r = flames[i].GetComponent<Renderer>();
            if (r != null) r.enabled = !hideFlames;   // el propio jugador no ve sus llamas (taparían la cámara)
        }
        if (flameLight != null)
        {
            // La luz algo por encima: pegada al suelo apenas ilumina.
            flameLight.transform.localPosition = local.center + Vector3.up * Mathf.Max(0.6f, local.extents.y);
            flameLight.range = 3f + Mathf.Max(ex, ez) * 3f;
        }
    }

    void Update()
    {
        if (_base == null) return;
        float t = Time.time;
        for (int i = 0; i < flames.Length; i++)
        {
            float k = Mathf.Repeat(t * 1.6f + _phase[i], 1f);
            float s = _size * Mathf.Sin(k * Mathf.PI) * (0.8f + 0.4f * Mathf.PerlinNoise(i * 3.1f, t * 5f));
            flames[i].localPosition = _base[i] + Vector3.up * k * _height * 0.5f;
            flames[i].localScale = new Vector3(s, s * 1.7f, s);
        }
        if (flameLight != null) flameLight.intensity = baseIntensity * (0.75f + 0.5f * Mathf.PerlinNoise(t * 7f, 3.3f));
    }
}
