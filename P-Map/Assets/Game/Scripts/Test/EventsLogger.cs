using System.Collections.Generic;
using System.IO;
using ProcGen;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;

/// <summary>
/// TESTEO (2026-12-22, petición: "añade logs para cuando haga el test, puedas rectificar y pulir cosas"): apunta en
/// <see cref="PlaytestLog"/> lo necesario para ajustar los eventos de la mazmorra. Lo añade <see cref="DungeonEvents"/>.
/// - ERROR: cualquier excepción o error de Unity, con su traza (los repetidos se cuentan).
/// - AJUSTES: los valores con los que se juega (para comparar partidas si se cambian).
/// - EVENTOS: qué hay en cada sala especial, y el recorrido del objeto a la salida (metros y segundos previstos).
/// - TRAMPA: si pasa cerca y no entra, estado cada 3 s, cuándo tiene la piedra a la vista y cuándo la pulsa, daño y desenlace.
/// - GAS: cada entrada con fuego (cuánto aguanta, si chisporrotea, si sale a tiempo) y las explosiones (causa y daño).
/// - MARCA: F4 apunta el momento con todo su contexto y guarda una captura (Playtest/..._marca_NN.png).
/// - EXPEDICIÓN: resumen de cada una al terminar (resultado, tiempos, objeto, salas, luz, sustos).
/// </summary>
[RequireComponent(typeof(MapBuilder))]
public class EventsLogger : MonoBehaviour, IGeneratedOrder
{
    /// <summary>Tras DungeonEvents (75): ya está todo puesto.</summary>
    public int GeneratedOrder => 80;

    public float trapStatusEvery = 3f;
    [Tooltip("A esta distancia de una puerta de una sala trampa sin entrar cuenta como 'pasa cerca'.")]
    public float nearDoor = 5f;

    class TrapStat
    {
        public TrapRoom trap;
        public TrapRoom.Phase prev;
        public bool near, died;
        public int passes;
        public float nearSince, triggeredAt = -1f, escapedAt = -1f, seenAt = -1f, hpIn, damage, nextStatus;
    }

    class GasStat
    {
        public GasRoom gas;
        public bool inside, spent;
        public float since, max, min;
        public int entries, sputters;
    }

    MapBuilder _builder;
    DungeonEvents _events;
    Expedition _exp;
    Transform _player;
    Health _hp;
    FirstPersonController _fpc;
    HandTorch _hand;
    PhysicsGrabber _grabber;
    readonly List<TrapStat> _traps = new List<TrapStat>();
    readonly List<GasStat> _gases = new List<GasStat>();
    readonly Dictionary<string, int> _errors = new Dictionary<string, int>();
    readonly HashSet<int> _visited = new HashSet<int>();
    class MonFate { public string name; public bool met; public float diedAt = -1f; public string how; }
    readonly Dictionary<MonsterAI, MonFate> _fates = new Dictionary<MonsterAI, MonFate>();

    // Expedición en curso
    int _run, _marks, _gusts, _gustsHit, _gustsTorch, _altarUses, _altarMax;
    bool _open;
    float _start, _dark, _crouched, _ran, _minHp, _firstPick = -1f, _tick, _fps = 60f, _msgUntil;
    float _carryTime, _carryDist;
    float _last;
    int _drops, _bag, _bagItems, _exhausted;
    bool _wasExhausted;
    string _objective, _msg;
    GUIStyle _style;

    void OnEnable()
    {
        _builder = GetComponent<MapBuilder>();
        _events = GetComponent<DungeonEvents>();
        _exp = GetComponent<Expedition>();
        _builder.Generated += OnGenerated;
        Application.logMessageReceived += OnUnityLog;
        WindGust.Finished += OnGust;
        DoorDraft.Finished += OnDraft;
        LootChest.Opened += OnChest;
        SearchSpot.Opened += OnSpot;
        Furniture.Broken += OnCrate;
        KeyItem.Taken += OnKeyTaken;
        MonsterAI.Detected += OnDetected;
        MonsterAI.Lost += OnLost;
        MonsterAI.Inspected += OnInspected;
        SealedDoor.Opened += OnSealed;
    }

