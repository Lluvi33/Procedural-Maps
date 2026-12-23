using System.Collections.Generic;
using ProcGen;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// En las salas cuyo suelo se hunde, al caer el centro cede también un trozo del borde (2026-12-23, el usuario: "al estar la cuerda pegada a la
/// pared, cuando se rompe el suelo nunca le ocurre nada al jugador, ya que está siempre en el borde").
/// - Cede donde está el peso: el trozo de borde bajo el jugador; si no hay nadie en el borde, el de la cuerda de la jaula.
/// - Avisa: el trozo se agrieta de golpe, tiembla y suelta polvo, y cae desde el agujero hacia la pared (de <see cref="FirstFall"/> a
///   <see cref="LastFall"/> s). Da tiempo a correr a una puerta si reaccionas; si no, caes al piso de abajo.
/// - Nunca corta el paso: delante de cada puerta en uso el suelo aguanta y solo cede un tramo entre dos puertas, así que siempre se puede
///   ir de una a otra por el otro lado.
/// Quita las losas del borde y el techo de abajo, y las vuelve a poner con la forma que queda. Solo en Play.
/// </summary>
public class LedgeFall : MonoBehaviour
{
    public const float FirstFall = 0.7f, LastFall = 1.5f;
    /// <summary>Hasta dónde llega desde el jugador (m) y tamaño de cada trozo.</summary>
    public const float Reach = 2.4f, Tile = 0.72f;
    const float Wall = 0.2f, DoorSafe = 0.35f;

    /// <summary>Al ceder: (módulo, trozos, si había un jugador encima).</summary>
    public static event System.Action<LedgeFall, int, bool> Started;

    class Cell { public int i, j; public Rect r; public float at; public bool down; public BoxCollider hold; public Transform piece; public Vector3 rest; }

