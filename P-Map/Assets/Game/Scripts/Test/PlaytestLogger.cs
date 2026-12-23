using System.Collections.Generic;
using ProcGen;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// TESTEO (2026-12-16): escribe en <see cref="PlaytestLog"/> lo que pasa en la partida, sobre todo los monstruos, para
/// analizarlo después de jugar y ajustar valores. Va en el MapBuilder; solo actúa en Play.
/// - MONSTRUO: cada cambio de estado con su motivo, golpes (acierta/falla), daño recibido, puertas, muerte.
/// - PERSECUCIÓN: cada persecución entera (duración, golpes, daño, cómo acaba) y cuánto tarda en encontrarte.
/// - ATASCO: quiere moverse y no avanza en <see cref="stuckSeconds"/> s.
/// - FOTO: cada <see cref="snapshotInterval"/> s, estado de cada monstruo (posición, vida, distancia recta y andando).
/// - JUGADOR / SALA: daño, muertes con su causa, módulo en el que entra y cuánto estuvo en el anterior.
/// - PERGAMINO: cuál se usa y dónde (los efectos los escribe cada pergamino).
/// - RENDIMIENTO: FPS medios y mínimos, luces con sombra, módulos visibles.
/// - RESUMEN: al salir de Play.
/// </summary>
[RequireComponent(typeof(MapBuilder))]
public class PlaytestLogger : MonoBehaviour
{
    public float snapshotInterval = 2f;
    public float perfInterval = 10f;
    public float stuckSeconds = 3f;

    class MonStat
    {
        public MonsterAI ai;
        public MonsterAI.State prev;
        public float chaseStart = -1f, firstSeen = -1f, stuckTime, damageTaken, damageDealt, chaseDamage, chaseTotal;
        public int chases, hits, misses, chaseHits, stucks, doors;
        public bool stuckLogged;
        public Vector3 lastPos;
        public string label;
        public float fireAcc, fireLogAt;
    }

    MapBuilder _builder;
    MapCulling _culling;
    Transform _player;
    Health _playerHealth;
    SpellBar _bar;
    HandTorch _hand;
    readonly Dictionary<MonsterAI, MonStat> _mons = new Dictionary<MonsterAI, MonStat>();
    readonly List<MonStat> _all = new List<MonStat>();
    float _runStart, _snap, _perf, _check, _roomSince, _frames, _frameTime, _worstFrame;
    int _room = -1, _runs, _deaths;
    float _playerDamage, _lastHitAt = -1f, _now;
    string _lastHit;
    readonly Dictionary<string, float> _damageBy = new Dictionary<string, float>();

    void OnEnable()
    {
        _builder = GetComponent<MapBuilder>();
        _culling = GetComponent<MapCulling>();
        _builder.Generated += OnGenerated;
        FragileFloor.AnyBroken += OnFloorBroken;
    }

    void OnFloorBroken(FragileFloor f) =>
        PlaytestLog.Write("SUELO", $"Se hunde un suelo de {f.Area:0} m² en {Where(f.transform.position)}: {f.Pieces.Count} trozos con física. Jugador a {PlayerDist(f.transform.position):0} m.");

    void OnDisable()
    {
        if (_builder != null) _builder.Generated -= OnGenerated;
        FragileFloor.AnyBroken -= OnFloorBroken;
        Unhook();
        if (Application.isPlaying) Summary();
    }

    void OnGenerated(MapBuilder b)
    {
        _runs++;
        _runStart = Time.time;
        _room = -1;
        foreach (var s in _all) s.firstSeen = -1f;
        Hook();
        PlaytestLog.Write("MAPA", $"Mapa {_runs}: semilla {b.seed}, {b.Instances.Count} módulos, {b.CurrentLayout.MaxDepth()} piso(s) bajo la entrada, hash {b.CurrentHash:X8}.");
    }