    void OnDisable()
    {
        if (_builder != null) _builder.Generated -= OnGenerated;
        Application.logMessageReceived -= OnUnityLog;
        WindGust.Finished -= OnGust;
        DoorDraft.Finished -= OnDraft;
        LootChest.Opened -= OnChest;
        SearchSpot.Opened -= OnSpot;
        Furniture.Broken -= OnCrate;
        KeyItem.Taken -= OnKeyTaken;
        MonsterAI.Detected -= OnDetected;
        MonsterAI.Lost -= OnLost;
        MonsterAI.Inspected -= OnInspected;
        SealedDoor.Opened -= OnSealed;
        if (_hp != null) _hp.Damaged -= OnDamaged;
        _hp = null;
    }

    // ------------------------------------------------------------------ registrar muebles

    int _searched, _found;
    void OnChest(LootChest c, GameObject item) => Searched("un cofre", item);
    void OnSpot(SearchSpot s, GameObject item) => Searched("un " + s.label, item);
    void OnCrate(Furniture f, GameObject item) => Searched("una caja", item);

    string _sealedLog = "";
    float _keyAt = -1f, _nearFalse;
    int _knocks, _deaths;
    void OnKeyTaken() { if (_keyAt < 0f) _keyAt = Time.time - _start; }
    void OnSealed(SealedDoor d, string how) => _sealedLog += $" {(d.mode == SealedDoor.Mode.Key ? "llave" : "secreta")} a los {Time.time - _start:0} s con {how};";
    // ---- ocultación (2026-12-22)
    PlayerVisibility _vis;
    bool _wasHidden;
    float _hideAt, _hideTotal, _hideNear, _hideMax;
    string _hideWhere, _hideWho;
    int _hides, _hidesClose, _hidesFound, _lost, _inspections, _bySight, _byNear, _bySearch, _suspicions;
    readonly HashSet<MonsterAI> _suspecting = new HashSet<MonsterAI>();

    void OnDetected(MonsterAI m, string how)
    {
        if (how == "registro") _bySearch++; else if (how == "vista") _bySight++; else _byNear++;
        if (_wasHidden) { _hidesFound++; PlaytestLog.Write("OCULTACIÓN", $"{m.name} le DESCUBRE escondido en {_hideWhere} por {how}, tras {Time.time - _hideAt:0.0} s."); }
    }

    void OnLost(MonsterAI m)
    {
        _lost++;
        PlaytestLog.Write("OCULTACIÓN", $"{m.name} deja de buscar. Jugador a {(_player != null ? Vector3.Distance(m.transform.position, _player.position) : -1f):0.0} m, {(_vis != null ? _vis.State.ToString() : "?")}.");
    }

    void OnInspected(MonsterAI m, HidingSpot s, bool found)
    {
        _inspections++;
        PlaytestLog.Write("OCULTACIÓN", $"{m.name} mira en {s.label}: {(found ? "ESTÁ AHÍ" : "nadie")}. Jugador a {(_player != null ? Vector3.Distance(s.transform.position, _player.position) : -1f):0.0} m del escondite.");
    }

    void StepHiding()
    {
        if (_vis == null) _vis = PlayerVisibility.Of(_player);
        if (_vis == null) return;
        foreach (var m in MonsterAI.All)
            if (m != null) { if (m.Current == MonsterAI.State.Suspicious) { if (_suspecting.Add(m)) _suspicions++; } else _suspecting.Remove(m); }
        bool hidden = _vis.State == PlayerVisibility.Stance.Hidden;
        if (hidden && !_wasHidden)
        {
            _hides++;
            _hideAt = Time.time;
            _hideWhere = _vis.Spot.label;
            _hideNear = 99f;
            _hideMax = 0f;
            _hideWho = "";
            int hunting = 0;
            foreach (var m in MonsterAI.All) if (m != null && m.Hunting) hunting++;
            PlaytestLog.Write("OCULTACIÓN", $"Se esconde en {_hideWhere}, luz {_vis.Light:0.0}{(_vis.Glowing ? " (antorcha encendida)" : "")}{(hunting > 0 ? $", con {hunting} persiguiéndole" : "")}.");
        }
        if (hidden)
        {
            _hideTotal += 0.1f;
            foreach (var m in MonsterAI.All)
            {
                if (m == null || m.Current == MonsterAI.State.Dead || Mathf.Abs(m.transform.position.y - _player.position.y) > 2.5f) continue;
                float d = RoomArea.Flat(m.transform.position - _player.position).magnitude;
                if (d < _hideNear) { _hideNear = d; _hideWho = m.name; }
                if (!m.Hunting) _hideMax = Mathf.Max(_hideMax, m.DetectionOf(_fpc));
            }
        }
        else if (_wasHidden)
        {
            if (_hideNear < 5f) _hidesClose++;
            PlaytestLog.Write("OCULTACIÓN", $"Sale de {_hideWhere} a los {Time.time - _hideAt:0.0} s. " + (_hideNear < 30f ? $"El más cercano, {_hideWho} a {_hideNear:0.0} m; detección máxima {_hideMax * 100f:0} %." : "Ningún monstruo cerca."));
        }
        _wasHidden = hidden;
    }

