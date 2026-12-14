using System.Collections.Generic;
using ProcGen;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Marcas de carbón que los jugadores dibujan con la antorcha (<see cref="TorchMarker"/>) para orientarse.
/// - Cada trazo es una cinta de malla pegada a la superficie ('lift' por encima, para que no parpadee).
/// - Los trazos terminados se juntan en una sola malla por módulo: 1 draw call por sala con marcas, y se ocultan
///   con su módulo (<see cref="MapCulling.IsVisible"/>). El trazo que se está dibujando va en una malla pequeña aparte,
///   así la grande solo se rehace al terminar un trazo.
/// - Tope: 'maxPoints' puntos entre todos (≈ 900 m de línea); al pasarlo se borran los trazos más viejos.
/// - Un mapa nuevo las borra todas.
/// Online: es solo visual, no hace falta que lo decida el host. Cada jugador dibuja en su equipo y manda sus trazos;
/// los demás llaman a <see cref="Begin"/> / <see cref="Add"/> / <see cref="End"/> con lo recibido (≈ 8 bytes por punto).
/// Quien entra a mitad de partida recibe los trazos que haya (<see cref="StrokeCount"/>, <see cref="GetStroke"/>).
/// </summary>
[ExecuteAlways]
public class TorchMarks : MonoBehaviour
{
    [Tooltip("Material de las marcas (carbón casi negro, iluminado). Vacío = uno creado al vuelo.")]
    public Material material;
    [Tooltip("Ancho medio del trazo (m).")]
    public float width = 0.03f;
    [Tooltip("Separación de la superficie (m), para que no parpadee con ella.")]
    public float lift = 0.003f;
    [Tooltip("Puntos como máximo entre todas las marcas. Al pasarlo se borran los trazos más viejos.")]
    public int maxPoints = 60000;
    [Tooltip("Puntos como máximo de un trazo: uno más largo sigue en otro.")]
    public int maxStrokePoints = 300;

    public static readonly Color Charcoal = new Color(0.025f, 0.022f, 0.02f);

    /// <summary>Un trazo: puntos sobre la superficie (sin la separación) y su normal.</summary>
    public class Stroke
    {
        public int Owner { get; }
        /// <summary>Módulo donde empieza (se junta y se oculta con él). -1 = fuera del mapa.</summary>
        public int Module { get; internal set; } = -1;
        public bool Finished { get; internal set; }
        public int Count => Points.Count;
        public Vector3 Point(int i) => Points[i];
        public Vector3 Normal(int i) => Normals[i];
        public Vector3 Last => Points[Points.Count - 1];
        public Vector3 LastNormal => Normals[Normals.Count - 1];

        internal readonly List<Vector3> Points = new List<Vector3>();
        internal readonly List<Vector3> Normals = new List<Vector3>();
        internal readonly float Seed;
        internal Part Live;

        internal Stroke(int owner, float seed) { Owner = owner; Seed = seed; }
    }

    internal class Part
    {
        public GameObject Go;
        public Mesh Mesh;
        public MeshRenderer Renderer;
        public bool Dirty = true;
    }

    class Chunk
    {
        public int Module;
        public Part Part;
        public readonly List<Stroke> Strokes = new List<Stroke>();
    }

    static TorchMarks _instance;
    static readonly List<Vector3> V = new List<Vector3>(), N = new List<Vector3>();
    static readonly List<int> T = new List<int>();
    static readonly List<Stroke> One = new List<Stroke>(1);

    readonly List<Stroke> _strokes = new List<Stroke>();   // del más viejo al más nuevo
    readonly List<Chunk> _chunks = new List<Chunk>();
    int _total, _made;
    Transform _root;
    MapBuilder _builder;
    MapCulling _culling;
    Material _fallback;

    public int PointCount => _total;
    public int StrokeCount => _strokes.Count;
    public Stroke GetStroke(int i) => _strokes[i];

    /// <summary>Las marcas de la escena (en Play, si no hay, se crean).</summary>
    public static TorchMarks Get()
    {
        if (_instance != null) return _instance;
        _instance = FindFirstObjectByType<TorchMarks>();
        if (_instance == null && Application.isPlaying) _instance = new GameObject("TorchMarks").AddComponent<TorchMarks>();
        return _instance;
    }