    void Hook()
    {
        var p = _builder.player;
        if (p == _player) return;
        Unhook();
        _player = p;
        if (_player == null) return;
        _playerHealth = _player.GetComponent<Health>();
        _bar = _player.GetComponentInChildren<SpellBar>(true);
        _hand = _player.GetComponentInChildren<HandTorch>(true);
        if (_playerHealth != null) { _playerHealth.Damaged += OnPlayerDamaged; _playerHealth.Died += OnPlayerDied; _playerHealth.Revived += OnPlayerRevived; }
        if (_bar != null) _bar.Casted += OnCast;
    }

    void Unhook()
    {
        if (_playerHealth != null) { _playerHealth.Damaged -= OnPlayerDamaged; _playerHealth.Died -= OnPlayerDied; _playerHealth.Revived -= OnPlayerRevived; }
        if (_bar != null) _bar.Casted -= OnCast;
        foreach (var s in _all)
        {
            if (s.ai == null) continue;
            s.ai.StateChanged -= OnState;
            s.ai.Swung -= OnSwung;
            s.ai.DoorPushed -= OnDoor;
            s.ai.Health.Damaged -= OnMonsterDamaged;
        }
        _player = null;
    }

    // ------------------------------------------------------------------ jugador

    string Where(Vector3 p)
    {
        int m = _builder.ModuleIndexAt(p);
        return m < 0 ? "fuera del mapa" : $"módulo {m}";
    }

    float PlayerDist(Vector3 p) => _player != null ? Vector3.Distance(p, _player.position) : -1f;

    static string Src(DamageInfo d) => d.source != null ? d.source.name : "-";

    void OnPlayerDamaged(Health h, DamageInfo d)
    {
        _playerDamage += d.amount;
        if (d.type != DamageType.Fire) { _lastHit = $"{d.type} de {Src(d)} ({d.amount:0})"; _lastHitAt = Time.time; }
        string key = $"{d.type} ({Src(d)})";
        _damageBy.TryGetValue(key, out float sum);
        _damageBy[key] = sum + d.amount;
        if (d.source != null)
        {
            var mon = d.source.GetComponentInParent<MonsterAI>();
            if (mon != null && _mons.TryGetValue(mon, out var s)) { s.damageDealt += d.amount; s.chaseDamage += d.amount; }
        }
        // El fuego llega cada medio segundo: solo se escribe si es más de un poco.
        if (d.type != DamageType.Fire || d.amount >= 5f)
            PlaytestLog.Write("JUGADOR", $"Daño {d.amount:0.#} de {d.type} ({Src(d)}). Vida {h.Current:0}/{h.max:0}. En {Where(_player.position)}.");
    }

    void OnPlayerDied(Health h, DamageInfo d)
    {
        _deaths++;
        string near = "";
        foreach (var s in _all)
            if (s.ai != null && s.ai.Current != MonsterAI.State.Dead)
                near += $" {s.label} a {PlayerDist(s.ai.transform.position):0} m ({s.ai.Current});";
        PlaytestLog.Write("JUGADOR", $"MUERE por {d.type} de {Src(d)} ({d.amount:0.#}) en {Where(_player.position)}, a los {Time.time - _runStart:0} s de la expedición." +
                                       (d.type == DamageType.Fire && _lastHit != null ? $" Antes, el último golpe: {_lastHit} hace {Time.time - _lastHitAt:0.0} s." : "") +
                                       $" Monstruos:{near}");
    }

    void OnPlayerRevived(Health h) => PlaytestLog.Write("JUGADOR", "Revive.");

    void OnCast(SpellBar bar, Spell s) =>
        PlaytestLog.Write(s is PotionSpell ? "POCIÓN" : "PERGAMINO", $"Usa {s.displayName}{(bar.Burning ? ", quemado con la antorcha" : bar.OtherFire != null ? $", quemado en {bar.OtherFire.name}" : "")} (le quedan {bar.Total(s)}) en {Where(_player.position)}.");

    // ------------------------------------------------------------------ monstruos