    void OnKnocked(FirstPersonController f)
    {
        _knocks++;
        PlaytestLog.Write("JUGADOR", $"Cae al suelo por un golpe ({_knocks}.ª vez).");
    }

    void Searched(string what, GameObject item)
    {
        _searched++;
        if (item != null) _found++;
        PlaytestLog.Write("REGISTRO", $"Abre {what}: {(item != null ? item.name.Replace("PG_Loot_", "").Replace("PG_", "") : "vacío")}. Van {_searched}, {_found} con algo, a los {Time.time - _start:0} s.");
    }

    // ------------------------------------------------------------------ errores

    void OnUnityLog(string text, string stack, LogType type)
    {
        if (type == LogType.Log || type == LogType.Warning) return;
        string key = text.Length > 160 ? text.Substring(0, 160) : text;
        _errors.TryGetValue(key, out int n);
        _errors[key] = n + 1;
        if (n >= 2) return;   // los repetidos, solo en el resumen
        var lines = (stack ?? "").Split('\n');
        string trace = "";
        for (int i = 0, k = 0; i < lines.Length && k < 6; i++)
            if (lines[i].Trim().Length > 0) { trace += "\n                         " + lines[i].Trim(); k++; }
        PlaytestLog.Write("ERROR", $"{type}: {text.Trim()}{trace}");
    }

    // ------------------------------------------------------------------ mapa nuevo

    void OnGenerated(MapBuilder b)
    {
        if (!Application.isPlaying) return;
        CloseRun("abandonada (mapa nuevo)");
        Hook(b.player);
        _run++;
        _open = true;
        _start = _last = Time.time;
        _nearFalse = 0f;
        _deaths = 0;
        _dark = _crouched = _ran = 0f;
        _exhausted = 0;
        _minHp = _hp != null ? _hp.Current : 0f;
        _firstPick = -1f;
        _gusts = _gustsHit = _gustsTorch = 0;
        _carryTime = _carryDist = 0f;
        _drops = _bag = _bagItems = 0;
        _searched = _found = _knocks = 0;
        _hides = _hidesClose = _hidesFound = _lost = _inspections = _bySight = _byNear = _bySearch = _suspicions = 0;
        _hideTotal = 0f;
        _wasHidden = false;
        _vis = null;
        _suspecting.Clear();
        _sealedLog = "";
        _keyAt = -1f;
        _visited.Clear();
        _traps.Clear();
        _gases.Clear();
        _fates.Clear();
        _altarMax = 0;
        _objective = null;
        if (_run == 1) Settings();

        foreach (var t in _events.Traps)
        {
            _traps.Add(new TrapStat { trap = t, prev = t.Current });
            var bp = t.Button != null ? t.Button.transform.position : Vector3.zero;
            PlaytestLog.Write("EVENTOS", $"Sala trampa {t.kind} en el módulo {t.Room.module}: {Size(t.Room)}, {t.Room.doors.Count} puerta(s), " +
                                         (t.Button != null ? $"piedra a {bp.y - t.Room.floorY:0.0} m de alto en {bp:F1}, a {RoomArea.Flat(bp - t.Room.Center).magnitude:0.0} m del centro. " : $"{t.JarsLeft} cántaros de agua. ") +
                                         From(t.Room.Center));
        }
        foreach (var g in _events.Gases)
        {
            _gases.Add(new GasStat { gas = g });
            PlaytestLog.Write("EVENTOS", $"Sala con gas en el módulo {g.Room.module}: {Size(g.Room)}. {From(g.Room.Center)}");
        }
        if (_events.AltarPlaced != null)
        {
            _altarMax = _altarUses = _events.AltarPlaced.uses;
            PlaytestLog.Write("EVENTOS", $"Altar en el módulo {b.ModuleIndexAt(_events.AltarPlaced.transform.position)}. {From(_events.AltarPlaced.transform.position)}");
        }
        foreach (var why in _events.Skipped) PlaytestLog.Write("EVENTOS", "Descartado: " + why);

        var obj = _exp != null ? _exp.Objective : null;
        if (obj != null)
        {
            _objective = obj.displayName;
            float path = _exp.Exit != null ? PathDist(obj.transform.position, _exp.Exit.transform.position) : -1f;
            float v = _fpc != null ? _fpc.walkSpeed * obj.carrySpeed : 0f;
            PlaytestLog.Write("EVENTOS", $"Objetivo {obj.displayName} en el módulo {b.ModuleIndexAt(obj.transform.position)}: vuelta a la salida " +
                                         (path < 0f ? "SIN RUTA por el NavMesh" : $"{path:0} m andando, ~{path / Mathf.Max(0.1f, v):0} s con él en brazos ({v:0.0} m/s)") + ".");
        }
    }

