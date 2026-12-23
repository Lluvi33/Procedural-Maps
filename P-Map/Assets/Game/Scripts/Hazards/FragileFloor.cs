using System;
using System.Collections.Generic;
using ProcGen;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Suelo frágil: tapa un agujero del suelo con una losa que parece suelo normal. Por arriba copia el material y las UV
/// del suelo de alrededor; por abajo, las del techo de la sala de abajo (desde las dos salas se ve igual que lo demás).
/// Una explosión cerca (Hazards.Explosion: barriles, poderes...) lo rompe en trozos que caen a la sala de abajo y deja
/// el agujero abierto. Nada más lo rompe (ni espadazos, ni fuego, ni pisarlo). Lo que haya encima (cofres, barriles...) cae con él.
///
/// Lo pone FragileFloorPlacer sobre algunos agujeros. Qué tapa: los HoleArea del suelo de su módulo; si no tiene,
/// mide el agujero con rayos desde su centro (el agujero de Room_Hole). Pivote: centro del agujero, a ras de suelo.
/// Online: lo decide el host. Sustituye <see cref="BreakRequest"/> por una petición al host y llama a Break en todos.
/// Los trozos son solo visuales (cada equipo los simula a su manera).
/// </summary>
[ExecuteAlways]
public class FragileFloor : MonoBehaviour
{
    /// <summary>Qué pasa cuando una explosión lo alcanza: (suelo, centro de la explosión, fuerza). Por defecto se rompe en local.</summary>
    public static Func<FragileFloor, Vector3, float, bool> BreakRequest = (f, center, force) => { f.Break(center, force); return true; };

    public static readonly List<FragileFloor> All = new List<FragileFloor>();
    public static event Action<FragileFloor> AnyBroken;
    public event Action<FragileFloor> Broken;

    [Header("Romperse")]
    [Tooltip("Daño de la explosión (ya rebajado por la distancia) a partir del que se rompe. " +
             "Barril de pólvora (90 en el centro, radio 4,5): con 30 se rompe si explota a 3 m o menos de la losa.")]
    public float breakDamage = 30f;

    [Header("Medidas")]
    [Tooltip("Sin HoleArea: hasta dónde se busca el borde del agujero desde el centro (m).")]
    public float maxReach = 2f;
    [Tooltip("Cuánto se mete bajo el suelo de alrededor (m), para que no se vea la junta.")]
    public float overlap = 0.01f;

    [Header("Aspecto si no encuentra el suelo o el techo de alrededor")]
    public Material topMaterial;
    public Material bottomMaterial;

    [Header("Trozos")]
    [Tooltip("Tamaño medio de los trozos (m). En agujeros grandes crece para no pasar de 'maxPieces'.")]
    public float pieceSize = 0.6f;
    [Min(1)] public int maxPieces = 96;
    [Tooltip("Tope de trozos con física (2026-12-16, playtest: al hundirse la sala de 16 m² salían ~44 trozos + grava y el juego " +
             "se quedó a 7 FPS varios segundos). Manda el más bajo de este y 'maxPieces'.")]
    [Min(1)] public int pieceBudget = 24;
    [Tooltip("Tope de piedrecitas.")]
    [Min(0)] public int gravelBudget = 8;
    [Tooltip("Cuántos trozos se quedan en la sala de abajo. Los demás se deshacen a los pocos segundos: si no, el suelo de una sala " +
             "entera la dejaría llena de escombros.")]
    [Min(0)] public int keepPieces = 16;
    public float crumbleTime = 7f;
    [Tooltip("Peso de los trozos: kg por m² de losa.")]
    public float massPerSquareMeter = 20f;
    [Tooltip("Velocidad con la que salen despedidos (m/s), según lo cerca que estén de la explosión.")]
    public float blastSpeed = 5f;
    [Tooltip("Piedrecitas sueltas que caen con los trozos y desaparecen (en losas grandes, hasta 4 veces más).")]
    [Min(0)] public int gravel = 16;
    public float gravelLifetime = 5f;