    void Track()
    {
        foreach (var ai in MonsterAI.All)
        {
            if (ai == null || _mons.ContainsKey(ai)) continue;
            var s = new MonStat { ai = ai, prev = ai.Current, lastPos = ai.transform.position, label = $"{ai.name.Replace("PG_", "")}(mapa {_runs})" };
            _mons[ai] = s;
            _all.Add(s);
            ai.StateChanged += OnState;
            ai.Swung += OnSwung;
            ai.DoorPushed += OnDoor;
            ai.Health.Damaged += OnMonsterDamaged;
            PlaytestLog.Write("MONSTRUO", $"{s.label} aparece en {Where(ai.transform.position)}, a {PlayerDist(ai.transform.position):0} m del jugador. " +
                                          $"Vida {ai.Health.max:0}, vista {ai.visionRange} m/{ai.visionAngle}°, oído {ai.hearingRadius} m, persecución {ai.chaseSpeed * MonsterAI.SpeedScale:0.0} m/s.");
        }
    }

    static bool Chasing(MonsterAI.State s) => s == MonsterAI.State.Chase || s == MonsterAI.State.Attack;

    void OnState(MonsterAI ai, MonsterAI.State st)
    {
        if (!_mons.TryGetValue(ai, out var s)) return;
        var prev = s.prev;
        s.prev = st;
        float d = PlayerDist(ai.transform.position);
        // Golpe → persecución y vuelta: solo se escribe el inicio del golpe (con OnSwung basta).
        if (!(prev == MonsterAI.State.Attack && st == MonsterAI.State.Chase))
            PlaytestLog.Write("MONSTRUO", $"{s.label} {prev} → {st}: {ai.Reason}. Jugador a {d:0.0} m. {Where(ai.transform.position)}.");
        if (!Chasing(prev) && Chasing(st))
        {
            s.chases++;
            s.chaseStart = Time.time;
            s.chaseHits = 0;
            s.chaseDamage = 0f;
            if (s.firstSeen < 0f)
            {
                s.firstSeen = Time.time;
                PlaytestLog.Write("PERSECUCIÓN", $"{s.label} encuentra al jugador por primera vez a los {Time.time - _runStart:0} s de la expedición ({ai.Reason}).");
            }
        }
        else if (Chasing(prev) && !Chasing(st) && s.chaseStart >= 0f)
        {
            float dur = Time.time - s.chaseStart;
            s.chaseTotal += dur;
            s.chaseStart = -1f;
            PlaytestLog.Write("PERSECUCIÓN", $"{s.label} termina una persecución de {dur:0.0} s: {s.chaseHits} golpe(s), {s.chaseDamage:0} de daño al jugador. " +
                                             $"Cómo acaba: {ai.Reason}. Jugador a {d:0.0} m.");
        }
    }

    void OnSwung(MonsterAI ai, int hits)
    {
        if (!_mons.TryGetValue(ai, out var s)) return;
        if (hits > 0) { s.hits++; s.chaseHits++; } else s.misses++;
        PlaytestLog.Write("MONSTRUO", $"{s.label} golpea: {(hits > 0 ? "ACIERTA (" + hits + ")" : "falla")}. Jugador a {PlayerDist(ai.transform.position):0.0} m.");
    }

    void OnDoor(MonsterAI ai, SwingDoor door)
    {
        if (!_mons.TryGetValue(ai, out var s)) return;
        s.doors++;
        PlaytestLog.Write("MONSTRUO", $"{s.label} empuja la puerta {door.name} ({ai.Current}).");
    }

    void OnMonsterDamaged(Health h, DamageInfo d)
    {
        var ai = h.GetComponent<MonsterAI>();
        if (ai == null || !_mons.TryGetValue(ai, out var s)) return;
        s.damageTaken += d.amount;
        // Fuego (cada 0,5 s) y rayo (cada 0,1 s): se suman y se escriben como mucho cada 2 s.
        if ((d.type == DamageType.Fire || d.type == DamageType.Magic) && !h.IsDead)
        {
            s.fireAcc += d.amount;
            if (Time.time < s.fireLogAt) return;
            s.fireLogAt = Time.time + 2f;
            PlaytestLog.Write("MONSTRUO", $"{s.label} recibe {s.fireAcc:0.#} de {d.type} en los últimos 2 s ({Src(d)}). Vida {h.Current:0}/{h.max:0}. Estado {ai.Current}.");
            s.fireAcc = 0f;
            return;
        }
            PlaytestLog.Write("MONSTRUO", $"{s.label} recibe {d.amount:0.#} de {d.type} ({Src(d)}). Vida {h.Current:0}/{h.max:0}{(h.IsDead ? " — MUERTO" : "")}.");
    }

