using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Monstruo sencillo de pruebas (2026-12-16, petición: "visión en cono corta de unos 3 m y un área esférica de audición de
/// unos 15 m; el jugador hace ruido al moverse de pie (agachado no), al atacar o al caer un objeto al suelo; el monstruo
/// viene y te ataca; persecución de 10 s como mucho, y si te pierde de vista 3 s lo deja; merodea por el mapa").
/// Estados:
///   - Wander: ronda de sala en sala por su piso (<see cref="RoamMap"/>), a la que hace más que no va, y se para a mirar hacia donde hay
///     espacio. Con <see cref="wanderRadius"/> < 15 (guardián, Dozer) se queda por su zona.
///   - Investigate: ha oído algo (<see cref="Noise"/>) a ≤ <see cref="hearingRadius"/> × lo fuerte que sea: va hasta allí,
///     mira alrededor y, si no ve a nadie, vuelve a merodear. Cada ruido nuevo cambia el destino (los pasos le guían).
///   - Chase: ve a un jugador (cono de <see cref="visionAngle"/>° y <see cref="visionRange"/> m, sin pared en medio) o le
///     ha golpeado: va a por él. Lo deja si no le ve en <see cref="loseSightTime"/> s (va a donde le vio por última vez) o
///     tras <see cref="maxChaseTime"/> s; entonces pasa <see cref="giveUpTime"/> s sin hacer caso a nadie (GiveUp), para que
///     se pueda escapar.
///   - Attack: a ≤ <see cref="attackRange"/>: levanta los brazos (<see cref="attackWindup"/> s) y golpea lo que tenga delante.
///   - Suspicious / Search / Inspect (2026-12-22, ocultación estilo R.E.P.O.): la vista ya no es instantánea; cada jugador
///     acumula detección (<see cref="Sense"/>) según postura, luz, distancia y cuánto cuerpo asoma. A medias se para y mira; al
///     perderte va a donde te vio y registra los escondites cercanos (<see cref="HidingSpot"/>). Nunca usa tu posición sin verte u oírte.
///   - Dead: cae y desaparece a los <see cref="corpseTime"/> s.
/// Abre las puertas batientes empujándolas al pasar; una guillotina bajada le corta el paso (NavMeshObstacle). Se puede
/// empujar (explosiones). Tiene vida (<see cref="Health"/>): espada, fuego y objetos lanzados le hacen daño.
/// Online: lo simula el host (estado y posición por red). Qué monstruos hay, su daño y su loot son del gameplay.
/// </summary>
[RequireComponent(typeof(NavMeshAgent), typeof(Health))]
public class MonsterAI : MonoBehaviour, IPushable
{
    public static readonly List<MonsterAI> All = new List<MonsterAI>();
    /// <summary>Suspicious, Search e Inspect (2026-12-22): le ha parecido ver algo, te busca y mira dentro de un escondite.</summary>
    public enum State { Wander, Investigate, Chase, Attack, GiveUp, Dead, Suspicious, Search, Inspect }

    [Header("Sentidos")]
    [Tooltip("Alcance de la vista (m).")]
    public float visionRange = 3f;
    [Tooltip("Ángulo total del cono de visión (grados).")]
    [Range(10f, 360f)] public float visionAngle = 120f;
    [Tooltip("Altura de los ojos (m).")]
    public float eyeHeight = 2f;
    [Tooltip("Radio de audición (m). Un ruido más fuerte (explosión) llega más lejos.")]
    public float hearingRadius = 15f;

    [Header("Persecución")]
    public float maxChaseTime = 10f;
    public float loseSightTime = 3f;
    [Tooltip("Tras rendirse, segundos sin hacer caso a nadie.")]
    public float giveUpTime = 4f;
    [Tooltip("Al llegar a un ruido, segundos mirando alrededor.")]
    public float searchTime = 2.5f;

    [Header("Movimiento (m/s; el jugador anda a 4, corre a 7 y agachado va a 2)")]
    public float wanderSpeed = 1.6f;
    public float investigateSpeed = 3f;
    public float chaseSpeed = 4.8f;
    /// <summary>
    /// Todas las velocidades de los monstruos (también las de sus prefabs) × esto. 0,8 desde que el jugador es más lento
    /// (2026-12-22: 4/7 → 3,2/5,4 m/s): se conserva la relación entre lo que corren ellos y tú.
    /// </summary>
    public const float SpeedScale = 0.8f;
    public float wanderRadius = 18f;
    public Vector2 wanderPause = new Vector2(1f, 3.5f);

    [Header("Ataque")]
    public float attackRange = 2f;
    public float attackDamage = 25f;
    public float attackWindup = 0.55f;
    public float attackRecover = 0.6f;
    public float attackCooldown = 1f;
    public float attackPush = 6f;
    [Tooltip("Mitad del ángulo del golpe delante de él (grados).")]
    public float attackArc = 70f;

    [Header("Otros")]
    [Tooltip("Al pasar empuja las puertas batientes a esta velocidad (m/s).")]
    public float doorPushSpeed = 3.5f;
    [Tooltip("Cuánto le mueve un empujón (explosión, golpe): es pesado.")]
    public float pushScale = 0.25f;
    public float corpseTime = 6f;

    public State Current { get; private set; } = State.Wander;
    /// <summary>Jugador al que persigue (o del que oyó el último ruido).</summary>
    public Transform Target { get; private set; }
    public float StateTime => Time.time - _stateStart;
    /// <summary>
    /// Va a por alguien. Solo entonces pisa las placas de presión: la mazmorra es su casa y, merodeando, las esquiva
    /// (2026-12-22, playtest 3: los cuatro monstruos murieron en trampas y brasas sin haber visto al jugador). Atraerlos
    /// a una trampa mientras te persiguen sigue funcionando.
    /// </summary>
    public bool Hunting => Current == State.Chase || Current == State.Attack;
    /// <summary>Segundos que lleva persiguiendo (con los golpes), o -1.</summary>
    public float ChaseTime => Current == State.Chase || Current == State.Attack ? Time.time - _chaseStart : -1f;
    public bool SeesTarget { get; private set; }
    /// <summary>Fase del golpe: -1 nada; 0-1 preparando (brazos arriba); 1-2 golpe y vuelta.</summary>
    public float AttackPhase { get; private set; } = -1f;
    /// <summary>Velocidad para la animación cuando lo mueve otro componente (la carga del Brutus).</summary>
    public Vector3? VelocityOverride { get; set; }
    public Vector3 Velocity => VelocityOverride ?? AgentVelocity;
    Vector3 AgentVelocity => _agent != null && _agent.enabled ? _agent.velocity : Vector3.zero;
    public Vector3 Goal { get; private set; }
    public event Action<MonsterAI, State> StateChanged;
    /// <summary>Ha golpeado a algo (para sonidos, el gameplay...).</summary>
    public event Action<MonsterAI, Health> Struck;
    /// <summary>Ha soltado un golpe (con cuántas cosas con vida ha acertado: 0 = fallo). Para el registro de pruebas.</summary>
    public event Action<MonsterAI, int> Swung;
    /// <summary>Empieza a empujar una puerta batiente (una vez por puerta y pasada).</summary>
    public event Action<MonsterAI, SwingDoor> DoorPushed;
    /// <summary>Por qué cambió de estado la última vez (para el registro de pruebas, PlaytestLogger).</summary>
    public string Reason { get; private set; } = "inicio";
    /// <summary>Congelado: no piensa ni se mueve (el Sentinel cuando alguien le mira). Sigue oyendo y sintiendo golpes.</summary>
    public bool Frozen { get; set; }
    float _iceUntil;
    GameObject _ice;
    /// <summary>Congelado con hielo (<see cref="Freeze"/>): como Frozen, pero se pasa con el tiempo o con fuego.</summary>
    public bool Iced => Time.time < _iceUntil;

    /// <summary>Hielo durante 'seconds' s (pergamino de Hielo). El fuego lo descongela al momento.</summary>
    public void Freeze(float seconds, Material ice)
    {
        if (Current == State.Dead) return;
        _iceUntil = Mathf.Max(_iceUntil, Time.time + seconds);
        if (_ice != null) return;
        // Costra de cristales alrededor (se quita al descongelarse).
        _ice = new GameObject("Ice");
        _ice.transform.SetParent(transform, false);
        for (int i = 0; i < 9; i++)
        {
            float a = i * 40f, h = 0.2f + (i * 0.37f) % 1.5f;
            var p = Prims.Part(_ice.transform, PrimitiveType.Cube, Quaternion.Euler(0f, a, 0f) * new Vector3(0f, h, 0.45f), new Vector3(0.28f, 0.5f, 0.12f), ice, false, new Vector3(20f, a, 35f), false);
            p.name = "Shard";
        }
    }

    public void Thaw() => _iceUntil = 0f;

    float _stunUntil;
    /// <summary>Paralizado por la electricidad (<see cref="Electric"/>).</summary>
    public bool Stunned => Time.time < _stunUntil;
    public void Stun(float seconds) => _stunUntil = Mathf.Max(_stunUntil, Time.time + seconds);
    /// <summary>No puede hacer nada (hielo o descarga): los rasgos también paran.</summary>
    public bool Held => Iced || Stunned;
    /// <summary>Hasta cuándo está mojado.</summary>
    public float WetUntil { get; set; }
    public bool IsWet => Time.time < WetUntil;
    /// <summary>
    /// Lo lleva otro componente (rasgos del Gloom o el Snuffer, 2026-12-16): no decide nada (ni ve, ni oye), pero el agente
    /// sigue andando a donde le manden (<see cref="MoveTo"/>) y empuja puertas.
    /// </summary>
    public bool Steered { get; set; }

    [Header("Sentidos especiales (2026-12-16)")]
    [Tooltip("Oír a quien persigue cuenta como verle (Listener, ciego: le persigue por el ruido).")]
    public bool hearingIsSight;
    [Tooltip("Nota a un jugador pegado a él aunque no le vea (m; 0 = no).")]
    public float touchRange;
    SwingDoor _lastDoor;
    float _lastDoorTime, _nextFlee, _calmUntil;
    /// <summary>Lo que ha empujado hace poco: su ruido al caer no le hace ir a investigar (2026-12-16, playtest: el Cinder
    /// investigaba en bucle los golpes de lo que él mismo tiraba).</summary>
    /// De todos (2026-12-23, playtest 7: tres monstruos pasaron minutos juntos investigando los golpes que daban ellos mismos).
    static readonly List<(Rigidbody rb, float t)> _pushed = new List<(Rigidbody, float)>();
    /// <summary>Sitios donde le ha hecho daño una trampa (2026-12-16, playtest 2: el golem y el Sentinel iban una y otra vez a
    /// "investigar" el clic de una placa, la pisaban y los pinchos los mataron a los 37 y 43 s). Durante
    /// <see cref="DangerMemory"/> s no va a investigar ruidos cerca de ellos (aprende).</summary>
    readonly List<(Vector3 pos, float t)> _danger = new List<(Vector3, float)>();
    public const float DangerMemory = 90f;

    bool NearDanger(Vector3 p)
    {
        for (int i = _danger.Count - 1; i >= 0; i--)
        {
            if (Time.time - _danger[i].t > DangerMemory) { _danger.RemoveAt(i); continue; }
            if (Flat(_danger[i].pos - p).magnitude < 3f) return true;
        }
        return false;
    }

    static void MarkPushed(Rigidbody rb)
    {
        if (rb == null) return;
        for (int i = _pushed.Count - 1; i >= 0; i--)
            if (_pushed[i].rb == null || _pushed[i].rb == rb || Mathf.Abs(Time.time - _pushed[i].t) > 6f) _pushed.RemoveAt(i);
        _pushed.Add((rb, Time.time));
    }

    /// <summary>¿Hay algún monstruo pegado a 'p'? Un golpe sin jugador ahí lo ha dado él.</summary>
    static bool MonsterAt(Vector3 p)
    {
        foreach (var m in All)
            if (m != null && m.Current != State.Dead && Mathf.Abs(m.transform.position.y - p.y) < 3f && Flat(m.transform.position - p).magnitude < 2.2f) return true;
        return false;
    }

    static bool PushedRecently(GameObject go)
    {
        var rb = go != null ? go.GetComponentInParent<Rigidbody>() : null;
        if (rb == null) return false;
        foreach (var p in _pushed) if (p.rb == rb && Time.time - p.t < 6f) return true;
        return false;
    }

    // ---- ocultación (2026-12-22)
    PerceptionProfile _profile;
    /// <summary>Sus sentidos según el tipo de monstruo.</summary>
    public PerceptionProfile Profile => _profile != null ? _profile : (_profile = PerceptionProfile.For(Kind()));
    readonly Dictionary<FirstPersonController, float> _detection = new Dictionary<FirstPersonController, float>();
    /// <summary>Lo que lleva acumulado del jugador que más ha visto (0-1; con 1 va a por él).</summary>
    public float Detection { get; private set; }
    public float DetectionOf(FirstPersonController p) => p != null && _detection.TryGetValue(p, out float d) ? d : 0f;
    /// <summary>Dónde cree que está su objetivo.</summary>
    public Vector3 LastKnown => _lastKnown;
    /// <summary>Ha detectado a un jugador (y cómo), ha dejado de buscarle, o ha mirado en un escondite (y si había alguien).</summary>
    public static event Action<MonsterAI, string> Detected;
    public static event Action<MonsterAI> Lost;
    public static event Action<MonsterAI, HidingSpot, bool> Inspected;
    float _nextSense, _sensedAt = -1f, _searchEnd, _lookUntil = -1f, _calmSuspicion;
    Vector3 _glimpse;
    /// <summary>Escondite en el que sabe que estás (te vio meterte o te ha encontrado).</summary>
    HidingSpot _knownSpot;
    HidingSpot _inspect;
    readonly HashSet<HidingSpot> _checked = new HashSet<HidingSpot>();

    /// <summary>Qué monstruo es (Golem, Cinder, Sentinel, Guardian, Brutus...).</summary>
    public string KindName => Kind();

    string Kind()
    {
        if (GetComponent<Mimic>() != null) return "Mimic";
        string n = name.Replace("PG_", "");
        int cut = n.IndexOfAny(new[] { '_', '(', ' ' });
        return cut > 0 ? n.Substring(0, cut) : n;
    }

    NavMeshAgent _agent;
    Health _health;
    float _stateStart, _lastSeen, _nextAttack, _pauseUntil, _nextRepath, _chaseStart;
    Vector3 _lastKnown, _push;
    bool _struck, _searching;
    System.Random _rng;

    public NavMeshAgent Agent => _agent != null ? _agent : (_agent = GetComponent<NavMeshAgent>());
    public Health Health => _health != null ? _health : (_health = GetComponent<Health>());

    void Awake()
    {
        _agent = GetComponent<NavMeshAgent>();
        _health = GetComponent<Health>();
        _rng = new System.Random(GetInstanceID());
    }

    void OnEnable()
    {
        if (!All.Contains(this)) All.Add(this);
        if (!Application.isPlaying) return;
        Noise.Heard += OnNoise;
        Health.Damaged += OnDamaged;
        Health.Died += OnDied;
    }

    void OnDisable()
    {
        All.Remove(this);
        Noise.Heard -= OnNoise;
        if (_health != null) { _health.Damaged -= OnDamaged; _health.Died -= OnDied; }
    }

    void Start()
    {
        if (!Application.isPlaying) return;
        if (Profile.visionDistance > 0f) { visionRange = Profile.visionDistance; visionAngle = Profile.visionAngle; }
        _nextSense = Time.time + (float)_rng.NextDouble() * 0.1f;   // repartidos entre fotogramas
        if (_agent.isOnNavMesh) Set(State.Wander);
    }

    // ------------------------------------------------------------------ sentidos

    static readonly List<FirstPersonController> Players = new List<FirstPersonController>();
    static float _playersAt = -10f;

    /// <summary>Jugadores vivos (se buscan como mucho una vez por segundo).</summary>
    static List<FirstPersonController> AlivePlayers()
    {
        if (Time.time - _playersAt > 1f || Players.Exists(p => p == null))
        {
            Players.Clear();
            Players.AddRange(FindObjectsByType<FirstPersonController>(FindObjectsSortMode.None));
            _playersAt = Time.time;
        }
        return Players;
    }

    public Vector3 Eye => transform.position + Vector3.up * eyeHeight;

    /// <summary>¿Le ve ahora mismo, aunque sea en parte? (no quiere decir que se haya dado cuenta: <see cref="Sense"/>).</summary>
    public bool CanSee(Transform player)
    {
        var v = PlayerVisibility.Of(player);
        return v != null && !v.Player.IsDead && SeeRate(v, out _) > 0f;
    }

    /// <summary>Hasta dónde ve a ese jugador ahora: según su postura y la luz que le da. Persiguiendo, algo más.</summary>
    public float SightRange(PlayerVisibility v)
    {
        if (v == null) return visionRange;
        float stance = StealthSettings.Current.Of(v.State).range;
        if (v.Glowing) stance = Mathf.Max(stance, 0.8f);   // con la antorcha encendida no hay postura que valga
        float light = Mathf.Lerp(Mathf.Lerp(0.45f, 1f, Mathf.Clamp01(v.Light)), 1f, Profile.darkVision);
        return visionRange * stance * light * (Hunting ? 1.25f : 1f);
    }

    public float SightAngle => Hunting ? Mathf.Max(visionAngle, 200f) : visionAngle;

    /// <summary>
    /// Detección por segundo de ese jugador (0 = no le ve). Vista: rayos a cinco puntos del cuerpo; postura, luz, distancia y lo que
    /// tape el escondite la frenan, con un mínimo si hay contacto real. Proximidad: muy cerca y sin nada en medio, casi al momento.
    /// </summary>
    float SeeRate(PlayerVisibility v, out string how)
    {
        how = null;
        if (visionRange <= 0f) return 0f;   // ciego o dormido
        var to = v.transform.position - transform.position;
        if (Mathf.Abs(to.y) > 3f) return 0f;
        to.y = 0f;
        float dist = to.magnitude;
        var set = StealthSettings.Current;
        var st = set.Of(v.State);
        bool front = dist < 0.1f || Vector3.Angle(transform.forward, to) <= SightAngle * 0.5f;
        float range = SightRange(v), near = st.proximity * Profile.proximityScale * (front ? 1f : set.behind);
        bool sight = front && dist <= range;
        if (!sight && dist > near) return 0f;
        float body = 0f;
        for (int i = 0; i < PlayerVisibility.Points.Length; i++)
            if (Unblocked(v.Point(i, Eye), v.transform)) body += PlayerVisibility.Points[i].weight;
        if (body <= 0f) return 0f;
        if (dist <= near) { how = "proximidad"; return front ? 3.3f : 1.7f; }
        how = "vista";
        float time = v.Glowing ? Mathf.Min(st.detectionTime, 2f) : st.detectionTime;
        float rate = body / time * Mathf.Lerp(v.Light, Mathf.Max(1f, v.Light), Profile.darkVision) * Mathf.Lerp(1f, 0.3f, Mathf.InverseLerp(3f, range, dist)) * Profile.visionSensitivity;
        if (v.State == PlayerVisibility.Stance.Hidden && v.Spot != null) rate *= v.Spot.concealment;
        if (Current == State.Search || Current == State.Inspect) rate *= 1.5f;   // alerta
        return Mathf.Max(rate, 1f / set.slowestDetection);
    }

    /// <summary>¿Llega la vista desde sus ojos hasta 'p'?</summary>
    public bool Unblocked(Vector3 p, Transform player) => LineOfSight(Eye, p, player);

    /// <summary>10 veces por segundo: acumula u olvida, por jugador. Al llegar a 1, le persigue.</summary>
    void Sense(float now)
    {
        if (now < _nextSense) return;
        float gap = _sensedAt < 0f ? 0.1f : now - _sensedAt;
        _sensedAt = now;
        _nextSense = now + 0.1f;
        Detection = 0f;
        foreach (var p in AlivePlayers())
        {
            if (p == null) continue;
            if (p.IsDead) { _detection[p] = 0f; continue; }
            var v = PlayerVisibility.Of(p);
            float d = DetectionOf(p), dist = Flat(p.transform.position - transform.position).magnitude;
            float rate = SeeRate(v, out string how);
            float touch = touchRange * (v.State == PlayerVisibility.Stance.Hidden ? 0.5f : 1f);
            if (touch > 0f && dist <= touch && Mathf.Abs(p.transform.position.y - transform.position.y) < 2f) { rate = 100f; how = "contacto"; }
            if (rate > 0f) { d += rate * Mathf.Min(gap, 0.3f); _glimpse = p.transform.position; }
            else d -= Profile.detectionDecay * gap;
            _detection[p] = d = Mathf.Clamp01(d);
            Detection = Mathf.Max(Detection, d);
            if (d < 1f) continue;
            Reason = $"detecta a {p.name} a {dist:0.0} m por {how} ({v.State}, luz {v.Light:0.0}{(v.Spot != null ? ", en " + v.Spot.label : "")})";
            Detected?.Invoke(this, how);
            StartChase(p.transform);
            return;
        }
    }

    static readonly RaycastHit[] Hits = new RaycastHit[16];

    bool LineOfSight(Vector3 from, Vector3 to, Transform other)
    {
        var d = to - from;
        float len = d.magnitude;
        if (len < 0.01f) return true;
        int n = Physics.RaycastNonAlloc(from, d / len, Hits, len, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            var t = Hits[i].collider.transform;
            if (t.IsChildOf(transform) || (other != null && t.IsChildOf(other))) continue;
            var rb = Hits[i].collider.attachedRigidbody;
            if (rb != null && !rb.isKinematic)
            {
                // Lo pequeño suelto no tapa, ni lo que alguien lleva en brazos; una caja o un barril, sí.
                var size = Hits[i].collider.bounds.size;
                if (rb.mass < 20f && (Mathf.Max(size.x, size.z) < 0.45f || size.y < 0.45f)) continue;
                var g = rb.GetComponent<Grabbable>();
                if (g != null && g.IsHeld) continue;
            }
            return false;
        }
        return true;
    }

    void OnNoise(Noise.Event e)
    {
        if (Current == State.Dead || Current == State.GiveUp || !isActiveAndEnabled) return;
        if (e.source != null && e.source.transform.IsChildOf(transform)) return;
        float heard = (e.position - transform.position).magnitude;
        // De otro piso llega mucho más flojo (playtest 4: el guardián se fue tras unos pasos que sonaban justo debajo).
        float through = Mathf.Abs(e.position.y - transform.position.y) > 2.5f ? heard + 12f : heard;
        float ear = hearingRadius * e.loudness * Profile.hearingSensitivity;
        if (through > ear) return;
        // Con una pared o una puerta cerrada en medio llega más flojo.
        if (through * 1.3f > ear && !LineOfSight(Eye, e.position + Vector3.up * 0.8f, e.source != null ? e.source.transform : null)) return;
        // Un ruido pegado a él (lo ha hecho él: un golpe, el clic de una placa que pisa) o de algo que ha tirado: no lo investiga.
        // Tampoco los que vienen de donde le hizo daño una trampa (salvo los pasos de un jugador).
        if (e.player == null && (heard < 3f || PushedRecently(e.source) || NearDanger(e.position) || (e.kind == NoiseKind.Impact && MonsterAt(e.position)))) return;
        if (Steered) return;
        if (Time.time < _calmUntil && !Hunting) return;   // se está apartando de un fuego: si no, oye pasos y vuelve a cruzarlo
        if (Current == State.Chase || Current == State.Attack)
        {
            if (e.player != null && e.player == Target)
            {
                _lastKnown = e.position;   // le sigue la pista, pero no "le ve"...
                if (hearingIsSight) _lastSeen = Time.time;   // ...salvo el que no ve (Listener)
            }
            return;
        }
        Reason = $"oye {e.kind} a {heard:0.0} m (fuerza {e.loudness:0.##}{(e.player != null ? ", de " + e.player.name : "")})";
        // Ruido dentro de un escondite: va a mirar justo ahí.
        var spot = e.player != null && Profile.inspectsNoise ? HidingSpot.At(e.position + Vector3.up * 0.3f) : null;
        if (spot != null)
        {
            if (Current == State.Inspect && _inspect == spot) return;
            _lastKnown = e.position;
            _searchEnd = Time.time + 8f;
            _checked.Clear();
            Target = e.player;
            if (StartInspect(spot)) return;
        }
        Investigate(e.position, e.player);
    }

    void OnDamaged(Health h, DamageInfo d)
    {
        if (h.IsDead) return;
        var p = d.source != null ? d.source.GetComponentInParent<FirstPersonController>() : null;
        Reason = $"recibe {d.amount:0.#} de {d.type}{(d.source != null ? " de " + d.source.name : "")} (vida {h.Current:0})";
        // Fuego: se aparta (antes iba a "investigar" las brasas que le quemaban y se quedaba en ellas hasta morir).
        if (d.type == DamageType.Fire && Iced) Thaw();
        if (d.type == DamageType.Fire) { FleeFire(d.point); return; }
        // Trampa: recuerda el sitio y se aparta.
        if (d.source != null && d.source.GetComponent<IMechanism>() != null)
        {
            _danger.Add((transform.position, Time.time));
            _nextFlee = 0f;
            FleeFire(d.source.transform.position);
            return;
        }
        if (p != null) StartChase(p.transform);
        else if (Current == State.Wander) Investigate(d.point, null);
    }

    void OnDied(Health h, DamageInfo d)
    {
        Reason = $"muere por {d.type}{(d.source != null ? " de " + d.source.name : "")}";
        _iceUntil = 0f;
        if (_ice != null) Destroy(_ice);
        Set(State.Dead);
        if (_agent.enabled && _agent.isOnNavMesh) _agent.isStopped = true;
        _agent.enabled = false;
        Destroy(gameObject, corpseTime);
    }

    // ------------------------------------------------------------------ estados

    void Set(State s)
    {
        if (Current == s && s != State.Wander) { _stateStart = Time.time; return; }
        Current = s;
        _stateStart = Time.time;
        _searching = false;
        _lookUntil = -1f;
        AttackPhase = -1f;
        if (_agent.enabled && _agent.isOnNavMesh) _agent.isStopped = s == State.Attack || s == State.Dead || s == State.Suspicious;
        _agent.speed = (s == State.Chase ? chaseSpeed : s == State.Investigate || s == State.Search || s == State.Inspect ? investigateSpeed : wanderSpeed) * SpeedScale;
        StateChanged?.Invoke(this, s);
    }

    public void Investigate(Vector3 where, Transform who)
    {
        if (Current == State.Dead) return;
        if (Current != State.Investigate) Set(State.Investigate);
        else _stateStart = Time.time;
        _searching = false;
        if (who != null) Target = who;
        GoTo(where);
    }

    /// <summary>Se aparta unos metros del fuego (si no está persiguiendo a alguien: entonces sigue, que ya se mueve).</summary>
    void FleeFire(Vector3 firePoint)
    {
        if (Time.time < _nextFlee || Current == State.Chase || Current == State.Attack || Current == State.Dead) return;
        _nextFlee = Time.time + 1.5f;
        var away = Flat(transform.position - firePoint);
        if (away.sqrMagnitude < 0.04f) away = -transform.forward;
        away.Normalize();
        for (int i = 0; i < 5; i++)
        {
            var dir = Quaternion.Euler(0f, (i % 2 == 0 ? 1 : -1) * i * 35f, 0f) * away;
            if (!NavMesh.SamplePosition(transform.position + dir * 5f, out var hit, 2f, NavMesh.AllAreas)) continue;
            Reason = "se aparta del peligro (fuego o trampa)";
            _calmUntil = Time.time + 3f;
            Set(State.Wander);
            _pauseUntil = -1f;
            Goal = hit.position;
            _strolling = false;
            _agent.SetDestination(hit.position);
            return;
        }
    }

    public void StartChase(Transform player)
    {
        if (Current == State.Dead || player == null) return;
        Target = player;
        _lastSeen = Time.time;
        _lastKnown = player.position;
        var fpc = player.GetComponent<FirstPersonController>();
        if (fpc != null) _detection[fpc] = Detection = 1f;
        if (Current != State.Chase && Current != State.Attack) { _chaseStart = Time.time; Set(State.Chase); }
    }

    /// <summary>Que ande hasta 'where' a 'speed' m/s (para quien lo lleva con <see cref="Steered"/>).</summary>
    public bool MoveTo(Vector3 where, float speed)
    {
        _agent.speed = speed * SpeedScale;
        return GoTo(where);
    }

    /// <summary>Se aparta 'dist' m de 'from' (probando varias direcciones). Devuelve si encontró sitio.</summary>
    public bool MoveAway(Vector3 from, float dist, float speed)
    {
        var away = Flat(transform.position - from);
        if (away.sqrMagnitude < 0.04f) away = -transform.forward;
        away.Normalize();
        for (int i = 0; i < 7; i++)
        {
            var dir = Quaternion.Euler(0f, (i % 2 == 0 ? 1 : -1) * ((i + 1) / 2) * 35f, 0f) * away;
            if (!NavMesh.SamplePosition(transform.position + dir * dist, out var hit, 2f, NavMesh.AllAreas)) continue;
            if ((hit.position - from).sqrMagnitude < (transform.position - from).sqrMagnitude) continue;
            if (MoveTo(hit.position, speed)) return true;
        }
        return false;
    }

    /// <summary>Que vuelva a merodear (al soltarlo un rasgo).</summary>
    public void ResumeWander(string why)
    {
        Reason = why;
        Set(State.Wander);
        _pauseUntil = -1f;
    }

    bool GoTo(Vector3 where)
    {
        if (!_agent.enabled || !_agent.isOnNavMesh) return false;
        if (!NavMesh.SamplePosition(where, out var hit, 3f, NavMesh.AllAreas)) return false;
        Goal = hit.position;
        _strolling = false;
        return _agent.SetDestination(hit.position);
    }

    bool Arrived => _agent.enabled && _agent.isOnNavMesh && !_agent.pathPending && _agent.remainingDistance <= Mathf.Max(0.4f, _agent.stoppingDistance + 0.1f);

    void Update()
    {
        if (!Application.isPlaying || Current == State.Dead) return;
        if (!_agent.enabled || !_agent.isOnNavMesh) return;
        if (_ice != null && !Iced) { Destroy(_ice); _ice = null; }
        if (Frozen || Held)
        {
            _stuckFor = 0f;
            if (!_agent.isStopped) _agent.isStopped = true;
            _agent.velocity = Vector3.zero;
            return;
        }
        if (_agent.isStopped && Current != State.Attack && (Current != State.Suspicious || Steered)) _agent.isStopped = false;
        if (!Steered) Step();
        Unstick(Time.deltaTime);
        PushDoors();
        if (_push.sqrMagnitude > 0.0001f)
        {
            _agent.Move(_push * Time.deltaTime);
            _push = Vector3.MoveTowards(_push, Vector3.zero, Time.deltaTime * 8f);
        }
    }

    /// <summary>Un paso de decisión (público para los tests).</summary>
    public void Step()
    {
        float now = Time.time;
        // ¿Nota a alguien? (en GiveUp no hace caso)
        if (Current == State.GiveUp) { _knownSpot = null; _detection.Clear(); Detection = 0f; }
        else if (!Hunting)
        {
            Sense(now);
            if (Current == State.Wander && Detection >= StealthSettings.Current.suspicionAt && now >= _calmUntil && now >= _calmSuspicion)
            {
                Reason = $"le parece ver algo ({Detection * 100f:0} %)";
                Set(State.Suspicious);
                SoundFX.Play(SoundFX.Snore, Eye, 0.5f, 1.5f, 14f);   // un gruñido corto: te da tiempo a apartarte
            }
        }

        switch (Current)
        {
            case State.Wander:
            case State.GiveUp:
                if (Current == State.GiveUp && StateTime > giveUpTime) { Reason = $"se le pasa el enfado ({giveUpTime:0} s)"; Set(State.Wander); break; }
                if (Arrived || !_agent.hasPath)
                {
                    if (_pauseUntil < 0f) _pauseUntil = now + Mathf.Lerp(wanderPause.x, wanderPause.y, (float)_rng.NextDouble());
                    else if (now >= _pauseUntil) { _pauseUntil = -1f; PickWander(); }
                    else LookAround(1.1f, 110f);
                }
                else if (_strolling) Stroll();
                break;

            case State.Suspicious:
                Face(_glimpse, 160f);
                if (Detection >= StealthSettings.Current.investigateAt && StateTime > 0.5f) { Reason = $"va a ver qué era ({Detection * 100f:0} %)"; Investigate(_glimpse, null); }
                else if ((Detection < 0.1f && StateTime > 1.2f) || StateTime > 5f) { Reason = "no era nada"; _calmSuspicion = now + 3f; Set(State.Wander); }
                break;

            case State.Search:
                if (now > _searchEnd) { StopSearching(); break; }
                if (!Arrived) break;
                if (_lookUntil < 0f) _lookUntil = now + 1.6f;
                LookAround(0.7f, 190f);
                if (now >= _lookUntil) { _lookUntil = -1f; NextSearch(); }
                break;

            case State.Inspect:
                if (_inspect == null || StateTime > 12f) { Reason = "deja de mirar ahí"; Set(State.Search); break; }
                if (!Arrived) break;
                Face(_inspect.transform.position, 300f);
                if (_lookUntil < 0f)
                {
                    // Se asoma: es el momento de quedarse quieto o de salir corriendo.
                    _lookUntil = now + 1.3f;
                    SoundFX.Play(SoundFX.Snore, Eye, 0.8f, 1.8f, 16f);
                }
                if (now >= _lookUntil) FinishInspect();
                break;

            case State.Investigate:
                if (StateTime > 25f) { Reason = "investigando 25 s sin llegar"; Set(State.Wander); break; }
                if (Arrived)
                {
                    if (!_searching) { _searching = true; _stateStart = now; }
                    LookAround(0.8f, 170f);
                    if (StateTime > searchTime) { Reason = "llega al ruido y no ve a nadie"; Set(State.Wander); }
                }
                break;

            case State.Chase:
                if (Target == null || IsDead(Target)) { Reason = "su objetivo ha muerto o ya no está"; Target = null; Set(State.Wander); break; }
                var vis = PlayerVisibility.Of(Target);
                bool sees = CanSee(Target);
                if (vis != null)
                {
                    // Se mete en un escondite mientras le ve (o le acaba de ver): sabe dónde está.
                    if (_knownSpot != null && vis.Spot != _knownSpot) _knownSpot = null;
                    if (_knownSpot == null && vis.Spot != null && (sees || now - _lastSeen < 0.8f)) _knownSpot = vis.Spot;
                }
                SeesTarget = sees || _knownSpot != null;
                if (SeesTarget) { _lastSeen = now; _lastKnown = Target.position; }
                if (now - _chaseStart > maxChaseTime) { Reason = $"persecución máxima ({maxChaseTime:0} s): se rinde"; Set(State.GiveUp); PickWander(); break; }   // los golpes cuentan
                if (now - _lastSeen > loseSightTime) { Reason = $"le pierde de vista {loseSightTime:0} s: le busca"; StartSearch(); break; }
                if (!SeesTarget && now - _lastSeen > 1f && (Arrived || Flat(_lastKnown - transform.position).magnitude < 1f)) { Reason = "llega a donde le vio y no está: le busca"; StartSearch(); break; }
                // Mientras le sigue la pista va a por él; cerca y de cara, le golpea.
                if (now >= _nextRepath) { _nextRepath = now + 0.2f; GoTo(_lastKnown); }   // nunca a donde está de verdad si no le ve ni le oye
                float dist = Flat(Target.position - transform.position).magnitude;
                if (dist <= attackRange && now >= _nextAttack && (SeesTarget || dist < (hearingIsSight ? 1.4f : 1f))) { if (_knownSpot != null) _knownSpot.Reveal(); Reason = $"a {dist:0.0} m: golpea"; Set(State.Attack); _struck = false; }
                break;

            case State.Attack:
                if (Target != null) Face(Target.position, 540f);
                float t = StateTime;
                AttackPhase = t < attackWindup ? t / attackWindup : 1f + Mathf.Clamp01((t - attackWindup) / attackRecover);
                if (!_struck && t >= attackWindup) { _struck = true; Swung?.Invoke(this, Strike()); }
                if (t >= attackWindup + attackRecover)
                {
                    _nextAttack = now + attackCooldown;
                    _lastSeen = Mathf.Max(_lastSeen, now - loseSightTime * 0.5f);
                    Reason = "termina el golpe";
                    Set(Target != null && !IsDead(Target) ? State.Chase : State.Wander);
                }
                break;
        }
    }

    /// <summary>Le ha perdido: va a donde le vio (u oyó) por última vez y registra los alrededores.</summary>
    void StartSearch()
    {
        _knownSpot = null;
        _checked.Clear();
        _searchEnd = Time.time + Mathf.Max(3f, Profile.searchDuration);
        var fpc = Target != null ? Target.GetComponent<FirstPersonController>() : null;
        if (fpc != null) _detection[fpc] = 0.3f;   // sigue alerta, pero hay que volver a notarle
        Set(State.Search);
        GoTo(_lastKnown);
    }

    void StopSearching()
    {
        Reason = "no le encuentra: lo deja";
        _calmSuspicion = Time.time + 2f;
        Set(State.Wander);
        Lost?.Invoke(this);
    }

    /// <summary>Siguiente sitio donde buscar: un escondite cercano (cada uno, una tirada) o un punto alrededor.</summary>
    void NextSearch()
    {
        HidingSpot best = null;
        float bd = 8f;
        foreach (var s in HidingSpot.All)
        {
            if (s == null || _checked.Contains(s) || Mathf.Abs(s.transform.position.y - transform.position.y) > 2f) continue;
            float d = Flat(s.transform.position - _lastKnown).magnitude;
            if (d < bd) { bd = d; best = s; }
        }
        if (best != null)
        {
            _checked.Add(best);
            if (_rng.NextDouble() < Profile.inspectChance) { Reason = $"mira en un escondite ({best.label})"; if (StartInspect(best)) return; }
        }
        float a = (float)_rng.NextDouble() * Mathf.PI * 2f, r = Mathf.Lerp(2f, 6f, (float)_rng.NextDouble());
        GoTo(_lastKnown + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * r);
    }

    bool StartInspect(HidingSpot spot)
    {
        if (!spot.Approach(transform.position, out var at)) return false;
        _inspect = spot;
        _checked.Add(spot);
        Set(State.Inspect);
        _lookUntil = -1f;
        return GoTo(at);
    }

    void FinishInspect()
    {
        var spot = _inspect;
        _inspect = null;
        FirstPersonController found = null;
        foreach (var p in AlivePlayers())
            if (p != null && !p.IsDead && spot.Contains(p.transform.position + Vector3.up * 0.3f)) found = p;
        spot.Reveal();
        Inspected?.Invoke(this, spot, found != null);
        if (found == null) { Reason = $"en {spot.label} no hay nadie"; Set(State.Search); return; }
        Reason = $"encuentra a {found.name} en {spot.label}";
        Detected?.Invoke(this, "registro");
        StartChase(found.transform);
        _knownSpot = spot;
    }

    static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

    static bool IsDead(Transform player)
    {
        var h = player.GetComponent<Health>();
        return h != null && h.IsDead;
    }

    void Face(Vector3 at, float degPerSec)
    {
        var d = Flat(at - transform.position);
        if (d.sqrMagnitude < 0.01f) return;
        transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(d), degPerSec * Time.deltaTime);
    }

    // ---- ronda (2026-12-23, el usuario: "los monstruos hacen un roam un poco raro")
    // Antes: un punto cualquiera a 4-18 m, muchas veces pegado a una pared o justo por donde venía, y parado mirando a la nada.
    readonly Dictionary<int, float> _visited = new Dictionary<int, float>();
    int _homeDepth = -1, _stops;
    bool _strolling;
    float _nextLook;
    Vector3 _lookDir;

    void PickWander()
    {
        if (wanderRadius >= 15f && Patrol()) return;
        RoamNear();
    }

    /// <summary>
    /// Ronda: alguna vez otro rincón de la misma sala; si no, la sala vecina a la que hace más que no va (así no da media vuelta).
    /// Siempre en su piso: si ha acabado en otro persiguiendo a alguien, vuelve al suyo.
    /// </summary>
    bool Patrol()
    {
        var map = RoamMap.Current;
        var here = map?.At(transform.position, out _);
        if (here == null) return false;
        if (_homeDepth < 0) _homeDepth = here.depth;
        _visited[here.module] = Time.time;
        if (here.depth != _homeDepth)
        {
            var back = map.At(transform.position, out _, _homeDepth);
            return back != null && WalkToRoom(back);
        }
        if (!here.treasure && _stops == 0 && _rng.NextDouble() < 0.4 && WalkToRoom(here)) { _stops++; return true; }
        _stops = 0;
        var options = new List<(RoamMap.Room room, float last)>();
        foreach (var r in here.next)
            if (!r.treasure) options.Add((r, (_visited.TryGetValue(r.module, out float at) ? at : -1000f) + (float)_rng.NextDouble() * 20f));
        options.Sort((a, b) => a.last.CompareTo(b.last));
        foreach (var o in options) if (WalkToRoom(o.room)) { _visited[o.room.module] = Time.time; return true; }
        return !here.treasure && WalkToRoom(here);
    }

    /// <summary>A un sitio despejado de esa sala: ni pegado a la pared ni en una puerta.</summary>
    bool WalkToRoom(RoamMap.Room room)
    {
        var b = room.area.bounds;
        for (int i = 0; i < 10; i++)
        {
            float hx = Mathf.Max(0f, b.extents.x - 1.4f), hz = Mathf.Max(0f, b.extents.z - 1.4f);
            var p = new Vector3(b.center.x + ((float)_rng.NextDouble() * 2f - 1f) * hx, room.area.floorY, b.center.z + ((float)_rng.NextDouble() * 2f - 1f) * hz);
            if (!NavMesh.SamplePosition(p, out var hit, 1f, NavMesh.AllAreas) || Mathf.Abs(hit.position.y - room.area.floorY) > 1.2f) continue;
            if (Flat(hit.position - transform.position).magnitude < 2.5f && Mathf.Abs(hit.position.y - transform.position.y) < 2f) continue;
            if (i < 7 && NavMesh.FindClosestEdge(hit.position, out var edge, NavMesh.AllAreas) && edge.distance < 0.7f) continue;
            bool door = false;
            foreach (var d in room.area.doors) if (Flat(d.pos - hit.position).magnitude < 2f) door = true;
            if (door && i < 7) continue;
            if (WalkPath(hit.position)) return true;
        }
        return false;
    }

    bool WalkPath(Vector3 to)
    {
        var path = new NavMeshPath();
        if (!_agent.CalculatePath(to, path) || path.status != NavMeshPathStatus.PathComplete || !_agent.SetPath(path)) return false;
        Goal = to;
        _strolling = true;
        return true;
    }

    /// <summary>Por su zona, sin cambiar de piso: mejor hacia delante, con espacio alrededor y sin dar un rodeo.</summary>
    void RoamNear()
    {
        NavMeshPath best = null;
        float bestScore = float.NegativeInfinity;
        var goal = Vector3.zero;
        for (int i = 0; i < 10; i++)
        {
            float a = (float)_rng.NextDouble() * Mathf.PI * 2f, r = Mathf.Lerp(3f, wanderRadius, (float)_rng.NextDouble());
            var p = transform.position + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * r;
            if (!NavMesh.SamplePosition(p, out var hit, 2f, NavMesh.AllAreas) || Mathf.Abs(hit.position.y - transform.position.y) > 1.5f) continue;
            var to = Flat(hit.position - transform.position);
            if (to.magnitude < 2f) continue;
            var path = new NavMeshPath();
            if (!_agent.CalculatePath(hit.position, path) || path.status != NavMeshPathStatus.PathComplete) continue;
            float len = 0f;
            for (int k = 1; k < path.corners.Length; k++) len += Vector3.Distance(path.corners[k - 1], path.corners[k]);
            float space = NavMesh.FindClosestEdge(hit.position, out var edge, NavMesh.AllAreas) ? Mathf.Min(1.5f, edge.distance) : 1.5f;
            float score = space + Vector3.Dot(to.normalized, transform.forward) * 0.8f - Mathf.Max(0f, len / to.magnitude - 1.4f) + (float)_rng.NextDouble() * 0.5f;
            if (score > bestScore) { bestScore = score; best = path; goal = hit.position; }
        }
        if (best == null || !_agent.SetPath(best)) return;
        Goal = goal;
        _strolling = true;
    }

    /// <summary>Paseando: en los giros cerrados frena y se vuelve, en vez de deslizarse de lado.</summary>
    void Stroll()
    {
        var d = Flat(_agent.steeringTarget - transform.position);
        float angle = d.sqrMagnitude > 0.04f ? Vector3.Angle(transform.forward, d) : 0f;
        _agent.speed = wanderSpeed * SpeedScale * Mathf.Lerp(1f, 0.2f, Mathf.InverseLerp(40f, 120f, angle));
    }

    /// <summary>Parado: mira hacia donde hay espacio (puertas, el fondo de la sala), un rato a cada lado, en vez de dar vueltas como una peonza.</summary>
    void LookAround(float hold, float degPerSec)
    {
        if (Time.time >= _nextLook || _lookDir == Vector3.zero)
        {
            _nextLook = Time.time + hold * Mathf.Lerp(0.8f, 1.5f, (float)_rng.NextDouble());
            float best = -1f, from = (float)_rng.NextDouble() * 30f;
            for (int i = 0; i < 12; i++)
            {
                var dir = Quaternion.Euler(0f, from + i * 30f, 0f) * Vector3.forward;
                if (Vector3.Angle(dir, transform.forward) < 40f) continue;
                float free = Physics.Raycast(transform.position + Vector3.up * 1.4f + dir * 0.6f, dir, out var hit, 10f, ~0, QueryTriggerInteraction.Ignore) ? hit.distance : 10f;
                free *= 0.5f + (float)_rng.NextDouble();
                if (free > best) { best = free; _lookDir = dir; }
            }
        }
        Face(transform.position + _lookDir * 3f, degPerSec);
    }

    static readonly Collider[] Overlap = new Collider[32];
    static readonly HashSet<UnityEngine.Object> Done = new HashSet<UnityEngine.Object>();

    /// <summary>El golpe: daña y empuja lo que tenga vida delante (jugadores, barriles...) y aparta lo suelto.</summary>
    public int Strike()
    {
        var center = transform.position + Vector3.up * 1.2f + transform.forward * (attackRange * 0.5f);
        int n = Physics.OverlapSphereNonAlloc(center, attackRange * 0.75f, Overlap, ~0, QueryTriggerInteraction.Ignore);
        int hits = 0;
        float minDot = Mathf.Cos(attackArc * Mathf.Deg2Rad);
        Done.Clear();
        for (int i = 0; i < n; i++)
        {
            var c = Overlap[i];
            if (c == null || c.transform.IsChildOf(transform)) continue;
            var p = c.ClosestPoint(Eye - Vector3.up * 0.8f);
            var to = Flat(p - transform.position);
            if (to.magnitude > attackRange + 0.5f || (to.sqrMagnitude > 0.04f && Vector3.Dot(to.normalized, transform.forward) < minDot)) continue;
            var h = c.GetComponentInParent<Health>();
            var rb = c.attachedRigidbody;
            var key = h != null ? (UnityEngine.Object)h : rb != null ? rb : c;
            if (!Done.Add(key)) continue;
            var dir = (Flat(to).normalized + Vector3.up * 0.3f).normalized;
            // Otro monstruo: no se hacen daño entre ellos (2026-12-16, playtest: "los enemigos se han matado entre sí"); solo lo aparta.
            if (h != null && h != Health && h.GetComponent<MonsterAI>() != null) { h.GetComponent<MonsterAI>().Push(dir * attackPush); continue; }
            if (h != null && h != Health)
            {
                Hazards.Hit(c, new DamageInfo(attackDamage, DamageType.Impact, p, dir * attackPush, gameObject));
                Struck?.Invoke(this, h);
                hits++;
            }
            else if (rb != null && !rb.isKinematic) { rb.AddForceAtPosition(dir * attackPush * 3f, p, ForceMode.Impulse); MarkPushed(rb); }
        }
        Done.Clear();
        Noise.Emit(transform.position, 1f, NoiseKind.Attack, gameObject);
        return hits;
    }

    /// <summary>Las puertas batientes que tiene delante se abren a su paso (como si las empujara).</summary>
    void PushDoors()
    {
        var v = Velocity;
        if (Flat(v).sqrMagnitude < 0.09f) return;
        var center = transform.position + Vector3.up * 1.2f + Flat(v).normalized * 0.9f;
        int n = Physics.OverlapSphereNonAlloc(center, 0.9f, Overlap, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            var c = Overlap[i];
            if (c == null || c.transform.IsChildOf(transform)) continue;
            var door = c.GetComponentInParent<SwingDoor>();
            if (door != null)
            {
                door.PushBy(c.ClosestPoint(center), Flat(v).normalized * Mathf.Max(doorPushSpeed, Flat(v).magnitude));
                if (door != _lastDoor || Time.time - _lastDoorTime > 2f) DoorPushed?.Invoke(this, door);
                _lastDoor = door;
                _lastDoorTime = Time.time;
                continue;
            }
            var rb = c.attachedRigidbody;
            // Merodeando no tira lo que arde, explota o se rompe, ni el objeto del encargo (playtest 4: empujaba a 1,8 m por
            // delante, volcaba los braseros y se quemaba con las brasas). Persiguiendo, se lleva todo por delante.
            if (rb != null && !Hunting && (Delicate(rb) || rb.GetComponent<Furniture>() != null || rb.GetComponent<LootTable>() != null || rb.GetComponent<HidingSpot>() != null)) continue;
            if (rb != null && !rb.isKinematic && rb.mass < 80f) { rb.AddForce(Flat(v).normalized * 60f, ForceMode.Force); MarkPushed(rb); }
        }
    }

    // ---- atascos (2026-12-23, playtest 7: Dozer, Screamer y guardián pasaron minutos empujando contra un mueble u otro monstruo)
    Vector3 _stuckAt;
    float _stuckFor, _squeezeUntil = -1f;
    int _stuckTries;
    ObstacleAvoidanceType _avoidance;

    /// <summary>
    /// Quiere andar y lleva <see cref="StuckTime"/> s en el sitio: aparta los muebles que tenga delante y deja un momento de
    /// esquivar a los demás; si sigue igual, se busca otro destino (cazando, insiste).
    /// </summary>
    public const float StuckTime = 1.5f;

    void Unstick(float dt)
    {
        if (_squeezeUntil > 0f && Time.time >= _squeezeUntil) { _squeezeUntil = -1f; _agent.obstacleAvoidanceType = _avoidance; }
        bool wants = VelocityOverride == null && !_agent.isStopped && _agent.hasPath && !_agent.pathPending && !Arrived && _agent.speed > 0.1f;
        if (!wants) { _stuckFor = 0f; return; }
        if (Flat(transform.position - _stuckAt).magnitude > 0.4f) { _stuckAt = transform.position; _stuckFor = 0f; _stuckTries = 0; return; }
        _stuckFor += dt;
        if (_stuckFor < StuckTime) return;
        _stuckFor = 0f;
        _stuckTries++;
        if (_squeezeUntil < 0f) _avoidance = _agent.obstacleAvoidanceType;
        _squeezeUntil = Time.time + 2f;
        _agent.obstacleAvoidanceType = ObstacleAvoidanceType.NoObstacleAvoidance;
        Shove();
        if (_stuckTries < 2 || Hunting || Steered) return;
        _stuckTries = 0;
        Reason = "atascado: se va a otro sitio";
        if (Current != State.GiveUp) Set(State.Wander);
        _pauseUntil = -1f;
        PickWander();
    }

    /// <summary>Aparta hacia un lado lo que tenga delante y se pueda mover (nunca lo que arde, explota o se rompe, ni donde haya alguien).</summary>
    void Shove()
    {
        var dir = Flat(_agent.steeringTarget - transform.position).normalized;
        if (dir.sqrMagnitude < 0.1f) dir = transform.forward;
        int n = Physics.OverlapSphereNonAlloc(transform.position + Vector3.up * 0.7f + dir * 0.7f, 1f, Overlap, ~0, QueryTriggerInteraction.Ignore);
        Done.Clear();
        for (int i = 0; i < n; i++)
        {
            var rb = Overlap[i] != null ? Overlap[i].attachedRigidbody : null;
            if (rb == null || rb.isKinematic || rb.mass > 150f || !Done.Add(rb) || Delicate(rb)) continue;
            var spot = rb.GetComponent<HidingSpot>();
            if (spot != null && AlivePlayers().Exists(p => p != null && spot.Contains(p.transform.position + Vector3.up * 0.3f))) continue;
            var side = Vector3.Cross(Vector3.up, dir);
            if (Vector3.Dot(rb.worldCenterOfMass - transform.position, side) < 0f) side = -side;
            rb.AddForce((dir * 0.5f + side).normalized * 1.8f + Vector3.up * 0.3f, ForceMode.VelocityChange);
            MarkPushed(rb);
        }
        Done.Clear();
    }

    static bool Delicate(Rigidbody rb) => rb.GetComponent<TippingBrazier>() != null || rb.GetComponent<PowderBarrel>() != null || rb.GetComponent<OilJar>() != null ||
                                          rb.GetComponent<WaterJar>() != null || rb.GetComponent<QuestItem>() != null;

    public void Push(Vector3 impulse)
    {
        if (Current == State.Dead) return;
        _push += new Vector3(impulse.x, 0f, impulse.z) * pushScale;
    }

    /// <summary>Lo pone en el NavMesh en 'pos' (al crearlo o para pruebas).</summary>
    public bool Place(Vector3 pos)
    {
        if (!NavMesh.SamplePosition(pos, out var hit, 3f, NavMesh.AllAreas)) return false;
        if (!Agent.enabled) Agent.enabled = true;
        return Agent.Warp(hit.position);
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.3f, 0.2f, 0.6f);
        Gizmos.DrawWireSphere(transform.position, hearingRadius);
        Gizmos.color = Color.yellow;
        float half = visionAngle * 0.5f;
        var l = Quaternion.Euler(0f, -half, 0f) * transform.forward * visionRange;
        var r = Quaternion.Euler(0f, half, 0f) * transform.forward * visionRange;
        Gizmos.DrawLine(Eye, Eye + l);
        Gizmos.DrawLine(Eye, Eye + r);
    }
}