    void OnEnable()
    {
        _instance = this;
        _builder = GetComponent<MapBuilder>();
        if (_builder == null) _builder = FindFirstObjectByType<MapBuilder>();
        _culling = _builder != null ? _builder.GetComponent<MapCulling>() : null;
        if (_builder != null) _builder.Generated += OnGenerated;
    }

    void OnDisable()
    {
        if (_builder != null) _builder.Generated -= OnGenerated;
        Clear();
        if (_instance == this) _instance = null;
    }

    void OnDestroy() { if (_fallback != null) DestroyObj(_fallback); }

    void OnGenerated(MapBuilder b) => Clear();

    void LateUpdate()
    {
        Flush();
        SyncVisibility();
    }

    // ------------------------------------------------------------------ trazos

    public Stroke Begin(int owner = 0)
    {
        var s = new Stroke(owner, (_made++ % 997) * 7.31f);
        _strokes.Add(s);
        return s;
    }

    /// <summary>Añade un punto de la superficie (la separación 'lift' la pone la malla).</summary>
    public void Add(Stroke s, Vector3 point, Vector3 normal)
    {
        if (s == null || s.Finished) return;
        if (s.Count == 0) s.Module = ModuleAt(point, normal);
        s.Points.Add(point);
        s.Normals.Add(normal.normalized);
        _total++;
        if (s.Count >= 2)
        {
            if (s.Live == null) s.Live = NewPart("Trazo");
            s.Live.Dirty = true;
        }
        Trim();
    }

    /// <summary>Termina el trazo: pasa a la malla de su módulo (uno de un solo punto no se ve y se quita).</summary>
    public void End(Stroke s)
    {
        if (s == null || s.Finished) return;
        s.Finished = true;
        DestroyPart(s.Live);
        s.Live = null;
        if (s.Count < 2) { Remove(s); return; }
        var c = ChunkFor(s.Module);
        c.Strokes.Add(s);
        c.Part.Dirty = true;
    }

    /// <summary>Borra todas las marcas (también lo hace un mapa nuevo).</summary>
    public void Clear()
    {
        foreach (var s in _strokes) { s.Finished = true; DestroyPart(s.Live); s.Live = null; }
        foreach (var c in _chunks) DestroyPart(c.Part);
        _strokes.Clear();
        _chunks.Clear();
        _total = 0;
        if (_root != null) DestroyObj(_root.gameObject);
        _root = null;
    }

    /// <summary>Borra las marcas de la zona 'where' (un suelo que se ha hundido). Un trazo que sale de ella se queda con lo de fuera.</summary>
    public void Erase(System.Func<Vector3, bool> where)
    {
        foreach (var s in _strokes.ToArray())
        {
            if (!s.Points.Exists(p => where(p))) continue;
            s.Finished = true;   // el que se esté dibujando se corta aquí
            Remove(s);
            Stroke run = null;
            for (int i = 0; i < s.Count; i++)
            {
                if (where(s.Points[i])) { End(run); run = null; continue; }
                if (run == null) run = Begin(s.Owner);
                Add(run, s.Points[i], s.Normals[i]);
            }
            End(run);
        }
    }

    void Remove(Stroke s)
    {
        if (!_strokes.Remove(s)) return;
        _total -= s.Count;
        DestroyPart(s.Live);
        s.Live = null;
        foreach (var c in _chunks)
            if (c.Strokes.Remove(s)) { c.Part.Dirty = true; break; }
    }

    /// <summary>Por encima del tope se quitan los trazos terminados más viejos.</summary>
    void Trim()
    {
        int i = 0;
        while (_total > maxPoints && i < _strokes.Count)
        {
            if (_strokes[i].Finished) Remove(_strokes[i]);
            else i++;
        }
    }

    int ModuleAt(Vector3 point, Vector3 normal) =>
        _builder != null && _builder.MapRoot != null ? _builder.ModuleIndexAt(point + normal * 0.05f) : -1;

    Chunk ChunkFor(int module)
    {
        foreach (var c in _chunks) if (c.Module == module) return c;
        var n = new Chunk { Module = module, Part = NewPart(module >= 0 ? $"Marcas_{module:000}" : "Marcas_fuera") };
        _chunks.Add(n);
        return n;
    }

    // ------------------------------------------------------------------ mallas