    void CheckStuck(MonStat s, float dt)
    {
        var ai = s.ai;
        var agent = ai.Agent;
        var pos = ai.transform.position;
        float moved = Vector3.Distance(pos, s.lastPos);
        s.lastPos = pos;
        bool wants = !ai.Held && !ai.Frozen && ai.Current != MonsterAI.State.Attack && ai.Current != MonsterAI.State.Dead && agent.enabled && agent.isOnNavMesh && !agent.isStopped &&
                     agent.hasPath && !agent.pathPending && agent.remainingDistance > agent.stoppingDistance + 0.6f;
        if (wants && moved < 0.15f)
        {
            s.stuckTime += dt;
            if (s.stuckTime >= stuckSeconds && !s.stuckLogged)
            {
                s.stuckLogged = true;
                s.stucks++;
                PlaytestLog.Write("ATASCO", $"{s.label} no avanza en {s.stuckTime:0} s ({ai.Current}) en {pos:F1} ({Where(pos)}). Destino {ai.Goal:F1} a {agent.remainingDistance:0.0} m, " +
                                            $"ruta {agent.pathStatus}, vel. {agent.velocity.magnitude:0.00}. Jugador a {PlayerDist(pos):0.0} m.");
            }
        }
        else
        {
            if (s.stuckLogged) PlaytestLog.Write("ATASCO", $"{s.label} vuelve a moverse tras {s.stuckTime:0} s.");
            s.stuckTime = 0f;
            s.stuckLogged = false;
        }
    }