    /// <summary>Índice de la conexión (agujero) del layout: el mismo en todos los equipos (online).</summary>
    public int Id { get => _id; set => _id = value; }
    public bool IsBroken => _broken;
    public bool IsBuilt => _intact != null;
    public float Thickness => _thickness;
    public IReadOnlyList<Rect> Rects => _rects;
    /// <summary>Superficie de la losa (m²).</summary>
    public float Area
    {
        get
        {
            float a = 0f;
            foreach (var r in _rects) a += r.width * r.height;
            return a;
        }
    }
    /// <summary>Material de arriba y de abajo que ha cogido de lo que le rodea.</summary>
    public Material TopUsed => _topMat;
    public Material BottomUsed => _bottomMat;
    /// <summary>La losa entera (antes de romperse).</summary>
    public GameObject Intact => _intact;
    /// <summary>Dónde caen los trozos (la sala de abajo). Si es null, el padre.</summary>
    public Transform debrisParent;
    public List<Rigidbody> Pieces { get; } = new List<Rigidbody>();

    [Serializable]
    public struct UvMap
    {
        public bool valid;
        public Vector3 a, e1, e2;
        public Vector2 uvA, duv1, duv2;

        /// <summary>UV de un triángulo, extendidas a todo su plano (las caras planas de ProBuilder siguen así).</summary>
        public static UvMap From(Vector3 a, Vector3 b, Vector3 c, Vector2 ua, Vector2 ub, Vector2 uc) =>
            new UvMap { valid = true, a = a, e1 = b - a, e2 = c - a, uvA = ua, duv1 = ub - ua, duv2 = uc - ua };

        public Vector2 Bary(Vector3 p)
        {
            Vector3 w = p - a;
            float d00 = Vector3.Dot(e1, e1), d01 = Vector3.Dot(e1, e2), d11 = Vector3.Dot(e2, e2);
            float d20 = Vector3.Dot(w, e1), d21 = Vector3.Dot(w, e2);
            float den = d00 * d11 - d01 * d01;
            if (Mathf.Abs(den) < 1e-9f) return new Vector2(-1f, -1f);
            return new Vector2((d11 * d20 - d01 * d21) / den, (d00 * d21 - d01 * d20) / den);
        }

        public Vector2 At(Vector3 p)
        {
            if (!valid) return new Vector2(p.x, p.z);
            var st = Bary(p);
            return uvA + st.x * duv1 + st.y * duv2;
        }
    }

    [SerializeField, HideInInspector] int _id = -1;
    [SerializeField, HideInInspector] bool _broken;
    [SerializeField, HideInInspector] GameObject _intact;
    [SerializeField, HideInInspector] List<Rect> _rects = new List<Rect>();
    [SerializeField, HideInInspector] float _thickness = 0.2f;
    [SerializeField, HideInInspector] Material _topMat, _bottomMat;
    [SerializeField, HideInInspector] UvMap _topMap, _bottomMap;

    static readonly RaycastHit[] Hits = new RaycastHit[16];

    void OnEnable()
    {
        if (!All.Contains(this)) All.Add(this);
        Hazards.Exploded -= OnExplosion;
        Hazards.Exploded += OnExplosion;
    }

    void OnDisable()
    {
        All.Remove(this);
        Hazards.Exploded -= OnExplosion;
        Cover(false);
    }

    /// <summary>Puesto a mano en un módulo: se monta al empezar la partida.</summary>
    void Start()
    {
        if (Application.isPlaying && !IsBuilt && !_broken) Build();
    }

    // ------------------------------------------------------------------ explosiones

    void OnExplosion(Vector3 center, float radius, float damage, float force, GameObject source)
    {
        if (_broken || _intact == null || radius <= 0f) return;
        float best = float.MaxValue;
        Vector3 bp = default;
        Collider bc = null;
        foreach (var c in _intact.GetComponents<BoxCollider>())
        {
            if (!c.enabled) continue;
            var p = c.ClosestPoint(center);
            float d = Vector3.Distance(p, center);
            if (d < best) { best = d; bp = p; bc = c; }
        }
        if (bc == null || best >= radius) return;
        float k = 1f - best / radius;
        if (damage * k < breakDamage) return;
        // Las paredes protegen. Se apunta un poco antes de la losa: justo en su cara, el rayo rozaría el suelo de al lado.
        var target = best > 0.06f ? bp + (center - bp) / best * 0.05f : bp;
        if (!FireSystem.Clear(center, target, null, bc)) return;
        BreakRequest(this, center, force * k);
    }

    // ------------------------------------------------------------------ montar

