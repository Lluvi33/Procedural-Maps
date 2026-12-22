using System.Collections.Generic;
using ProcGen;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Sala trampa (2026-12-22, petición: "salas trampa donde te atrapan y tienes que hacer algo para escapar: encontrar una
/// piedra en la pared que si la pulsas se abre; mientras la sala se inunda, o unos pinchos avanzan lentamente, o se llena
/// de aceite el suelo mientras una mecha de la pared se va quemando hacia el suelo"; "habitaciones básicamente, donde la
/// puerta se cierra y te encuentras con la situación"; "detectables de formas sutiles: si hay una señal muy obvia nunca
/// entrarán").
/// - Es una sala normal del mapa. Al entrar (a ≥ <see cref="triggerInset"/> m de las paredes) caen rejas en todas sus puertas.
/// - Escapar (inundación y pinchos): una piedra suelta en una pared (<see cref="TrapButton"/>, F) abre las rejas y para la trampa.
/// - Escapar (aceite y mecha; 2026-12-22, petición: "jarrones con agua para apagar la mecha en vez del botón... y si hay hechizo
///   de agua también"): apagar la mecha. Es un <see cref="Flammable"/>: vale cualquier agua (<see cref="Water"/>), y se puede volver a
///   encender con fuego. Si llega al suelo, prende el aceite y las rejas se abren a los <see cref="openAfterFire"/> s.
/// - Pistas sutiles antes de entrar: un "clac clac" mecánico muy flojo de vez en cuando cerca de la sala, arañazos y
///   huesos junto a una pared, y una pista de cada tipo (marca de humedad en las paredes, agujeros en la pared de los
///   pinchos, manchas de aceite en el suelo y la mecha en la pared).
/// Todo con primitivas en runtime (testeo). Las rejas cortan el NavMesh (los monstruos tampoco pasan).
/// </summary>
public class TrapRoom : MonoBehaviour
{
    public enum Kind { Flood, Spikes, OilFuse }
    public enum Phase { Armed, Active, Escaped }

    public Kind kind;
    public Phase Current { get; private set; } = Phase.Armed;
    [Tooltip("Metros desde las paredes a los que hay que entrar para que salte.")]
    public float triggerInset = 1.4f;

    [Header("Inundación")]
    public float floodTime = 45f;   // 70 al principio: salió a los 18 s con el agua por la rodilla (playtest 3)
    public float floodHeight = 3.2f;
    public float drownDps = 15f;

    [Header("Pinchos")]
    public float spikeSpeed = 0.22f;
    public float spikeDamage = 25f;

    [Header("Aceite y mecha")]
    public float fuseTime = 40f;
    public float oilEvery = 1.5f;
    [Tooltip("Parte del suelo que cubre como mucho (más no aporta peligro y cuesta rendimiento).")]
    [Range(0.1f, 1f)] public float oilMaxShare = 0.55f;
    [Tooltip("Cántaros de agua que hay en la sala para apagar la mecha.")]
    [Min(1)] public int waterJars = 3;
    [Tooltip("Segundos desde que la mecha llega al suelo hasta que se abren las puertas.")]
    public float openAfterFire = 3f;

    public RoomArea Room { get; private set; }
    public TrapButton Button { get; private set; }
    /// <summary>"Clac clac" que han sonado cerca del jugador (registro: ¿se nota la pista?).</summary>
    public int Clacks { get; private set; }

    /// <summary>Cómo va la trampa, para el registro ('p' = jugador).</summary>
    public string Status(Vector3 p)
    {
        switch (kind)
        {
            case Kind.Flood: return $"Agua a {_level:0.00} m (al jugador le llega a {Room.floorY + _level - p.y:0.00}).";
            case Kind.Spikes:
                float total = Vector3.Distance(_spikeStart, _spikeEnd);
                return $"Pinchos {_spikeAt:0.0}/{total:0.0} m, a {Vector3.Dot(p - (_spikeStart + _spikeDir * (_spikeAt + 0.25f)), _spikeDir):0.0} m del jugador.";
            default:
                float oil = 0f;
                foreach (var s in _spills) if (s != null) oil += s.WetArea;
                return $"Mecha al {_fuseAt * 100f:0} % ({(_fuseDone ? "ha llegado al suelo" : _fuseFlame != null && _fuseFlame.IsBurning ? "ardiendo" : "APAGADA")}), aceite {oil:0.0} m², cántaros {JarsLeft}{(JarsLeft > 0 ? $" (el más cercano a {NearestJar(p):0.0} m)" : "")}.";
        }
    }

    readonly List<WaterJar> _jars = new List<WaterJar>();
    public int JarsLeft { get { int n = 0; foreach (var j in _jars) if (j != null && !j.Broken) n++; return n; } }
    float NearestJar(Vector3 p) { float d = float.MaxValue; foreach (var j in _jars) if (j != null) d = Mathf.Min(d, Vector3.Distance(p, j.transform.position)); return d; }

    public Material DarkMaterial => _dark;
    public float ActiveTime => Current == Phase.Active ? Time.time - _start : 0f;

    readonly List<Transform> _gates = new List<Transform>();
    float _gateOpen = 1f;   // 1 = subida
    float _start, _nextClack;
    PcgRandom _rng;
    Material _dark;

    public static TrapRoom Create(RoomArea room, Kind kind, PcgRandom rng, DungeonEvents ev, Transform parent)
    {
        var go = new GameObject($"TrapRoom_{kind}_{room.module}");
        go.transform.SetParent(parent, true);
        go.transform.position = room.Center;
        var t = go.AddComponent<TrapRoom>();
        t.Room = room;
        t.kind = kind;
        t._rng = rng;
        t._dark = ev.darkMaterial;
        foreach (var d in room.doors) t._gates.Add(t.MakeGate(d.pos, d.outward, ev.ironMaterial));
        var buttonAvoid = new List<Vector3>();
        t.Hints(ev, buttonAvoid);
        switch (kind)
        {
            case Kind.Flood: t.BuildFlood(ev); break;
            case Kind.Spikes: t.BuildSpikes(ev, buttonAvoid); break;
            case Kind.OilFuse: t.BuildOilFuse(ev, buttonAvoid); break;
        }
        if (kind == Kind.OilFuse)
        {
            if (t._fuseFlame == null || t.JarsLeft < 2) t.Current = Phase.Escaped;   // sin mecha o sin agua no es una trampa con salida
            return t;
        }
        // Piedra suelta: lejos de las puertas y de lo de la trampa, y siempre alcanzable.
        if (t.ButtonSpot(buttonAvoid, out var wp, out var n))
        {
            float h = 0.6f + rng.Range(1100) / 1000f;
            t.Button = TrapButton.Create(wp + Vector3.up * h, n, go.transform, t, RoomArea.Tint(ev.stoneMaterial, new Color(0.47f, 0.45f, 0.41f)));
        }
        else PlaytestLog.Write("AVISO", $"Sala trampa {room.module}: no cabe la piedra; la trampa no se arma.");
        if (go.GetComponentInChildren<TrapButton>() == null) { t.Current = Phase.Escaped; t.SetGates(1f); }
        return t;
    }

    /// <summary>
    /// Pared para la piedra: con sitio delante para ponerse (ningún mueble tapándola) y, con los pinchos, en la mitad de la
    /// sala a la que tardan en llegar (si no, el muro la taparía a los pocos segundos y no habría salida).
    /// </summary>
    bool ButtonSpot(List<Vector3> avoid, out Vector3 wp, out Vector3 n)
    {
        for (int i = 0; i < 25; i++)
        {
            if (!Room.WallSpot(_rng, 1.6f, out wp, out n, avoid, 1.2f)) continue;
            if (kind == Kind.Spikes && Vector3.Dot(wp - _spikeStart, _spikeDir) < Vector3.Distance(_spikeStart, _spikeEnd) * 0.6f) continue;
            if (Physics.CheckBox(wp + n * 0.5f + Vector3.up * 1f, new Vector3(0.35f, 0.8f, 0.4f), Quaternion.LookRotation(n), ~0, QueryTriggerInteraction.Ignore)) continue;
            return true;
        }
        wp = n = default;
        return false;
    }

    // ------------------------------------------------------------------ rejas

    Transform MakeGate(Vector3 doorPos, Vector3 outward, Material iron)
    {
        float w = DoorSize.Width + 0.5f, h = DoorSize.Height + 0.2f;
        var pivot = new GameObject("TrapGate").transform;
        pivot.SetParent(transform, true);
        // En la cara de dentro de la pared (la pared de 0,2 m va por dentro del borde del módulo).
        pivot.SetPositionAndRotation(doorPos - outward * 0.32f + Vector3.up * h, Quaternion.LookRotation(outward));
        var slab = Prims.Part(pivot, PrimitiveType.Cube, new Vector3(0f, -h * 0.5f, 0f), new Vector3(w, h, 0.12f), iron, true);
        for (int i = 0; i < 7; i++)
            Prims.Part(pivot, PrimitiveType.Cube, new Vector3(-w * 0.5f + 0.2f + i * (w - 0.4f) / 6f, -h * 0.5f, -0.08f), new Vector3(0.07f, h, 0.06f), iron);
        var obst = slab.AddComponent<NavMeshObstacle>();
        obst.carving = true;
        obst.enabled = false;
        pivot.localScale = new Vector3(1f, 0.001f, 1f);
        pivot.gameObject.SetActive(false);
        return pivot;
    }

    void SetGates(float open)
    {
        _gateOpen = open;
        foreach (var g in _gates)
        {
            if (g == null) continue;
            g.gameObject.SetActive(open < 0.999f);
            g.localScale = new Vector3(1f, Mathf.Max(0.001f, 1f - open), 1f);
            var o = g.GetComponentInChildren<NavMeshObstacle>(true);
            if (o != null) o.enabled = open < 0.3f;
        }
    }

    // ------------------------------------------------------------------ pistas sutiles

    void Hints(DungeonEvents ev, List<Vector3> avoid)
    {
        // Arañazos junto a una pared y algún hueso.
        if (Room.WallSpot(_rng, 1.2f, out var wp, out var n, avoid))
        {
            var rot = Quaternion.LookRotation(-n);
            var side = Vector3.Cross(Vector3.up, n);
            for (int i = 0; i < 4; i++)
            {
                var s = Prims.Part(transform, PrimitiveType.Cube, Vector3.zero, new Vector3(0.012f, 0.32f, 0.006f), _dark, false, default, false);
                s.transform.SetPositionAndRotation(wp + n * 0.005f + side * (i * 0.045f) + Vector3.up * (0.35f + i * 0.02f), rot * Quaternion.Euler(0f, 0f, 14f));
            }
            for (int i = 0; i < 2; i++)
            {
                var bone = Prims.Part(transform, PrimitiveType.Capsule, Vector3.zero, new Vector3(0.05f, 0.14f, 0.05f), ev.boneMaterial, false, default, false);
                bone.transform.SetPositionAndRotation(wp + n * (0.25f + i * 0.15f) + side * (0.2f - i * 0.35f) + Vector3.up * 0.03f,
                                                       Quaternion.Euler(90f, _rng.Range(360), 0f));
            }
            avoid.Add(wp);
        }
    }

    void Update()
    {
        var player = DungeonEvents.Player;
        switch (Current)
        {
            case Phase.Armed:
                if (player == null) return;
                float d = RoomArea.Flat(player.position - Room.Center).magnitude;
                // Clac clac muy flojo de vez en cuando (se oye desde la puerta).
                // El primero, nada más acercarse: corriendo se llega en 2-3 s y antes no daba tiempo a oírlo (playtest 3).
                bool close = d < Mathf.Max(Room.bounds.extents.x, Room.bounds.extents.z) + 8f && Mathf.Abs(player.position.y - Room.floorY) < 2.5f;
                if (close && Time.time >= _nextClack)
                {
                    _nextClack = Time.time + 2f + Random.value * 2f;
                    Clacks++;
                    SoundFX.Play(SoundFX.Clack, Room.Center + Vector3.up * 1.5f, 0.18f, 0.9f + Random.value * 0.2f, 14f);
                }
                if (Room.Contains(player.position, triggerInset)) Trigger();
                break;
            case Phase.Active:
                if (_gateOpen > 0f) SetGates(Mathf.MoveTowards(_gateOpen, 0f, Time.deltaTime / 0.35f));
                StepHazard(Time.deltaTime, true);
                break;
            case Phase.Escaped:
                if (_gateOpen < 1f) SetGates(Mathf.MoveTowards(_gateOpen, 1f, Time.deltaTime / (kind == Kind.OilFuse ? 0.8f : 2.5f)));
                StepHazard(Time.deltaTime, false);
                break;
        }
    }

    void Trigger()
    {
        Current = Phase.Active;
        _start = Time.time;
        SetGates(1f);
        foreach (var g in _gates) if (g != null) SoundFX.Play(SoundFX.Slam, g.position - Vector3.up * 1.5f, 1f, 0.8f, 30f);
        Noise.Emit(Room.Center, 1.2f, NoiseKind.Other, gameObject);
        var p = DungeonEvents.Player;
        if (p != null) p.GetComponent<FirstPersonController>()?.Shake(0.35f);
        StartHazard();
        PlaytestLog.Write("TRAMPA", $"Sala trampa ({kind}) en el módulo {Room.module}: ¡se cierran las {_gates.Count} puertas!");
    }

    /// <summary>La piedra suelta: se abren las rejas y para la trampa.</summary>
    public void Escape(GameObject by) => Open($"{Prims.Who(by)} encuentra la piedra");

    /// <summary>Por qué se abrió (registro).</summary>
    public string OpenedBy { get; private set; } = "-";

    void Open(string why)
    {
        if (Current != Phase.Active) return;
        Current = Phase.Escaped;
        OpenedBy = why;
        foreach (var g in _gates) if (g != null) SoundFX.Play(SoundFX.Grind, g.position - Vector3.up * 1.5f, 0.6f, 1.2f, 25f);
        PlaytestLog.Write("TRAMPA", $"Sala trampa ({kind}): {why} a los {Time.time - _start:0} s. Se abren las puertas.");
    }

    // ------------------------------------------------------------------ trampas

    Transform _water;
    float _level;
    readonly List<Transform> _inlets = new List<Transform>();
    AudioSource _loop;

    Transform _spikes;
    Rigidbody _spikeBody;
    Vector3 _spikeDir, _spikeStart, _spikeEnd;
    float _spikeAt, _nextSpikeHit, _nextMonsterHit, _nextDrown, _nextDouse;

    Flammable _fuseFlame;
    Transform _fuseCord;
    Vector3 _fuseTop, _fuseBottom;
    float _fuseAt;   // 0 arriba, 1 abajo
    bool _fuseDone;
    float _burnedAt;
    readonly List<Vector3> _cracks = new List<Vector3>();
    readonly List<OilSpill> _spills = new List<OilSpill>();
    OilSpill _oilPrefab;
    float _nextOil;

    void BuildFlood(DungeonEvents ev)
    {
        // Marca de humedad a 2,6 m en todas las paredes (casi no se ve).
        var b = Room.bounds;
        var stain = RoomArea.Tint(_dark, new Color(0.12f, 0.13f, 0.12f));
        foreach (var (c, s) in new[] { (new Vector3(b.center.x, 0f, b.min.z + 0.01f), new Vector3(b.size.x, 0.1f, 0.01f)), (new Vector3(b.center.x, 0f, b.max.z - 0.01f), new Vector3(b.size.x, 0.1f, 0.01f)),
                                        (new Vector3(b.min.x + 0.01f, 0f, b.center.z), new Vector3(0.01f, 0.1f, b.size.z)), (new Vector3(b.max.x - 0.01f, 0f, b.center.z), new Vector3(0.01f, 0.1f, b.size.z)) })
        {
            var part = Prims.Part(transform, PrimitiveType.Cube, Vector3.zero, s, stain, false, default, false);
            part.transform.position = new Vector3(c.x, Room.floorY + 2.6f, c.z);
        }
        _water = Prims.Part(transform, PrimitiveType.Cube, Vector3.zero, new Vector3(b.size.x - 0.02f, 0.04f, b.size.z - 0.02f), ev.waterMaterial, false, default, false).transform;
        _water.position = new Vector3(b.center.x, Room.floorY - 0.1f, b.center.z);
        _water.gameObject.SetActive(false);
        // Dos caños altos.
        for (int i = 0; i < 2; i++)
        {
            if (!Room.WallSpot(_rng, 1.5f, out var wp, out var n)) continue;
            var inlet = new GameObject("Inlet").transform;
            inlet.SetParent(transform, true);
            inlet.SetPositionAndRotation(wp + Vector3.up * 3.3f, Quaternion.LookRotation(n));
            Prims.Part(inlet, PrimitiveType.Cube, new Vector3(0f, 0f, 0.02f), new Vector3(0.45f, 0.3f, 0.04f), ev.ironMaterial, false, default, false);
            var jet = Prims.Part(inlet, PrimitiveType.Cylinder, new Vector3(0f, -1.6f, 0.25f), new Vector3(0.16f, 1.6f, 0.16f), ev.waterMaterial, false, default, false);
            jet.SetActive(false);
            _inlets.Add(inlet);
        }
    }

    void BuildSpikes(DungeonEvents ev, List<Vector3> avoid)
    {
        var b = Room.bounds;
        int k = _rng.Range(4);
        var dirs = new[] { Vector3.forward, Vector3.back, Vector3.right, Vector3.left };
        _spikeDir = dirs[k];
        bool alongZ = k < 2;
        float span = alongZ ? b.size.x : b.size.z;
        float depth = alongZ ? b.size.z : b.size.x;
        // Empieza en la pared de un lado y llega hasta 0,45 m de la de enfrente.
        _spikeStart = new Vector3(b.center.x, Room.floorY, b.center.z) - _spikeDir * (depth * 0.5f - 0.15f);
        _spikeEnd = new Vector3(b.center.x, Room.floorY, b.center.z) + _spikeDir * (depth * 0.5f - 0.45f);
        var go = new GameObject("SpikeWall");
        go.transform.SetParent(transform, true);
        go.transform.SetPositionAndRotation(_spikeStart, Quaternion.LookRotation(_spikeDir));
        Prims.Part(go.transform, PrimitiveType.Cube, new Vector3(0f, 1.5f, -0.1f), new Vector3(span - 0.06f, 3f, 0.2f), ev.ironMaterial, true);
        for (int x = 0; x < Mathf.FloorToInt(span / 0.45f); x++)
            for (int y = 0; y < 6; y++)
                Prims.Part(go.transform, PrimitiveType.Cylinder, new Vector3(-span * 0.5f + 0.25f + x * 0.45f, 0.25f + y * 0.48f, 0.12f), new Vector3(0.05f, 0.14f, 0.05f), ev.ironMaterial, false, new Vector3(90f, 0f, 0f), false);
        _spikeBody = go.AddComponent<Rigidbody>();
        _spikeBody.isKinematic = true;
        _spikeBody.interpolation = RigidbodyInterpolation.Interpolate;
        _spikes = go.transform;
        go.SetActive(false);   // escondido en la pared
        // Pista: agujeros en esa pared.
        var wallC = _spikeStart - _spikeDir * 0.14f;
        var side = Vector3.Cross(Vector3.up, _spikeDir);
        for (int i = 0; i < 10; i++)
        {
            var hole = Prims.Part(transform, PrimitiveType.Cube, Vector3.zero, new Vector3(0.05f, 0.05f, 0.01f), _dark, false, default, false);
            hole.transform.SetPositionAndRotation(wallC + side * ((_rng.Range(1000) / 1000f - 0.5f) * (span - 1f)) + Vector3.up * (0.3f + _rng.Range(2400) / 1000f), Quaternion.LookRotation(_spikeDir));
        }
        avoid.Add(wallC);
        // La piedra no puede ir en la pared de los pinchos.
        for (int i = 0; i < 6; i++) avoid.Add(wallC + side * (i - 2.5f) * (span / 5f));
    }

    void BuildOilFuse(DungeonEvents ev, List<Vector3> avoid)
    {
        _oilPrefab = ev.OilPrefab;
        // Mecha en una pared, de 2,6 m al suelo.
        if (Room.WallSpot(_rng, 1.6f, out var wp, out var n, avoid))
        {
            _fuseTop = wp + n * 0.03f + Vector3.up * 2.6f;
            _fuseBottom = wp + n * 0.03f + Vector3.up * 0.08f;
            Prims.Part(transform, PrimitiveType.Cube, Vector3.zero, new Vector3(0.12f, 0.12f, 0.05f), ev.ironMaterial, false, default, false).transform
                 .SetPositionAndRotation(_fuseTop + Vector3.up * 0.06f, Quaternion.LookRotation(n));
            _fuseCord = Prims.Part(transform, PrimitiveType.Cylinder, Vector3.zero, Vector3.one, ev.ropeMaterial, false, default, false).transform;
            UpdateCord();
            var flame = new GameObject("FuseFlame");
            flame.transform.SetParent(transform, true);
            flame.transform.position = _fuseTop;
            GameObject fx;
            if (ev.fireFx != null) { fx = Instantiate(ev.fireFx, flame.transform); fx.transform.localScale = Vector3.one * 0.14f; }
            else fx = Prims.Part(flame.transform, PrimitiveType.Sphere, Vector3.zero, Vector3.one * 0.06f, ev.sparkMaterial, false, default, false);
            fx.transform.localPosition = Vector3.zero;
            var l = new GameObject("Light").AddComponent<Light>();
            l.transform.SetParent(fx.transform, false);
            l.type = LightType.Point; l.color = new Color(1f, 0.6f, 0.25f); l.range = 2.2f; l.intensity = 1.2f; l.shadows = LightShadows.None;
            fx.SetActive(false);
            _fuseFlame = flame.AddComponent<Flammable>();
            _fuseFlame.flame = fx;
            _fuseFlame.spreadRadius = 0.3f;   // es fuego de verdad: enciende tu antorcha o unas enredaderas
            _fuseFlame.canIgnite = false;     // hasta que salte la trampa
            _fuseFlame.igniteTime = 0.6f;
            _fuseFlame.SetBurning(false, true);
            avoid.Add(wp);
            _cracks.Add(_fuseBottom - n * 0.03f + n * 0.35f - Vector3.up * 0.08f);
        }
        // Grietas en el suelo de las que sale el aceite (manchas oscuras: la pista).
        for (int i = 0; i < 3; i++)
            if (Room.WallSpot(_rng, 1.2f, out var cp, out var cn, null))
                _cracks.Add(cp + cn * (0.5f + _rng.Range(800) / 1000f));
        foreach (var c in _cracks)
        {
            var stain = Prims.Part(transform, PrimitiveType.Cylinder, Vector3.zero, new Vector3(0.6f, 0.002f, 0.45f), _dark, false, default, false);
            stain.transform.SetPositionAndRotation(new Vector3(c.x, Room.floorY + 0.004f, c.z), Quaternion.Euler(0f, _rng.Range(360), 0f));
        }
        // Cántaros de agua arrimados a las paredes, no debajo de la mecha (hay que cogerlos y lanzarlos).
        if (ev.WaterJarPrefab == null || _fuseFlame == null) return;
        var taken = new List<Vector3> { _fuseBottom };
        for (int i = 0; i < 40 && _jars.Count < waterJars; i++)
        {
            if (!Room.WallSpot(_rng, 1.6f, out var jp, out var jn, taken, 1f)) continue;
            var at = jp + jn * 0.4f;
            if (Physics.CheckSphere(at + Vector3.up * 0.4f, 0.28f, ~0, QueryTriggerInteraction.Ignore)) continue;
            var jar = Instantiate(ev.WaterJarPrefab, at + Vector3.up * 0.03f, Quaternion.Euler(0f, _rng.Range(360), 0f), transform);
            jar.name = "WaterJar_Trap";
            _jars.Add(jar);
            taken.Add(jp);
        }
    }

    void UpdateCord()
    {
        if (_fuseCord == null) return;
        var top = Vector3.Lerp(_fuseTop, _fuseBottom, _fuseAt);
        float len = Mathf.Max(0.001f, (top - _fuseBottom).magnitude);
        _fuseCord.position = (top + _fuseBottom) * 0.5f;
        _fuseCord.localScale = new Vector3(0.025f, len * 0.5f, 0.025f);
        _fuseCord.gameObject.SetActive(len > 0.01f);
    }

    void StartHazard()
    {
        switch (kind)
        {
            case Kind.Flood:
                _water.gameObject.SetActive(true);
                foreach (var i in _inlets) { var jet = i.GetChild(1).gameObject; jet.SetActive(true); }
                _loop = SoundFX.Loop(SoundFX.WaterRush, transform, Vector3.up * 2f, 0.7f, 25f);
                break;
            case Kind.Spikes:
                _spikes.gameObject.SetActive(true);
                _nextSpikeHit = Time.time + 2f;   // al salir de la pared empuja pero aún no hiere (pudo pillarte pegado a ella)
                _loop = SoundFX.Loop(SoundFX.Grind, _spikes, Vector3.up * 1.5f, 0.5f, 25f);
                break;
            case Kind.OilFuse:
                if (_fuseFlame != null) { _fuseFlame.canIgnite = true; _fuseFlame.SetBurning(true, true); }
                _loop = SoundFX.Loop(SoundFX.Crackle, _fuseFlame != null ? _fuseFlame.transform : transform, Vector3.zero, 0.4f, 12f);
                break;
        }
    }

    void StepHazard(float dt, bool active)
    {
        switch (kind)
        {
            case Kind.Flood: StepFlood(dt, active); break;
            case Kind.Spikes: StepSpikes(dt, active); break;
            case Kind.OilFuse: StepOil(dt, active); break;
        }
    }

    float _iceUntil;
    /// <summary>Hay agua que conduce (el rayo): inundada y sin helar.</summary>
    public bool Conducts => _water != null && _water.gameObject.activeSelf && _level > 0.03f && Time.time >= _iceUntil;
    public float WaterY => Room.floorY + _level;
    Material _waterMat;

    /// <summary>Congela el agua un rato: deja de subir (pergamino de Hielo). Devuelve si había agua que congelar.</summary>
    public bool FreezeWater(float seconds, Material ice)
    {
        if (kind != Kind.Flood || Current != Phase.Active || _water == null || _level < 0.02f) return false;
        _iceUntil = Time.time + seconds;
        var r = _water.GetComponent<Renderer>();
        if (_waterMat == null) _waterMat = r.sharedMaterial;
        if (ice != null) r.sharedMaterial = ice;
        return true;
    }

    void StepFlood(float dt, bool active)
    {
        if (_water == null || !_water.gameObject.activeSelf) return;
        bool ice = Time.time < _iceUntil;
        if (!ice && _waterMat != null) { _water.GetComponent<Renderer>().sharedMaterial = _waterMat; _waterMat = null; }
        if (ice && active) dt = 0f;   // helada: no sube
        _level = active ? Mathf.Min(floodHeight, _level + floodHeight / floodTime * dt) : Mathf.Max(0f, _level - dt * 0.6f);
        _water.position = new Vector3(_water.position.x, Room.floorY + _level - 0.02f, _water.position.z);
        foreach (var i in _inlets)
        {
            var jet = i.GetChild(1);
            jet.gameObject.SetActive(active);
            float len = Mathf.Max(0.05f, 3.3f - _level);
            jet.localScale = new Vector3(0.16f, len * 0.5f, 0.16f);
            jet.localPosition = new Vector3(0f, -len * 0.5f, 0.25f);
        }
        if (!active && _loop != null) { Destroy(_loop.gameObject); _loop = null; }
        if (!active && _level <= 0f) { _water.gameObject.SetActive(false); ResetPlayerSpeed(); return; }
        float waterY = Room.floorY + _level;
        // Todo lo que arde bajo el agua se apaga (antorchas, aceite, enredaderas, alguien en llamas, el Cinder...).
        if (Time.time >= _nextDouse) { _nextDouse = Time.time + 0.2f; Water.Flood(Room.bounds, waterY, gameObject); }
        // Jugador: el agua frena y, por encima de los ojos, ahoga.
        var p = DungeonEvents.Player;
        if (p == null) return;
        var fpc = p.GetComponent<FirstPersonController>();
        if (fpc == null) return;
        if (!Room.Contains(p.position)) { fpc.envSpeedMultiplier = 1f; return; }
        float depth = waterY - p.position.y;
        fpc.envSpeedMultiplier = depth > 1.2f ? 0.55f : depth > 0.5f ? 0.75f : 1f;
        float eye = fpc.cameraPivot != null ? fpc.cameraPivot.position.y : p.position.y + 1.6f;
        if (eye < waterY && Time.time >= _nextDrown)
        {
            // A golpes de medio segundo (cada fotograma llenaría el registro y gastaría la bendición de Protección en nada).
            _nextDrown = Time.time + 0.5f;
            var h = p.GetComponent<Health>();
            if (h != null && !h.IsDead) h.Damage(new DamageInfo(drownDps * 0.5f, DamageType.Generic, p.position, Vector3.zero, gameObject));
        }
    }

    void ResetPlayerSpeed()
    {
        var p = DungeonEvents.Player;
        var fpc = p != null ? p.GetComponent<FirstPersonController>() : null;
        if (fpc != null) fpc.envSpeedMultiplier = 1f;
    }

    void StepSpikes(float dt, bool active)
    {
        if (_spikes == null || !_spikes.gameObject.activeSelf) return;
        float total = Vector3.Distance(_spikeStart, _spikeEnd);
        _spikeAt = active ? Mathf.Min(total, _spikeAt + spikeSpeed * dt) : Mathf.Max(0f, _spikeAt - dt * 1.5f);
        _spikeBody.MovePosition(_spikeStart + _spikeDir * _spikeAt);
        if (!active && _spikeAt <= 0f) { if (_loop != null) Destroy(_loop.gameObject); _loop = null; _spikes.gameObject.SetActive(false); return; }
        if (!active) return;
        var front = _spikeStart + _spikeDir * (_spikeAt + 0.25f);
        // Jugador: no puede quedar detrás del muro; si le toca, daño y empujón.
        var p = DungeonEvents.Player;
        if (p != null && Room.Contains(p.position))
        {
            float along = Vector3.Dot(p.position - front, _spikeDir);
            if (along < 0.35f)
            {
                // Le lleva por delante sin acumular velocidad (con Push en cada fotograma saldría disparado).
                p.GetComponent<CharacterController>()?.Move(_spikeDir * Mathf.Clamp(0.36f - along, 0f, 3f * dt));
                if (Time.time >= _nextSpikeHit)
                {
                    _nextSpikeHit = Time.time + 0.8f;
                    p.GetComponent<Health>()?.Damage(new DamageInfo(spikeDamage, DamageType.Pierce, p.position, _spikeDir * 3f, gameObject));
                }
            }
        }
        // Monstruos y lo que tenga vida pegado a los pinchos.
        if (Time.time < _nextMonsterHit) return;
        _nextMonsterHit = Time.time + 0.8f;
        for (int i = MonsterAI.All.Count - 1; i >= 0; i--)
        {
            var m = MonsterAI.All[i];
            if (m == null || !Room.Contains(m.transform.position) || Vector3.Dot(m.transform.position - front, _spikeDir) > 0.7f) continue;
            m.Push(_spikeDir * 4f);
            if (m.Health != null) m.Health.Damage(new DamageInfo(spikeDamage, DamageType.Pierce, m.transform.position, _spikeDir * 2f, gameObject));
        }
    }

    void StepOil(float dt, bool active)
    {
        // Apagada (con cualquier agua): se abren las puertas. Si alguien la vuelve a encender, sigue bajando.
        if (active && !_fuseDone && _fuseFlame != null && !_fuseFlame.IsBurning) Open("apagan la mecha");
        if (active && _fuseDone && Time.time >= _burnedAt + openAfterFire) Open("la mecha ha llegado al final y las puertas se abren");
        if (_fuseFlame != null && !_fuseDone && (Current != Phase.Armed))
        {
            if (_fuseFlame.IsBurning)
            {
                if (_loop != null && !_loop.isPlaying) _loop.UnPause();
                _fuseAt = Mathf.Min(1f, _fuseAt + dt / fuseTime);
                _fuseFlame.transform.position = Vector3.Lerp(_fuseTop, _fuseBottom, _fuseAt);
                UpdateCord();
                _fuseFlame.spreadsFire = _fuseAt < 0.85f;   // cerca del suelo no: el aceite prende cuando llega al final
                if (Random.value < 0.3f) Motes.Sparks(_fuseFlame.transform.position, 1);
                if (_fuseAt >= 1f)
                {
                    _fuseDone = true;
                    _burnedAt = Time.time;
                    FireSystem.Burst(_fuseBottom, 1.2f);
                    foreach (var c in _cracks) FireSystem.Burst(c + Vector3.up * 0.05f, 0.6f);
                    _fuseFlame.canIgnite = false;
                    _fuseFlame.SetBurning(false);
                    if (_loop != null) { Destroy(_loop.gameObject); _loop = null; }
                    PlaytestLog.Write("TRAMPA", $"Sala trampa (aceite): la mecha llega al suelo a los {Time.time - _start:0} s. ¡Fuego!");
                }
            }
            else if (_loop != null && _loop.isPlaying) _loop.Pause();   // apagada con agua (o el viento)
        }
        if (Current != Phase.Active || _fuseDone || _oilPrefab == null || Time.time < _nextOil || _cracks.Count == 0) return;
        _nextOil = Time.time + oilEvery;
        float wet = 0f;
        foreach (var s in _spills) if (s != null) wet += s.WetArea;
        if (wet >= Room.bounds.size.x * Room.bounds.size.z * oilMaxShare) return;
        // Sale aceite de las grietas (cada una su derrame, que se juntan).
        for (int i = 0; i < _cracks.Count; i++)
        {
            var c = _cracks[i];
            while (_spills.Count <= i) _spills.Add(null);
            if (_spills[i] == null) _spills[i] = OilJar.SpillAt(_oilPrefab, c, 12, false, transform);
            else if (_spills[i].Covers(c)) _spills[i].AddOil(6f, c);
        }
    }

    void OnDestroy() => ResetPlayerSpeed();
}

/// <summary>La piedra suelta de una sala trampa: F la hunde y abre la sala. Solo responde con la trampa en marcha.</summary>
public class TrapButton : MonoBehaviour, IInteractable
{
    TrapRoom _trap;
    bool _pressed;
    Transform _stone;

    public static TrapButton Create(Vector3 wallPoint, Vector3 normal, Transform parent, TrapRoom trap, Material mat)
    {
        var go = new GameObject("LooseStone");
        go.transform.SetParent(parent, true);
        go.transform.SetPositionAndRotation(wallPoint, Quaternion.LookRotation(normal));
        var stone = Prims.Part(go.transform, PrimitiveType.Cube, new Vector3(0f, 0f, 0.015f), new Vector3(0.26f, 0.2f, 0.05f), mat, true);
        Frame(go.transform, stone, trap.DarkMaterial);
        var b = go.AddComponent<TrapButton>();
        b._trap = trap;
        b._stone = stone.transform;
        return b;
    }

    /// <summary>
    /// Que se reconozca como una piedra suelta: una rendija oscura alrededor y más fácil de apuntar (playtest 5: la tuvo delante a
    /// 1,3 m durante 15 s sin darse cuenta y se ahogó).
    /// </summary>
    public static void Frame(Transform root, GameObject stone, Material dark)
    {
        Prims.Part(root, PrimitiveType.Cube, new Vector3(0f, 0f, 0.002f), new Vector3(0.31f, 0.25f, 0.01f), dark, false, default, false);
        var c = stone.GetComponent<BoxCollider>();
        if (c != null) c.size = new Vector3(1.6f, 1.8f, 1.2f);
    }

    float _nextHint;

    void Update()
    {
        // Pasado un rato, la piedra se delata: cae polvo de ella y se oye un clic flojo ahí.
        if (_trap == null || _pressed || _trap.Current != TrapRoom.Phase.Active || _trap.ActiveTime < 6f || Time.time < _nextHint) return;
        _nextHint = Time.time + 1.6f;
        for (int i = 0; i < 4; i++)
            Motes.Emit(transform.position + transform.right * Random.Range(-0.15f, 0.15f) + transform.forward * 0.05f - Vector3.up * 0.1f, Random.insideUnitSphere * 0.15f, 1f, Random.Range(0.012f, 0.028f), Motes.dustMaterial, 2f);
        SoundFX.Play(SoundFX.StoneClick, transform.position, 0.3f, 1.4f, 9f);
    }

    public string GetPrompt(Interactor who) => _trap != null && _trap.Current == TrapRoom.Phase.Active && !_pressed ? "¿Una piedra suelta? Empujar" : null;
    public bool CanInteract(Interactor who) => _trap != null && _trap.Current == TrapRoom.Phase.Active && !_pressed;

    public void Interact(Interactor who)
    {
        if (_pressed) return;
        _pressed = true;
        _stone.localPosition = new Vector3(0f, 0f, -0.01f);
        SoundFX.Play(SoundFX.StoneClick, transform.position, 0.8f);
        _trap.Escape(who != null ? who.Owner.gameObject : null);
    }
}