    Module _host;
    readonly List<Cell> _cells = new List<Cell>();
    float _t;
    public bool Done { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Hook()
    {
        FragileFloor.AnyBroken -= OnBroken;
        FragileFloor.AnyBroken += OnBroken;
    }

    static void OnBroken(FragileFloor f)
    {
        if (!Application.isPlaying || f == null) return;
        var host = f.GetComponentInParent<Module>();
        if (host == null || host.GetComponent<LedgeFall>() != null) return;
        HoleArea hole = null;
        foreach (var h in host.GetComponentsInChildren<HoleArea>()) if (!h.ceiling) hole = h;
        var below = f.debrisParent != null ? f.debrisParent.GetComponent<Module>() : null;
        var b = host.GetComponentInParent<MapBuilder>();
        if (hole == null || below == null || b == null) return;
        var fall = host.gameObject.AddComponent<LedgeFall>();
        if (!fall.Begin(b, host, below, hole, f)) Destroy(fall);
    }

    static List<BoxCollider> Slabs(Module m, string prefix)
    {
        var list = new List<BoxCollider>();
        var geo = m.transform.Find("Geometry");
        if (geo != null) foreach (Transform t in geo) if (t.name.StartsWith(prefix) && t.TryGetComponent<BoxCollider>(out var c)) list.Add(c);
        return list;
    }

    static Rect Flat(BoxCollider c) => new Rect(c.center.x - c.size.x / 2f, c.center.z - c.size.z / 2f, c.size.x, c.size.z);

    /// <summary>Líneas de la rejilla: pared, bordes del agujero y trozos de más o menos <see cref="Tile"/> entre medias.</summary>
    static List<float> Lines(float a, float h0, float h1, float b)
    {
        var l = new List<float> { a };
        void To(float from, float to) { int n = Mathf.Max(1, Mathf.RoundToInt((to - from) / Tile)); for (int k = 1; k <= n; k++) l.Add(Mathf.Lerp(from, to, k / (float)n)); }
        To(a, h0); To(h0, h1); To(h1, b);
        return l;
    }

    bool Begin(MapBuilder b, Module host, Module below, HoleArea hole, FragileFloor floor)
    {
        _host = host;
        var floors = Slabs(host, "Floor");
        var ceils = Slabs(below, "Ceiling");
        if (floors.Count == 0 || ceils.Count == 0 || Quaternion.Angle(host.transform.rotation, below.transform.rotation) > 1f) return false;
        var area = Flat(floors[0]);
        foreach (var s in floors) { var r = Flat(s); area = Rect.MinMaxRect(Mathf.Min(area.xMin, r.xMin), Mathf.Min(area.yMin, r.yMin), Mathf.Max(area.xMax, r.xMax), Mathf.Max(area.yMax, r.yMax)); }
        var hc = host.transform.InverseTransformPoint(hole.transform.position);
        var gap = new Rect(hc.x - hole.size.x / 2f, hc.z - hole.size.y / 2f, hole.size.x, hole.size.y);
        var xs = Lines(area.xMin + Wall, gap.xMin, gap.xMax, area.xMax - Wall);
        var zs = Lines(area.yMin + Wall, gap.yMin, gap.yMax, area.yMax - Wall);

        // Delante de las puertas en uso no cede: de la pared al agujero.
        var safe = new List<Rect>();
        foreach (var d in PropPlacer.DoorZones(b, b.Instances.IndexOf(host)))
        {
            var p = host.transform.InverseTransformPoint(d.t.position);
            float w = DoorSize.Width / 2f + DoorSafe;
            bool side = Mathf.Min(Mathf.Abs(p.x - area.xMin), Mathf.Abs(p.x - area.xMax)) < Mathf.Min(Mathf.Abs(p.z - area.yMin), Mathf.Abs(p.z - area.yMax));
            if (side) safe.Add(Rect.MinMaxRect(p.x < hc.x ? area.xMin : gap.xMax, p.z - w, p.x < hc.x ? gap.xMin : area.xMax, p.z + w));
            else safe.Add(Rect.MinMaxRect(p.x - w, p.z < hc.z ? area.yMin : gap.yMax, p.x + w, p.z < hc.z ? gap.yMin : area.yMax));
        }
        var free = new Dictionary<Vector2Int, Rect>();
        for (int i = 0; i + 1 < xs.Count; i++)
            for (int j = 0; j + 1 < zs.Count; j++)
            {
                var r = Rect.MinMaxRect(xs[i], zs[j], xs[i + 1], zs[j + 1]);
                if (gap.Contains(r.center) || safe.Exists(s => s.Contains(r.center))) continue;
                free[new Vector2Int(i, j)] = r;
            }
        if (free.Count == 0) return false;

        // Dónde: bajo el jugador que esté en el borde; si no hay, donde se ata la cuerda de la jaula.
        bool someone = false;
        var at = Vector2.zero;
        foreach (var cc in FindObjectsByType<CharacterController>(FindObjectsSortMode.None))
        {
            var p = host.transform.InverseTransformPoint(cc.transform.position);
            if (Mathf.Abs(p.y) > 1.2f || !area.Contains(new Vector2(p.x, p.z)) || gap.Contains(new Vector2(p.x, p.z))) continue;
            someone = true;
            at = new Vector2(p.x, p.z);
        }
        if (!someone)
        {
            HangingCage cage = null;
            foreach (var c in HangingCage.All) if (c != null && c.transform.IsChildOf(host.transform) && c.cleat != null) cage = c;
            if (cage == null) return false;
            var p = host.transform.InverseTransformPoint(cage.cleat.position);
            at = new Vector2(p.x, p.z);
        }

        // Desde el trozo más cercano, los que se tocan: así no salta por encima del paso de una puerta.
        var start = new Vector2Int(-1, -1);
        float bd = float.PositiveInfinity;
        foreach (var k in free) { float d = Distance(k.Value, at); if (d < bd) { bd = d; start = k.Key; } }
        if (bd > 1.5f) return false;
        var seen = new HashSet<Vector2Int> { start };
        var q = new Queue<Vector2Int>();
        q.Enqueue(start);
        while (q.Count > 0)
        {
            var k = q.Dequeue();
            _cells.Add(new Cell { i = k.x, j = k.y, r = free[k] });
            foreach (var d in new[] { Vector2Int.up, Vector2Int.down, Vector2Int.left, Vector2Int.right })
                if (free.TryGetValue(k + d, out var r) && (r.center - at).magnitude < Reach && seen.Add(k + d)) q.Enqueue(k + d);
        }
        float far = 0.01f;
        foreach (var c in _cells) { c.at = Distance(gap, c.r.center); far = Mathf.Max(far, c.at); }
        var rng = new PcgRandom(PcgRandom.Mix(b.seed, 8150 + floor.Id));
        foreach (var c in _cells) c.at = Mathf.Lerp(FirstFall, LastFall, c.at / far) + rng.Range(120) / 1000f;

        // Las losas que quedan, con su mismo aspecto, y los trozos sueltos en su sitio.
        var topBox = floors[0];
        float top = topBox.center.y + topBox.size.y / 2f, drop = host.transform.position.y - below.transform.position.y;
        float bottom = ceils[0].center.y - ceils[0].size.y / 2f - drop;
        Material topMat = floors[0].GetComponent<Renderer>().sharedMaterial, bottomMat = ceils[0].GetComponent<Renderer>().sharedMaterial;
        var topMaps = new List<(Rect r, FragileFloor.UvMap map)>();
        foreach (var s in floors) topMaps.Add((Flat(s), Map(s, Vector3.up)));
        var bottomMap = Map(ceils[0], Vector3.down);
        foreach (var s in floors) Rebuild(s, host, xs, zs);
        foreach (var s in ceils) Rebuild(s, below, xs, zs);

        // Rejilla torcida: los trozos no son cuadrados. Los bordes con lo que aguanta y con la pared, rectos.
        var bend = new Dictionary<Vector2Int, Vector2>();
        Vector2 Corner(int i, int j)
        {
            var k = new Vector2Int(i, j);
            if (bend.TryGetValue(k, out var v)) return v;
            v = new Vector2(xs[i], zs[j]);
            int around = 0;
            foreach (var c in _cells) if ((c.i == i || c.i == i - 1) && (c.j == j || c.j == j - 1)) around++;
            if (around == 4) v += new Vector2(rng.Range(-160, 161), rng.Range(-160, 161)) / 1000f;
            return bend[k] = v;
        }
        foreach (var c in _cells)
        {
            var poly = new[] { Corner(c.i, c.j), Corner(c.i + 1, c.j), Corner(c.i + 1, c.j + 1), Corner(c.i, c.j + 1) };
            var mid = (poly[0] + poly[1] + poly[2] + poly[3]) / 4f;
            for (int k = 0; k < 4; k++) poly[k] = mid + (poly[k] - mid) * 0.965f;   // las grietas
            var map = topMaps[0].map;
            foreach (var m in topMaps) if (m.r.Contains(c.r.center)) map = m.map;
            var pivot = new Vector3(mid.x, (top + bottom) / 2f, mid.y);
            var go = Prism("LedgeDebris", host.transform, poly, top, bottom, pivot, topMat, bottomMat, map, bottomMap);
            c.piece = go.transform;
            c.rest = go.transform.localPosition;
            var hold = new GameObject("LedgeHold");
            hold.transform.SetParent(host.transform, false);
            c.hold = hold.AddComponent<BoxCollider>();
            c.hold.center = new Vector3(c.r.center.x, (top + bottom) / 2f, c.r.center.y);
            c.hold.size = new Vector3(c.r.width, top - bottom, c.r.height);
        }
        Physics.SyncTransforms();
        PlaytestLog.Write("SUELO", $"El borde cede en {host.name}: {_cells.Count} trozos, {(someone ? "bajo el jugador" : "donde la cuerda")}.");
        Started?.Invoke(this, _cells.Count, someone);
        return true;
    }

    static float Distance(Rect r, Vector2 p) => (new Vector2(Mathf.Clamp(p.x, r.xMin, r.xMax), Mathf.Clamp(p.y, r.yMin, r.yMax)) - p).magnitude;

    static FragileFloor.UvMap Map(BoxCollider s, Vector3 face)
    {
        var p = s.transform.TransformPoint(s.center + Vector3.Scale(s.size / 2f, face) + new Vector3(0.03f, 0f, 0.05f));
        return s.TryGetComponent<MeshFilter>(out var mf) && FragileFloor.FaceAt(mf, p, s.transform.TransformDirection(face), out _, out var map) ? map : default;
    }

    /// <summary>Cambia la losa por lo que queda de ella: la rejilla sin los trozos que caen, en tiras.</summary>
    void Rebuild(BoxCollider slab, Module parent, List<float> xs, List<float> zs)
    {
        var all = Flat(slab);
        if (!_cells.Exists(c => all.Contains(c.r.center))) return;
        var keep = new List<Rect>();
        // Cortes: los de los trozos que caen dentro de esta losa.
        var cx = new List<float> { all.xMin, all.xMax };
        var cz = new List<float> { all.yMin, all.yMax };
        foreach (float x in xs) if (x > all.xMin + 0.001f && x < all.xMax - 0.001f) cx.Add(x);
        foreach (float z in zs) if (z > all.yMin + 0.001f && z < all.yMax - 0.001f) cz.Add(z);
        cx.Sort();
        cz.Sort();
        for (int j = 0; j + 1 < cz.Count; j++)
        {
            float from = float.NaN;
            for (int i = 0; i + 1 < cx.Count; i++)
            {
                var mid = new Vector2((cx[i] + cx[i + 1]) / 2f, (cz[j] + cz[j + 1]) / 2f);
                bool gone = _cells.Exists(c => c.r.Contains(mid));
                if (!gone && float.IsNaN(from)) from = cx[i];
                if (!float.IsNaN(from) && (gone || i + 2 == cx.Count)) { keep.Add(Rect.MinMaxRect(from, cz[j], gone ? cx[i] : cx[i + 1], cz[j + 1])); from = float.NaN; }
            }
        }
        float top = slab.center.y + slab.size.y / 2f, bottom = slab.center.y - slab.size.y / 2f;
        var mat = slab.GetComponent<Renderer>().sharedMaterial;
        FragileFloor.UvMap up = Map(slab, Vector3.up), down = Map(slab, Vector3.down);
        foreach (var r in keep)
        {
            var poly = new[] { new Vector2(r.xMin, r.yMin), new Vector2(r.xMax, r.yMin), new Vector2(r.xMax, r.yMax), new Vector2(r.xMin, r.yMax) };
            var go = Prism(slab.name + "_Left", slab.transform.parent, poly, top, bottom, Vector3.zero, mat, mat, up, down);
            go.layer = slab.gameObject.layer;
            var c = go.AddComponent<BoxCollider>();
            c.center = new Vector3(r.center.x, (top + bottom) / 2f, r.center.y);
            c.size = new Vector3(r.width, top - bottom, r.height);
        }
        slab.gameObject.SetActive(false);
    }

    /// <summary>Losa de cuatro lados (x, z locales del padre). Submallas: arriba y lados, y abajo.</summary>
    static GameObject Prism(string name, Transform parent, Vector2[] poly, float top, float bottom, Vector3 pivot, Material topMat, Material bottomMat, FragileFloor.UvMap up, FragileFloor.UvMap down)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pivot;
        var v = new List<Vector3>();
        var n = new List<Vector3>();
        var uv = new List<Vector2>();
        var a = new List<int>();
        var b = new List<int>();
        void Quad(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector3 nrm, List<int> tris, System.Func<Vector3, Vector2> tex)
        {
            int k = v.Count;
            foreach (var p in new[] { p0, p1, p2, p3 }) { v.Add(p - pivot); n.Add(nrm); uv.Add(tex(p)); }
            bool flip = Vector3.Dot(Vector3.Cross(p1 - p0, p2 - p0), nrm) < 0f;
            tris.AddRange(flip ? new[] { k, k + 2, k + 1, k, k + 3, k + 2 } : new[] { k, k + 1, k + 2, k, k + 2, k + 3 });
        }
        Vector3 L(int i, float y) => new Vector3(poly[i & 3].x, y, poly[i & 3].y);
        Quad(L(0, top), L(1, top), L(2, top), L(3, top), Vector3.up, a, p => up.At(parent.TransformPoint(p)));
        Quad(L(0, bottom), L(1, bottom), L(2, bottom), L(3, bottom), Vector3.down, b, p => down.At(parent.TransformPoint(p)));
        for (int i = 0; i < 4; i++)
        {
            var e = L(i + 1, top) - L(i, top);
            var nrm = new Vector3(e.z, 0f, -e.x).normalized;
            Quad(L(i, top), L(i + 1, top), L(i + 1, bottom), L(i, bottom), nrm, a, p => new Vector2(Vector3.Dot(p, e.normalized), p.y));
        }
        var mesh = new Mesh { name = name, subMeshCount = 2 };
        mesh.SetVertices(v);
        mesh.SetNormals(n);
        mesh.SetUVs(0, uv);
        mesh.subMeshCount = 2;
        mesh.SetTriangles(a, 0);
        mesh.SetTriangles(b, 1);
        mesh.RecalculateBounds();
        mesh.RecalculateTangents();
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterials = new[] { topMat, bottomMat };
        return go;
    }