    /// <summary>Mide el agujero, copia el aspecto de alrededor y pone la losa. False si no encuentra un agujero que tapar.</summary>
    public bool Build()
    {
        ClearBuilt();
        _broken = false;
        _rects.Clear();
        var host = GetComponentInParent<Module>();
        Physics.SyncTransforms();

        // Qué tapar: los agujeros del suelo marcados en el módulo o, si no hay, el que se mide con rayos.
        if (host != null)
            foreach (var h in host.GetComponentsInChildren<HoleArea>())
                if (!h.ceiling) _rects.Add(LocalRect(h));
        if (_rects.Count == 0 && MeasureHole(host, out var measured)) _rects.Add(measured);
        if (_rects.Count == 0) return false;
        for (int i = 0; i < _rects.Count; i++)
        {
            var r = _rects[i];
            _rects[i] = Rect.MinMaxRect(r.xMin - overlap, r.yMin - overlap, r.xMax + overlap, r.yMax + overlap);
        }

        // Aspecto: arriba, el suelo de alrededor; abajo, el techo de la sala de abajo (y su altura da el grosor).
        _topMat = topMaterial;
        _topMap = default;
        _bottomMat = null;
        _bottomMap = default;
        _thickness = 0.2f;
        float top = transform.position.y;
        bool gotTop = false, gotBottom = false;
        foreach (var p in EdgeSamples())
        {
            if (!gotTop && Sample(p + Vector3.up * 0.5f, Vector3.down, 0.8f, c => host == null || c.transform.IsChildOf(host.transform),
                    h => Mathf.Abs(h.point.y - top) < 0.03f && h.normal.y > 0.9f, out var m, out var map, out _))
            {
                gotTop = true;
                if (m != null) _topMat = m;
                _topMap = map;
            }
            if (!gotBottom && Sample(p + Vector3.down * 1.5f, Vector3.up, 1.45f, c => true,
                    h => h.normal.y < -0.9f && h.point.y < top - 0.05f && h.point.y > top - 1f, out var bm, out var bmap, out var bpoint))
            {
                gotBottom = true;
                _bottomMat = bm;
                _bottomMap = bmap;
                _thickness = top - bpoint.y;
            }
            if (gotTop && gotBottom) break;
        }
        if (_bottomMat == null) { _bottomMat = bottomMaterial != null ? bottomMaterial : _topMat; if (!gotBottom) _bottomMap = _topMap; }

        // La losa: una malla (arriba material del suelo, abajo el del techo) y una caja por agujero.
        _intact = new GameObject("Intact");
        _intact.transform.SetParent(transform, false);
        var mb = new MeshBuild();
        foreach (var r in _rects) AddPrism(mb, RectPoly(r), Vector3.zero);
        var mesh = mb.ToMesh("FragileFloor");
        _intact.AddComponent<MeshFilter>().sharedMesh = mesh;
        _intact.AddComponent<MeshRenderer>().sharedMaterials = new[] { _topMat, _bottomMat };
        foreach (var r in _rects)
        {
            var bc = _intact.AddComponent<BoxCollider>();
            bc.center = new Vector3(r.center.x, -_thickness / 2f, r.center.y);
            bc.size = new Vector3(r.width, _thickness, r.height);
        }
        Cover(true);
        Physics.SyncTransforms();
        return true;
    }

    /// <summary>Avisa a los HoleArea del suelo de su módulo de si están tapados (los que colocan objetos lo miran).</summary>
    void Cover(bool on)
    {
        var host = GetComponentInParent<Module>();
        if (host == null) return;
        foreach (var h in host.GetComponentsInChildren<HoleArea>()) if (!h.ceiling) h.covered = on;
    }

    /// <summary>¿Está el punto sobre la losa (o en ella)? A ras de suelo: de 10 cm por encima a la cara de abajo.</summary>
    bool OnSlab(Vector3 world)
    {
        var p = transform.InverseTransformPoint(world);
        if (p.y > 0.1f || p.y < -_thickness - 0.02f) return false;
        foreach (var r in _rects) if (r.Contains(new Vector2(p.x, p.z))) return true;
        return false;
    }

