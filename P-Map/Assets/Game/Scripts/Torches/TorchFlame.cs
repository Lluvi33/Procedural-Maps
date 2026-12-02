using UnityEngine;

/// <summary>Llama: crece al encenderse y parpadea (luz + malla). Solo visual, no afecta al juego.</summary>
public class TorchFlame : MonoBehaviour
{
    public Light flameLight;
    public Transform flameMesh;
    public float baseIntensity = 2.5f;
    [Range(0f, 1f)] public float flicker = 0.3f;
    public float flickerSpeed = 8f;
    [Tooltip("Segundos que tarda en crecer al encenderse.")]
    public float growTime = 0.5f;

    float _level;
    float _seed;
    Vector3 _meshScale = Vector3.one;

    void Awake()
    {
        _seed = Random.value * 100f;   // solo visual: no necesita ser determinista
        if (flameMesh != null) _meshScale = flameMesh.localScale;
    }

    void OnEnable() => _level = 0f;

    /// <summary>Llama al máximo sin animación (antorchas que empiezan encendidas).</summary>
    public void SnapFull() => _level = 1f;

    void Update()
    {
        _level = Mathf.MoveTowards(_level, 1f, Time.deltaTime / Mathf.Max(0.01f, growTime));
        float t = Time.time * flickerSpeed;
        float n1 = Mathf.PerlinNoise(_seed, t);
        float n2 = Mathf.PerlinNoise(_seed + 17.3f, t * 1.7f);
        if (flameLight != null)
            flameLight.intensity = baseIntensity * _level * (1f - flicker + flicker * 2f * n1);
        if (flameMesh != null)
            flameMesh.localScale = new Vector3(_meshScale.x * (0.9f + 0.2f * n2), _meshScale.y * (0.8f + 0.4f * n1), _meshScale.z * (0.9f + 0.2f * n2)) * _level;
    }
}
