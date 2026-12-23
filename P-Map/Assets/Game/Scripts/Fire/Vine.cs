using System;
using System.Collections.Generic;
using ProcGen;
using UnityEngine;

/// <summary>
/// Enredadera marrón pegada a una pared (2026-12-14, petición: "enredaderas por las paredes, inflamables; queman más lento
/// que el aceite pero se queman; marrones"). Malla de tallos y hojas hecha con la semilla (sin collider: no estorba).
/// Fuego por nudos: un nudo prende, arde <see cref="nodeBurnTime"/> s y contagia a sus vecinos a <see cref="spreadSpeed"/> m/s
/// (el aceite corre a 1,3 m/s). Lo quemado queda negro y sin hojas.
/// No es un Flammable (son muchos nudos): FireSystem.Expose/Burst la exponen aparte, como al aceite derramado.
/// Espacio local: X a lo largo de la pared, Y hacia arriba, Z hacia fuera de la pared (pivote en la pared, abajo en el centro).
/// Online: el host decide qué nudo prende (<see cref="IgniteRequest"/>); el avance es determinista.
/// Es [ExecuteAlways] solo para registrarse y limpiar su malla también fuera de Play; el fuego solo avanza en Play.
/// </summary>
[ExecuteAlways]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class Vine : MonoBehaviour
{
    public static readonly List<Vine> All = new List<Vine>();
    public static Func<Vine, int, bool> IgniteRequest = (v, node) => { v.IgniteNode(node); return true; };

    [Header("Aspecto")]
    public Material liveMaterial;
    public Material burntMaterial;
    [Tooltip("Fuego de partículas (PG_FireFx). Sin él no se ven llamas, pero arde igual.")]
    public GameObject flamePrefab;

    [Header("Fuego")]
    [Tooltip("Velocidad a la que el fuego avanza por la enredadera (m/s). El aceite: 1,3.")]
    public float spreadSpeed = 0.22f;
    [Tooltip("Lo que arde cada trozo antes de quedar negro (s). El aceite: 3-7.")]
    public float nodeBurnTime = 9f;
    [Tooltip("Contacto con un fuego que hace falta para prender (s).")]
    public float igniteTime = 0.6f;
    [Tooltip("Lo que prende lo que arde cerca (m).")]
    public float exposeRadius = 0.5f;
    public float damagePerSecond = 8f;
    public float catchFireSeconds = 2f;

    const float Step = 0.12f, Lift = 0.012f, Block = 0.6f, Tick = 0.2f;

    // Nudos (local), vecinos y estado. 0 vivo, 1 a punto de prender, 2 ardiendo, 3 quemado.
    Vector3[] _node = new Vector3[0];
    Vector3[] _world = new Vector3[0];
    List<int>[] _nb = new List<int>[0];
    byte[] _state = new byte[0];
    float[] _at = new float[0];       // cuándo prende (estado 1) o cuándo empezó a arder (estado 2)
    float[] _width = new float[0];    // ancho del tallo en ese nudo
    readonly List<(int a, int b)> _segs = new List<(int, int)>();
    readonly List<(int node, Vector2 offset, float angle, float size)> _leaves = new List<(int, Vector2, float, float)>();
    int _seed, _active, _blocksX;
    float _width0, _height, _contact, _lastContact = -10f, _nextTick, _nextMesh;
    bool _dirty;
    Bounds _bounds;
    Mesh _mesh;
    readonly Dictionary<int, Transform> _flames = new Dictionary<int, Transform>();
    /// <summary>Luces de enredaderas ardiendo a la vez: con una por cada una, una sala entera eran 50 y el juego bajaba a 25 FPS (playtest 11). El resto lo pone RoomGlow.</summary>
    const int MaxLights = 8;
    static readonly List<Light> Lit = new List<Light>();
    Light _light;

    public int NodeCount => _node.Length;
    public bool IsBurning => _active > 0;
    /// <summary>Dónde arde y cuántos nudos, en el último repaso de las llamas.</summary>
    public Vector3 BurningCenter { get; private set; }
    public int LastBurning { get; private set; }
    public int BurntCount { get { int n = 0; foreach (var s in _state) if (s == 3) n++; return n; } }
    public int BurningCount { get { int n = 0; foreach (var s in _state) if (s == 2) n++; return n; } }
    public Vector3 NodePosition(int i) => _world[i];

    void OnEnable() { if (!All.Contains(this)) All.Add(this); }
    void OnDisable() => All.Remove(this);

    // ------------------------------------------------------------------ forma

    /// <summary>
    /// Crea la enredadera: 'width' de ancho y 'height' de alto. Colgando = crece desde arriba ('height') hacia abajo, hasta
    /// 'reach' m como mucho (por defecto, toda la altura).
    /// 'thickness' (2026-12-16, bioma): 1 = normal; más = más tallos, más hojas y más grandes (zonas que lo cubren todo).
    /// Sirve en cualquier superficie: en el techo o el suelo, la "pared" es esa superficie (Z local hacia fuera de ella).
    /// </summary>
    public void Build(int seed, float width, float height, bool hanging, float reach = -1f, float thickness = 1f)
    {
        _seed = seed;
        _width0 = width;
        _height = height;
        var rng = new PcgRandom((ulong)(uint)seed);
        var nodes = new List<Vector3>();
        var widths = new List<float>();
        _segs.Clear();
        _leaves.Clear();
        float half = width / 2f;
        thickness = Mathf.Max(1f, thickness);
        int leafChance = Mathf.Min(950, Mathf.RoundToInt(700f * thickness));
        float leafScale = 1f + 0.35f * (thickness - 1f);
        int maxNodes = Mathf.RoundToInt(600f * Mathf.Min(thickness, 1.8f));

        // Tallos principales repartidos a lo ancho; ramas laterales.
        int stems = Mathf.RoundToInt((Mathf.Clamp(Mathf.RoundToInt(width / 0.45f), 2, 6) + rng.Range(2)) * thickness);
        var pending = new List<(Vector2 p, float ang, float len, float w, int parent)>();
        for (int i = 0; i < stems; i++)
        {
            float x = -half + (i + 0.5f) * width / stems + (rng.Range(-100, 101) / 100f) * 0.15f;
            float y = hanging ? height : 0.03f;
            float len = (reach > 0f ? Mathf.Min(reach, height) : height) * (0.55f + rng.Range(450) / 1000f);
            pending.Add((new Vector2(x, y), hanging ? 180f : 0f, len, 0.032f, -1));
        }
        for (int q = 0; q < pending.Count && nodes.Count < maxNodes; q++)
        {
            var (p, ang, len, w, parent) = pending[q];
            float baseAng = ang;
            int prev = parent;
            if (prev < 0) { prev = nodes.Count; nodes.Add(new Vector3(p.x, p.y, Lift)); widths.Add(w); }
            int steps = Mathf.Max(2, Mathf.RoundToInt(len / Step));
            int branches = 0;
            for (int s = 1; s <= steps; s++)
            {
                ang += rng.Range(-22, 23);
                ang = Mathf.Clamp(ang, baseAng - 38f, baseAng + 38f);
                var dir = new Vector2(Mathf.Sin(ang * Mathf.Deg2Rad), Mathf.Cos(ang * Mathf.Deg2Rad));
                p += dir * Step;
                if (p.x < -half || p.x > half) { ang = baseAng - (ang - baseAng); p.x = Mathf.Clamp(p.x, -half, half); }
                if (p.y < 0.03f || p.y > height) break;
                float t = s / (float)steps;
                int k = nodes.Count;
                nodes.Add(new Vector3(p.x, p.y, Lift));
                widths.Add(Mathf.Lerp(w, w * 0.35f, t));
                _segs.Add((prev, k));
                prev = k;
                if (rng.Range(1000) < leafChance)
                {
                    var side = new Vector2(dir.y, -dir.x) * ((rng.Range(2) == 0 ? -1f : 1f) * 0.05f);
                    _leaves.Add((k, side, rng.Range(360), (0.07f + rng.Range(60) / 1000f) * leafScale));
                }
                if (branches < 3 && s > 2 && s < steps - 2 && rng.Range(1000) < 130)
                {
                    branches++;
                    float side = rng.Range(2) == 0 ? -1f : 1f;
                    pending.Add((p, ang + side * (45f + rng.Range(25)), len * (0.25f + rng.Range(350) / 1000f), widths[k] * 0.8f, k));
                }
            }
        }

        int n = nodes.Count;
        _node = nodes.ToArray();
        _width = widths.ToArray();
        _state = new byte[n];
        _at = new float[n];
        _nb = new List<int>[n];
        for (int i = 0; i < n; i++) _nb[i] = new List<int>();
        foreach (var (a, b) in _segs) { _nb[a].Add(b); _nb[b].Add(a); }
        // El fuego salta también entre tallos que se cruzan o pasan cerca (barrido ordenado por X: las espesas tienen
        // más de mil nudos y comparar todos con todos se notaba al generar).
        const float Jump = 0.28f;
        var byX = new int[n];
        for (int i = 0; i < n; i++) byX[i] = i;
        System.Array.Sort(byX, (a, b) => _node[a].x != _node[b].x ? _node[a].x.CompareTo(_node[b].x) : a.CompareTo(b));
        for (int ii = 0; ii < n; ii++)
        {
            int i = byX[ii];
            for (int jj = ii + 1; jj < n; jj++)
            {
                int j = byX[jj];
                if (_node[j].x - _node[i].x >= Jump) break;
                if ((_node[i] - _node[j]).sqrMagnitude < Jump * Jump && !_nb[i].Contains(j)) { _nb[i].Add(j); _nb[j].Add(i); }
            }
        }

        _blocksX = Mathf.Max(1, Mathf.CeilToInt(width / Block));
        RefreshWorld();
        RebuildMesh();
    }

    /// <summary>Recalcula las posiciones en el mundo (si se mueve la enredadera después de crearla).</summary>
    public void RefreshWorld()
    {
        _world = new Vector3[_node.Length];
        _bounds = new Bounds(transform.position, Vector3.zero);
        for (int i = 0; i < _node.Length; i++)
        {
            _world[i] = transform.TransformPoint(_node[i]);
            _bounds.Encapsulate(_world[i]);
        }
    }

    void RebuildMesh()
    {
        if (_mesh == null)
        {
            _mesh = new Mesh { name = "Vine" };
            _mesh.hideFlags = HideFlags.DontSave;
            GetComponent<MeshFilter>().sharedMesh = _mesh;
        }
        var v = new List<Vector3>();
        var nrm = new List<Vector3>();
        var uv = new List<Vector2>();
        var live = new List<int>();
        var burnt = new List<int>();

        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, List<int> tris)
        {
            int i = v.Count;
            v.Add(a); v.Add(b); v.Add(c); v.Add(d);
            for (int k = 0; k < 4; k++) nrm.Add(Vector3.forward);
            uv.Add(new Vector2(0, 0)); uv.Add(new Vector2(0, 1)); uv.Add(new Vector2(1, 1)); uv.Add(new Vector2(1, 0));
            // Las dos caras: así da igual el sentido en que se dibuja.
            tris.Add(i); tris.Add(i + 1); tris.Add(i + 2); tris.Add(i); tris.Add(i + 2); tris.Add(i + 3);
            tris.Add(i); tris.Add(i + 2); tris.Add(i + 1); tris.Add(i); tris.Add(i + 3); tris.Add(i + 2);
        }

        foreach (var (a, b) in _segs)
        {
            Vector3 pa = _node[a], pb = _node[b];
            var d = pb - pa;
            var side = new Vector3(-d.y, d.x, 0f).normalized;
            var tris = _state[a] == 3 && _state[b] == 3 ? burnt : live;
            Quad(pa - side * _width[a] / 2f, pb - side * _width[b] / 2f, pb + side * _width[b] / 2f, pa + side * _width[a] / 2f, tris);
        }
        foreach (var (node, off, angle, size) in _leaves)
        {
            if (_state[node] == 3) continue;   // las hojas se queman
            var c = _node[node] + (Vector3)off + Vector3.forward * 0.004f;
            var r = Quaternion.Euler(0f, 0f, angle);
            Vector3 up = r * Vector3.up * size, rt = r * Vector3.right * size * 0.45f;
            Quad(c - up * 0.5f, c, c + up * 0.5f, c + rt, _state[node] == 2 ? burnt : live);
            Quad(c - up * 0.5f, c - rt, c + up * 0.5f, c, _state[node] == 2 ? burnt : live);
        }

        _mesh.Clear();
        _mesh.indexFormat = v.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
        _mesh.SetVertices(v);
        _mesh.SetNormals(nrm);
        _mesh.SetUVs(0, uv);
        _mesh.subMeshCount = 2;
        _mesh.SetTriangles(live, 0);
        _mesh.SetTriangles(burnt, 1);
        _mesh.RecalculateBounds();
        var mr = GetComponent<MeshRenderer>();
        mr.sharedMaterials = new[] { liveMaterial, burntMaterial != null ? burntMaterial : liveMaterial };
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        _dirty = false;
    }

    void OnDestroy()
    {
        if (_mesh != null) { if (Application.isPlaying) Destroy(_mesh); else DestroyImmediate(_mesh); }
    }

    // ------------------------------------------------------------------ fuego que llega

    /// <summary>Nudo sin quemar más cercano a 'p' a ≤ 'radius', o -1.</summary>
    public int Nearest(Vector3 p, float radius)
    {
        var b = _bounds;
        b.Expand(radius * 2f);
        if (!b.Contains(p)) return -1;
        int best = -1;
        float bd = radius * radius;
        for (int i = 0; i < _world.Length; i++)
        {
            if (_state[i] != 0) continue;
            float d = (_world[i] - p).sqrMagnitude;
            if (d <= bd) { bd = d; best = i; }
        }
        return best;
    }

    /// <summary>Contacto con un fuego en 'firePos' (de radio 'ra'): a 'igniteTime' prende el nudo más cercano. Lo llama FireSystem.</summary>
    public int Expose(Vector3 firePos, float ra, float radius, float dt, Flammable source, bool lineOfSight)
    {
        if (!Application.isPlaying || _node.Length == 0) return 0;
        int k = Nearest(firePos, radius + ra + 0.05f);
        if (k < 0) return 0;
        var p = _world[k] + transform.forward * 0.05f;
        if (FireSystem.Gap(firePos, ra, p, 0f) > radius) return 0;
        if (lineOfSight && !FireSystem.Clear(FireSystem.Toward(firePos, ra, p), p, source, this)) return 0;
        if (Time.time - _lastContact > 0.5f) _contact = 0f;   // el contacto se pierde si se aparta
        _lastContact = Time.time;
        _contact += dt;
        if (_contact < igniteTime) return 0;
        _contact = 0f;
        return IgniteRequest(this, k) ? 1 : 0;
    }

    /// <summary>Lo mismo, desde las llamas de algo con volumen (un mueble que arde).</summary>
    public int Expose(Bounds flames, float radius, float dt, Component emitter)
    {
        if (!Application.isPlaying || _node.Length == 0) return 0;
        var near = _bounds;
        near.Expand(radius * 2f);
        if (!near.Intersects(flames)) return 0;
        int k = -1;
        float bd = radius * radius;
        for (int i = 0; i < _world.Length; i++)
        {
            if (_state[i] != 0) continue;
            float d = flames.SqrDistance(_world[i]);
            if (d <= bd) { bd = d; k = i; }
        }
        if (k < 0) return 0;
        var p = _world[k] + transform.forward * 0.05f;
        if (!FireSystem.Clear(flames.ClosestPoint(p), p, emitter, this)) return 0;
        if (Time.time - _lastContact > 0.5f) _contact = 0f;
        _lastContact = Time.time;
        _contact += dt;
        if (_contact < igniteTime) return 0;
        _contact = 0f;
        return IgniteRequest(this, k) ? 1 : 0;
    }

    /// <summary>Prende al momento lo que haya a ≤ 'radius' (explosión, bola de fuego).</summary>
    public int Burst(Vector3 center, float radius)
    {
        if (!Application.isPlaying || _node.Length == 0) return 0;
        int k = Nearest(center, radius);
        if (k < 0 || !FireSystem.Clear(center, _world[k] + transform.forward * 0.05f, null, this)) return 0;
        return IgniteRequest(this, k) ? 1 : 0;
    }

    /// <summary>Agua (2026-12-16): apaga los nudos a ≤ 'radius' (los que ardían quedan quemados). Devuelve cuántos ardían.</summary>
    public int Douse(Vector3 center, float radius) => Douse(p => (p - center).sqrMagnitude <= radius * radius);

    /// <summary>Apaga los nudos que cumplan 'where'.</summary>
    public int Douse(System.Func<Vector3, bool> where)
    {
        if (_active <= 0) return 0;   // nada ardiendo (lo normal): no recorre los nudos
        int out_ = 0;
        for (int i = 0; i < _state.Length; i++)
        {
            if (_state[i] != 1 && _state[i] != 2) continue;
            if (!where(_world[i])) continue;
            if (_state[i] == 2) { _state[i] = 3; out_++; } else _state[i] = 0;
            _active--;
            _dirty = true;
        }
        return out_;
    }

    /// <summary>Prende un nudo (desde el host en online).</summary>
    public void IgniteNode(int node)
    {
        if (node < 0 || node >= _state.Length || _state[node] != 0) return;
        _state[node] = 1;
        _at[node] = Time.time;
        _active++;
    }

    // ------------------------------------------------------------------ fuego que avanza

    /// <summary>Retraso entre dos nudos, ±25 % según la semilla (igual en todos los equipos).</summary>
    float Jitter(int a, int b)
    {
        uint h = (uint)(_seed * 73856093) ^ (uint)(a * 19349663) ^ (uint)(b * 83492791);
        h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15;
        return 0.75f + (h % 1000) / 2000f;
    }

    void Update()
    {
        if (!Application.isPlaying || (_active <= 0 && !_dirty)) return;   // al acabar, un último repaso: todo negro
        float now = Time.time;
        for (int i = 0; i < _state.Length; i++)
        {
            if (_state[i] == 1 && now >= _at[i])
            {
                _state[i] = 2;
                _at[i] = now;
                _dirty = true;
                foreach (int j in _nb[i])
                {
                    float when = now + (_node[i] - _node[j]).magnitude / Mathf.Max(0.01f, spreadSpeed) * Jitter(i, j);
                    if (_state[j] == 0) { _state[j] = 1; _at[j] = when; _active++; }
                    else if (_state[j] == 1 && when < _at[j]) _at[j] = when;
                }
            }
            else if (_state[i] == 2 && now >= _at[i] + nodeBurnTime)
            {
                _state[i] = 3;
                _active--;
                _dirty = true;
            }
        }
        if (_dirty && now >= _nextMesh) { RebuildMesh(); _nextMesh = now + 0.25f; }
        Flames();
        Spread(Time.deltaTime);
        if (now >= _nextTick) { _nextTick = now + Tick; Burn(Tick); }
    }

    int BlockOf(int i) => Mathf.Clamp(Mathf.FloorToInt((_node[i].x + _width0 / 2f) / Block), 0, _blocksX - 1) + _blocksX * Mathf.FloorToInt(_node[i].y / Block);

    readonly Dictionary<int, (Vector3 sum, int n)> _burning = new Dictionary<int, (Vector3, int)>();
    readonly List<int> _keys = new List<int>();

    /// <summary>Llamas por bloques de 0,6 m (en el centro de lo que arde en cada uno) y una luz en el centro de todo el fuego.</summary>
    void Flames()
    {
        _burning.Clear();
        Vector3 all = Vector3.zero;
        int total = 0;
        for (int i = 0; i < _state.Length; i++)
        {
            if (_state[i] != 2) continue;
            int b = BlockOf(i);
            _burning.TryGetValue(b, out var acc);
            _burning[b] = (acc.sum + _node[i], acc.n + 1);
            all += _node[i];
            total++;
        }
        _keys.Clear();
        _keys.AddRange(_flames.Keys);
        foreach (int b in _keys)
            if (!_burning.ContainsKey(b)) { PutOut(_flames[b]); _flames.Remove(b); }
        if (flamePrefab != null)
            foreach (var kv in _burning)
            {
                if (!_flames.TryGetValue(kv.Key, out var f) || f == null)
                {
                    f = Instantiate(flamePrefab, transform).transform;
                    f.name = "VineFlame";
                    f.localRotation = Quaternion.Inverse(transform.rotation);   // derecho aunque la pared no lo esté
                    _flames[kv.Key] = f;
                }
                f.localPosition = kv.Value.sum / kv.Value.n + Vector3.forward * 0.08f;
                f.localScale = Vector3.one * Mathf.Lerp(0.22f, 0.5f, Mathf.Clamp01(kv.Value.n / 10f));
            }
        LastBurning = total;
        BurningCenter = total > 0 ? transform.TransformPoint(all / total + Vector3.forward * 0.3f) : transform.position;
        if (total > 0)
        {
            if (_light == null) Lit.RemoveAll(l => l == null);
            if (_light == null && Lit.Count < MaxLights)
            {
                var lg = new GameObject("VineFireLight");
                lg.transform.SetParent(transform, false);
                _light = lg.AddComponent<Light>();
                _light.type = LightType.Point;
                _light.color = new Color(1f, 0.55f, 0.2f);
                _light.range = 4.5f;
                _light.shadows = LightShadows.None;
                Lit.Add(_light);
            }
            if (_light == null) return;
            _light.transform.localPosition = all / total + Vector3.forward * 0.5f;
            _light.intensity = Mathf.Clamp(1.2f + 0.08f * total, 1.2f, 3.5f) * (0.9f + 0.1f * Mathf.Sin(Time.time * 17f));
        }
        else if (_light != null) { Lit.Remove(_light); Destroy(_light.gameObject); _light = null; }
    }

    /// <summary>La llama deja de echar fuego y se va apagando (como las del aceite).</summary>
    static void PutOut(Transform flame)
    {
        if (flame == null) return;
        var ps = flame.GetComponent<ParticleSystem>();
        if (ps == null) { Destroy(flame.gameObject); return; }
        ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        Destroy(flame.gameObject, 1.2f);
    }

    /// <summary>Centro de lo que arde en un bloque, un poco separado de la pared.</summary>
    Vector3 FireCenter((Vector3 sum, int n) block) => transform.TransformPoint(block.sum / block.n) + transform.forward * 0.15f;

    /// <summary>
    /// Contagia a lo cercano (barriles, antorchas, aceite, cuerdas, otras enredaderas). Cada frame: a ratos no valdría, porque
    /// lo que no está junto a un fuego ese frame va perdiendo el contacto (Flammable.LateUpdate).
    /// </summary>
    void Spread(float dt)
    {
        foreach (var kv in _burning)
            FireSystem.Expose(FireCenter(kv.Value), exposeRadius, dt, Flammable.All, null, true, -1f, null, this);
    }

    static readonly Collider[] Overlap = new Collider[16];
    static readonly HashSet<Health> Hurt = new HashSet<Health>();

    /// <summary>Quema a quien toca lo que arde (una vez, aunque toque varios bloques).</summary>
    void Burn(float dt)
    {
        Hurt.Clear();
        foreach (var kv in _burning)
        {
            var c = FireCenter(kv.Value);
            int n = Physics.OverlapSphereNonAlloc(c + transform.forward * 0.15f, 0.45f, Overlap, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var h = Overlap[i] != null ? Overlap[i].GetComponentInParent<Health>() : null;
                if (h == null || h.IsDead || !Hurt.Add(h)) continue;
                h.Damage(new DamageInfo(damagePerSecond * dt, DamageType.Fire, c, Vector3.zero, gameObject));
                if (!h.IsDead) OnFire.ApplyRequest(h.gameObject, catchFireSeconds);
            }
        }
    }
}
