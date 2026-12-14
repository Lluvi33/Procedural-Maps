using System.Collections.Generic;
using ProcGen;
using UnityEngine;

/// <summary>
/// Pone enredaderas (<see cref="Vine"/>) al azar en paredes de salas y pasillos al generarse el mapa.
/// Determinista: flujo Mix(seed, 8700 + attempt); la forma de cada una, Mix(seed, 8800 + i).
/// Solo en trozos de pared enteros (sin puertas ni esquinas) y lejos de antorchas, braseros y cuerdas de jaula:
/// si no, empezarían ardiendo.
/// </summary>
[ExecuteAlways]
[RequireComponent(typeof(MapBuilder))]
public class VinePlacer : MonoBehaviour, IGeneratedOrder
{
    /// <summary>Después de antorchas, braseros y jaulas colgadas: se aparta de todos ellos.</summary>
    public int GeneratedOrder => 50;

    public Material liveMaterial;
    public Material burntMaterial;
    public GameObject flamePrefab;
    [Min(0)] public int count = 10;
    [Tooltip("Ancho (m), entre x e y.")]
    public Vector2 width = new Vector2(1.2f, 2.8f);
    [Tooltip("Alto (m), entre x e y (nunca más que la pared).")]
    public Vector2 height = new Vector2(1.6f, 3.8f);
    [Tooltip("Probabilidad de que cuelgue del techo en vez de trepar desde el suelo.")]
    [Range(0f, 1f)] public float hangingChance = 0.3f;

    public List<Vine> Vines { get; } = new List<Vine>();

    MapBuilder _builder;

    void OnEnable()
    {
        _builder = GetComponent<MapBuilder>();
        _builder.Generated += Place;
    }

    void OnDisable()
    {
        if (_builder != null) _builder.Generated -= Place;
    }

    public void Place(MapBuilder b)
    {
        Clear();
        var layout = b.CurrentLayout;
        if (liveMaterial == null || layout == null || b.Shapes == null) return;
        Physics.SyncTransforms();
        var rng = new PcgRandom(PcgRandom.Mix(layout.seed, 8700 + layout.attempt));
        var mods = new List<int>();
        for (int m = 0; m < layout.modules.Count; m++)
            if (b.Shapes[layout.modules[m].def].Floors == 1) mods.Add(m);   // en la escalera no
        if (mods.Count == 0) return;
        for (int i = 0; i < count; i++)
        {
            int m = mods[rng.Range(mods.Count)];
            for (int attempt = 0; attempt < 8; attempt++)
                if (TryPlace(b, m, rng, (int)(PcgRandom.Mix(layout.seed, 8800 + i) & 0x7FFFFFFF))) break;
        }
    }

    bool TryPlace(MapBuilder b, int m, PcgRandom rng, int seed)
    {
        var inst = b.Instances[m];
        var root = inst.transform;
        var shape = b.Shapes[b.CurrentLayout.modules[m].def];
        float w = Mathf.Lerp(width.x, width.y, rng.Range(1001) / 1000f);
        float h = Mathf.Lerp(height.x, height.y, rng.Range(1001) / 1000f);
        bool hanging = rng.Range(1000) < Mathf.RoundToInt(hangingChance * 1000f);
        if (!WallSpots.Find(inst, shape, rng, 0.05f, out var floorPos, out _, out var n)) return false;
        var wallPos = floorPos - n * 0.05f;
        var right = Vector3.Cross(Vector3.up, n).normalized;

        // Altura de la pared (hasta el techo).
        if (!WallSpots.Wall(floorPos + Vector3.up * 0.5f + n * 0.3f, Vector3.up, 8f, root, out var ceil)) return false;
        float wallH = ceil.point.y - floorPos.y;
        h = Mathf.Min(h, wallH - 0.2f);
        if (h < 1f) return false;

        // Pared entera en todo el rectángulo (sin puertas, esquinas ni huecos).
        for (float x = -w / 2f; x <= w / 2f + 0.01f; x += w / 4f)
            for (float y = 0.2f; y <= (hanging ? wallH - 0.1f : h); y += 0.6f)
            {
                float yy = hanging ? Mathf.Max(y, wallH - h) : y;
                var o = wallPos + right * x + Vector3.up * yy + n * 0.35f;
                if (!WallSpots.Wall(o, -n, 0.6f, root, out var hit) || Mathf.Abs(hit.distance - 0.35f) > 0.06f || Vector3.Dot(hit.normal, n) < 0.95f) return false;
            }

        // Lejos de fuegos (empezaría ardiendo), de cuerdas de jaula y de otras enredaderas.
        var mid = wallPos + Vector3.up * (hanging ? wallH - h / 2f : h / 2f);
        float reach = w / 2f + 1.2f;
        foreach (var f in Flammable.All)
            if (WallSpots.IsMapFire(f, b.MapRoot) && Inside(f.FirePosition, mid, right, n, reach, h / 2f + 1.2f)) return false;
        foreach (var c in inst.GetComponentsInChildren<HangingCage>())
            if (c.cleat != null && Inside(c.cleat.position, mid, right, n, reach, h / 2f + 1.2f)) return false;
        foreach (var v in Vines)
            if (v != null && Inside(v.transform.position, wallPos, right, n, w / 2f + 1.6f, 10f)) return false;

        var go = new GameObject($"Vine_{Vines.Count:00}", typeof(MeshFilter), typeof(MeshRenderer), typeof(Vine));
        go.transform.SetParent(root, true);
        go.transform.SetPositionAndRotation(wallPos, Quaternion.LookRotation(n, Vector3.up));
        var vine = go.GetComponent<Vine>();
        vine.liveMaterial = liveMaterial;
        vine.burntMaterial = burntMaterial;
        vine.flamePrefab = flamePrefab;
        vine.Build(seed, w, hanging ? wallH - 0.05f : h, hanging, h);
        Vines.Add(vine);
        return true;
    }

    /// <summary>¿'p' cae en la caja de la pared centrada en 'c' (medio ancho 'hx' a lo largo, medio alto 'hy', 1,2 m hacia la sala)?</summary>
    static bool Inside(Vector3 p, Vector3 c, Vector3 right, Vector3 n, float hx, float hy)
    {
        var d = p - c;
        return Mathf.Abs(Vector3.Dot(d, right)) <= hx && Mathf.Abs(d.y) <= hy && Vector3.Dot(d, n) > -0.3f && Vector3.Dot(d, n) < 1.2f;
    }

    void Clear()
    {
        foreach (var v in Vines)
        {
            if (v == null) continue;
            v.gameObject.SetActive(false);
            if (Application.isPlaying) Destroy(v.gameObject); else DestroyImmediate(v.gameObject);
        }
        Vines.Clear();
    }
}
