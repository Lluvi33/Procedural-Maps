using UnityEngine;

/// <summary>
/// Fuente de agua que sale de la pared (2026-12-16): caño de piedra, chorro y pilón. Marca el centro de una zona de
/// enredaderas (la pone <see cref="VinePlacer"/>: mucha enredadera en su sala y menos cuanto más lejos).
/// Solo visual: el chorro y el agua del pilón se mueven (textura de vetas que baja), y salpica (partículas del prefab).
/// Solo el pilón tiene collider. Pivote en el suelo junto a la pared, +Z hacia la sala. Prefab: CageVineSetup.
/// </summary>
public class WaterFountain : MonoBehaviour
{
    public Renderer stream;
    public Renderer surface;
    [Tooltip("Velocidad a la que baja el agua por el chorro (vueltas de textura por segundo).")]
    public float flowSpeed = 1.8f;
    [Tooltip("Repeticiones de la textura a lo ancho (x) y a lo largo (y) del chorro.")]
    public Vector2 streamTiling = new Vector2(1f, 2.5f);

    static readonly int BaseMap = Shader.PropertyToID("_BaseMap");
    static readonly int BaseMapST = Shader.PropertyToID("_BaseMap_ST");
    static Texture2D _streaks;
    MaterialPropertyBlock _mpb;

    /// <summary>Vetas claras verticales (se crea una vez, en memoria).</summary>
    static Texture2D Streaks()
    {
        if (_streaks != null) return _streaks;
        const int W = 32, H = 64;
        _streaks = new Texture2D(W, H, TextureFormat.RGBA32, false) { name = "WaterStreaks", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
        _streaks.hideFlags = HideFlags.DontSave;
        var px = new Color32[W * H];
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                // Sin costuras: ruido sobre un cilindro en x y periódico en y.
                float ax = x / (float)W * Mathf.PI * 2f, ay = y / (float)H * Mathf.PI * 2f;
                float n = Mathf.PerlinNoise(3f + Mathf.Cos(ax) * 1.6f, 5f + Mathf.Sin(ax) * 1.6f + Mathf.Sin(ay) * 0.35f);
                float m = Mathf.PerlinNoise(11f + Mathf.Cos(ax) * 4f, 2f + Mathf.Cos(ay) * 0.8f + Mathf.Sin(ax) * 4f);
                float v = Mathf.Clamp01(0.55f + (n - 0.5f) * 1.2f + (m - 0.5f) * 0.6f);
                byte c = (byte)(200 + 55 * v);
                px[y * W + x] = new Color32(c, c, c, (byte)(255 * (0.45f + 0.55f * v)));
            }
        _streaks.SetPixels32(px);
        _streaks.Apply(false, true);
        return _streaks;
    }

    void Update() => Refresh(Time.time);

    /// <summary>Pone la textura y la mueve al instante 't' (fuera de Play no hay Update: lo llaman las capturas).</summary>
    public void Refresh(float t)
    {
        if (_mpb == null) _mpb = new MaterialPropertyBlock();
        // La V del chorro crece hacia abajo (de la boca al pilón): para que el agua baje, el desfase disminuye.
        Scroll(stream, new Vector4(streamTiling.x, streamTiling.y, 0f, -((t * flowSpeed) % 1f)));
        Scroll(surface, new Vector4(1.5f, 1.5f, (t * 0.06f) % 1f, (t * 0.11f) % 1f));
    }

    void Scroll(Renderer r, Vector4 st)
    {
        if (r == null) return;
        r.GetPropertyBlock(_mpb);
        _mpb.SetTexture(BaseMap, Streaks());
        _mpb.SetVector(BaseMapST, st);
        r.SetPropertyBlock(_mpb);
    }
}