    void Update()
    {
        if (Done || _host == null) return;
        _t += Time.deltaTime;
        bool left = false, fell = false;
        foreach (var c in _cells)
        {
            if (c.down) continue;
            left = true;
            // Tiembla y se va hundiendo un poco; polvo por las grietas.
            float k = Mathf.Clamp01(_t / c.at);
            c.piece.localPosition = c.rest + new Vector3(Random.Range(-1f, 1f), 0f, Random.Range(-1f, 1f)) * (0.008f * k) + Vector3.down * (0.05f * k * k);
            if (Random.value < 5f * Time.deltaTime)
                Motes.Emit(_host.transform.TransformPoint(new Vector3(c.r.center.x + Random.Range(-0.35f, 0.35f), 0.05f, c.r.center.y + Random.Range(-0.35f, 0.35f))), Vector3.up * Random.Range(0.3f, 0.9f), 0.8f, 0.025f, Motes.dustMaterial);
            if (_t >= c.at) { Drop(c); fell = true; }
        }
        var player = DungeonEvents.Player;
        if (left && player != null && (player.position - _host.transform.TransformPoint(_cells[0].rest)).magnitude < 6f && player.TryGetComponent<FirstPersonController>(out var fpc))
            fpc.Shake(fell ? 0.22f : 0.08f);
        if (fell) SoundFX.Play(SoundFX.Slam, _host.transform.TransformPoint(_cells[0].rest), 0.35f, Random.Range(1.2f, 1.6f), 25f);
        if (!left) Done = true;
    }