    /// <summary>Rehace las mallas cambiadas (lo hace LateUpdate; público para tests y capturas).</summary>
    public void Flush()
    {
        for (int i = _chunks.Count - 1; i >= 0; i--)
        {
            var c = _chunks[i];
            if (c.Strokes.Count == 0) { DestroyPart(c.Part); _chunks.RemoveAt(i); continue; }
            if (c.Part.Dirty) Build(c.Part, c.Strokes);
        }
        foreach (var s in _strokes)
            if (s.Live != null && s.Live.Dirty) { One.Clear(); One.Add(s); Build(s.Live, One); }
        One.Clear();
    }

    /// <summary>Muestra u oculta la malla de cada módulo como el culling del mapa.</summary>
    public void SyncVisibility()
    {
        foreach (var c in _chunks)
            if (c.Part.Renderer != null) c.Part.Renderer.enabled = _culling == null || _culling.IsVisible(c.Module);
    }

    /// <summary>Renderer con las marcas terminadas de un módulo (-1 = fuera del mapa), o null.</summary>
    public MeshRenderer ChunkRenderer(int module)
    {
        foreach (var c in _chunks) if (c.Module == module) return c.Part.Renderer;
        return null;
    }

    void Build(Part p, List<Stroke> strokes)
    {
        p.Dirty = false;
        V.Clear(); N.Clear(); T.Clear();
        foreach (var s in strokes) Ribbon(s);
        var m = p.Mesh;
        m.Clear();
        m.indexFormat = V.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
        m.SetVertices(V);
        m.SetNormals(N);
        m.SetTriangles(T, 0, true);
    }

    /// <summary>Cinta a lo largo del trazo: dos vértices por punto, a los lados, mirando hacia fuera de la superficie.</summary>
    void Ribbon(Stroke s)
    {
        int n = s.Count, b = V.Count;
        if (n < 2) return;
        float half = width * 0.5f;
        Vector3 prevSide = Vector3.zero;
        for (int i = 0; i < n; i++)
        {
            Vector3 p = s.Points[i], nr = s.Normals[i];
            Vector3 t = s.Points[Mathf.Min(i + 1, n - 1)] - s.Points[Mathf.Max(i - 1, 0)];
            t -= Vector3.Dot(t, nr) * nr;
            Vector3 side = Vector3.Cross(nr, t);
            side = side.sqrMagnitude > 1e-12f ? side.normalized : prevSide;
            prevSide = side;
            // A mano: el ancho cambia un poco a lo largo y las puntas se afinan.
            float w = half * (0.75f + 0.5f * Mathf.PerlinNoise(s.Seed, i * 0.18f));
            int fromEnd = Mathf.Min(i, n - 1 - i);
            if (fromEnd < 3) w *= Mathf.Lerp(0.55f, 1f, fromEnd / 3f);
            Vector3 c = p + nr * lift;
            V.Add(c + side * w);
            V.Add(c - side * w);
            N.Add(nr);
            N.Add(nr);
            if (i == 0) continue;
            int v0 = b + 2 * (i - 1);
            T.Add(v0); T.Add(v0 + 1); T.Add(v0 + 2);
            T.Add(v0 + 1); T.Add(v0 + 3); T.Add(v0 + 2);
        }
    }

    Part NewPart(string name)
    {
        var flags = Application.isPlaying ? HideFlags.None : HideFlags.DontSave;   // fuera de Play nunca se guardan en la escena
        if (_root == null) _root = new GameObject("TorchMarks (marcas)") { hideFlags = flags }.transform;
        var go = new GameObject(name) { hideFlags = flags };
        go.transform.SetParent(_root, false);
        var mesh = new Mesh { name = name, hideFlags = flags };
        mesh.MarkDynamic();
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = Mat;
        mr.shadowCastingMode = ShadowCastingMode.Off;
        mr.lightProbeUsage = LightProbeUsage.Off;
        mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
        return new Part { Go = go, Mesh = mesh, Renderer = mr };
    }

    Material Mat
    {
        get
        {
            if (material != null) return material;
            if (_fallback == null)
            {
                _fallback = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "M_TorchMark (al vuelo)", hideFlags = HideFlags.DontSave };
                _fallback.SetColor("_BaseColor", Charcoal);
                _fallback.SetFloat("_Smoothness", 0.05f);
            }
            return _fallback;
        }
    }

    static void DestroyPart(Part p)
    {
        if (p == null) return;
        DestroyObj(p.Mesh);
        DestroyObj(p.Go);
    }

    static void DestroyObj(Object o)
    {
        if (o == null) return;
        if (Application.isPlaying) Destroy(o);
        else DestroyImmediate(o);
    }
}