    void Settings()
    {
        PlaytestLog.Write("AJUSTES", $"Salas: {_events.trapRooms.x}-{_events.trapRooms.y} trampa (separadas ≥ {_events.dangerSpacing} módulos), {_events.gasRooms} gas, altar {_events.altar}, biblioteca {_events.library} ({_events.libraryScrolls} pergaminos), " +
                                     $"≥ {_events.minHops} saltos. {DoorDraft.All.Count} puerta(s) con corriente al abrirlas, {_events.Vents.Count} respiradero(s).");
        if (_events.Traps.Count > 0)
        {
            var t = _events.Traps[0];
            PlaytestLog.Write("AJUSTES", $"Trampas: inundación {t.floodHeight} m en {t.floodTime:0} s (ahoga {t.drownDps}/s) · pinchos {t.spikeSpeed} m/s ({t.spikeDamage} de daño) · mecha {t.fuseTime:0} s, aceite cada {t.oilEvery} s.");
        }
        if (_events.Gases.Count > 0)
        {
            var g = _events.Gases[0];
            PlaytestLog.Write("AJUSTES", $"Gas: se nota desde medio camino a la siguiente sala (hasta {g.Outer:0.0} m de la puerta), explota con fuego dentro, daño {g.damage}; se desactiva con la válvula.");
        }
        if (_fpc != null) PlaytestLog.Write("AJUSTES", $"Jugador: anda a {_fpc.walkSpeed} m/s, corre a {_fpc.runSpeed} (stamina {_fpc.maxStamina:0}: {_fpc.maxStamina / _fpc.runCost:0.0} s seguidos, recupera de {_fpc.regenEmpty}/s vacía a {_fpc.regenFull}/s llena, tras {_fpc.regenDelay} s), vida {(_hp != null ? _hp.max : 0f):0}.");
    }

    void Hook(Transform p)
    {
        if (p == _player && _hp != null) return;
        if (_hp != null) _hp.Damaged -= OnDamaged;
        _player = p;
        if (p == null) { _hp = null; _fpc = null; return; }
        _hp = p.GetComponent<Health>();
        _fpc = p.GetComponent<FirstPersonController>();
        _hand = p.GetComponentInChildren<HandTorch>(true);
        _grabber = p.GetComponentInChildren<PhysicsGrabber>(true);
        if (_hp != null) _hp.Damaged += OnDamaged;
        if (_fpc != null) { _fpc.KnockedDown -= OnKnocked; _fpc.KnockedDown += OnKnocked; }
    }

    static string Size(RoomArea r) => $"{r.bounds.size.x:0.#}×{r.bounds.size.z:0.#} m";

    string From(Vector3 p)
    {
        if (_exp == null || _exp.Exit == null) return "";
        float d = PathDist(_exp.Exit.transform.position, p);
        return d < 0f ? "Sin ruta andando desde el inicio." : $"A {d:0} m andando desde el inicio.";
    }

