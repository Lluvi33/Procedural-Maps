using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Monstruo sencillo de pruebas (2026-12-16, petición: "visión en cono corta de unos 3 m y un área esférica de audición de
/// unos 15 m; el jugador hace ruido al moverse de pie (agachado no), al atacar o al caer un objeto al suelo; el monstruo
/// viene y te ataca; persecución de 10 s como mucho, y si te pierde de vista 3 s lo deja; merodea por el mapa").
/// Estados:
///   - Wander: va a sitios al azar del NavMesh (a ≤ <see cref="wanderRadius"/>) y se para un rato en cada uno.
///   - Investigate: ha oído algo (<see cref="Noise"/>) a ≤ <see cref="hearingRadius"/> × lo fuerte que sea: va hasta allí,
///     mira alrededor y, si no ve a nadie, vuelve a merodear. Cada ruido nuevo cambia el destino (los pasos le guían).
///   - Chase: ve a un jugador (cono de <see cref="visionAngle"/>° y <see cref="visionRange"/> m, sin pared en medio) o le
///     ha golpeado: va a por él. Lo deja si no le ve en <see cref="loseSightTime"/> s (va a donde le vio por última vez) o
///     tras <see cref="maxChaseTime"/> s; entonces pasa <see cref="giveUpTime"/> s sin hacer caso a nadie (GiveUp), para que
///     se pueda escapar.
///   - Attack: a ≤ <see cref="attackRange"/>: levanta los brazos (<see cref="attackWindup"/> s) y golpea lo que tenga delante.
///   - Dead: cae y desaparece a los <see cref="corpseTime"/> s.
/// Abre las puertas batientes empujándolas al pasar; una guillotina bajada le corta el paso (NavMeshObstacle). Se puede
/// empujar (explosiones). Tiene vida (<see cref="Health"/>): espada, fuego y objetos lanzados le hacen daño.
/// Online: lo simula el host (estado y posición por red). Qué monstruos hay, su daño y su loot son del gameplay.
/// </summary>
[RequireComponent(typeof(NavMeshAgent), typeof(Health))]
public class MonsterAI : MonoBehaviour, IPushable
{
    public static readonly List<MonsterAI> All = new List<MonsterAI>();
    public enum State { Wander, Investigate, Chase, Attack, GiveUp, Dead }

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
    /// <summary>Segundos que lleva persiguiendo (con los golpes), o -1.</summary>
    public float ChaseTime => Current == State.Chase || Current == State.Attack ? Time.time - _chaseStart : -1f;
    public bool SeesTarget { get; private set; }
    /// <summary>Fase del golpe: -1 nada; 0-1 preparando (brazos arriba); 1-2 golpe y vuelta.</summary>
    public float AttackPhase { get; private set; } = -1f;
    public Vector3 Velocity => _agent != null && _agent.enabled ? _agent.velocity : Vector3.zero;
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
    float _lastDoorTime, _nextFlee;
    /// <summary>Lo que ha empujado hace poco: su ruido al caer no le hace ir a investigar (2026-12-16, playtest: el Cinder
    /// investigaba en bucle los golpes de lo que él mismo tiraba).</summary>
    readonly List<(Rigidbody rb, float t)> _pushed = new List<(Rigidbody, float)>();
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

    void MarkPushed(Rigidbody rb)
    {
        if (rb == null) return;
        for (int i = _pushed.Count - 1; i >= 0; i--)
            if (_pushed[i].rb == rb || Time.time - _pushed[i].t > 6f) _pushed.RemoveAt(i);
        _pushed.Add((rb, Time.time));
    }

    bool PushedRecently(GameObject go)
    {
        var rb = go != null ? go.GetComponentInParent<Rigidbody>() : null;
        if (rb == null) return false;
        foreach (var p in _pushed) if (p.rb == rb && Time.time - p.t < 6f) return true;
        return false;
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

    /// <summary>¿Ve al jugador? Cono delante, a ≤ visionRange en horizontal y sin nada fijo en medio.</summary>
    public bool CanSee(Transform player)
    {
        if (player == null) return false;
        var fpc = player.GetComponent<FirstPersonController>();
        if (fpc != null && fpc.IsDead) return false;
        var cc = player.GetComponent<CharacterController>();
        Vector3 target = cc != null ? player.TransformPoint(cc.center) : player.position + Vector3.up;
        Vector3 to = target - transform.position;
        float dy = to.y;
        to.y = 0f;
        if (to.magnitude > visionRange || Mathf.Abs(dy) > 3f) return false;
        if (to.sqrMagnitude > 0.01f && Vector3.Angle(transform.forward, to) > visionAngle * 0.5f) return false;
        return LineOfSight(Eye, target, player);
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
            if (rb != null && !rb.isKinematic && rb.mass < 20f) continue;   // lo pequeño suelto no tapa
            return false;
        }
        return true;
    }

    void OnNoise(Noise.Event e)
    {
        if (Current == State.Dead || Current == State.GiveUp || !isActiveAndEnabled) return;
        if (e.source != null && e.source.transform.IsChildOf(transform)) return;
        float heard = (e.position - transform.position).magnitude;
        if (heard > hearingRadius * e.loudness) return;
        // Un ruido pegado a él (lo ha hecho él: un golpe, el clic de una placa que pisa) o de algo que ha tirado: no lo investiga.
        // Tampoco los que vienen de donde le hizo daño una trampa (salvo los pasos de un jugador).
        if (e.player == null && (heard < 3f || PushedRecently(e.source) || NearDanger(e.position))) return;
        if (Steered) return;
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
        Investigate(e.position, e.player);
    }

    void OnDamaged(Health h, DamageInfo d)
    {
        if (h.IsDead) return;
        var p = d.source != null ? d.source.GetComponentInParent<FirstPersonController>() : null;
        Reason = $"recibe {d.amount:0.#} de {d.type}{(d.source != null ? " de " + d.source.name : "")} (vida {h.Current:0})";
        // Fuego: se aparta (antes iba a "investigar" las brasas que le quemaban y se quedaba en ellas hasta morir).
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
        AttackPhase = -1f;
        if (_agent.enabled && _agent.isOnNavMesh) _agent.isStopped = s == State.Attack || s == State.Dead;
        _agent.speed = s == State.Chase ? chaseSpeed : s == State.Investigate ? investigateSpeed : wanderSpeed;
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
            Set(State.Wander);
            _pauseUntil = -1f;
            Goal = hit.position;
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
        if (Current != State.Chase && Current != State.Attack) { _chaseStart = Time.time; Set(State.Chase); }
    }

    /// <summary>Que ande hasta 'where' a 'speed' m/s (para quien lo lleva con <see cref="Steered"/>).</summary>
    public bool MoveTo(Vector3 where, float speed)
    {
        _agent.speed = speed;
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
        return _agent.SetDestination(hit.position);
    }

    bool Arrived => _agent.enabled && _agent.isOnNavMesh && !_agent.pathPending && _agent.remainingDistance <= Mathf.Max(0.4f, _agent.stoppingDistance + 0.1f);

    void Update()
    {
        if (!Application.isPlaying || Current == State.Dead) return;
        if (!_agent.enabled || !_agent.isOnNavMesh) return;
        if (Frozen)
        {
            if (!_agent.isStopped) _agent.isStopped = true;
            _agent.velocity = Vector3.zero;
            return;
        }
        if (_agent.isStopped && Current != State.Attack) _agent.isStopped = false;
        if (!Steered) Step();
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
        // ¿Ve a alguien? (en GiveUp no hace caso)
        if (Current != State.GiveUp && Current != State.Chase && Current != State.Attack)
            foreach (var p in AlivePlayers())
                if (p != null && (CanSee(p.transform) || (touchRange > 0f && !p.IsDead && Flat(p.transform.position - transform.position).magnitude <= touchRange)))
                {
                    Reason = $"ve a {p.name} a {Flat(p.transform.position - transform.position).magnitude:0.0} m";
                    StartChase(p.transform);
                    break;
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
                }
                break;

            case State.Investigate:
                if (StateTime > 25f) { Reason = "investigando 25 s sin llegar"; Set(State.Wander); break; }
                if (Arrived)
                {
                    if (!_searching) { _searching = true; _stateStart = now; }
                    transform.Rotate(0f, 90f * Time.deltaTime, 0f);   // mira alrededor
                    if (StateTime > searchTime) { Reason = "llega al ruido y no ve a nadie"; Set(State.Wander); }
                }
                break;

            case State.Chase:
                if (Target == null || IsDead(Target)) { Reason = "su objetivo ha muerto o ya no está"; Target = null; Set(State.Wander); break; }
                SeesTarget = CanSee(Target);
                if (SeesTarget) { _lastSeen = now; _lastKnown = Target.position; }
                if (now - _chaseStart > maxChaseTime) { Reason = $"persecución máxima ({maxChaseTime:0} s): se rinde"; Set(State.GiveUp); PickWander(); break; }   // los golpes cuentan
                if (now - _lastSeen > loseSightTime) { Reason = $"le pierde de vista {loseSightTime:0} s: va a donde le vio"; Investigate(_lastKnown, Target); break; }
                // Mientras le sigue la pista va a por él; cerca y de cara, le golpea.
                if (now >= _nextRepath) { _nextRepath = now + 0.2f; GoTo(now - _lastSeen < 1f ? Target.position : _lastKnown); }
                float dist = Flat(Target.position - transform.position).magnitude;
                if (dist <= attackRange && now >= _nextAttack && (SeesTarget || dist < 1.4f)) { Reason = $"a {dist:0.0} m: golpea"; Set(State.Attack); _struck = false; }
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

    void PickWander()
    {
        for (int i = 0; i < 8; i++)
        {
            float a = (float)_rng.NextDouble() * Mathf.PI * 2f, r = Mathf.Lerp(4f, wanderRadius, (float)_rng.NextDouble());
            var p = transform.position + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * r;
            if (!NavMesh.SamplePosition(p, out var hit, 3f, NavMesh.AllAreas) || Mathf.Abs(hit.position.y - transform.position.y) > 6f) continue;
            var path = new NavMeshPath();
            if (!_agent.CalculatePath(hit.position, path) || path.status != NavMeshPathStatus.PathComplete) continue;
            Goal = hit.position;
            _agent.SetPath(path);
            return;
        }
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
            if (rb != null && !rb.isKinematic && rb.mass < 80f) { rb.AddForce(Flat(v).normalized * 60f, ForceMode.Force); MarkPushed(rb); }
        }
    }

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