    /// <summary>Rectángulo de un HoleArea en los ejes de este suelo (x, z locales).</summary>
    Rect LocalRect(HoleArea h)
    {
        float x0 = float.MaxValue, x1 = float.MinValue, z0 = float.MaxValue, z1 = float.MinValue;
        for (int i = 0; i < 4; i++)
        {
            var p = transform.InverseTransformPoint(h.Corner(i));
            x0 = Mathf.Min(x0, p.x); x1 = Mathf.Max(x1, p.x);
            z0 = Mathf.Min(z0, p.z); z1 = Mathf.Max(z1, p.z);
        }
        return Rect.MinMaxRect(x0, z0, x1, z1);
    }

    /// <summary>Agujero sin HoleArea: rayos horizontales desde el centro, por dentro de la losa del suelo y de la del techo de abajo.</summary>
    bool MeasureHole(Module host, out Rect rect)
    {
        rect = default;
        float[] ext = new float[4];
        var dirs = new[] { transform.right, -transform.right, transform.forward, -transform.forward };
        for (int k = 0; k < 4; k++)
        {
            float a = Edge(transform.position + Vector3.down * 0.1f, dirs[k]);
            if (a < 0f) return false;   // sin borde cerca: no es un agujero que se pueda tapar
            float b = Edge(transform.position + Vector3.down * 0.3f, dirs[k]);
            ext[k] = Mathf.Max(a, b);
        }
        rect = Rect.MinMaxRect(-ext[1], -ext[3], ext[0], ext[2]);
        return true;
    }

    float Edge(Vector3 from, Vector3 dir)
    {
        int n = Physics.RaycastNonAlloc(from, dir, Hits, maxReach, ~0, QueryTriggerInteraction.Ignore);
        float best = -1f;
        for (int i = 0; i < n; i++)
        {
            var rb = Hits[i].collider.attachedRigidbody;
            if (rb != null && !rb.isKinematic) continue;   // objetos sueltos
            if (best < 0f || Hits[i].distance < best) best = Hits[i].distance;
        }
        return best;
    }

    /// <summary>Puntos justo fuera de los bordes de los agujeros (en el mundo, a ras de suelo).</summary>
    IEnumerable<Vector3> EdgeSamples()
    {
        foreach (float off in new[] { 0.25f, 0.4f, 0.12f, 0.7f })
            foreach (var r in _rects)
                foreach (float t in new[] { 0.5f, 0.25f, 0.75f })
                {
                    yield return transform.TransformPoint(new Vector3(r.xMax + off, 0f, Mathf.Lerp(r.yMin, r.yMax, t)));
                    yield return transform.TransformPoint(new Vector3(r.xMin - off, 0f, Mathf.Lerp(r.yMin, r.yMax, t)));
                    yield return transform.TransformPoint(new Vector3(Mathf.Lerp(r.xMin, r.xMax, t), 0f, r.yMax + off));
                    yield return transform.TransformPoint(new Vector3(Mathf.Lerp(r.xMin, r.xMax, t), 0f, r.yMin - off));
                }
    }