    static float PathDist(Vector3 from, Vector3 to)
    {
        if (!NavMesh.SamplePosition(from, out var a, 2.5f, NavMesh.AllAreas) || !NavMesh.SamplePosition(to, out var c, 2.5f, NavMesh.AllAreas)) return -1f;
        var path = new NavMeshPath();
        if (!NavMesh.CalculatePath(a.position, c.position, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete) return -1f;
        float d = 0f;
        for (int i = 1; i < path.corners.Length; i++) d += Vector3.Distance(path.corners[i - 1], path.corners[i]);
        return d;
    }

    // ------------------------------------------------------------------ durante la partida

    void OnDamaged(Health h, DamageInfo d)
    {
        _minHp = Mathf.Min(_minHp, h.Current);
        foreach (var s in _traps)
            if (s.trap != null && s.triggeredAt >= 0f && s.trap.Room.Contains(h.transform.position)) s.damage += d.amount;
        foreach (var s in _gases)
            if (s.gas != null && d.source == s.gas.gameObject)
                PlaytestLog.Write("GAS", $"La explosión hace {d.amount:0} al jugador, a {RoomArea.Flat(h.transform.position - s.gas.Room.Center).magnitude:0.0} m del centro. Vida {h.Current:0}/{h.max:0}.");
    }

    void OnDraft(bool hit, bool torch)
    {
        _gusts++;
        if (hit) _gustsHit++;
        if (torch) _gustsTorch++;
    }

    void OnGust(WindGust g)
    {
        _gusts++;
        if (g.PlayerHit) _gustsHit++;
        if (g.TorchLost) _gustsTorch++;
    }

    void Update()
    {
        if (!Application.isPlaying) return;
        _fps = Mathf.Lerp(_fps, 1f / Mathf.Max(0.0001f, Time.unscaledDeltaTime), 0.05f);
        if (Keyboard.current != null && Keyboard.current.f4Key.wasPressedThisFrame) Mark();
        if (!_open || _player == null) return;
        float dt = Time.deltaTime;
        _last = Time.time;
        if (_hp == null || !_hp.IsDead)
        {
            if (_hand == null || !_hand.IsHolding || !_hand.Current.IsLit) _dark += dt;
            if (_fpc != null && _fpc.IsCrouching) _crouched += dt;
            if (_fpc != null && _fpc.IsRunning) _ran += dt;
            if (_fpc != null && _fpc.OutOfStamina && !_wasExhausted) _exhausted++;
            _wasExhausted = _fpc != null && _fpc.OutOfStamina;
        }
        _tick -= dt;
        if (_tick > 0f) return;
        _tick = 0.1f;

        int m = _builder.ModuleIndexAt(_player.position);
        if (m >= 0) _visited.Add(m);
        foreach (var a in MonsterAI.All)
        {
            if (a == null) continue;
            if (!_fates.TryGetValue(a, out var fate)) _fates[a] = fate = new MonFate { name = a.name.Replace("PG_", "") };
            if (a.Hunting) fate.met = true;
            if (a.Current == MonsterAI.State.Dead && fate.diedAt < 0f) { fate.diedAt = Time.time - _start; fate.how = a.Reason; }
        }
        foreach (var d in SealedDoor.All)
            if (d != null && d.mode == SealedDoor.Mode.Secret && !d.IsOpen && (d.DoorPos - _player.position).sqrMagnitude < 16f)
            {
                if (_nearFalse <= 0f) PlaytestLog.Write("SELLADA", $"Pasa a menos de 4 m de la pared falsa del módulo {d.module}.");
                _nearFalse += 0.1f;
                break;
            }
        StepHiding();
        foreach (var s in _traps) if (s.trap != null) StepTrap(s);
        foreach (var s in _gases) if (s.gas != null) StepGas(s);
        if (_events.AltarPlaced != null) _altarUses = _events.AltarPlaced.uses;
        if (_exp == null) return;
        var obj = _exp.Objective;
        if (obj != null)
        {
            if (obj.IsCarried && _firstPick < 0f) _firstPick = Time.time - _start;
            _carryTime = obj.CarryTime;
            _carryDist = obj.CarryDistance;
            _drops = obj.Drops;
        }
        if (_exp.Ended) CloseRun(_hp != null && _hp.IsDead ? "MUERTE" : _exp.QuestDone ? "ENCARGO COMPLETADO" : "retirada sin el objeto");
        else { _deaths = _exp.Deaths; _bag = _exp.BagValue; _bagItems = _exp.BagCount; }
    }

    void StepTrap(TrapStat s)
    {
        var t = s.trap;
        var p = _player.position;
        float hp = _hp != null ? _hp.Current : 0f;
        if (t.Current == TrapRoom.Phase.Armed)
        {
            // ¿Pasa por la puerta y no entra? Dice si las pistas se notan demasiado (o si nadie pasa por ahí).
            bool near = Mathf.Abs(p.y - t.Room.floorY) < 2.5f && t.Room.DistanceToDoor(p) < nearDoor;
            if (near && !s.near) s.nearSince = Time.time;
            else if (!near && s.near)
            {
                s.passes++;
                PlaytestLog.Write("TRAMPA", $"Pasa junto a la sala trampa {t.kind} ({t.Room.module}) {Time.time - s.nearSince:0} s y NO entra ({s.passes}.ª vez). Clac clac que han sonado: {t.Clacks}.");
            }
            s.near = near;
        }
        if (s.prev != t.Current)
        {
            if (t.Current == TrapRoom.Phase.Active)
            {
                s.triggeredAt = Time.time;
                s.hpIn = hp;
                s.nextStatus = Time.time + trapStatusEvery;
                PlaytestLog.Write("TRAMPA", $"Cae en la sala {t.kind} con {hp:0} de vida, tras {(s.near ? Time.time - s.nearSince : 0f):0} s cerca y {s.passes} pase(s) sin entrar. " +
                                            $"{StoneAt(t, p)}Clac clac que han sonado: {t.Clacks}.");
            }
            else if (t.Current == TrapRoom.Phase.Escaped && s.triggeredAt >= 0f)
            {
                s.escapedAt = Time.time - s.triggeredAt;
                PlaytestLog.Write("TRAMPA", $"SALE de la sala {t.kind} a los {s.escapedAt:0.0} s ({t.OpenedBy})" + (t.Button == null ? "" : s.seenAt >= 0f ? $" (tuvo la piedra a la vista a los {s.seenAt:0.0} s)" : " (la piedra no llegó a estar en el centro de la vista antes)") +
                                            $". Daño dentro {s.damage:0}, vida {s.hpIn:0} → {hp:0}. {t.Status(p)}");
            }
            s.prev = t.Current;
        }
        if (s.died && _hp != null && !_hp.IsDead) s.died = false;   // Intro: sigue dentro
        if (t.Current != TrapRoom.Phase.Active || s.died) return;
        if (_hp != null && _hp.IsDead)
        {
            s.died = true;
            PlaytestLog.Write("TRAMPA", $"MUERE en la sala {t.kind} a los {Time.time - s.triggeredAt:0.0} s sin salir" + (t.Button == null ? "" : s.seenAt >= 0f ? $"; tuvo la piedra a la vista a los {s.seenAt:0.0} s y no la pulsó" : "; nunca tuvo la piedra a la vista") + $". {t.Status(p)}");
            return;
        }
        var cam = Camera.main;
        if (s.seenAt < 0f && cam != null && t.Button != null)
        {
            var eye = cam.transform.position;
            var to = t.Button.transform.position - eye;
            if (to.magnitude < 8f && Vector3.Angle(cam.transform.forward, to) < 8f &&
                Interactor.Nearest(eye, to.normalized, to.magnitude + 0.2f, _player, out var hit) && hit.collider.GetComponentInParent<TrapButton>() == t.Button)
            {
                s.seenAt = Time.time - s.triggeredAt;
                PlaytestLog.Write("TRAMPA", $"Tiene la piedra a la vista a los {s.seenAt:0.0} s, a {to.magnitude:0.0} m.");
            }
        }
        if (Time.time >= s.nextStatus)
        {
            s.nextStatus = Time.time + trapStatusEvery;
            PlaytestLog.Write("TRAMPA", $"  {t.kind} +{Time.time - s.triggeredAt:0} s: {t.Status(p)} Vida {hp:0}. {StoneAt(t, p)}" +
                                        $"Antorcha {(TorchLit ? "encendida" : "apagada")}. {_fps:0} FPS.");
        }
    }

    /// <summary>La sala del aceite no tiene piedra: se sale apagando la mecha (los cántaros van en Status).</summary>
    static string StoneAt(TrapRoom t, Vector3 p) => t.Button != null ? $"Piedra a {Vector3.Distance(p, t.Button.transform.position):0.0} m. " : "";

    void StepGas(GasStat s)
    {
        var g = s.gas;
        float d = g.Reach(_player.position + Vector3.up * 0.5f, out float warn);   // metros andando a su puerta; 0 = dentro
        bool inside = d < warn;   // desde donde se nota
        if (inside && !s.inside)
        {
            s.entries++;
            s.since = Time.time;
            s.max = 0f;
            s.min = d;
            PlaytestLog.Write("GAS", $"Se acerca al gas ({g.Room.module}), antorcha {TorchState}{(g.Spent ? ", gas ya gastado" : "")}.");
        }
        if (inside) s.min = Mathf.Min(s.min, d);
        if (g.Spent && !s.spent && g.Disarmed)
        {
            s.spent = true;
            PlaytestLog.Write("GAS", $"Desactivada {Time.time - s.since:0.0} s después de empezar a notarla. Vida {(_hp != null ? _hp.Current : 0f):0}.");
        }
        if (g.Spent && !s.spent)
        {
            s.spent = true;
            PlaytestLog.Write("GAS", $"Explota por {g.Cause}. Jugador a {(float.IsInfinity(d) ? "lejos de la sala" : d <= 0f ? "dentro" : $"{d:0.0} m de la puerta")}" +
                                     (inside ? $", {Time.time - s.since:0.0} s después de empezar a notarlo" : "") + $". Vida {(_hp != null ? _hp.Current : 0f):0}. {_fps:0} FPS.");
        }
        if (inside && TorchLit) s.max = Mathf.Max(s.max, 1f - d / warn);
        if (!inside && s.inside && !s.spent)
        {
            bool sput = s.max >= g.sputterFrom;
            if (sput) s.sputters++;
            PlaytestLog.Write("GAS", $"Se aleja del gas a los {Time.time - s.since:0.0} s. Lo más cerca de la puerta: {(s.min <= 0f ? "entró" : $"{s.min:0.0} m")}. " +
                                     (s.max <= 0f ? "Sin fuego." : sput ? $"La antorcha chisporroteó (hasta el {s.max * 100f:0} %) y se apartó." : "La antorcha solo brilló más."));
        }
        s.inside = inside;
    }

    string TorchState => TorchLit ? "ENCENDIDA" : _hand != null && _hand.Ember ? "tapada" : "apagada";
    bool TorchLit => _hand != null && _hand.IsHolding && _hand.Current.IsLit;

    // ------------------------------------------------------------------ marca (F4)

    /// <summary>"Aquí ha pasado algo": apunta el contexto y guarda una captura.</summary>
    void Mark()
    {
        _marks++;
        string shot = "sin captura";
        PlaytestLog.Write("MARCA", $"───── MARCA {_marks} (F4) ─────");   // abre el archivo si aún no lo está
        if (!string.IsNullOrEmpty(PlaytestLog.FilePath))
        {
            var file = Path.ChangeExtension(PlaytestLog.FilePath, null) + $"_marca_{_marks:00}.png";
            ScreenCapture.CaptureScreenshot(file);
            shot = Path.GetFileName(file);
        }
        _msg = $"Marca {_marks} guardada";
        _msgUntil = Time.unscaledTime + 2f;
        if (_player == null) return;
        var p = _player.position;
        var cam = Camera.main;
        string look = "nada cerca";
        if (cam != null && Interactor.Nearest(cam.transform.position, cam.transform.forward, 30f, _player, out var hit))
            look = $"{PathOf(hit.collider.transform)} a {hit.distance:0.0} m";
        PlaytestLog.Write("MARCA", $"{shot} · {p:F1}, módulo {_builder.ModuleIndexAt(p)} · mira {look} · vida {(_hp != null ? _hp.Current : 0f):0} · antorcha {(TorchLit ? "encendida" : "apagada")} · " +
                                   $"velocidad {(_fpc != null ? RoomArea.Flat(_fpc.Velocity).magnitude : 0f):0.0} m/s · lleva {(_grabber != null && _grabber.Held != null ? _grabber.Held.name : "nada")} · {_fps:0} FPS");
        foreach (var s in _traps) if (s.trap != null && s.trap.Current == TrapRoom.Phase.Active) PlaytestLog.Write("MARCA", $"  trampa {s.trap.kind}: {s.trap.Status(p)}");
        foreach (var s in _gases) if (s.gas != null && s.inside) PlaytestLog.Write("MARCA", $"  gas: cercanía {s.gas.Closeness * 100f:0} %, a {s.gas.Reach(p + Vector3.up * 0.5f, out _):0.0} m de la puerta, gastado {(s.gas.Spent ? "sí" : "no")}");
        foreach (var a in MonsterAI.All)
            if (a != null && (a.transform.position - p).magnitude < 20f)
                PlaytestLog.Write("MARCA", $"  {a.name} {a.Current} a {(a.transform.position - p).magnitude:0.0} m, vida {a.Health.Current:0} ({a.Reason})");
    }

    static string PathOf(Transform t)
    {
        string s = t.name;
        for (int i = 0; i < 3 && t.parent != null; i++) { t = t.parent; s = t.name + "/" + s; }
        return s;
    }

    void OnGUI()
    {
        if (Time.unscaledTime >= _msgUntil) return;
        if (_style == null) _style = new GUIStyle(GUI.skin.label) { fontSize = 16, alignment = TextAnchor.MiddleCenter };
        GUI.Label(new Rect(0f, 60f, Screen.width, 30f), _msg, _style);
    }

    // ------------------------------------------------------------------ resumen

    void CloseRun(string result)
    {
        if (!_open) return;
        _open = false;
        float time = Mathf.Max(0.1f, _last - _start);   // al salir de Play, Time.time ya es 0
        void W(string s) => PlaytestLog.Write("EXPEDICIÓN", s);
        W($"═════ {_run}: {result} en {time / 60f:0.0} min ═════");
        W($"  Módulos visitados {_visited.Count}/{(_builder.CurrentLayout != null ? _builder.CurrentLayout.modules.Count : 0)} · bolsa {_bag} oro ({_bagItems} objetos) · vida mínima {_minHp:0} · " +
          $"sin antorcha encendida {_dark / time * 100f:0} % · agachado {_crouched / time * 100f:0} % · corriendo {_ran / time * 100f:0} %, stamina a cero {_exhausted} vez/veces");
        W($"  Objetivo {_objective ?? "-"}: " + (_firstPick < 0f ? "no lo coge" : $"lo coge a los {_firstPick:0} s; en brazos {_carryTime:0} s, {_carryDist:0} m ({_carryDist / Mathf.Max(0.1f, _carryTime):0.0} m/s), se suelta {_drops} vez/veces"));
        foreach (var s in _traps)
            W($"  Trampa {(s.trap != null ? s.trap.kind.ToString() : "?")}: " + (s.triggeredAt < 0f ? $"no entra ({s.passes} pase(s) por la puerta)" : s.escapedAt >= 0f ? $"sale a los {s.escapedAt:0} s, {s.damage:0} de daño" : s.died ? "muere dentro" : "no llega a salir") +
              (s.triggeredAt >= 0f && s.trap != null && s.trap.kind != TrapRoom.Kind.OilFuse ? $", piedra a la vista {(s.seenAt < 0f ? "nunca" : $"a los {s.seenAt:0} s")}" : ""));
        foreach (var s in _gases)
            W($"  Gas: {s.entries} entrada(s), {s.sputters} vez/veces chisporrotea y sale, {(s.spent ? "explota" : "no explota")}");
        W($"  Registrados {_searched} sitios, {_found} con algo ({_events.FurniturePlaced} muebles añadidos en el mapa) · {_searched / (time / 60f):0.0} por minuto");
        W($"  Selladas: {_events.Sealed.Count} en el mapa; abiertas:{(_sealedLog.Length > 0 ? _sealedLog.TrimEnd(';') : " ninguna")} · llave {(_keyAt < 0f ? "no encontrada" : $"a los {_keyAt:0} s")} · junto a la pared falsa {_nearFalse:0} s · caídas al suelo {_knocks} · muertes {_deaths}");
        W($"  Monstruos:{Fates()}");
        W($"  Ocultación: se esconde {_hides} vez/veces ({_hideTotal:0} s), {_hidesClose} con un monstruo a < 5 m, le descubren {_hidesFound} · detectado por vista {_bySight}, cerca {_byNear}, registrando {_bySearch} · " +
          $"sospechas {_suspicions}, escondites que miran {_inspections}, le pierden {_lost}");
        W($"  Viento: {_gusts} ráfaga(s), {_gustsHit} le pillan, {_gustsTorch} le apagan la antorcha · Altar: {(_altarMax == 0 ? "no hay" : $"{_altarMax - _altarUses}/{_altarMax} usos")}");
    }

    /// <summary>Un monstruo que muere sin haberte visto es un fallo de equilibrio (se mata solo).</summary>
    string Fates()
    {
        string s = "";
        foreach (var x in _fates.Values)
            s += $" {x.name}: {(x.met ? "te encontró" : "NUNCA te vio")}{(x.diedAt >= 0f ? $", muere a los {x.diedAt:0} s ({x.how}){(x.met ? "" : " SOLO")}" : ", vivo")};";
        return s.TrimEnd(';');
    }

    /// <summary>Al salir de Play (lo llama PlaytestLogger antes de cerrar el archivo).</summary>
    public void Summary()
    {
        CloseRun("sin terminar (sale de Play)");
        foreach (var e in _errors) PlaytestLog.Write("RESUMEN", $"ERROR ×{e.Value}: {e.Key}");
        if (_errors.Count == 0) PlaytestLog.Write("RESUMEN", "Sin errores de Unity.");
    }
}
