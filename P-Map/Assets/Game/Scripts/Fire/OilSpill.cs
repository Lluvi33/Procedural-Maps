using System;
using System.Collections.Generic;
using ProcGen;
using UnityEngine;

/// <summary>Algo que el PropPlacer coloca y que necesita prepararse con la semilla (p. ej. un derrame de aceite).</summary>
public interface IPlacedProp
{
    void OnPlaced(int seed);
}

/// <summary>
/// Aceite derramado como un líquido de verdad sobre un suelo irregular: una rejilla fina (4 cm) que el aceite va mojando.
/// - Un líquido derramado avanza por donde le cuesta menos: lo más bajo del suelo (<see cref="FloorSlope"/>: pendiente
///   de 2-5 %, baches y rugosidad fina) y lo que antes moja (cada punto del suelo moja distinto). Siempre crece desde
///   su borde, así que sale un charco de borde fractal, con lenguas largas cuesta abajo, islas secas y agujeros.
/// - El golpe al caer lo extiende alrededor (también algo cuesta arriba) y salpica gotas y regueritos.
/// - Cada celda mojada gasta aceite: cuando se acaba, se para. Más grueso por dentro, fino en los bordes y las lenguas.
/// - Rodea paredes y objetos, no sube ni baja escalones.
/// Fuego:
/// - Prende con fuego a ras de suelo (antorcha tirada, brasas, explosión, alguien en llamas...), no con la antorcha en la mano.
/// - Corre por el aceite a 'fireRunSpeed' (y salta a las gotas cercanas); lo que haya al lado (un barril...) se prende.
/// - Quema lo que tiene vida encima (daño Fire) y lo deja en llamas (OnFire). Cada celda arde según su espesor y se consume.
/// Los derrames del mapa salen ya hechos; los de una vasija se ven correr (el frente avanza deprisa y va frenando).
/// Determinista: con la misma semilla y el mismo suelo sale igual. Online: lo decide el host; <see cref="IgniteRequest"/>
/// se sustituye por una petición (el entero es la celda de la rejilla).
/// </summary>
[ExecuteAlways]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class OilSpill : MonoBehaviour, IPlacedProp
{
    public static readonly List<OilSpill> All = new List<OilSpill>();
    public static Func<OilSpill, int, bool> IgniteRequest = (s, i) => { s.IgniteCell(i); return true; };

    [Header("Derrame")]
    [Tooltip("Aceite de los derrames que ya vienen en el mapa (mín-máx). Una vasija lleva 45.")]
    public Vector2Int placedAmount = new Vector2Int(38, 62);
    [Tooltip("Lado de una celda de la rejilla (m).")]
    public float cellSize = 0.04f;
    [Tooltip("Volumen de una unidad de aceite (m³). 45 unidades ≈ 3,6 litros.")]
    public float unitVolume = 0.00008f;
    [Tooltip("Espesor medio que gasta cada celda mojada (m): decide cuánto se extiende.")]
    public float averageDepth = 0.0016f;
    [Tooltip("Espesor en el borde y en las lenguas finas / en el centro de un charco (m).")]
    public Vector2 depth = new Vector2(0.0008f, 0.004f);
    [Tooltip("Radio que alcanza el golpe al caer (m, para 45 unidades): lo extiende alrededor, también cuesta arriba.")]
    public float splashRadius = 0.34f;
    [Tooltip("Fuerza del golpe (m de 'altura' que vence): más = charco central más redondo y grande.")]
    public float impact = 0.008f;
    [Tooltip("Lo que le cuesta al aceite alejarse de donde cayó (m por m): por encima de la pendiente del suelo (2-5 %), " +
             "así se alarga cuesta abajo en vez de irse en un hilo. Y lo que se añade por m² (se agota lejos).")]
    public Vector2 flowResistance = new Vector2(0.031f, 0.003f);
    [Tooltip("Cuánto varía lo que cuesta mojar cada punto (m): bordes fractales.")]
    public float wetting = 0.007f;
    [Tooltip("Manchas que no se mojan (m): islas secas dentro del charco.")]
    public float drySpots = 0.03f;
    [Tooltip("Gotas y regueritos que salpica al caer (mín-máx, para 45 unidades).")]
    public Vector2Int droplets = new Vector2Int(10, 24);
    [Tooltip("Parte del aceite que se escapa del charco en 1-2 regueros largos, casi en la misma dirección (cuesta abajo).")]
    [Range(0f, 0.5f)] public float runnerShare = 0.17f;
    [Tooltip("Lo más lejos que llega del sitio donde cayó (m).")]
    public float maxReach = 4f;
    [Tooltip("La rejilla se hace al menos para esta cantidad de aceite: una vasija que empieza a verter (chorritos de 2) puede acabar echando toda la suya aquí. 100 = la vasija (antes 45 fijo).")]
    public int minGridAmount = 100;
    [Tooltip("En Play: velocidad a la que avanza el frente (parte de lo que falta por mojar, por segundo) y mínimo (celdas/s).")]
    public Vector2 flowRate = new Vector2(1.5f, 45f);

    [Header("Fuego")]
    public float igniteTime = 0.3f;
    [Tooltip("Distancia a la que el aceite ardiendo prende lo de al lado.")]
    public float spreadRadius = 0.5f;
    [Tooltip("Segundos que arde el aceite más grueso (lo fino, menos).")]
    public float burnTime = 7f;
    [Tooltip("Velocidad a la que el fuego corre por el aceite (m/s): da tiempo a apartarse... o no.")]
    public float fireRunSpeed = 1.3f;
    [Tooltip("Hasta dónde salta el fuego a gotas sueltas (m).")]
    public float fireJump = 0.22f;
    public float damagePerSecond = 15f;
    public float catchFireSeconds = 3f;
    public Material flameMaterial;
    [Tooltip("Fuego de partículas (escala 1 ≈ 1 m de llama), uno por zona de 'fxBlock' celdas. Vacío = esferas con flameMaterial.")]
    public GameObject flamePrefab;
    [Tooltip("Lado en celdas de la zona que lleva un fuego de partículas (12 = 48 cm): pocas llamas grandes se ven mejor que muchas pequeñas.")]
    public int fxBlock = 12;

    const byte Dry = 0, Oil = 1, Burning = 2, Burnt = 3;
    const int FlameBlock = 5, LightBlock = 32;
    const float Ramp = 0.35f;   // s que tarda una celda recién mojada en verse entera (el frente avanza suave)

    // Rejilla (n x n celdas, alineada con el mundo: el ruido de cada punto del suelo es siempre el mismo).
    int _n, _ix0, _iz0, _seed;
    float _baseY;
    float[] _floorY, _depth, _burnLeft, _burnTotal, _wetAt, _igniteAt;
    byte[] _flag;    // 0 sin mirar, 1 libre, 2 sin suelo / escalón / borde, 3 algo encima (pared, objeto)
    string _lastObstacle = "";
    byte[] _state;
    bool[] _queued;
    readonly List<int> _order = new List<int>();   // celdas en el orden en que se mojaron
    int _droplets;
    int _imin, _imax, _jmin, _jmax;
    bool _hasCells;
    readonly Heap _front = new Heap();
    readonly Heap _fire = new Heap();
    float _vol, _amount;
    Vector3? _low;
    Vector3 _tilt;
    Vector2 _o1, _o2, _o3;
    struct Impact { public Vector3 p; public float r, k; }
    readonly List<Impact> _impacts = new List<Impact>();

    // Play: el frente avanza poco a poco.
    bool _animate;
    int _revealed;
    float _revealAcc, _rampUntil;

    // Fuego
    float _clock, _fireAcc, _dmgAcc, _contact;
    int _contactFrame = -1, _burnt;
    readonly List<int> _burning = new List<int>();
    int _nb, _nl, _nv, _vb;
    int[] _blockCount, _lightCount;
    Vector3[] _blockSum, _lightSum;
    Transform[] _flames;   // por zona visual (_vb celdas de lado)
    int[] _visCount;
    Vector3[] _visSum;
    readonly List<int> _activeVis = new List<int>();
    Light[] _lights;
    readonly List<int> _activeBlocks = new List<int>();
    readonly List<int> _activeLights = new List<int>();

    bool _dirty, _meshPending;
    float _nextMesh;
    Mesh _mesh;
    static Mesh _sphere;

    // ------------------------------------------------------------------ consultas (tests, capturas)

    /// <summary>Celdas mojadas (también las que arden o ya se quemaron), en el orden en que se mojaron.</summary>
    public int CellCount => _order.Count;
    public Vector3 CellPosition(int k) => CellPos(_order[k]);
    public bool CellBurning(int k) => _state[_order[k]] == Burning;
    public bool CellBurnt(int k) => _state[_order[k]] == Burnt;
    public float CellDepth(int k) => _depth[_order[k]];
    /// <summary>Índice en la rejilla de la celda k (el que usa <see cref="IgniteRequest"/>).</summary>
    public int CellIndex(int k) => _order[k];
    public float CellSize => cellSize;
    public float WetArea => _order.Count * cellSize * cellSize;
    /// <summary>Celdas de gotas sueltas (salpicadura).</summary>
    public int DropletCells => _droplets;
    /// <summary>Aceite echado (unidades).</summary>
    public float Amount => _amount;
    public bool IsFlowing => _revealed < _order.Count;
    public int BurningCount => _burning.Count;
    public bool AnyBurning => _burning.Count > 0;
    /// <summary>Más o menos el centro de lo que arde (mira unas cuantas celdas).</summary>
    public Vector3 BurningCenter
    {
        get
        {
            if (_burning.Count == 0) return transform.position;
            int step = Mathf.Max(1, _burning.Count / 24), n = 0;
            var c = Vector3.zero;
            for (int i = 0; i < _burning.Count; i += step) { c += CellPos(_burning[i]); n++; }
            return c / n + Vector3.up * 0.3f;
        }
    }
    /// <summary>Dónde cayó.</summary>
    public Vector3 Origin => _order.Count > 0 ? CellPos(_order[0]) : transform.position;

    /// <summary>Celdas mojadas que tocan una seca (el borde). Comparado con el de un círculo dice lo irregular que es.</summary>
    public int EdgeCellCount
    {
        get
        {
            int c = 0;
            foreach (int i in _order)
            {
                if (_state[i] == Dry) continue;
                if (!IsOil(i - 1) || !IsOil(i + 1) || !IsOil(i - _n) || !IsOil(i + _n)) c++;
            }
            return c;
        }
    }

    /// <summary>Celdas secas rodeadas de aceite (islas / agujeros).</summary>
    public int HoleCells
    {
        get
        {
            if (!_hasCells) return 0;
            int i0 = Mathf.Max(0, _imin - 1), i1 = Mathf.Min(_n - 1, _imax + 1), j0 = Mathf.Max(0, _jmin - 1), j1 = Mathf.Min(_n - 1, _jmax + 1);
            int w = i1 - i0 + 1, h = j1 - j0 + 1;
            var seen = new bool[w * h];
            var st = new Stack<int>();
            for (int a = 0; a < w; a++) { st.Push(a); st.Push(a + (h - 1) * w); }
            for (int b = 0; b < h; b++) { st.Push(b * w); st.Push(w - 1 + b * w); }
            int outside = 0;
            while (st.Count > 0)
            {
                int q = st.Pop();
                if (seen[q]) continue;
                int qi = q % w, qj = q / w;
                if (IsOil(i0 + qi + (j0 + qj) * _n)) continue;
                seen[q] = true;
                outside++;
                if (qi > 0) st.Push(q - 1);
                if (qi < w - 1) st.Push(q + 1);
                if (qj > 0) st.Push(q - w);
                if (qj < h - 1) st.Push(q + w);
            }
            int oil = 0;
            for (int b = 0; b < h; b++)
                for (int a = 0; a < w; a++)
                    if (IsOil(i0 + a + (j0 + b) * _n)) oil++;
            return w * h - outside - oil;
        }
    }

    /// <summary>Diagnóstico: celdas miradas sin suelo (o escalón) y con algo encima (y qué).</summary>
    public string BlockInfo
    {
        get
        {
            if (_flag == null) return "";
            int floor = 0, obst = 0;
            foreach (var f in _flag) { if (f == 2) floor++; else if (f == 3) obst++; }
            return $"{floor} sin suelo, {obst} con '{_lastObstacle}' encima";
        }
    }

    /// <summary>¿'p' cae dentro de la rejilla (con margen)? Una vasija que vierte ahí alarga este derrame.</summary>
    public bool Covers(Vector3 p)
    {
        if (_n == 0) return false;
        const float m = 0.35f;
        float x0 = _ix0 * cellSize + m, x1 = (_ix0 + _n) * cellSize - m;
        float z0 = _iz0 * cellSize + m, z1 = (_iz0 + _n) * cellSize - m;
        return p.x > x0 && p.x < x1 && p.z > z0 && p.z < z1 && Mathf.Abs(p.y - _baseY) < 1.5f;
    }

    void OnEnable() { if (!All.Contains(this)) All.Add(this); }
    void OnDisable() => All.Remove(this);

    // ------------------------------------------------------------------ derrame

    /// <summary>Derrames que ya vienen en el mapa: se hacen enteros al momento.</summary>
    public void OnPlaced(int seed)
    {
        var rng = new PcgRandom((ulong)(uint)seed);
        Begin(transform.position, placedAmount.x + rng.Range(Mathf.Max(1, placedAmount.y - placedAmount.x + 1)), seed, true, true);
    }

    /// <summary>
    /// Derrama 'amount' de aceite en 'origin'. instant = todo de golpe (mapa, tests); si no, se ve correr (vasija).
    /// </summary>
    /// <param name="fromMap">Derrame del mapa: si cae junto al punto bajo, corre por la inclinación general.</param>
    /// <param name="inertia">Velocidad con la que cayó (vasija lanzada): las salpicaduras salen más hacia ahí.</param>
    public void Begin(Vector3 origin, int amount, int seed, bool instant, bool fromMap = false, Vector3 inertia = default)
    {
        ClearFire();
        _seed = seed;
        var rng = new PcgRandom((ulong)(uint)seed);
        Physics.SyncTransforms();
        _baseY = FloorAt(origin + Vector3.up * 0.3f, 3f, out float y) ? y : origin.y;
        var c = new Vector3(origin.x, _baseY, origin.z);
        transform.SetPositionAndRotation(c, Quaternion.identity);
        _low = fromMap && FloorSlope.DistanceToLowPoint(c) < 2.5f ? null : FloorSlope.LowPointAt(c);
        _tilt = FloorSlope.TiltOf(c);
        _o1 = new Vector2(rng.Range(10000) * 0.0127f, rng.Range(10000) * 0.0161f);
        _o2 = new Vector2(rng.Range(10000) * 0.0149f, rng.Range(10000) * 0.0113f);
        _o3 = new Vector2(rng.Range(10000) * 0.0171f, rng.Range(10000) * 0.0137f);
        amount = Mathf.Max(1, amount);

        // Rejilla: lo bastante grande para lo que puede llegar a correr (una vasija puede seguir vertiendo aquí).
        float area = Mathf.Max(amount, minGridAmount) * unitVolume / averageDepth;
        float reach = Mathf.Min(maxReach, 1.6f + 1.3f * Mathf.Sqrt(area));   // con sitio para los regueros largos
        int h = Mathf.CeilToInt(reach / cellSize);
        _n = 2 * h + 1;
        int nn = _n * _n;
        _ix0 = Mathf.FloorToInt(c.x / cellSize) - h;
        _iz0 = Mathf.FloorToInt(c.z / cellSize) - h;
        _floorY = new float[nn];
        _depth = new float[nn];
        _burnLeft = new float[nn];
        _burnTotal = new float[nn];
        _wetAt = new float[nn];
        _igniteAt = new float[nn];
        _flag = new byte[nn];
        _state = new byte[nn];
        _queued = new bool[nn];
        for (int i = 0; i < nn; i++) _igniteAt[i] = float.MaxValue;
        _order.Clear();
        _front.Clear();
        _impacts.Clear();
        _hasCells = false;
        _droplets = 0;
        _vol = 0f;
        _amount = 0f;
        _animate = !instant && Application.isPlaying;
        _revealed = 0;
        _revealAcc = 0f;
        _nb = (_n + FlameBlock - 1) / FlameBlock;
        _nl = (_n + LightBlock - 1) / LightBlock;
        _blockCount = new int[_nb * _nb];
        _blockSum = new Vector3[_nb * _nb];
        _vb = flamePrefab != null ? Mathf.Max(FlameBlock, fxBlock) : FlameBlock;
        _nv = (_n + _vb - 1) / _vb;
        _visCount = new int[_nv * _nv];
        _visSum = new Vector3[_nv * _nv];
        _flames = new Transform[_nv * _nv];
        _lightCount = new int[_nl * _nl];
        _lightSum = new Vector3[_nl * _nl];
        _lights = new Light[_nl * _nl];

        // El golpe: lo extiende alrededor de donde cae.
        float k = Mathf.Pow(amount / 45f, 1f / 3f);
        _impacts.Add(new Impact { p = c, r = Mathf.Clamp(splashRadius * k, 0.12f, 0.7f), k = impact });
        // Si justo debajo hay algo (cae pegado a un barril), empieza en el hueco libre más cercano.
        int center = NearestFree(c, 0.6f);
        if (center >= 0) Wet(center, true);
        _amount = amount;
        _vol += amount * unitVolume;
        // Una parte se escapa en 1-2 regueros largos; lo que no puedan llevar (paredes) vuelve al charco.
        float reserve = amount * unitVolume * runnerShare * (0.75f + rng.Range(51) / 100f);
        _vol -= reserve;
        Spread();
        _vol += Runners(c, reserve, ref rng);
        Spread();
        Splatter(c, amount, inertia, ref rng);
        if (_order.Count > 0) { _revealed = 1; _wetAt[_order[0]] = Now; }   // donde cae se ve ya (y puede arder)
        Finish();
    }

    /// <summary>
    /// Echa más aceite (una vasija que sigue vertiendo). Si 'at' cae en otra celda, el chorro moja ahí y se extiende
    /// desde ahí (si toca el charco, se une a él).
    /// </summary>
    public void AddOil(float amount, Vector3? at = null)
    {
        if (_n == 0 || amount <= 0f) return;
        if (at.HasValue)
        {
            var p = at.Value;
            int i = CellAt(p);
            if (i >= 0)
            {
                _impacts.Add(new Impact { p = new Vector3(p.x, _baseY, p.z), r = Mathf.Clamp(splashRadius * 0.45f, 0.08f, 0.3f), k = impact * 0.6f });
                if (_state[i] == Dry && Free(i)) Wet(i, true);
                else Requeue(i);
            }
        }
        _amount += amount;
        _vol += amount * unitVolume;
        Spread();
        Finish();
    }

    /// <summary>Lo que falta por verse correr, de golpe (tests).</summary>
    public void FlowAll()
    {
        while (_revealed < _order.Count) Reveal();
        _dirty = true;
        RebuildMesh();
    }

    /// <summary>Quita el aceite de la zona 'where' (puntos del suelo): se ha quedado sin suelo debajo. Ahí ya no puede volver a correr.</summary>
    public void Remove(Func<Vector3, bool> where)
    {
        if (_n == 0) return;
        bool any = false;
        for (int i = 0; i < _state.Length; i++)
        {
            if (!where(new Vector3((_ix0 + i % _n + 0.5f) * cellSize, _baseY, (_iz0 + i / _n + 0.5f) * cellSize))) continue;
            any = true;
            _flag[i] = 2;
            if (_state[i] != Oil && _state[i] != Burning) continue;
            _state[i] = Burnt;
            _burnt++;
        }
        if (!any) return;
        _dirty = true;
        RebuildMesh();
    }

    void Finish()
    {
        ComputeDepth();
        if (!_animate)
        {
            for (int k = _revealed; k < _order.Count; k++) _wetAt[_order[k]] = -1000f;
            _revealed = _order.Count;
        }
        _dirty = true;
        RebuildMesh();
    }

    float CellCost => cellSize * cellSize * averageDepth;

    /// <summary>Avanza el borde por donde menos cuesta mientras quede aceite.</summary>
    void Spread()
    {
        float cost = CellCost;
        while (_vol >= cost && _front.Count > 0)
        {
            int i = _front.Pop(out _);
            if (_state[i] != Dry || _flag[i] == 2) continue;
            Wet(i, true);
        }
    }

    void Wet(int i, bool grow)
    {
        _state[i] = Oil;
        _wetAt[i] = float.MaxValue;   // aún no se ve (en Play)
        _order.Add(i);
        _vol -= CellCost;
        int ci = i % _n, cj = i / _n;
        if (!_hasCells) { _imin = _imax = ci; _jmin = _jmax = cj; _hasCells = true; }
        else
        {
            _imin = Mathf.Min(_imin, ci); _imax = Mathf.Max(_imax, ci);
            _jmin = Mathf.Min(_jmin, cj); _jmax = Mathf.Max(_jmax, cj);
        }
        if (!grow) return;
        Push(i - 1); Push(i + 1); Push(i - _n); Push(i + _n);
    }

    void Push(int j)
    {
        if (j < 0 || j >= _state.Length || _queued[j] || _state[j] != Dry || !Free(j) || Repels(j)) return;
        _queued[j] = true;
        _front.Push(Cost(j), j);
    }

    /// <summary>Un chorro que cae en aceite que ya estaba: vuelve a mirar sus vecinas con el golpe nuevo.</summary>
    void Requeue(int i)
    {
        int ci = i % _n, cj = i / _n;
        int r = Mathf.CeilToInt(0.3f / cellSize);
        for (int b = Mathf.Max(1, cj - r); b <= Mathf.Min(_n - 2, cj + r); b++)
            for (int a = Mathf.Max(1, ci - r); a <= Mathf.Min(_n - 2, ci + r); a++)
            {
                int j = a + b * _n;
                if (_state[j] != Dry || !_queued[j]) continue;
                _front.Push(Cost(j), j);   // la entrada vieja se ignora al salir (ya mojada) o sale después
            }
    }

    /// <summary>
    /// Lo que le cuesta al aceite llegar a la celda: la altura del suelo, lo que cuesta mojar ese punto y
    /// el golpe al caer (que lo empuja alrededor). Siempre avanza por lo más barato del borde.
    /// </summary>
    float Cost(int i)
    {
        var p = CellPos(i);
        float h = FloorSlope.Height(p, _low, _tilt);
        // Cada punto moja distinto: lóbulos (35 cm), manchas (12 cm) y grano de celda.
        float wv = (Mathf.PerlinNoise(p.x / 0.45f + _o3.y, p.z / 0.45f + _o3.x) - 0.5f) * 3.2f +
                   (Mathf.PerlinNoise(p.x / 0.16f + _o1.y, p.z / 0.16f + _o2.x) - 0.5f) * 1.8f +
                   (Mathf.PerlinNoise(p.x / 0.07f + _o1.x, p.z / 0.07f + _o1.y) - 0.5f) * 1.0f + (Hash01(WorldHash(i)) - 0.5f) * 0.7f;
        h += wetting * wv;
        // Manchas que no se mojan: islas secas.
        float dv = Mathf.PerlinNoise(p.x / 0.08f + _o2.x, p.z / 0.08f + _o2.y);
        if (dv > 0.62f) h += drySpots * (dv - 0.62f) / 0.38f;
        float near = float.MaxValue;
        foreach (var im in _impacts)
        {
            float dx = p.x - im.p.x, dz = p.z - im.p.z;
            float r = Mathf.Sqrt(dx * dx + dz * dz);
            near = Mathf.Min(near, r);
            if (r < im.r) { float t = 1f - r / im.r; h -= im.k * t * t; }
        }
        // Alejarse cuesta (el líquido frena al extenderse): sin esto correría en un hilo hasta el final de la pendiente.
        return h + flowResistance.x * near + flowResistance.y * near * near;
    }

    /// <summary>Celda libre más cercana a 'c' (hasta 'max' m), o -1.</summary>
    int NearestFree(Vector3 c, float max)
    {
        int c0 = CellAt(c);
        if (c0 < 0) return -1;
        if (Free(c0)) return c0;
        int ci = c0 % _n, cj = c0 / _n, rmax = Mathf.CeilToInt(max / cellSize);
        for (int r = 1; r <= rmax; r++)
        {
            int best = -1, bd = int.MaxValue;
            for (int b = cj - r; b <= cj + r; b++)
                for (int a = ci - r; a <= ci + r; a++)
                {
                    if (Mathf.Max(Mathf.Abs(a - ci), Mathf.Abs(b - cj)) != r) continue;
                    if (a < 1 || b < 1 || a >= _n - 1 || b >= _n - 1) continue;
                    int j = a + b * _n, d = (a - ci) * (a - ci) + (b - cj) * (b - cj);
                    if (d < bd && Free(j)) { bd = d; best = j; }
                }
            if (best >= 0) return best;
        }
        return -1;
    }

    float H(Vector3 p) => FloorSlope.Height(p, _low, _tilt);

    /// <summary>Hacia dónde baja el suelo en 'p' (mirando a 'e' m alrededor; más = ignora los baches pequeños).</summary>
    Vector3 DownAt(Vector3 p, float e)
    {
        float hx = H(p + new Vector3(e, 0f, 0f)) - H(p - new Vector3(e, 0f, 0f));
        float hz = H(p + new Vector3(0f, 0f, e)) - H(p - new Vector3(0f, 0f, e));
        var v = new Vector3(-hx, 0f, -hz);
        return v.sqrMagnitude > 1e-12f ? v.normalized : Vector3.zero;
    }

    bool FreeAt(Vector3 p)
    {
        int i = CellAt(p);
        return i >= 0 && Free(i);
    }

    /// <summary>
    /// Regueros largos: 1 o 2 (el segundo casi en la misma dirección) que salen del borde del charco cuesta abajo
    /// y siguen la pendiente con inercia, serpenteando un poco; se afinan hasta la punta. Devuelve el aceite que sobró.
    /// </summary>
    float Runners(Vector3 c, float budget, ref PcgRandom rng)
    {
        if (budget < CellCost * 20f) return budget;
        var down = DownAt(c, 0.3f);
        if (down == Vector3.zero) down = _tilt;
        float baseA = Mathf.Atan2(down.z, down.x) + (rng.Range(41) - 20) * Mathf.Deg2Rad;
        int count = rng.Range(100) < 60 ? 2 : 1;
        float side = rng.Range(2) == 0 ? -1f : 1f;
        float left = 0f;
        for (int k = 0; k < count; k++)
        {
            float a = baseA + (k == 0 ? 0f : side * (10 + rng.Range(16)) * Mathf.Deg2Rad);
            float share = count == 1 ? 1f : k == 0 ? 0.62f : 0.38f;
            left += Runner(c, new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)), budget * share, ref rng);
        }
        return left;
    }

    float Runner(Vector3 c, Vector3 dir, float budget, ref PcgRandom rng)
    {
        // Sale del borde del charco en esa dirección.
        float edge = 0f;
        for (float t = 0f; t < _n * cellSize * 0.5f; t += cellSize)
        {
            int k = CellAt(c + dir * t);
            if (k < 0) break;
            if (_state[k] != Dry) edge = t;
        }
        var p = c + dir * edge;
        float rStart = (1.4f + rng.Range(90) / 100f) * cellSize, rEnd = 0.55f * cellSize;
        float wig = rng.Range(1000) * 0.37f;
        float used = 0f, cost = CellCost;
        var d = dir;
        for (int step = 0; step < 600 && used < budget; step++)
        {
            // Sigue la pendiente con inercia (gira poco a poco) y serpentea.
            var g = DownAt(p, 0.12f);
            var want = (d + g).normalized;
            float w = (Mathf.PerlinNoise(step * 0.07f, wig) - 0.5f) * 50f;
            want = Quaternion.Euler(0f, w, 0f) * want;
            d = Vector3.RotateTowards(d, want, 7f * Mathf.Deg2Rad, 0f);
            var next = p + d * cellSize;
            // Cerca del final de la rejilla, se acaba (no la recorre por el borde).
            int nc = CellAt(next);
            if (nc < 0 || nc % _n < 4 || nc / _n < 4 || nc % _n >= _n - 4 || nc / _n >= _n - 4) break;
            if (!FreeAt(next))
            {
                // Rodea lo que encuentra; si no puede, se acaba ahí.
                bool found = false;
                foreach (float turn in new[] { 25f, -25f, 50f, -50f, 75f, -75f })
                {
                    var nd = Quaternion.Euler(0f, turn, 0f) * d;
                    if (!FreeAt(p + nd * cellSize)) continue;
                    d = nd;
                    next = p + nd * cellSize;
                    found = true;
                    break;
                }
                if (!found) break;
            }
            p = next;
            float t = used / budget;
            float r = Mathf.Lerp(rStart, rEnd, Mathf.Pow(t, 0.7f)) * (0.8f + 0.4f * Mathf.PerlinNoise(step * 0.15f, wig + 31f));
            int ci = CellAt(p);
            if (ci < 0) break;
            int cx = ci % _n, cz = ci / _n, rr = Mathf.CeilToInt(r / cellSize);
            for (int b = cz - rr; b <= cz + rr; b++)
                for (int a = cx - rr; a <= cx + rr; a++)
                {
                    if (a < 1 || b < 1 || a >= _n - 1 || b >= _n - 1) continue;
                    int j = a + b * _n;
                    var q = CellPos(j) - p;
                    q.y = 0f;
                    if (q.magnitude > r + cellSize * 0.2f || _state[j] != Dry || !Free(j)) continue;
                    Wet(j, false);
                    _vol += cost;   // lo paga la reserva de los regueros, no el charco
                    used += cost;
                }
        }
        return Mathf.Max(0f, budget - used);
    }

    /// <summary>Manchas del suelo que el aceite no moja (polvo, grasa...): agujeros dentro del charco.</summary>
    bool Repels(int i)
    {
        var p = CellPos(i);
        return Mathf.PerlinNoise(p.x / 0.3f + _o3.x, p.z / 0.3f + _o2.y) > 0.7f &&
               Mathf.PerlinNoise(p.x / 0.7f + _o2.x, p.z / 0.7f + _o3.y) > 0.35f;
    }

    /// <summary>
    /// Salpicaduras: gotas y regueritos que saltan más allá del borde del charco (más hacia donde iba lo que cayó).
    /// Se ven a la vez que cae (van justo detrás de la primera celda).
    /// </summary>
    void Splatter(Vector3 c, int amount, Vector3 inertia, ref PcgRandom rng)
    {
        float scale = Mathf.Clamp(amount / 45f, 0.25f, 1.6f);
        int count = Mathf.RoundToInt((droplets.x + rng.Range(Mathf.Max(1, droplets.y - droplets.x + 1))) * scale);
        var flat = new Vector3(inertia.x, 0f, inertia.z);
        float im = Mathf.Clamp01(flat.magnitude / 4f);
        var inDir = im > 0f ? flat.normalized : Vector3.zero;
        var drops = new List<int>();
        for (int d = 0; d < count; d++)
        {
            float a = rng.Range(3600) * 0.1f * Mathf.Deg2Rad;
            var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            if (im > 0f) dir = Vector3.Slerp(dir, inDir, im * rng.Range(70) / 100f).normalized;
            // Borde del charco en esa dirección.
            float edge = 0f;
            for (float t = 0f; t < _n * cellSize * 0.5f; t += cellSize)
            {
                int k = CellAt(c + dir * t);
                if (k < 0) break;
                if (_state[k] != Dry) edge = t;
            }
            float gap = (0.04f + rng.Range(100) / 100f * 0.32f) * (1f + 1.2f * im * Mathf.Max(0f, Vector3.Dot(dir, inDir)));
            var p = c + dir * (edge + gap);
            float rad = (0.5f + rng.Range(110) / 100f) * cellSize;                 // gota de 1-3 celdas
            float len = rng.Range(100) < 40 ? (2 + rng.Range(5)) * cellSize : 0f;   // algunas, alargadas hacia fuera
            int r = Mathf.CeilToInt((rad + len) / cellSize) + 1;
            int ci = CellAt(p);
            if (ci < 0 || Blocked(c, p + dir * len)) continue;   // no salta paredes ni objetos
            int cx = ci % _n, cz = ci / _n;
            for (int b = cz - r; b <= cz + r; b++)
                for (int e = cx - r; e <= cx + r; e++)
                {
                    if (e < 1 || b < 1 || e >= _n - 1 || b >= _n - 1) continue;
                    int j = e + b * _n;
                    var q = CellPos(j) - p;
                    q.y = 0f;
                    float along = Vector3.Dot(q, dir);
                    // Gota (disco) o reguerito (cápsula hacia fuera que se afina).
                    float t = len > 0f ? Mathf.Clamp(along, 0f, len) : 0f;
                    float rr = rad * (len > 0f ? Mathf.Lerp(1f, 0.5f, t / len) : 1f);
                    if ((q - dir * t).magnitude > rr) continue;
                    if (_state[j] != Dry || !Free(j)) continue;
                    if (Mathf.Abs(_floorY[j] - _baseY) > 0.03f) continue;
                    Wet(j, false);
                    _order.RemoveAt(_order.Count - 1);
                    drops.Add(j);
                    _droplets++;
                }
        }
        if (_order.Count > 0) _order.InsertRange(1, drops); else _order.AddRange(drops);
    }

    /// <summary>Espesor de cada celda: fino en el borde, más grueso por dentro (y algo distinto de un sitio a otro).</summary>
    void ComputeDepth()
    {
        if (!_hasCells) return;
        int i0 = Mathf.Max(0, _imin - 1), i1 = Mathf.Min(_n - 1, _imax + 1), j0 = Mathf.Max(0, _jmin - 1), j1 = Mathf.Min(_n - 1, _jmax + 1);
        int w = i1 - i0 + 1, h = j1 - j0 + 1;
        var dist = Buf(ref _distBuf, w * h);
        for (int b = 0; b < h; b++)
            for (int a = 0; a < w; a++)
                dist[a + b * w] = _state[i0 + a + (j0 + b) * _n] == Dry ? 0f : 1e6f;
        const float D = 1.4142f;
        for (int b = 0; b < h; b++)
            for (int a = 0; a < w; a++)
            {
                int q = a + b * w;
                float v = dist[q];
                if (v == 0f) continue;
                v = Mathf.Min(v, a > 0 ? dist[q - 1] + 1f : 1f);
                v = Mathf.Min(v, b > 0 ? dist[q - w] + 1f : 1f);
                if (a > 0 && b > 0) v = Mathf.Min(v, dist[q - w - 1] + D);
                if (a < w - 1 && b > 0) v = Mathf.Min(v, dist[q - w + 1] + D);
                dist[q] = v;
            }
        for (int b = h - 1; b >= 0; b--)
            for (int a = w - 1; a >= 0; a--)
            {
                int q = a + b * w;
                float v = dist[q];
                if (v == 0f) continue;
                v = Mathf.Min(v, a < w - 1 ? dist[q + 1] + 1f : 1f);
                v = Mathf.Min(v, b < h - 1 ? dist[q + w] + 1f : 1f);
                if (a < w - 1 && b < h - 1) v = Mathf.Min(v, dist[q + w + 1] + D);
                if (a > 0 && b < h - 1) v = Mathf.Min(v, dist[q + w - 1] + D);
                dist[q] = v;
            }
        foreach (int i in _order)
        {
            int a = i % _n - i0, b = i / _n - j0;
            float t = Mathf.Clamp01((dist[a + b * w] - 1f) / 4f);
            t = t * t * (3f - 2f * t);
            var p = CellPos(i);
            float nz = 0.7f + 0.6f * Mathf.PerlinNoise(p.x / 0.3f + _o3.x, p.z / 0.3f + _o3.y);
            _depth[i] = Mathf.Lerp(depth.x, depth.y * nz, t);
        }
    }

    // ------------------------------------------------------------------ rejilla y suelo

    Vector3 CellPos(int i)
    {
        int a = i % _n, b = i / _n;
        float y = _flag[i] == 1 ? _floorY[i] : _baseY;
        return new Vector3((_ix0 + a + 0.5f) * cellSize, y, (_iz0 + b + 0.5f) * cellSize);
    }

    int CellAt(Vector3 p)
    {
        int a = Mathf.FloorToInt(p.x / cellSize) - _ix0, b = Mathf.FloorToInt(p.z / cellSize) - _iz0;
        if (a < 1 || b < 1 || a >= _n - 1 || b >= _n - 1) return -1;
        return a + b * _n;
    }

    int WorldHash(int i) => (_ix0 + i % _n) * 73856093 ^ (_iz0 + i / _n) * 19349663 ^ _seed * 83492791;

    bool IsOil(int i) => i >= 0 && i < _state.Length && (_state[i] == Oil || _state[i] == Burning);

    /// <summary>¿Puede haber aceite en la celda? Suelo a la misma altura (sin escalones) y nada encima (paredes, barriles...).</summary>
    bool Free(int i)
    {
        if (_flag[i] != 0) return _flag[i] == 1;
        int a = i % _n, b = i / _n;
        bool ok = a > 0 && b > 0 && a < _n - 1 && b < _n - 1;
        if (ok)
        {
            var p = new Vector3((_ix0 + a + 0.5f) * cellSize, _baseY, (_iz0 + b + 0.5f) * cellSize);
            ok = FloorAt(p + Vector3.up * 0.3f, 0.6f, out float y) && Mathf.Abs(y - _baseY) < 0.06f;
            if (ok)
            {
                _floorY[i] = y;
                if (Obstacle(new Vector3(p.x, y, p.z))) { _flag[i] = 3; return false; }
            }
        }
        _flag[i] = ok ? (byte)1 : (byte)2;
        return ok;
    }

    static readonly RaycastHit[] Hits = new RaycastHit[16];
    static readonly Collider[] Overlap = new Collider[64];

    /// <summary>Algo sólido a ras de suelo (no cuentan los jugadores ni los objetos sueltos ligeros: vasijas, brasas).</summary>
    bool Obstacle(Vector3 p)
    {
        int n = Physics.OverlapBoxNonAlloc(p + Vector3.up * 0.05f, new Vector3(cellSize * 0.45f, 0.03f, cellSize * 0.45f), Overlap,
                                           Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
        for (int k = 0; k < n; k++)
        {
            var c = Overlap[k];
            if (c is CharacterController) continue;
            var rb = c.attachedRigidbody;
            if (rb != null && !rb.isKinematic && rb.mass < 10f) continue;
            _lastObstacle = c.name;
            return true;
        }
        return false;
    }

    /// <summary>¿Hay algo sólido entre a y b a ras de suelo (5 cm)?</summary>
    bool Blocked(Vector3 a, Vector3 b)
    {
        a.y = b.y = _baseY + 0.05f;
        var d = b - a;
        float len = d.magnitude;
        if (len < 1e-4f) return false;
        int n = Physics.RaycastNonAlloc(a, d / len, Hits, len, ~0, QueryTriggerInteraction.Ignore);
        for (int k = 0; k < n; k++)
        {
            var c = Hits[k].collider;
            if (c is CharacterController) continue;
            var rb = c.attachedRigidbody;
            if (rb != null && !rb.isKinematic && rb.mass < 10f) continue;
            return true;
        }
        return false;
    }

    /// <summary>Suelo bajo 'from' (no la parte de arriba de objetos sueltos).</summary>
    static bool FloorAt(Vector3 from, float dist, out float y)
    {
        y = 0f;
        int n = Physics.RaycastNonAlloc(from, Vector3.down, Hits, dist, ~0, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue;
        for (int i = 0; i < n; i++)
        {
            var c = Hits[i].collider;
            if (c is CharacterController) continue;
            var rb = c.attachedRigidbody;
            if (rb != null && !rb.isKinematic) continue;
            if (Hits[i].distance < best) { best = Hits[i].distance; y = Hits[i].point.y; }
        }
        return best < float.MaxValue;
    }

    static float Hash01(int i)
    {
        uint x = (uint)i * 2654435761u;
        x ^= x >> 15;
        x *= 2246822519u;
        x ^= x >> 13;
        return (x & 0xFFFF) / 65535f;
    }

    float Now => Application.isPlaying ? Time.time : 0f;

    // ------------------------------------------------------------------ Play

    void Update()
    {
        if (!Application.isPlaying || _n == 0) return;
        float dt = Time.deltaTime;
        if (_revealed < _order.Count)
        {
            // El frente corre deprisa al principio y va frenando según se acaba el aceite.
            float rate = Mathf.Max(flowRate.y, (_order.Count - _revealed) * flowRate.x);
            _revealAcc += dt * rate;
            while (_revealAcc >= 1f && _revealed < _order.Count) { _revealAcc -= 1f; Reveal(); }
            _dirty = true;
        }
        _fireAcc += dt;
        if (_fireAcc >= 0.1f) { Tick(_fireAcc); _fireAcc = 0f; }
        if (this == null) return;
        if (_contactFrame != Time.frameCount && _contact > 0f) _contact = Mathf.Max(0f, _contact - dt);
        // Rehacer la malla cuesta según lo grande que es: los charcos grandes, menos veces por segundo (2026-12-22, playtest 4:
        // cuatro derrames creciendo a la vez, 28 m², bajaban de 54 a 16 FPS).
        if (_dirty || Time.time < _rampUntil) _meshPending = true;
        if (_meshPending && Time.time >= _nextMesh)
        {
            _meshPending = false;
            _nextMesh = Time.time + (_order.Count < 800 ? 0f : Mathf.Lerp(0.06f, 0.25f, (_order.Count - 800) / 2500f));
            RebuildMesh();
        }
        Animate();
    }

    void Reveal()
    {
        int i = _order[_revealed++];
        _wetAt[i] = Now;
        _rampUntil = Now + Ramp;
        // Llega aceite nuevo junto a uno que arde: prende enseguida.
        if (_burning.Count > 0 && (IsBurning(i - 1) || IsBurning(i + 1) || IsBurning(i - _n) || IsBurning(i + _n)))
            Schedule(i, _clock + cellSize / Mathf.Max(0.05f, fireRunSpeed));
    }

    bool IsBurning(int i) => i >= 0 && i < _state.Length && _state[i] == Burning;
    bool Visible(int i) => _wetAt[i] < float.MaxValue;

    // ------------------------------------------------------------------ fuego

    /// <summary>
    /// Un fuego (en 'p', de radio 'pr') a ≤ 'radius' del aceite le da contacto; al rato prende la celda más cercana.
    /// Lo llama FireSystem.Expose. Devuelve cuántas celdas se pidieron encender.
    /// </summary>
    public int Expose(Vector3 p, float pr, float radius, float dt, OilSpill from, Component ignore, bool lineOfSight)
    {
        if (!_hasCells || from == this) return 0;   // dentro del propio derrame el fuego corre por su cuenta (Tick)
        if (Mathf.Abs(p.y - _baseY) > radius + 0.05f) return 0;
        int best = Nearest(p, radius + pr, pr, out float bestGap);
        if (best < 0 || bestGap > radius) return 0;
        var q = CellPos(best);
        if (lineOfSight && !FireSystem.Clear(FireSystem.Toward(p, pr, q), FireSystem.Toward(q, cellSize * 0.5f, p), ignore, null)) return 0;
        _contact += dt;
        _contactFrame = Time.frameCount;
        if (_contact < igniteTime) return 0;
        _contact = 0f;
        return IgniteRequest(this, best) ? 1 : 0;
    }

    /// <summary>Celda con aceite (sin arder) más cercana a 'p' dentro de 'range' (en horizontal), o -1.</summary>
    int Nearest(Vector3 p, float range, float pr, out float gap)
    {
        gap = float.MaxValue;
        int best = -1;
        int a0 = Mathf.Max(_imin, Mathf.FloorToInt((p.x - range) / cellSize) - _ix0);
        int a1 = Mathf.Min(_imax, Mathf.FloorToInt((p.x + range) / cellSize) - _ix0);
        int b0 = Mathf.Max(_jmin, Mathf.FloorToInt((p.z - range) / cellSize) - _iz0);
        int b1 = Mathf.Min(_jmax, Mathf.FloorToInt((p.z + range) / cellSize) - _iz0);
        float half = cellSize * 0.5f;
        for (int b = b0; b <= b1; b++)
            for (int a = a0; a <= a1; a++)
            {
                int i = a + b * _n;
                if (_state[i] != Oil || !Visible(i)) continue;
                float g = FireSystem.Gap(p, pr, CellPos(i), half);
                if (g < gap) { gap = g; best = i; }
            }
        return best;
    }

    /// <summary>Explosión: prende al momento el aceite a ≤ 'radius' que se ve desde el centro.</summary>
    public int Burst(Vector3 center, float radius)
    {
        if (!_hasCells || Mathf.Abs(center.y - _baseY) > radius) return 0;
        // Una celda por bloque (la más cercana): el fuego corre al resto enseguida.
        var bestIdx = new Dictionary<int, int>();
        var bestGap = new Dictionary<int, float>();
        int a0 = Mathf.Max(_imin, Mathf.FloorToInt((center.x - radius) / cellSize) - _ix0);
        int a1 = Mathf.Min(_imax, Mathf.FloorToInt((center.x + radius) / cellSize) - _ix0);
        int b0 = Mathf.Max(_jmin, Mathf.FloorToInt((center.z - radius) / cellSize) - _iz0);
        int b1 = Mathf.Min(_jmax, Mathf.FloorToInt((center.z + radius) / cellSize) - _iz0);
        float half = cellSize * 0.5f;
        for (int b = b0; b <= b1; b++)
            for (int a = a0; a <= a1; a++)
            {
                int i = a + b * _n;
                if (_state[i] != Oil || !Visible(i)) continue;
                float g = FireSystem.Gap(center, 0f, CellPos(i), half);
                if (g > radius) continue;
                int blk = BlockOf(i);
                if (!bestGap.TryGetValue(blk, out float bg) || g < bg) { bestGap[blk] = g; bestIdx[blk] = i; }
            }
        int lit = 0;
        foreach (var kv in bestIdx)
        {
            var q = CellPos(kv.Value);
            if (!FireSystem.Clear(center, FireSystem.Toward(q, half, center))) continue;
            if (IgniteRequest(this, kv.Value)) lit++;
            if (this == null) break;
        }
        return lit;
    }

    /// <summary>
    /// Agua (2026-12-16): lo que hay a ≤ 'radius' de 'center' se lava (aceite y fuego): queda como consumido y desaparece.
    /// Devuelve cuántas celdas ardían. Lo de fuera sigue igual (un incendio grande no se apaga de un cántaro).
    /// </summary>
    public int Douse(Vector3 center, float radius)
    {
        if (!_hasCells || Mathf.Abs(center.y - _baseY) > radius + 0.5f || !Covers(center)) return 0;
        int a0 = Mathf.Max(_imin, Mathf.FloorToInt((center.x - radius) / cellSize) - _ix0);
        int a1 = Mathf.Min(_imax, Mathf.FloorToInt((center.x + radius) / cellSize) - _ix0);
        int b0 = Mathf.Max(_jmin, Mathf.FloorToInt((center.z - radius) / cellSize) - _iz0);
        int b1 = Mathf.Min(_jmax, Mathf.FloorToInt((center.z + radius) / cellSize) - _iz0);
        int out_ = 0;
        for (int b = b0; b <= b1; b++)
            for (int a = a0; a <= a1; a++)
            {
                int i = a + b * _n;
                if (_state[i] != Oil && _state[i] != Burning) continue;
                var p = CellPos(i);
                if ((p.x - center.x) * (p.x - center.x) + (p.z - center.z) * (p.z - center.z) > radius * radius) continue;
                if (_state[i] == Burning) out_++;
                _state[i] = Burnt;
                _burnt++;
            }
        _dirty = true;
        return out_;
    }

    /// <summary>Como el otro, para una zona cualquiera (una sala que se inunda).</summary>
    public int Douse(Func<Vector3, bool> where)
    {
        if (!_hasCells) return 0;
        int out_ = 0;
        bool any = false;
        foreach (int i in _order)
        {
            if ((_state[i] != Oil && _state[i] != Burning) || !where(CellPos(i))) continue;
            if (_state[i] == Burning) out_++;
            _state[i] = Burnt;
            _burnt++;
            any = true;
        }
        if (any) _dirty = true;
        return out_;
    }

    /// <summary>Prende una celda (índice de la rejilla). El fuego correrá desde ahí.</summary>
    public void IgniteCell(int i)
    {
        if (_state == null || i < 0 || i >= _state.Length || _state[i] != Oil) return;
        _state[i] = Burning;
        float th = Mathf.InverseLerp(0f, depth.y, _depth[i]);
        _burnTotal[i] = _burnLeft[i] = burnTime * (0.45f + 0.55f * th) * (0.85f + 0.3f * Hash01(i * 7 + _seed));
        _burning.Add(i);
        _contact = 0f;
        _dirty = true;
        // Programa las de alrededor: llegan a la velocidad del fuego (y salta más despacio a gotas sueltas cercanas).
        int r = Mathf.CeilToInt(fireJump / cellSize);
        int ci = i % _n, cj = i / _n;
        float speed = Mathf.Max(0.05f, fireRunSpeed);
        for (int b = Mathf.Max(_jmin, cj - r); b <= Mathf.Min(_jmax, cj + r); b++)
            for (int a = Mathf.Max(_imin, ci - r); a <= Mathf.Min(_imax, ci + r); a++)
            {
                int j = a + b * _n;
                if (_state[j] != Oil || !Visible(j)) continue;
                int da = a - ci, db = b - cj;
                float d = Mathf.Sqrt(da * da + db * db) * cellSize;
                if (d > fireJump) continue;
                bool touching = da * da + db * db <= 2;
                float t = d / speed * (0.75f + 0.5f * Hash01(j * 31 + i)) * (touching ? 1f : 1.8f);
                Schedule(j, _clock + t);
            }
    }

    void Schedule(int j, float t)
    {
        if (t >= _igniteAt[j]) return;
        _igniteAt[j] = t;
        _fire.Push(t, j);
    }

    /// <summary>Enciende donde cayó (vasija rota ardiendo).</summary>
    public void IgniteSource()
    {
        if (_order.Count > 0) IgniteRequest(this, _order[0]);
    }

    /// <summary>Avanza el fuego 'dt' segundos: corre, consume, contagia y quema (público para los tests).</summary>
    public void Tick(float dt)
    {
        if (_n == 0) return;
        _clock += dt;
        while (_fire.Count > 0 && _fire.TopKey <= _clock)
        {
            int j = _fire.Pop(out float t);
            if (_state[j] != Oil || t > _igniteAt[j] + 1e-5f) continue;
            IgniteRequest(this, j);
            if (this == null) return;
        }
        bool any = _burning.Count > 0;
        for (int k = _burning.Count - 1; k >= 0; k--)
        {
            int i = _burning[k];
            if (_state[i] != Burning) { _burning.RemoveAt(k); continue; }
            _burnLeft[i] -= dt;
            if (_burnLeft[i] > 0f) continue;
            _state[i] = Burnt;
            _burnt++;
            _burning[k] = _burning[_burning.Count - 1];
            _burning.RemoveAt(_burning.Count - 1);
        }
        if (any)
        {
            _dirty = true;
            UpdateBlocks();
            // Fuera del aceite: otros derrames, barriles, antorchas, cuerdas... Desde la altura de sus llamas (~30 cm):
            // así prende lo que está al lado (un barril), no solo lo que pisa.
            for (int k = _activeBlocks.Count - 1; k >= 0; k--)
            {
                if (k >= _activeBlocks.Count) continue;
                int blk = _activeBlocks[k];
                if (_blockCount[blk] == 0) continue;
                var c = _blockSum[blk] / _blockCount[blk];
                float side = FlameBlock * cellSize * 0.8f;
                FireSystem.ExposeFlames(new Bounds(c + Vector3.up * 0.35f, new Vector3(side, 0.7f, side)), spreadRadius, dt, null, null, this);
                if (this == null) return;
            }
            _dmgAcc += dt;
            if (_dmgAcc >= 0.5f) { Burn(_dmgAcc); _dmgAcc = 0f; }
        }
        // Todo consumido: fuera.
        if (!IsFlowing && _order.Count > 0 && _burnt >= _order.Count)
        {
            if (Application.isPlaying) Destroy(gameObject); else DestroyImmediate(gameObject);
            return;
        }
        if (!Application.isPlaying && _dirty) RebuildMesh();
    }

    int BlockOf(int i) => (i % _n) / FlameBlock + (i / _n) / FlameBlock * _nb;
    int LightOf(int i) => (i % _n) / LightBlock + (i / _n) / LightBlock * _nl;
    int VisOf(int i) => (i % _n) / _vb + (i / _n) / _vb * _nv;

    /// <summary>
    /// Fuego por bloques de 20 cm (contagio), llamas por zonas de 'fxBlock' celdas (o 20 cm con esferas) y una luz
    /// por cada ~1,3 m de aceite ardiendo.
    /// </summary>
    void UpdateBlocks()
    {
        foreach (int b in _activeBlocks) { _blockCount[b] = 0; _blockSum[b] = Vector3.zero; }
        foreach (int l in _activeLights) { _lightCount[l] = 0; _lightSum[l] = Vector3.zero; }
        foreach (int v in _activeVis) { _visCount[v] = 0; _visSum[v] = Vector3.zero; }
        foreach (int i in _burning)
        {
            if (_state[i] != Burning) continue;
            var p = CellPos(i);
            int b = BlockOf(i);
            if (_blockCount[b] == 0 && !_activeBlocks.Contains(b)) _activeBlocks.Add(b);
            _blockCount[b]++;
            _blockSum[b] += p;
            int l = LightOf(i);
            if (_lightCount[l] == 0 && !_activeLights.Contains(l)) _activeLights.Add(l);
            _lightCount[l]++;
            _lightSum[l] += p;
            int v = VisOf(i);
            if (_visCount[v] == 0 && !_activeVis.Contains(v)) _activeVis.Add(v);
            _visCount[v]++;
            _visSum[v] += p;
        }
        for (int k = _activeBlocks.Count - 1; k >= 0; k--)
            if (_blockCount[_activeBlocks[k]] == 0) _activeBlocks.RemoveAt(k);
        for (int k = _activeVis.Count - 1; k >= 0; k--)
        {
            int v = _activeVis[k];
            if (_visCount[v] == 0)
            {
                KillFlame(_flames[v]);
                _flames[v] = null;
                _activeVis.RemoveAt(k);
            }
            else if (_flames[v] == null && (flamePrefab != null || flameMaterial != null)) _flames[v] = MakeFlame();
        }
        for (int k = _activeLights.Count - 1; k >= 0; k--)
        {
            int l = _activeLights[k];
            if (_lightCount[l] == 0)
            {
                if (_lights[l] != null) Kill(_lights[l].transform);
                _lights[l] = null;
                _activeLights.RemoveAt(k);
            }
            else if (_lights[l] == null) _lights[l] = MakeLight();
        }
        Animate();
    }

    static readonly HashSet<Health> Done = new HashSet<Health>();

    /// <summary>Daño de fuego a lo que tiene vida encima del aceite ardiendo. Devuelve a cuántos dañó.</summary>
    public int Burn(float seconds)
    {
        if (_burning.Count == 0) return 0;
        Bounds bb = default;
        bool has = false;
        foreach (int i in _burning)
        {
            var b = new Bounds(CellPos(i) + Vector3.up * 0.9f, new Vector3(cellSize + 0.4f, 1.8f, cellSize + 0.4f));
            if (has) bb.Encapsulate(b); else { bb = b; has = true; }
        }
        int count = Physics.OverlapBoxNonAlloc(bb.center, bb.extents, Overlap, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
        int hurt = 0;
        Done.Clear();
        for (int k = 0; k < count; k++)
        {
            var c = Overlap[k];
            var h = c.GetComponentInParent<Health>();
            if (h == null || h.IsDead || Done.Contains(h)) continue;
            var cb = c.bounds;
            if (cb.max.y < _baseY - 0.3f || cb.min.y > _baseY + 1.8f) continue;
            // ¿Hay aceite ardiendo bajo él (o a 15 cm)?
            const float m = 0.15f;
            int a0 = Mathf.Max(_imin, Mathf.FloorToInt((cb.min.x - m) / cellSize) - _ix0);
            int a1 = Mathf.Min(_imax, Mathf.FloorToInt((cb.max.x + m) / cellSize) - _ix0);
            int b0 = Mathf.Max(_jmin, Mathf.FloorToInt((cb.min.z - m) / cellSize) - _iz0);
            int b1 = Mathf.Min(_jmax, Mathf.FloorToInt((cb.max.z + m) / cellSize) - _iz0);
            bool onFire = false;
            for (int b = b0; b <= b1 && !onFire; b++)
                for (int a = a0; a <= a1 && !onFire; a++)
                    onFire = _state[a + b * _n] == Burning;
            if (!onFire) continue;
            Done.Add(h);
            if (h.Damage(new DamageInfo(damagePerSecond * seconds, DamageType.Fire, cb.center, Vector3.zero, gameObject))) hurt++;
            if (h != null && !h.IsDead) OnFire.ApplyRequest(h.gameObject, catchFireSeconds);
        }
        Done.Clear();
        return hurt;
    }

    // ------------------------------------------------------------------ llamas y luces

    Transform MakeFlame()
    {
        if (flamePrefab != null)
        {
            var p = Instantiate(flamePrefab, transform);
            p.name = "OilFlame";
            p.transform.localScale = Vector3.one * 0.01f;   // crece en Animate
            return p.transform;
        }
        if (_sphere == null)
        {
            var tmp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            _sphere = tmp.GetComponent<MeshFilter>().sharedMesh;
            DestroyImmediate(tmp);
        }
        var f = new GameObject("OilFlame");
        f.transform.SetParent(transform, false);
        f.AddComponent<MeshFilter>().sharedMesh = _sphere;
        var mr = f.AddComponent<MeshRenderer>();
        mr.sharedMaterial = flameMaterial;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return f.transform;
    }

    Light MakeLight()
    {
        var lg = new GameObject("OilFireLight");
        lg.transform.SetParent(transform, false);
        var l = lg.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = new Color(1f, 0.55f, 0.2f);
        l.range = 5.5f;   // sin sombras: más lejos atravesaría paredes; la sala entera la ilumina RoomGlow
        l.intensity = 3f;
        l.shadows = LightShadows.None;
        return l;
    }

    void Kill(Transform t)
    {
        if (t == null) return;
        if (Application.isPlaying) Destroy(t.gameObject); else DestroyImmediate(t.gameObject);
    }

    /// <summary>Llama de un bloque que se ha consumido: el fuego de partículas deja de echar llamas y se va apagando.</summary>
    void KillFlame(Transform t)
    {
        if (t == null) return;
        var ps = Application.isPlaying ? t.GetComponent<ParticleSystem>() : null;
        if (ps == null) { Kill(t); return; }
        ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        Destroy(t.gameObject, 1.2f);
    }

    void ClearFire()
    {
        if (_flames != null) foreach (var f in _flames) Kill(f);
        if (_lights != null) foreach (var l in _lights) if (l != null) Kill(l.transform);
        _activeBlocks.Clear();
        _activeVis.Clear();
        _activeLights.Clear();
        _burning.Clear();
        _fire.Clear();
        _burnt = 0;
        _clock = 0f;
        _contact = 0f;
    }

    void Animate()
    {
        float t = Application.isPlaying ? Time.time : 0f;
        foreach (int b in _activeVis)
        {
            var f = _flames[b];
            if (f == null || _visCount[b] == 0) continue;
            var c = _visSum[b] / _visCount[b];
            float full = _visCount[b] / (float)(_vb * _vb);
            if (flamePrefab != null)
            {
                // Fuego de partículas: uno por zona de ~50 cm, en el centro de lo que arde en ella (ya se mueve solo).
                // Zona entera ardiendo ≈ 70 cm de llama; unas gotas, ~25 cm. Crece y mengua suave.
                f.position = c + Vector3.up * 0.005f;
                f.rotation = Quaternion.identity;
                float target = (0.22f + 0.42f * Mathf.Sqrt(full)) * (0.85f + 0.3f * Hash01(b * 13 + 5));
                float cur = f.localScale.x;
                float next = Application.isPlaying ? Mathf.MoveTowards(cur, target, Time.deltaTime * 0.6f) : target;
                f.localScale = Vector3.one * next;
                continue;
            }
            // Tamaño según cuánto arde en el bloque, distinto en cada uno (si no, parecen un collar de bolas).
            float s = (0.05f + 0.11f * Mathf.Sqrt(full)) * (0.7f + 0.6f * Hash01(b * 13 + 5));
            float k = Mathf.Repeat(t * 1.5f + b * 0.37f, 1f);
            s *= 0.9f + 0.5f * Mathf.Sin(k * Mathf.PI);
            float a = Hash01(b * 7 + 1) * Mathf.PI * 2f;
            var off = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * cellSize * 1.2f * Hash01(b * 3 + 2);
            f.position = c + off + Vector3.up * (s * 1.1f + k * 0.12f);
            f.localScale = new Vector3(s * 1.1f, s * 2.6f, s * 1.1f);
        }
        foreach (int l in _activeLights)
        {
            var li = _lights[l];
            if (li == null || _lightCount[l] == 0) continue;
            li.transform.position = _lightSum[l] / _lightCount[l] + Vector3.up * 0.6f;
            li.intensity = 3f * Mathf.Clamp01(_lightCount[l] / 60f + 0.25f) * (0.75f + 0.5f * Mathf.PerlinNoise(t * 7f, l * 0.3f));
        }
    }

    // ------------------------------------------------------------------ malla

    static float[] _distBuf, _wBuf, _hBuf, _bBuf, _hsBuf, _gxBuf, _gzBuf, _tmpBuf;
    static readonly List<Vector3> V = new List<Vector3>();
    static readonly List<Vector3> Nm = new List<Vector3>();
    static readonly List<int> Tr = new List<int>();
    static readonly Vector2[] Poly = new Vector2[8];

    static float[] Buf(ref float[] b, int size)
    {
        if (b == null || b.Length < size) b = new float[size];
        return b;
    }

    /// <summary>
    /// Malla del aceite: el contorno suave de las celdas mojadas (marching squares sobre la rejilla suavizada),
    /// algo más alta y con brillo donde es más gruesa. Lo que se ha quemado desaparece.
    /// </summary>
    public void RebuildMesh()
    {
        _dirty = false;
        var mf = GetComponent<MeshFilter>();
        if (_mesh == null)
        {
            _mesh = new Mesh { name = "OilSpill", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            _mesh.MarkDynamic();
        }
        V.Clear(); Nm.Clear(); Tr.Clear();
        if (_hasCells)
        {
            int i0 = Mathf.Max(0, _imin - 2), i1 = Mathf.Min(_n - 1, _imax + 2), j0 = Mathf.Max(0, _jmin - 2), j1 = Mathf.Min(_n - 1, _jmax + 2);
            int w = i1 - i0 + 1, h = j1 - j0 + 1;
            var wv = Buf(ref _wBuf, w * h);
            var hv = Buf(ref _hBuf, w * h);
            var bv = Buf(ref _bBuf, w * h);
            var hs = Buf(ref _hsBuf, w * h);
            float now = Now;
            for (int b = 0; b < h; b++)
                for (int a = 0; a < w; a++)
                {
                    int i = i0 + a + (j0 + b) * _n;
                    float x = 0f;
                    byte s = _state[i];
                    if ((s == Oil || s == Burning) && Visible(i))
                    {
                        x = _animate ? Mathf.Clamp01((now - _wetAt[i]) / Ramp) : 1f;
                        if (s == Burning) x *= Mathf.Clamp01(_burnLeft[i] / (_burnTotal[i] * 0.4f));
                    }
                    wv[a + b * w] = x;
                    hv[a + b * w] = x * _depth[i];
                }
            // Suavizado (1-2-1, dos pasadas ≈ 5x5): bordes redondeados en vez de escalones de celda.
            Blur(wv, bv, w, h); Blur(bv, wv, w, h);
            Blur(hv, hs, w, h); Blur(hs, hv, w, h);
            // wv = forma suavizada, hv = espesor suavizado. Altura de la superficie: espesor + un poco de la forma
            // (bordes redondeados que brillan); su pendiente en cada punto de la rejilla da normales suaves.
            for (int q = 0; q < w * h; q++) bv[q] = hv[q] + wv[q] * 0.0012f;
            var gx = Buf(ref _gxBuf, w * h);
            var gz = Buf(ref _gzBuf, w * h);
            for (int b = 0; b < h; b++)
                for (int a = 0; a < w; a++)
                {
                    int q = a + b * w;
                    gx[q] = (bv[a < w - 1 ? q + 1 : q] - bv[a > 0 ? q - 1 : q]) / (2f * cellSize);
                    gz[q] = (bv[b < h - 1 ? q + w : q] - bv[b > 0 ? q - w : q]) / (2f * cellSize);
                }
            const float iso = 0.2f;
            for (int b = 0; b < h - 1; b++)
                for (int a = 0; a < w - 1; a++)
                {
                    int q0 = a + b * w, q1 = q0 + 1, q2 = q0 + 1 + w, q3 = q0 + w;
                    float v0 = wv[q0], v1 = wv[q1], v2 = wv[q2], v3 = wv[q3];
                    if (v0 <= iso && v1 <= iso && v2 <= iso && v3 <= iso) continue;
                    // Esquinas en sentido antihorario visto desde arriba: (a,b) (a+1,b) (a+1,b+1) (a,b+1).
                    int m = 0;
                    if (v0 > iso) Poly[m++] = new Vector2(0f, 0f);
                    Edge(0f, 0f, 1f, 0f, v0, v1, iso, ref m);
                    if (v1 > iso) Poly[m++] = new Vector2(1f, 0f);
                    Edge(1f, 0f, 1f, 1f, v1, v2, iso, ref m);
                    if (v2 > iso) Poly[m++] = new Vector2(1f, 1f);
                    Edge(1f, 1f, 0f, 1f, v2, v3, iso, ref m);
                    if (v3 > iso) Poly[m++] = new Vector2(0f, 1f);
                    Edge(0f, 1f, 0f, 0f, v3, v0, iso, ref m);
                    if (m < 3) continue;
                    int start = V.Count;
                    for (int t = 0; t < m; t++)
                    {
                        float u = Poly[t].x, vq = Poly[t].y;
                        float hh = Bilerp(bv, q0, q1, q2, q3, u, vq);
                        float dx = Bilerp(gx, q0, q1, q2, q3, u, vq), dz = Bilerp(gz, q0, q1, q2, q3, u, vq);
                        int ci = i0 + a + Mathf.RoundToInt(u) + (j0 + b + Mathf.RoundToInt(vq)) * _n;
                        float fy = _flag[ci] == 1 ? _floorY[ci] : _baseY;
                        var wp = new Vector3((_ix0 + i0 + a + u + 0.5f) * cellSize, fy + 0.002f + hh * 0.7f, (_iz0 + j0 + b + vq + 0.5f) * cellSize);
                        V.Add(transform.InverseTransformPoint(wp));
                        Nm.Add(transform.InverseTransformDirection(new Vector3(-dx * 4f, 1f, -dz * 4f).normalized));
                    }
                    // Antihorario visto desde arriba → se invierte (Unity: cara delantera en sentido horario).
                    for (int t = 1; t < m - 1; t++) { Tr.Add(start); Tr.Add(start + t + 1); Tr.Add(start + t); }
                }
        }
        _mesh.Clear();
        _mesh.SetVertices(V);
        _mesh.SetNormals(Nm);
        _mesh.SetTriangles(Tr, 0);
        _mesh.RecalculateBounds();
        mf.sharedMesh = _mesh;
    }

    static float Bilerp(float[] f, int q0, int q1, int q2, int q3, float u, float v) =>
        Mathf.Lerp(Mathf.Lerp(f[q0], f[q1], u), Mathf.Lerp(f[q3], f[q2], u), v);

    /// <summary>Suavizado 1-2-1 en x y en y (los bordes de la rejilla cuentan como vacíos).</summary>
    static void Blur(float[] src, float[] dst, int w, int h)
    {
        var tmp = Buf(ref _tmpBuf, w * h);
        for (int b = 0; b < h; b++)
            for (int a = 0; a < w; a++)
            {
                int q = a + b * w;
                tmp[q] = (src[q] * 2f + (a > 0 ? src[q - 1] : 0f) + (a < w - 1 ? src[q + 1] : 0f)) * 0.25f;
            }
        for (int b = 0; b < h; b++)
            for (int a = 0; a < w; a++)
            {
                int q = a + b * w;
                dst[q] = (tmp[q] * 2f + (b > 0 ? tmp[q - w] : 0f) + (b < h - 1 ? tmp[q + w] : 0f)) * 0.25f;
            }
    }

    static void Edge(float u0, float v0, float u1, float v1, float f0, float f1, float iso, ref int m)
    {
        if ((f0 > iso) == (f1 > iso)) return;
        float t = (iso - f0) / (f1 - f0);
        Poly[m++] = new Vector2(Mathf.Lerp(u0, u1, t), Mathf.Lerp(v0, v1, t));
    }

    void OnDestroy()
    {
        if (_mesh != null) { if (Application.isPlaying) Destroy(_mesh); else DestroyImmediate(_mesh); }
    }

    /// <summary>Montículo mínimo (clave, valor); a igual clave, el valor menor (determinista).</summary>
    class Heap
    {
        float[] _k = new float[256];
        int[] _v = new int[256];
        public int Count;
        public void Clear() => Count = 0;
        public float TopKey => _k[0];

        static bool Less(float ka, int va, float kb, int vb) => ka < kb || (ka == kb && va < vb);

        public void Push(float k, int v)
        {
            if (Count == _k.Length) { Array.Resize(ref _k, Count * 2); Array.Resize(ref _v, Count * 2); }
            int i = Count++;
            while (i > 0)
            {
                int p = (i - 1) >> 1;
                if (Less(_k[p], _v[p], k, v)) break;
                _k[i] = _k[p]; _v[i] = _v[p];
                i = p;
            }
            _k[i] = k; _v[i] = v;
        }

        public int Pop(out float key)
        {
            int top = _v[0];
            key = _k[0];
            Count--;
            if (Count > 0)
            {
                float k = _k[Count];
                int v = _v[Count];
                int i = 0;
                while (true)
                {
                    int l = 2 * i + 1;
                    if (l >= Count) break;
                    int r = l + 1;
                    int c = r < Count && Less(_k[r], _v[r], _k[l], _v[l]) ? r : l;
                    if (Less(k, v, _k[c], _v[c])) break;
                    _k[i] = _k[c]; _v[i] = _v[c];
                    i = c;
                }
                _k[i] = k; _v[i] = v;
            }
            return top;
        }
    }
}