    /// <summary>
    /// Lanza un rayo y, si lo primero que toca vale, saca el material y las UV de la cara tocada (de su malla).
    /// </summary>
    bool Sample(Vector3 from, Vector3 dir, float dist, Func<Collider, bool> accept, Func<RaycastHit, bool> where,
                out Material mat, out UvMap map, out Vector3 point)
    {
        mat = null;
        map = default;
        point = default;
        int n = Physics.RaycastNonAlloc(from, dir, Hits, dist, ~0, QueryTriggerInteraction.Ignore);
        int best = -1;
        for (int i = 0; i < n; i++)
        {
            if (_intact != null && Hits[i].collider.transform.IsChildOf(_intact.transform)) continue;
            if (best < 0 || Hits[i].distance < Hits[best].distance) best = i;
        }
        if (best < 0) return false;
        var hit = Hits[best];
        var col = hit.collider;
        if (col.attachedRigidbody != null && !col.attachedRigidbody.isKinematic) return false;   // tapado por un objeto
        if (!accept(col) || !where(hit)) return false;
        point = hit.point;

        // La malla de la cara: la del propio collider o, si el modelo los tiene separados, otra que esté ahí.
        var own = col.GetComponent<MeshFilter>();
        if (own != null && FaceAt(own, point, -dir, out mat, out map)) return true;
        var root = col.GetComponentInParent<Module>();
        if (root != null)
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>())
            {
                if (mf == own) continue;
                var mr = mf.GetComponent<MeshRenderer>();
                if (mr == null || !mr.bounds.Contains(point) && mr.bounds.SqrDistance(point) > 0.0025f) continue;
                if (FaceAt(mf, point, -dir, out mat, out map)) return true;
            }
        var r = col.GetComponent<Renderer>();
        if (r == null) r = col.GetComponentInParent<Renderer>();
        mat = r != null ? r.sharedMaterial : null;
        map = default;   // UV = posición en el mundo
        return true;
    }

    internal static bool FaceAt(MeshFilter mf, Vector3 point, Vector3 facing, out Material mat, out UvMap map)
    {
        mat = null;
        map = default;
        var mesh = mf.sharedMesh;
        var mr = mf.GetComponent<MeshRenderer>();
        if (mesh == null || mr == null || !mesh.isReadable) return false;
        var verts = mesh.vertices;
        var uvs = mesh.uv;
        if (uvs.Length != verts.Length) return false;
        var tr = mf.transform;
        var mats = mr.sharedMaterials;
        for (int sm = 0; sm < mesh.subMeshCount; sm++)
        {
            var tris = mesh.GetTriangles(sm);
            for (int i = 0; i + 2 < tris.Length; i += 3)
            {
                Vector3 a = tr.TransformPoint(verts[tris[i]]), b = tr.TransformPoint(verts[tris[i + 1]]), c = tr.TransformPoint(verts[tris[i + 2]]);
                var nrm = Vector3.Cross(b - a, c - a);
                float len = nrm.magnitude;
                if (len < 1e-6f) continue;
                nrm /= len;
                if (Vector3.Dot(nrm, facing) < 0.95f || Mathf.Abs(Vector3.Dot(point - a, nrm)) > 0.02f) continue;
                var m = UvMap.From(a, b, c, uvs[tris[i]], uvs[tris[i + 1]], uvs[tris[i + 2]]);
                var st = m.Bary(point);
                if (st.x < -0.01f || st.y < -0.01f || st.x + st.y > 1.01f) continue;
                mat = mats.Length > 0 ? mats[Mathf.Min(sm, mats.Length - 1)] : null;
                map = m;
                return true;
            }
        }
        return false;
    }

    // ------------------------------------------------------------------ romper

    /// <summary>Rompe la losa: trozos que caen (con física, se pueden agarrar) y piedrecitas. Usa BreakRequest para el online.</summary>
    public void Break(Vector3 center, float force)
    {
        if (_broken) return;
        if (_intact == null && !Build()) return;
        _broken = true;
        var rng = new PcgRandom(PcgRandom.Mix(_id >= 0 ? _id : Mathf.RoundToInt(transform.position.x * 7f + transform.position.z * 13f), 8100));
        var parent = debrisParent != null ? debrisParent : transform.parent;
        float area = Area;
        float size = Mathf.Max(pieceSize, Mathf.Sqrt(area / Mathf.Min(maxPieces, pieceBudget)));
        float strength = Mathf.Clamp(force / 12f, 0.3f, 1.5f);

        // Los trozos, un poco más pequeños que el agujero y separados entre sí: si no, se encajan como un arco y no caen.
        float shrink = overlap + 0.01f;
        foreach (var r in _rects)
            foreach (var poly in Shatter(Rect.MinMaxRect(r.xMin + shrink, r.yMin + shrink, r.xMax - shrink, r.yMax - shrink), size, rng))
                SpawnPiece(Inset(poly, 0.012f), parent, center, strength, rng);
        for (int left = Pieces.Count, keep = keepPieces, i = 0; i < Pieces.Count; i++, left--)
        {
            if (rng.Range(left) < keep) { keep--; continue; }   // se quedan 'keepPieces' al azar
            Pieces[i].GetComponent<FragileDebris>().lifetime = crumbleTime * (0.7f + rng.Range(600) / 1000f);
        }
        int stones = Mathf.Min(gravelBudget, Mathf.RoundToInt(gravel * Mathf.Clamp(area / 15f, 1f, 4f)));
        for (int i = 0; i < stones; i++) SpawnGravel(parent, center, strength, rng);

        Kill(_intact);
        _intact = null;
        Cover(false);
        Physics.SyncTransforms();
        DropContents();
        Broken?.Invoke(this);
        AnyBroken?.Invoke(this);
    }

    static readonly Collider[] Above = new Collider[256];

    /// <summary>
    /// Lo que había encima se queda sin suelo: despierta los objetos con física (dormidos no caerían), borra el aceite y las
    /// marcas de antorcha de esa zona y quita el hueco del NavMesh.
    /// </summary>
    void DropContents()
    {
        foreach (var r in _rects)
        {
            int n = Physics.OverlapBoxNonAlloc(transform.TransformPoint(new Vector3(r.center.x, 1f, r.center.y)),
                new Vector3(r.width / 2f, 1.1f, r.height / 2f), Above, transform.rotation, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var rb = Above[i].attachedRigidbody;
                if (rb != null && !rb.isKinematic) rb.WakeUp();
            }
            var hole = new GameObject("NavMeshHole");
            hole.transform.SetParent(transform, false);
            hole.transform.localPosition = new Vector3(r.center.x, 0f, r.center.y);
            var obstacle = hole.AddComponent<NavMeshObstacle>();
            obstacle.shape = NavMeshObstacleShape.Box;
            obstacle.size = new Vector3(r.width, 0.6f, r.height);
            obstacle.carving = true;
        }
        for (int i = OilSpill.All.Count - 1; i >= 0; i--) OilSpill.All[i].Remove(OnSlab);
        var marks = TorchMarks.Get();
        if (marks != null) marks.Erase(OnSlab);
    }

    void SpawnPiece(List<Vector2> poly, Transform parent, Vector3 center, float strength, PcgRandom rng)
    {
        float area = Mathf.Abs(SignedArea(poly));
        if (poly.Count < 3 || area < 0.004f) return;
        var c = Centroid(poly);
        var pivot = new Vector3(c.x, -_thickness / 2f, c.y);
        var mb = new MeshBuild();
        AddPrism(mb, poly, pivot);
        var go = new GameObject("FloorDebris");
        go.transform.SetPositionAndRotation(transform.TransformPoint(pivot), transform.rotation);
        go.transform.SetParent(parent, true);
        var mesh = mb.ToMesh("FloorDebris");
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterials = new[] { _topMat, _bottomMat };
        var col = go.AddComponent<MeshCollider>();
        col.sharedMesh = mesh;
        col.convex = true;
        var rb = go.AddComponent<Rigidbody>();
        rb.mass = Mathf.Max(1f, area * massPerSquareMeter);
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        go.AddComponent<Grabbable>();
        go.AddComponent<FragileDebris>().IgnorePlayers();
        Launch(rb, center, strength, rng);
        Pieces.Add(rb);
    }

    void SpawnGravel(Transform parent, Vector3 center, float strength, PcgRandom rng)
    {
        if (_rects.Count == 0) return;
        var r = _rects[rng.Range(_rects.Count)];
        // Por debajo de la losa: dentro de los trozos se engancharían con ellos.
        var local = new Vector3(Mathf.Lerp(r.xMin, r.xMax, rng.Range(1000) / 1000f), -_thickness - 0.06f - 0.2f * rng.Range(1000) / 1000f,
                                Mathf.Lerp(r.yMin, r.yMax, rng.Range(1000) / 1000f));
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = "FloorGravel";
        go.transform.SetPositionAndRotation(transform.TransformPoint(local), Quaternion.Euler(rng.Range(360), rng.Range(360), rng.Range(360)));
        go.transform.localScale = new Vector3(0.05f + rng.Range(100) / 1000f, 0.04f + rng.Range(60) / 1000f, 0.05f + rng.Range(100) / 1000f);
        go.transform.SetParent(parent, true);
        var mr = go.GetComponent<MeshRenderer>();
        mr.sharedMaterial = rng.Range(2) == 0 ? _topMat : _bottomMat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        var rb = go.AddComponent<Rigidbody>();
        rb.mass = 0.3f;
        var deb = go.AddComponent<FragileDebris>();
        deb.lifetime = gravelLifetime * (0.7f + rng.Range(600) / 1000f);
        deb.IgnorePlayers();
        Launch(rb, center, strength, rng);
    }

    /// <summary>Despedido desde la explosión (más cuanto más cerca) y algo al azar.</summary>
    void Launch(Rigidbody rb, Vector3 center, float strength, PcgRandom rng)
    {
        Vector3 away = rb.transform.position - center;
        float d = away.magnitude;
        Vector3 dir = d > 1e-3f ? away / d : Vector3.down;
        float k = Mathf.Clamp01(1f - d / 5f);
        Vector3 jitter = new Vector3(rng.Range(-500, 501), rng.Range(-500, 201), rng.Range(-500, 501)) / 1000f;
        rb.linearVelocity = dir * blastSpeed * strength * (0.25f + k) + jitter;
        rb.angularVelocity = new Vector3(rng.Range(-400, 401), rng.Range(-400, 401), rng.Range(-400, 401)) / 100f;
    }

    // ------------------------------------------------------------------ geometría

    /// <summary>Trozos de un rectángulo: celdas de Voronoi de puntos repartidos en una rejilla con algo de azar.</summary>
    static List<List<Vector2>> Shatter(Rect r, float size, PcgRandom rng)
    {
        int nx = Mathf.Max(1, Mathf.RoundToInt(r.width / size)), nz = Mathf.Max(1, Mathf.RoundToInt(r.height / size));
        float cw = r.width / nx, ch = r.height / nz;
        var seeds = new List<Vector2>();
        for (int i = 0; i < nx; i++)
            for (int j = 0; j < nz; j++)
                seeds.Add(new Vector2(r.xMin + (i + 0.5f + (rng.Range(1000) / 1000f - 0.5f) * 0.75f) * cw,
                                      r.yMin + (j + 0.5f + (rng.Range(1000) / 1000f - 0.5f) * 0.75f) * ch));
        var result = new List<List<Vector2>>();
        float near = 3f * Mathf.Max(cw, ch);
        for (int i = 0; i < seeds.Count; i++)
        {
            var poly = RectPoly(r);
            for (int j = 0; j < seeds.Count && poly.Count > 2; j++)
            {
                if (i == j || (seeds[j] - seeds[i]).sqrMagnitude > near * near) continue;
                poly = Clip(poly, (seeds[i] + seeds[j]) / 2f, seeds[j] - seeds[i]);
            }
            if (poly.Count > 2) result.Add(poly);
        }
        return result;
    }

    /// <summary>Se queda con la parte del polígono convexo donde (p - m)·n ≤ 0.</summary>
    static List<Vector2> Clip(List<Vector2> poly, Vector2 m, Vector2 n)
    {
        var res = new List<Vector2>(poly.Count + 1);
        for (int i = 0; i < poly.Count; i++)
        {
            var a = poly[i];
            var b = poly[(i + 1) % poly.Count];
            float da = Vector2.Dot(a - m, n), db = Vector2.Dot(b - m, n);
            if (da <= 0f) res.Add(a);
            if ((da < 0f && db > 0f) || (da > 0f && db < 0f)) res.Add(a + (b - a) * (da / (da - db)));
        }
        return res;
    }

    /// <summary>El polígono algo encogido hacia su centro ('d' metros en cada vértice).</summary>
    static List<Vector2> Inset(List<Vector2> poly, float d)
    {
        var c = Centroid(poly);
        var res = new List<Vector2>(poly.Count);
        foreach (var v in poly)
        {
            var e = v - c;
            float len = e.magnitude;
            res.Add(len > d * 2f ? c + e * ((len - d) / len) : v);
        }
        return res;
    }

    static List<Vector2> RectPoly(Rect r) => new List<Vector2>
        { new Vector2(r.xMin, r.yMin), new Vector2(r.xMax, r.yMin), new Vector2(r.xMax, r.yMax), new Vector2(r.xMin, r.yMax) };

    static float SignedArea(List<Vector2> p)
    {
        float a = 0f;
        for (int i = 0; i < p.Count; i++) { var u = p[i]; var v = p[(i + 1) % p.Count]; a += u.x * v.y - v.x * u.y; }
        return a / 2f;
    }

    static Vector2 Centroid(List<Vector2> p)
    {
        Vector2 s = Vector2.zero;
        foreach (var v in p) s += v;
        return s / p.Count;
    }

    class MeshBuild
    {
        public readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>();
        public readonly List<Vector2> uv = new List<Vector2>();
        public readonly List<int> top = new List<int>(), bottom = new List<int>();

        public Mesh ToMesh(string name)
        {
            var m = new Mesh { name = name };
            m.SetVertices(v);
            m.SetNormals(n);
            m.SetUVs(0, uv);
            m.subMeshCount = 2;
            m.SetTriangles(top, 0);
            m.SetTriangles(bottom, 1);
            m.RecalculateBounds();
            m.RecalculateTangents();
            return m;
        }
    }

    /// <summary>
    /// Prisma de un polígono (x, z locales de este suelo) de la cara de arriba (y = 0) a la de abajo (y = -grosor).
    /// Arriba y los lados con las UV del suelo; abajo, con las del techo. Vértices relativos a 'pivot'.
    /// </summary>
    void AddPrism(MeshBuild mb, List<Vector2> poly, Vector3 pivot)
    {
        float yTop = 0f, yBot = -_thickness;
        Vector3 L(Vector2 p, float y) => new Vector3(p.x, y, p.y);
        Vector3 W(Vector3 local) => transform.TransformPoint(local);
        int count = poly.Count;

        // Arriba y abajo: abanico (el polígono es convexo).
        for (int face = 0; face < 2; face++)
        {
            float y = face == 0 ? yTop : yBot;
            var nrm = face == 0 ? Vector3.up : Vector3.down;
            var map = face == 0 ? _topMap : _bottomMap;
            int b0 = mb.v.Count;
            foreach (var p in poly)
            {
                var local = L(p, y);
                mb.v.Add(local - pivot);
                mb.n.Add(nrm);
                mb.uv.Add(map.At(W(local)));
            }
            var tris = face == 0 ? mb.top : mb.bottom;
            for (int i = 1; i + 1 < count; i++) Tri(mb, tris, b0, b0 + i, b0 + i + 1, nrm);
        }

        // Lados (material del suelo): UV en metros a lo largo del borde y en altura.
        var c = Centroid(poly);
        for (int i = 0; i < count; i++)
        {
            var a = poly[i];
            var b = poly[(i + 1) % count];
            var e = b - a;
            if (e.sqrMagnitude < 1e-8f) continue;
            var nrm = new Vector3(e.y, 0f, -e.x).normalized;
            var mid = (a + b) / 2f;
            if (Vector3.Dot(nrm, new Vector3(mid.x - c.x, 0f, mid.y - c.y)) < 0f) nrm = -nrm;
            var dirW = transform.TransformDirection(new Vector3(e.x, 0f, e.y).normalized);
            int b0 = mb.v.Count;
            foreach (var local in new[] { L(a, yTop), L(b, yTop), L(b, yBot), L(a, yBot) })
            {
                mb.v.Add(local - pivot);
                mb.n.Add(nrm);
                var w = W(local);
                mb.uv.Add(new Vector2(Vector3.Dot(w, dirW), w.y));
            }
            Tri(mb, mb.top, b0, b0 + 1, b0 + 2, nrm);
            Tri(mb, mb.top, b0, b0 + 2, b0 + 3, nrm);
        }
    }

    /// <summary>Triángulo con la cara hacia 'nrm' (Unity: cara delantera = horario visto desde delante).</summary>
    static void Tri(MeshBuild mb, List<int> tris, int i0, int i1, int i2, Vector3 nrm)
    {
        var cross = Vector3.Cross(mb.v[i1] - mb.v[i0], mb.v[i2] - mb.v[i0]);
        if (Vector3.Dot(cross, nrm) < 0f) { tris.Add(i0); tris.Add(i2); tris.Add(i1); }
        else { tris.Add(i0); tris.Add(i1); tris.Add(i2); }
    }

    // ------------------------------------------------------------------ limpieza

    void ClearBuilt()
    {
        if (_intact != null) Kill(_intact);
        _intact = null;
        var old = transform.Find("Intact");
        if (old != null) Kill(old.gameObject);
    }

    /// <summary>Quita los trozos que haya soltado (mapa nuevo o tests).</summary>
    public void ClearDebris()
    {
        foreach (var p in Pieces) if (p != null) Kill(p.gameObject);
        Pieces.Clear();
    }

    static void Kill(GameObject go)
    {
        if (go == null) return;
        go.SetActive(false);
        if (Application.isPlaying) Destroy(go); else DestroyImmediate(go);
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.color = new Color(1f, 0.6f, 0.1f, 0.9f);
        if (_rects.Count == 0) Gizmos.DrawWireCube(new Vector3(0f, -0.1f, 0f), new Vector3(2.4f, 0.2f, 2.4f));
        foreach (var r in _rects) Gizmos.DrawWireCube(new Vector3(r.center.x, -_thickness / 2f, r.center.y), new Vector3(r.width, _thickness, r.height));
        Gizmos.matrix = Matrix4x4.identity;
    }
}