    float PathDist(Vector3 from, Vector3 to)
    {
        var path = new NavMeshPath();
        if (!NavMesh.SamplePosition(to, out var hit, 2f, NavMesh.AllAreas)) return -1f;
        if (!NavMesh.CalculatePath(from, hit.position, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete) return -1f;
        float d = 0f;
        for (int i = 1; i < path.corners.Length; i++) d += Vector3.Distance(path.corners[i - 1], path.corners[i]);
        return d;
    }

    // ------------------------------------------------------------------ cada frame

    void Update()
    {
        if (!Application.isPlaying) return;
        float dt = Time.unscaledDeltaTime;
        _now = Time.time;
        _frames++;
        _frameTime += dt;
        _worstFrame = Mathf.Max(_worstFrame, dt);
        // Picos: un frame de más de 0,25 s se apunta al momento, con lo que había (para saber qué lo causa).
        if (dt > 0.25f && Time.time > 3f)
        {
            int awake = 0, bodies = 0;
            foreach (var rb in FindObjectsByType<Rigidbody>(FindObjectsSortMode.None)) { if (rb.isKinematic) continue; bodies++; if (!rb.IsSleeping()) awake++; }
            PlaytestLog.Write("PICO", $"Frame de {dt * 1000f:0} ms · físicas despiertas {awake}/{bodies} · fuegos {Flammable.All.FindAll(f => f != null && f.IsBurning).Count} · " +
                                      $"{(_player != null ? Where(_player.position) : "-")}.");
        }
        Track();

        _check -= Time.deltaTime;
        if (_check <= 0f)
        {
            _check = 0.5f;
            foreach (var s in _all) if (s.ai != null && s.ai.Current != MonsterAI.State.Dead) CheckStuck(s, 0.5f);
            if (_player != null)
            {
                int m = _builder.ModuleIndexAt(_player.position);
                if (m != _room && m >= 0)
                {
                    string kind = "";
                    var l = _builder.CurrentLayout;
                    if (l != null && m < l.modules.Count && _builder.Shapes != null) kind = _builder.Shapes[l.modules[m].def].def.name.Replace("MD_", "");
                    PlaytestLog.Write("SALA", $"Entra en el módulo {m} ({kind})" + (_room >= 0 ? $"; {Time.time - _roomSince:0} s en el {_room}." : "."));
                    _room = m;
                    _roomSince = Time.time;
                }
            }
        }

        _snap -= Time.deltaTime;
        if (_snap <= 0f)
        {
            _snap = snapshotInterval;
            foreach (var s in _all)
            {
                var ai = s.ai;
                if (ai == null || ai.Current == MonsterAI.State.Dead) continue;
                var pos = ai.transform.position;
                float path = _player != null ? PathDist(pos, _player.position) : -1f;
                PlaytestLog.Write("FOTO", $"{s.label} {ai.Current} {pos:F1} {Where(pos)} vida {ai.Health.Current:0} · jugador {PlayerDist(pos):0.0} m recto / " +
                                          $"{(path < 0 ? "sin ruta" : path.ToString("0.0") + " m andando")} · le ve {(ai.SeesTarget ? "sí" : "no")} · vel {ai.Velocity.magnitude:0.0}");
            }
        }

        _perf -= Time.deltaTime;
        if (_perf <= 0f)
        {
            _perf = perfInterval;
            if (_frames > 0 && Time.time > 1f)
            {
                int lights = 0, shadowed = 0;
                foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
                {
                    if (!l.isActiveAndEnabled || l.intensity <= 0.01f) continue;
                    lights++;
                    if (l.shadows != LightShadows.None) shadowed++;
                }
                int awake = 0;
                foreach (var rb in FindObjectsByType<Rigidbody>(FindObjectsSortMode.None)) if (!rb.isKinematic && !rb.IsSleeping()) awake++;
                bool lit = _hand != null && _hand.Current != null && _hand.IsHolding && _hand.Current.IsLit;
                PlaytestLog.Write("RENDIMIENTO", $"{_frames / Mathf.Max(0.001f, _frameTime):0} FPS de media, mínimo {1f / Mathf.Max(0.0001f, _worstFrame):0} · luces {lights} ({shadowed} con sombra) · " +
                                                 $"módulos visibles {(_culling != null ? _culling.VisibleCount.ToString() : "-")} · físicas despiertas {awake} · fuegos {Flammable.All.FindAll(f => f != null && f.IsBurning).Count} · antorcha en mano {(lit ? "encendida" : "apagada/no")}" +
                                                 (_playerHealth != null ? $" · vida {_playerHealth.Current:0}" : ""));
            }
            _frames = 0;
            _frameTime = 0f;
            _worstFrame = 0f;
        }
    }

    // Al salir de Play o cambiar de ventana el editor se para unos segundos: se apunta para no confundirlo con un pico del juego.
    void OnApplicationFocus(bool focus)
    {
        if (Application.isPlaying && Time.time > 1f) PlaytestLog.Write("FOCO", focus ? "Vuelve a la ventana del juego." : "La ventana del juego pierde el foco (los picos de aquí son del editor).");
    }

    void Summary()
    {
        var ev = GetComponent<EventsLogger>();
        if (ev != null) ev.Summary();
        PlaytestLog.Write("RESUMEN", $"{_now / 60f:0.0} min de juego · {_runs} mapa(s) · {_deaths} muerte(s) · daño recibido {_playerDamage:0}.");
        foreach (var kv in _damageBy) PlaytestLog.Write("RESUMEN", $"  daño al jugador por {kv.Key}: {kv.Value:0}");
        foreach (var s in _all)
            PlaytestLog.Write("RESUMEN", $"  {s.label}: {s.chases} persecución(es), {s.chaseTotal:0} s persiguiendo, golpes {s.hits} aciertos / {s.misses} fallos, " +
                                         $"daño hecho {s.damageDealt:0}, recibido {s.damageTaken:0}, atascos {s.stucks}, puertas {s.doors}" +
                                         (s.ai != null && s.ai.GetComponent<CinderTraits>() != null ? $", fuegos prendidos {s.ai.GetComponent<CinderTraits>().Ignited}" : ""));
        PlaytestLog.Close();
    }
}