    static readonly Collider[] Above = new Collider[64];

    void Drop(Cell c)
    {
        c.down = true;
        Destroy(c.hold.gameObject);
        c.hold.enabled = false;
        var go = c.piece.gameObject;
        var col = go.AddComponent<MeshCollider>();
        col.sharedMesh = go.GetComponent<MeshFilter>().sharedMesh;
        col.convex = true;
        var rb = go.AddComponent<Rigidbody>();
        rb.mass = 12f;
        rb.angularVelocity = Random.insideUnitSphere * 1.5f;
        rb.linearVelocity = Vector3.down * 0.8f;
        var deb = go.AddComponent<FragileDebris>();
        deb.lifetime = Random.Range(4f, 7f);
        deb.IgnorePlayers();
        var mid = _host.transform.TransformPoint(new Vector3(c.r.center.x, 1f, c.r.center.y));
        var half = new Vector3(c.r.width / 2f, 1.1f, c.r.height / 2f);
        int n = Physics.OverlapBoxNonAlloc(mid, half, Above, _host.transform.rotation, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++) { var b = Above[i].attachedRigidbody; if (b != null && !b.isKinematic) b.WakeUp(); }
        bool On(Vector3 w) { var p = _host.transform.InverseTransformPoint(w); return p.y > -0.5f && p.y < 0.1f && c.r.Contains(new Vector2(p.x, p.z)); }
        for (int i = OilSpill.All.Count - 1; i >= 0; i--) OilSpill.All[i].Remove(On);
        var marks = TorchMarks.Get();
        if (marks != null) marks.Erase(On);
        var hole = new GameObject("NavMeshHole");
        hole.transform.SetParent(_host.transform, false);
        hole.transform.localPosition = new Vector3(c.r.center.x, 0f, c.r.center.y);
        var o = hole.AddComponent<NavMeshObstacle>();
        o.shape = NavMeshObstacleShape.Box;
        o.size = new Vector3(c.r.width, 0.6f, c.r.height);
        o.carving = true;
    }
}
