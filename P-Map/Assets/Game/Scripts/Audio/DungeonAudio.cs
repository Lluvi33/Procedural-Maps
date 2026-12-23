using System.Collections.Generic;
using System.Threading;
using UnityEngine;

/// <summary>
/// Sonido de la mazmorra (2026-12-18, petición: "sí, el sonido"). Se crea solo al entrar en Play (no hay que tocar la escena)
/// y escucha lo que ya pasa en el juego: pasos (<see cref="FirstPersonController.Footstep"/> y <c>Landed</c>, al ritmo del balanceo de cámara), golpes (<see cref="ImpactNoise.Bumped"/>),
/// ruidos de trampas y mecanismos (<see cref="Noise.Heard"/>, según quién lo emite), explosiones, fuego, puertas, monstruos,
/// botín, hechizos y ambiente. Los sonidos salen de <see cref="SfxSynth"/> (sintetizados, en otro hilo al empezar) o de
/// <see cref="SfxLibrary"/> si hay grabaciones.
/// Todo es local: cada equipo oye lo que pasa en su mundo (en el online basta con que los eventos lleguen a todos).
/// </summary>
[DefaultExecutionOrder(-40)]
public class DungeonAudio : MonoBehaviour
{
    public static DungeonAudio Instance { get; private set; }
    /// <summary>Ponlo a false antes de entrar en Play para jugar sin sonido (tests).</summary>
    public static bool AutoCreate = true;

    [Header("Volumen")]
    [Range(0f, 1f)] public float master = 0.9f;
    [Range(0f, 1f)] public float effects = 1f;
    [Range(0f, 1f)] public float ambience = 0.6f;
    [Range(0f, 1f)] public float footsteps = 0.55f;

    [Header("Espacio")]
    [Tooltip("Sonidos a la vez (además de los bucles de fuego y el ambiente).")]
    public int voices = 28;
    [Tooltip("Distancia a la que deja de oírse un sonido normal (m). Las explosiones llegan más lejos.")]
    public float maxDistance = 30f;
    [Tooltip("Con una pared entre el sonido y tú, suena apagado (filtro de graves) y más bajo.")]
    public bool occlusion = true;
    public float occludedCutoff = 900f;
    [Range(0f, 1f)] public float occludedVolume = 0.5f;
    [Tooltip("Reverberación en el oyente (piedra).")]
    public AudioReverbPreset reverb = AudioReverbPreset.Stoneroom;

    [Header("Fuego")]
    [Tooltip("Fuegos que crepitan a la vez (los más cercanos).")]
    public int fireLoops = 6;
    public float fireRange = 16f;

    [Header("Ambiente")]
    public Vector2 ambientInterval = new Vector2(3f, 9f);

    // ---------- clips ----------
    AudioClip[][] _clips;
    float[] _libVolume;
    float[][][] _data;          // lo que genera el hilo
    Thread _worker;
    volatile bool _stop;
    readonly int[] _lastVariant = new int[64];

    // ---------- voces ----------
    sealed class Voice
    {
        public AudioSource src;
        public AudioLowPassFilter lp;
        public Transform follow;
        public float baseVolume, started, stopAt, nextOcclusion;
        public int priority;
        public bool occluded;
    }

    readonly List<Voice> _voices = new List<Voice>();
    readonly List<Voice> _loops = new List<Voice>();
    readonly Object[] _loopKey = new Object[16];
    readonly float[] _loopTarget = new float[16];
    Voice _drone, _crank;
    float _crankUntil;
    AnimationCurve _rolloff;
    Transform _listener;
    static readonly RaycastHit[] Hits = new RaycastHit[16];

    // ---------- estado del mundo ----------
    struct Delayed { public SfxId id; public Vector3 pos; public float vol, pitch, at; }
    readonly List<Delayed> _delayed = new List<Delayed>();
    readonly List<Flammable> _ignited = new List<Flammable>();
    readonly List<OnFire> _onFire = new List<OnFire>();
    readonly Dictionary<Flammable, (SfxId id, float vol)> _fireKind = new Dictionary<Flammable, (SfxId, float)>();

    class DoorState { public float angle, speed, nextCreak; }
    class GateState { public float height; public bool falling; }
    class MonsterState { public Vector3 last; public float stride, nextGrowl, nextHurt, pitch; public bool steps; public Health health; }

    readonly Dictionary<SwingDoor, DoorState> _doors = new Dictionary<SwingDoor, DoorState>();
    readonly Dictionary<GuillotineDoor, GateState> _gates = new Dictionary<GuillotineDoor, GateState>();
    readonly Dictionary<MonsterAI, MonsterState> _monsters = new Dictionary<MonsterAI, MonsterState>();
    readonly List<EmberGroup> _embers = new List<EmberGroup>();
    SwingDoor[] _doorList = new SwingDoor[0];
    GuillotineDoor[] _gateList = new GuillotineDoor[0];

    FirstPersonController _player;
    Health _playerHealth;
    HandSword _sword;
    SpellBar _bar;
    ProcGen.MapBuilder _map;
    float _nextScan, _nextFires, _nextAmbient, _quietUntil, _nextPlayerHurt, _nextHiss;

    // =====================================================================

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (!AutoCreate || Instance != null) return;
        var go = new GameObject("DungeonAudio");
        DontDestroyOnLoad(go);
        go.AddComponent<DungeonAudio>();
    }

    void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
        _clips = new AudioClip[SfxSynth.Count][];
        _libVolume = new float[SfxSynth.Count];
        _data = new float[SfxSynth.Count][][];
        var lib = SfxLibrary.Load();
        for (int i = 0; i < SfxSynth.Count; i++)
        {
            _libVolume[i] = 1f;
            var e = lib != null ? lib.Find((SfxId)i) : null;
            if (e != null) { _clips[i] = e.clips; _libVolume[i] = e.volume; }
        }
        _rolloff = new AnimationCurve(
            new Keyframe(0f, 1f), new Keyframe(0.04f, 1f), new Keyframe(0.09f, 0.62f), new Keyframe(0.17f, 0.36f),
            new Keyframe(0.33f, 0.16f), new Keyframe(0.5f, 0.075f), new Keyframe(0.75f, 0.025f), new Keyframe(1f, 0f));
        for (int i = 0; i < voices; i++) _voices.Add(MakeVoice("Voz " + i));
        for (int i = 0; i < Mathf.Min(fireLoops, _loopKey.Length); i++) { var v = MakeVoice("Fuego " + i); v.src.loop = true; _loops.Add(v); }
        _drone = MakeVoice("Ambiente");
        _drone.src.loop = true;
        _drone.src.spatialBlend = 0f;
        _crank = MakeVoice("Manivela");
        _crank.src.loop = true;
        _quietUntil = Time.time + 2f;
        _nextAmbient = Time.time + 4f;

        // Los sintetizados, en otro hilo (C# puro): ~1 s de cálculo que no frena el juego.
        _worker = new Thread(Work) { IsBackground = true, Name = "SfxSynth" };
        _worker.Start();
    }

    void Work()
    {
        for (int i = 0; i < SfxSynth.Count && !_stop; i++)
        {
            if (_clips[i] == null)
            {
                int n = SfxSynth.Variants((SfxId)i);
                var d = new float[n][];
                for (int v = 0; v < n && !_stop; v++) d[v] = SfxSynth.Generate((SfxId)i, v);
                _data[i] = d;
            }
        }
    }

    void OnEnable()
    {
        ImpactNoise.Bumped += OnBumped;
        Noise.Heard += OnNoise;
        Hazards.Exploded += OnExploded;
        Flammable.BurningChanged += OnBurningChanged;
        OnFire.Started += OnFireStarted;
        OnFire.Ended += OnFireEnded;
        FragileFloor.AnyBroken += OnFloorBroken;
        HangingCage.AnyDropped += OnCageDropped;
        LootChest.Opened += OnChestOpened;
        LootItem.PickedUp += OnPickedUp;
        OilJar.AnyBroken += OnJarBroken;
        Water.Doused += OnDoused;
    }

    void OnDisable()
    {
        ImpactNoise.Bumped -= OnBumped;
        Noise.Heard -= OnNoise;
        Hazards.Exploded -= OnExploded;
        Flammable.BurningChanged -= OnBurningChanged;
        OnFire.Started -= OnFireStarted;
        OnFire.Ended -= OnFireEnded;
        FragileFloor.AnyBroken -= OnFloorBroken;
        HangingCage.AnyDropped -= OnCageDropped;
        LootChest.Opened -= OnChestOpened;
        LootItem.PickedUp -= OnPickedUp;
        OilJar.AnyBroken -= OnJarBroken;
        Water.Doused -= OnDoused;
        Unhook();
    }

    void OnDestroy()
    {
        _stop = true;
        if (Instance == this) Instance = null;
    }

    Voice MakeVoice(string name)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        var s = go.AddComponent<AudioSource>();
        s.playOnAwake = false;
        s.spatialBlend = 1f;
        s.dopplerLevel = 0f;
        s.rolloffMode = AudioRolloffMode.Custom;
        s.SetCustomCurve(AudioSourceCurveType.CustomRolloff, _rolloff);
        s.maxDistance = maxDistance;
        s.spread = 30f;
        var lp = go.AddComponent<AudioLowPassFilter>();
        lp.cutoffFrequency = 22000f;
        return new Voice { src = s, lp = lp };
    }

    // =====================================================================
    // API

    /// <summary>Clips de un sonido (los crea si el hilo aún no ha llegado).</summary>
    AudioClip[] Clips(SfxId id)
    {
        int k = (int)id;
        if (_clips[k] != null) return _clips[k];
        var d = _data[k];
        if (d == null)
        {
            int n = SfxSynth.Variants(id);
            d = new float[n][];
            for (int v = 0; v < n; v++) d[v] = SfxSynth.Generate(id, v);
        }
        var arr = new AudioClip[d.Length];
        for (int v = 0; v < d.Length; v++)
        {
            arr[v] = AudioClip.Create($"sfx_{id}_{v}", d[v].Length, 1, SfxSynth.Rate, false);
            arr[v].SetData(d[v], 0);
        }
        _data[k] = null;
        return _clips[k] = arr;
    }

    AudioClip Pick(SfxId id)
    {
        var c = Clips(id);
        if (c.Length == 1) return c[0];
        int k = (int)id, v = Random.Range(0, c.Length - 1);
        if (v >= _lastVariant[k]) v++;   // nunca la misma dos veces seguidas
        _lastVariant[k] = v;
        return c[v];
    }

    /// <summary>Suena 'id' en 'pos' (3D). 'follow' = va pegado a algo. Devuelve la fuente o null si no se oye.</summary>
    public static AudioSource Play(SfxId id, Vector3 pos, float volume = 1f, float pitch = 1f, Transform follow = null,
        int priority = 0, float range = -1f, float duration = -1f)
        => Instance != null ? Instance.PlayAt(id, pos, volume, pitch, follow, priority, range, duration) : null;

    /// <summary>Sin posición (en la cabeza del jugador): interfaz, ambiente.</summary>
    public static AudioSource Play2D(SfxId id, float volume = 1f, float pitch = 1f)
    {
        var a = Instance;
        if (a == null) return null;
        var s = a.PlayAt(id, Vector3.zero, volume, pitch, null, 5, -1f, -1f, true);
        return s;
    }

    AudioSource PlayAt(SfxId id, Vector3 pos, float volume, float pitch, Transform follow, int priority, float range, float duration,
        bool flat = false)
    {
        if (volume <= 0.001f || !isActiveAndEnabled) return null;
        if (range <= 0f) range = maxDistance;
        if (follow != null) pos = follow.position;
        if (!flat && _listener != null && (pos - _listener.position).sqrMagnitude > range * range) return null;
        var v = Take(priority);
        if (v == null) return null;
        v.follow = follow;
        v.priority = priority;
        v.started = Time.time;
        v.stopAt = duration > 0f ? Time.time + duration : -1f;
        v.baseVolume = volume * _libVolume[(int)id];
        var s = v.src;
        s.Stop();
        s.clip = Pick(id);
        s.loop = false;
        s.pitch = pitch;
        s.spatialBlend = flat ? 0f : 1f;
        s.maxDistance = range;
        s.transform.position = pos;
        v.occluded = !flat && Occluded(pos);
        v.nextOcclusion = Time.time + 0.2f;
        ApplyVolume(v, effects, true);
        s.Play();
        return s;
    }

    Voice Take(int priority)
    {
        Voice best = null;
        foreach (var v in _voices)
        {
            if (!v.src.isPlaying) return v;
            if (v.priority > priority) continue;
            if (best == null || v.priority < best.priority || (v.priority == best.priority && v.started < best.started)) best = v;
        }
        return best;
    }

    void ApplyVolume(Voice v, float group, bool instant)
    {
        float vol = v.baseVolume * group * master * (v.occluded ? occludedVolume : 1f);
        v.src.volume = instant ? vol : Mathf.MoveTowards(v.src.volume, vol, Time.deltaTime * 2f);
        float cut = v.occluded ? occludedCutoff : 22000f;
        v.lp.cutoffFrequency = instant ? cut : Mathf.Lerp(v.lp.cutoffFrequency, cut, Time.deltaTime * 8f);
    }

    /// <summary>Hay una pared (algo fijo, sin Rigidbody) entre el oyente y 'pos'.</summary>
    bool Occluded(Vector3 pos)
    {
        if (!occlusion || _listener == null) return false;
        Vector3 from = _listener.position, d = pos - from;
        float dist = d.magnitude;
        if (dist < 0.5f) return false;
        int n = Physics.RaycastNonAlloc(from, d / dist, Hits, dist - 0.35f, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            var c = Hits[i].collider;
            if (c == null || c.attachedRigidbody != null || c is CharacterController) continue;
            return true;
        }
        return false;
    }

    void Later(SfxId id, Vector3 pos, float delay, float vol = 1f, float pitch = 1f) =>
        _delayed.Add(new Delayed { id = id, pos = pos, vol = vol, pitch = pitch, at = Time.time + delay });

    static float Jitter(float k = 0.06f) => 1f + Random.Range(-k, k);

    // =====================================================================
    // Bucle

    void Update()
    {
        if (_listener == null || !_listener.gameObject.activeInHierarchy) FindListener();
        if (Time.time >= _nextScan) { _nextScan = Time.time + 1f; Scan(); }

        // Lo que ha preparado el hilo: los clips se crean aquí (un sonido por frame).
        for (int i = 0; i < SfxSynth.Count; i++)
            if (_clips[i] == null && _data[i] != null) { Clips((SfxId)i); break; }

        for (int i = _delayed.Count - 1; i >= 0; i--)
        {
            var d = _delayed[i];
            if (Time.time < d.at) continue;
            _delayed.RemoveAt(i);
            PlayAt(d.id, d.pos, d.vol, d.pitch, null, 2, -1f, -1f);
        }

        foreach (var v in _voices)
        {
            if (!v.src.isPlaying) continue;
            if (v.stopAt > 0f && Time.time >= v.stopAt) { v.src.Stop(); continue; }
            if (v.follow != null) v.src.transform.position = v.follow.position;
            if (Time.time >= v.nextOcclusion && v.src.spatialBlend > 0f)
            {
                v.nextOcclusion = Time.time + 0.25f;
                v.occluded = Occluded(v.src.transform.position);
            }
            ApplyVolume(v, effects, false);
        }

        Ambient();
        Fires();
        Doors();
        Gates();
        Monsters();
    }

    void LateUpdate()
    {
        // Encendidos de este frame: si son muchos a la vez es el mapa al generarse (no suenan).
        if (_ignited.Count > 0)
        {
            if (_ignited.Count <= 3 && Time.time >= _quietUntil)
                foreach (var f in _ignited)
                    if (f != null)
                    {
                        var k = FireKind(f);
                        PlayAt(SfxId.Ignite, f.FirePosition, k.id == SfxId.FuseLoop ? 0.4f : Mathf.Clamp(k.vol * 1.3f, 0.3f, 0.9f), Jitter(0.12f), null, 1, 18f, -1f);
                    }
            _ignited.Clear();
        }
    }

    void FindListener()
    {
        var l = FindAnyObjectByType<AudioListener>();
        _listener = l != null ? l.transform : null;
        if (l != null && l.GetComponent<AudioReverbFilter>() == null)
        {
            var r = l.gameObject.AddComponent<AudioReverbFilter>();
            r.reverbPreset = reverb;
        }
    }

    /// <summary>Cada segundo: jugador, mapa, puertas, monstruos y carbones nuevos.</summary>
    void Scan()
    {
        if (_player == null)
        {
            Unhook();
            _player = FindAnyObjectByType<FirstPersonController>();
            if (_player != null)
            {
                _playerHealth = _player.GetComponent<Health>();
                _sword = _player.GetComponentInChildren<HandSword>(true);
                _bar = _player.GetComponentInChildren<SpellBar>(true);
                if (_playerHealth != null) { _playerHealth.Damaged += OnPlayerDamaged; _playerHealth.Died += OnPlayerDied; }
                _player.Footstep += OnFootstep;
                _player.Landed += OnLanded;
                _player.SlideStarted += OnSlide;
                if (_sword != null) _sword.HitDone += OnSword;
                if (_bar != null) { _bar.Casted += OnCast; _bar.Started += OnUse; }
            }
        }
        if (_map == null)
        {
            _map = FindAnyObjectByType<ProcGen.MapBuilder>();
            if (_map != null) _map.Generated += OnMapGenerated;
        }
        _doorList = FindObjectsByType<SwingDoor>(FindObjectsSortMode.None);
        _gateList = FindObjectsByType<GuillotineDoor>(FindObjectsSortMode.None);
        _embers.Clear();
        _embers.AddRange(FindObjectsByType<EmberGroup>(FindObjectsSortMode.None));
        _gone.Clear();
        foreach (var kv in _monsters) if (kv.Key == null) _gone.Add(kv.Key);
        foreach (var m in _gone) _monsters.Remove(m);
        foreach (var m in MonsterAI.All)
            if (m != null && !_monsters.ContainsKey(m)) HookMonster(m);
    }

    readonly List<MonsterAI> _gone = new List<MonsterAI>();

    void Unhook()
    {
        if (_playerHealth != null) { _playerHealth.Damaged -= OnPlayerDamaged; _playerHealth.Died -= OnPlayerDied; }
        if (_player != null) { _player.Footstep -= OnFootstep; _player.Landed -= OnLanded; _player.SlideStarted -= OnSlide; }
        if (_sword != null) _sword.HitDone -= OnSword;
        if (_bar != null) { _bar.Casted -= OnCast; _bar.Started -= OnUse; }
        if (_map != null) _map.Generated -= OnMapGenerated;
        _player = null; _playerHealth = null; _sword = null; _bar = null; _map = null;
        foreach (var kv in _monsters)
            if (kv.Key != null)
            {
                kv.Key.StateChanged -= OnMonsterState;
                kv.Key.Swung -= OnMonsterSwung;
                if (kv.Value.health != null) kv.Value.health.Damaged -= OnMonsterDamaged;
            }
        _monsters.Clear();
    }

    void OnMapGenerated(ProcGen.MapBuilder b)
    {
        _quietUntil = Time.time + 1.5f;   // al montarse el mapa se encienden antorchas y caen cosas
        _doors.Clear();
        _gates.Clear();
        _fireKind.Clear();
        _onFire.Clear();
        _delayed.Clear();
    }

    // =====================================================================
    // Ambiente

    void Ambient()
    {
        if (_listener == null) return;
        if (!_drone.src.isPlaying)
        {
            _drone.src.clip = Pick(SfxId.AmbientDrone);
            _drone.baseVolume = 0.55f;
            _drone.src.Play();
        }
        _drone.src.volume = _drone.baseVolume * ambience * master;
        if (Time.time < _nextAmbient) return;
        _nextAmbient = Time.time + Random.Range(ambientInterval.x, ambientInterval.y);
        float r = Random.value;
        Vector3 at = _listener.position + Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Vector3.forward * Random.Range(4f, 14f)
                     + Vector3.up * Random.Range(0.5f, 2.5f);
        if (r < 0.55f) PlayAt(SfxId.Drip, at, ambience * Random.Range(0.4f, 0.9f), Jitter(0.15f), null, -1, 20f, -1f);
        else if (r < 0.7f) PlayAt(SfxId.Rumble, Vector3.zero, ambience * 0.6f, Jitter(0.1f), null, -1, -1f, -1f, true);
        else if (r < 0.85f) PlayAt(SfxId.Chains, at + (at - _listener.position).normalized * 8f, ambience * 0.8f, Jitter(0.1f), null, -1, 30f, -1f);
        else PlayAt(SfxId.Wind, Vector3.zero, ambience * 0.55f, Jitter(0.1f), null, -1, -1f, -1f, true);
    }

    // =====================================================================
    // Fuego que crepita

    (SfxId id, float vol) FireKind(Flammable f)
    {
        if (_fireKind.TryGetValue(f, out var k)) return k;
        if (f.GetComponentInParent<PowderBarrel>() != null) k = (SfxId.FuseLoop, 0.55f);
        else if (f.GetComponentInParent<TippingBrazier>() != null) k = (SfxId.FireLoop, 0.9f);
        else if (f.GetComponentInParent<WallTorch>() != null) k = (SfxId.FireLoop, 0.35f);
        else if (f.GetComponentInParent<GuillotineDoor>() != null || f.GetComponentInParent<HangingCage>() != null) k = (SfxId.FuseLoop, 0.3f);
        else if (f.GetComponentInParent<FirstPersonController>() != null) k = (SfxId.FireLoop, 0.22f);
        else k = (SfxId.FireLoop, 0.45f);
        _fireKind[f] = k;
        return k;
    }

    struct FireSpot { public Object key; public Transform t; public Vector3 offset; public SfxId id; public float vol, score; }
    readonly List<FireSpot> _spots = new List<FireSpot>();

    void AddSpot(Object key, Transform t, Vector3 offset, SfxId id, float vol)
    {
        if (t == null) return;
        float d = Vector3.Distance(t.position + offset, _listener.position);
        if (d > fireRange) return;
        _spots.Add(new FireSpot { key = key, t = t, offset = offset, id = id, vol = vol, score = vol / (1f + d) });
    }

    void Fires()
    {
        if (_listener == null) return;
        if (Time.time >= _nextFires)
        {
            _nextFires = Time.time + 0.25f;
            _spots.Clear();
            foreach (var f in Flammable.All)
            {
                if (f == null || !f.IsBurning || !f.isActiveAndEnabled) continue;
                var k = FireKind(f);
                var t = f.firePoint != null ? f.firePoint : f.transform;
                AddSpot(f, t, Vector3.zero, k.id, k.vol);
            }
            for (int i = _onFire.Count - 1; i >= 0; i--)
                if (_onFire[i] == null) _onFire.RemoveAt(i);
                else AddSpot(_onFire[i], _onFire[i].transform, Vector3.up * 0.5f, SfxId.FireLoop, 0.55f);
            foreach (var s in OilSpill.All)
                if (s != null && s.AnyBurning) AddSpot(s, s.transform, Vector3.zero, SfxId.FireLoop, Mathf.Clamp(0.35f + s.BurningCount / 500f, 0.35f, 1f));
            foreach (var v in Vine.All)
                if (v != null && v.IsBurning) AddSpot(v, v.transform, Vector3.zero, SfxId.FireLoop, 0.6f);
            foreach (var e in _embers)
                if (e != null && e.LitCount > 0) AddSpot(e, e.transform, Vector3.zero, SfxId.FireLoop, 0.3f);
            _spots.Sort((a, b) => b.score.CompareTo(a.score));
            int n = Mathf.Min(_spots.Count, _loops.Count);

            // Los que siguen entre los más cercanos conservan su voz; los nuevos cogen una libre.
            var keep = new bool[_loops.Count];
            var placed = new bool[n];
            for (int s = 0; s < n; s++)
                for (int l = 0; l < _loops.Count; l++)
                    if (!keep[l] && _loopKey[l] == _spots[s].key) { keep[l] = true; placed[s] = true; Assign(l, _spots[s], false); break; }
            for (int s = 0; s < n; s++)
            {
                if (placed[s]) continue;
                for (int l = 0; l < _loops.Count; l++)
                    if (!keep[l]) { keep[l] = true; Assign(l, _spots[s], true); break; }
            }
            for (int l = 0; l < _loops.Count; l++)
                if (!keep[l]) { _loopKey[l] = null; _loopTarget[l] = 0f; _loops[l].follow = null; }
        }
        for (int l = 0; l < _loops.Count; l++)
        {
            var v = _loops[l];
            if (v.follow != null) v.src.transform.position = v.follow.position;
            float target = _loopTarget[l] * effects * master * (v.occluded ? occludedVolume : 1f);
            v.src.volume = Mathf.MoveTowards(v.src.volume, target, Time.deltaTime * 1.5f);
            v.lp.cutoffFrequency = Mathf.Lerp(v.lp.cutoffFrequency, v.occluded ? occludedCutoff : 22000f, Time.deltaTime * 6f);
            if (v.src.isPlaying && v.src.volume <= 0.001f && _loopKey[l] == null) v.src.Stop();
        }
    }

    void Assign(int l, FireSpot s, bool fresh)
    {
        var v = _loops[l];
        _loopKey[l] = s.key;
        _loopTarget[l] = s.vol;
        v.follow = s.t;
        v.occluded = Occluded(s.t.position + s.offset);
        var clip = Clips(s.id)[0];
        if (fresh || v.src.clip != clip || !v.src.isPlaying)
        {
            v.src.clip = clip;
            v.src.pitch = Jitter(0.1f);
            v.src.volume = 0f;
            v.src.time = Random.Range(0f, clip.length * 0.9f);
            v.src.Play();
        }
    }

    // =====================================================================
    // Puertas y guillotinas (se miran cada frame: el ángulo y la altura ya dicen lo que pasa)

    void Doors()
    {
        if (_listener == null) return;
        float dt = Mathf.Max(Time.deltaTime, 1e-4f);
        foreach (var d in _doorList)
        {
            if (d == null) continue;
            if (!_doors.TryGetValue(d, out var s)) { _doors[d] = new DoorState { angle = d.Angle }; continue; }
            float speed = Mathf.Abs(d.Angle - s.angle) / dt;
            Vector3 p = d.hinge != null ? d.hinge.position + Vector3.up * 1.5f : d.transform.position;
            bool near = (p - _listener.position).sqrMagnitude < maxDistance * maxDistance;
            if (near && Time.time >= _quietUntil)
            {
                if (speed > 25f && Time.time >= s.nextCreak)
                {
                    s.nextCreak = Time.time + 0.75f;
                    PlayAt(SfxId.DoorCreak, p, Mathf.Clamp01(speed / 160f) * 0.7f, Jitter(0.12f) * (0.9f + speed / 900f), d.hinge, 1, -1f, -1f);
                }
                if (s.speed > 80f && speed < 12f)
                    PlayAt(SfxId.DoorBang, p, Mathf.Clamp(s.speed / 300f, 0.3f, 1f), Jitter(), null, 2, -1f, -1f);
                else if (Mathf.Abs(d.Angle) < 2f && Mathf.Abs(s.angle) >= 2f)
                    PlayAt(SfxId.DoorBang, p, 0.45f, 1.25f * Jitter(), null, 1, -1f, -1f);   // se cierra
            }
            s.speed = Mathf.Lerp(s.speed, speed, 0.5f);
            s.angle = d.Angle;
        }
    }

    void Gates()
    {
        bool cranking = false;
        foreach (var g in _gateList)
        {
            if (g == null) continue;
            if (!_gates.TryGetValue(g, out var s)) { _gates[g] = new GateState { height = g.Height, falling = g.IsFalling }; continue; }
            Vector3 p = g.transform.position + Vector3.up * 2.5f;
            if (g.IsFalling && !s.falling && Time.time >= _quietUntil)
            {
                PlayAt(SfxId.RopeSnap, p, 0.9f, Jitter(), null, 3, -1f, -1f);
                PlayAt(SfxId.Chains, p, 0.6f, 0.8f, null, 2, -1f, -1f);
            }
            if (!g.IsFalling && g.Height > s.height + 1e-4f)
            {
                cranking = true;
                _crank.src.transform.position = g.transform.position + Vector3.up * 1.2f;
            }
            s.height = g.Height;
            s.falling = g.IsFalling;
        }
        if (cranking) _crankUntil = Time.time + 0.15f;
        bool on = Time.time < _crankUntil;
        if (on && !_crank.src.isPlaying) { _crank.src.clip = Clips(SfxId.CrankLoop)[0]; _crank.src.Play(); }
        _crank.baseVolume = on ? 0.7f : 0f;
        _crank.src.volume = Mathf.MoveTowards(_crank.src.volume, _crank.baseVolume * effects * master, Time.deltaTime * 6f);
        if (!on && _crank.src.isPlaying && _crank.src.volume <= 0.001f) _crank.src.Stop();
    }

    // =====================================================================
    // Monstruos

    void HookMonster(MonsterAI m)
    {
        var st = new MonsterState { last = m.transform.position, nextGrowl = Time.time + Random.Range(6f, 15f), steps = m.GetComponent<Mimic>() == null };
        float scale = Mathf.Max(0.3f, m.transform.lossyScale.y);
        st.pitch = 0.9f / scale;
        if (m.GetComponent<GloomTraits>() != null) st.pitch = 1.35f;
        else if (m.GetComponent<SnufferTraits>() != null) st.pitch = 1.12f;
        else if (m.GetComponent<SentinelTraits>() != null) st.pitch = 0.72f;
        else if (m.GetComponent<CinderTraits>() != null) st.pitch = 1.0f;
        else if (m.GetComponent<Mimic>() != null) st.pitch = 1.45f;
        else if (m.name.Contains("Listener")) st.pitch = 0.95f;
        st.health = m.GetComponent<Health>();
        m.StateChanged += OnMonsterState;
        m.Swung += OnMonsterSwung;
        if (st.health != null) st.health.Damaged += OnMonsterDamaged;
        _monsters[m] = st;
    }

    void Monsters()
    {
        if (_listener == null) return;
        foreach (var m in MonsterAI.All)
        {
            if (m == null || !_monsters.TryGetValue(m, out var s)) continue;
            Vector3 p = m.transform.position, d = p - s.last;
            s.last = p;
            if (m.Current == MonsterAI.State.Dead || m.Frozen) continue;
            if ((p - _listener.position).sqrMagnitude > 35f * 35f) continue;
            d.y = 0f;
            float scale = Mathf.Max(0.3f, m.transform.lossyScale.y);
            if (s.steps && d.magnitude < 2f)
            {
                s.stride += d.magnitude;
                float stride = 1.25f * scale * (m.Current == MonsterAI.State.Chase ? 1.3f : 1f);
                if (s.stride >= stride)
                {
                    s.stride = 0f;
                    float vol = Mathf.Clamp(0.45f * scale + m.Velocity.magnitude * 0.06f, 0.2f, 1f);
                    PlayAt(SfxId.MonsterStep, p, vol, Jitter(0.08f) / Mathf.Sqrt(scale), null, 1, 34f, -1f);
                }
            }
            if (Time.time >= s.nextGrowl)
            {
                s.nextGrowl = Time.time + Random.Range(9f, 22f);
                if (m.Current == MonsterAI.State.Wander && m.GetComponent<SentinelTraits>() == null) PlayAt(SfxId.Growl, p + Vector3.up * 1.5f, 0.35f, s.pitch * Jitter(), m.transform, 1, 26f, -1f);
            }
        }
    }

    void OnMonsterState(MonsterAI m, MonsterAI.State st)
    {
        if (!_monsters.TryGetValue(m, out var s)) return;
        Vector3 p = m.transform.position + Vector3.up * 1.5f;
        switch (st)
        {
            case MonsterAI.State.Chase when m.GetComponent<SentinelTraits>() != null:
                PlayAt(SfxId.Metal, p, 0.9f, 0.6f * Jitter(), m.transform, 4, 30f, -1f);   // una armadura no ruge: chirría
                break;
            case MonsterAI.State.Chase:
                PlayAt(SfxId.Roar, p, 1f, s.pitch * Jitter(), m.transform, 4, 40f, -1f);
                s.nextGrowl = Time.time + Random.Range(6f, 12f);
                break;
            case MonsterAI.State.Investigate:
                if (Time.time >= s.nextGrowl - 5f) PlayAt(SfxId.Growl, p, 0.55f, s.pitch * Jitter(), m.transform, 2, 30f, -1f);
                break;
            case MonsterAI.State.GiveUp:
                PlayAt(SfxId.Growl, p, 0.4f, s.pitch * 0.9f * Jitter(), m.transform, 1, 26f, -1f);
                break;
            case MonsterAI.State.Dead:
                PlayAt(SfxId.MonsterDeath, p, 1f, s.pitch * Jitter(), null, 5, 40f, -1f);
                break;
        }
    }

    void OnMonsterSwung(MonsterAI m, int hits)
    {
        if (!_monsters.TryGetValue(m, out var s)) return;
        Vector3 p = m.transform.position + Vector3.up * 1.4f;
        if (m.GetComponent<Mimic>() == null)
        {
            PlayAt(SfxId.Swing, p, 0.9f, 0.6f * Jitter(), null, 3, -1f, -1f);
            PlayAt(SfxId.Roar, p, 0.6f, s.pitch * 1.15f * Jitter(), m.transform, 2, -1f, 0.6f);
        }
        if (hits > 0) PlayAt(SfxId.Impact, p, 1f, 0.6f * Jitter(), null, 3, -1f, -1f);
    }

    void OnMonsterDamaged(Health h, DamageInfo info)
    {
        var m = h != null ? h.GetComponent<MonsterAI>() : null;
        if (m == null || !_monsters.TryGetValue(m, out var s) || Time.time < s.nextHurt || h.IsDead) return;
        s.nextHurt = Time.time + (info.type == DamageType.Fire ? 1.5f : 0.4f);
        PlayAt(SfxId.MonsterHurt, m.transform.position + Vector3.up * 1.5f, 0.8f, s.pitch * Jitter(), m.transform, 3, -1f, -1f);
    }

    // =====================================================================
    // Jugador

    /// <summary>Pisada: pie (0/1) y fuerza (1 = andando), justo al apoyar (<see cref="BodyMotion"/>): suena lo que se nota.</summary>
    void OnFootstep(int foot, float force)
    {
        if (_player == null) return;
        var t = _player.transform;
        // Un pie suena un poco distinto del otro (como al andar de verdad).
        float pitch = Jitter(0.05f) * (foot == 0 ? 1f : 0.95f);
        if (_player.IsCrouching) PlayAt(SfxId.StepSoft, t.position, footsteps * Mathf.Clamp(0.9f * force, 0.15f, 0.55f), pitch, t, 0, 10f, -1f);
        else PlayAt(SfxId.Step, t.position, footsteps * Mathf.Clamp(0.4f + 0.32f * force, 0.4f, 1.1f), pitch * Mathf.Clamp(1.05f - 0.05f * force, 0.9f, 1.05f), t, 1, 20f, -1f);
    }

    /// <summary>Aliento al cansarse (al ritmo con el que sube y baja la cabeza).</summary>
    void OnSlide()
    {
        if (_player == null) return;
        PlayAt(SfxId.Slide, _player.transform.position, footsteps * 1.1f, Jitter(0.06f), _player.transform, 2, 20f, -1f);
    }

    /// <summary>Aterrizaje (velocidad de caída).</summary>
    void OnLanded(float fall)
    {
        if (_player == null) return;
        var t = _player.transform;
        PlayAt(SfxId.Land, t.position, footsteps * Mathf.Clamp(fall / 9f, 0.35f, 1.2f), Jitter(0.05f), t, 2, 24f, -1f);
    }

    void OnSword(HandSword s, int hits)
    {
        Vector3 p = s.transform.position;
        PlayAt(SfxId.Swing, p, 0.75f, Jitter(0.1f), s.transform, 2, -1f, -1f);
        if (hits > 0) PlayAt(SfxId.SwordHit, p + s.transform.forward, 0.9f, Jitter(0.08f), null, 3, -1f, -1f);
    }

    /// <summary>Empieza a quemar un pergamino (el papel que prende) o a beber.</summary>
    void OnUse(SpellBar bar, Spell spell)
    {
        var t = bar.transform;
        if (spell.NeedsFire) PlayAt(SfxId.Ignite, t.position, 0.45f, 1.7f, t, 2, -1f, -1f);
        else if (spell is PotionSpell) PlayAt(SfxId.Splash, t.position, 0.22f, 1.9f, t, 2, -1f, -1f);
    }

    void OnCast(SpellBar bar, Spell spell)
    {
        var t = bar.transform;
        Vector3 p = t.position;
        switch (spell)
        {
            case FireboltSpell _:
                PlayAt(SfxId.Ignite, p, 0.9f, 1.35f, t, 3, -1f, -1f);
                PlayAt(SfxId.SpellCast, p, 0.5f, 0.8f, t, 2, -1f, -1f);
                break;
            case LightningSpell ls:
                PlayAt(SfxId.Lightning, p, 0.85f, 1f, t, 4, -1f, ls.duration);
                break;
            case LightSpell _:
                PlayAt(SfxId.Chime, p, 0.8f, 1f, t, 3, -1f, -1f);
                break;
            case RevealSpell _:
                PlayAt(SfxId.Chime, p, 0.8f, 0.75f, t, 3, -1f, -1f);
                PlayAt(SfxId.SpellCast, p, 0.5f, 0.7f, t, 2, -1f, -1f);
                break;
            case PotionSpell _:
                PlayAt(SfxId.Chime, p, 0.35f, 1.5f, t, 2, -1f, -1f);
                break;
            case WaterSpell _:
                PlayAt(SfxId.Splash, p, 0.7f, 1.1f, t, 3, -1f, -1f);
                break;
            default:
                PlayAt(SfxId.SpellCast, p, 0.7f, 1f, t, 2, -1f, -1f);
                break;
        }
    }

    void OnPlayerDamaged(Health h, DamageInfo info)
    {
        if (Time.time < _nextPlayerHurt || h.IsDead) return;
        bool fire = info.type == DamageType.Fire;
        if (fire && info.amount < 4f && Time.time < _nextPlayerHurt + 0.8f) return;
        _nextPlayerHurt = Time.time + (fire ? 1.2f : 0.45f);
        PlayAt(SfxId.PlayerHurt, h.transform.position + Vector3.up * 1.5f, fire ? 0.6f : Mathf.Clamp(0.5f + info.amount / 40f, 0.5f, 1f),
            Jitter(), h.transform, 4, -1f, -1f);
    }

    void OnPlayerDied(Health h, DamageInfo info)
    {
        PlayAt(SfxId.PlayerHurt, h.transform.position + Vector3.up * 1.5f, 1f, 0.8f, h.transform, 5, -1f, -1f);
        PlayAt(SfxId.Rumble, Vector3.zero, 0.9f, 0.8f, null, 5, -1f, -1f, true);
    }

    // =====================================================================
    // Mundo

    void OnBumped(ImpactNoise obj, Vector3 p, float speed, float mass)
    {
        if (Time.time < _quietUntil || obj == null) return;
        var g = obj.GetComponent<Grabbable>();
        if (g != null && g.IsHeld && speed < 3f) return;   // lo que llevas roza al moverlo
        float vol = Mathf.Clamp01((speed - 0.6f) / 6f) * Mathf.Clamp(0.5f + mass / 40f, 0.5f, 1.3f);
        if (obj.GetComponent<LootItem>() != null && obj.GetComponent<LootItem>().itemId == "gold")
        {
            PlayAt(SfxId.Coins, p, vol * 0.7f, Jitter(0.1f), null, 1, -1f, -1f);
            return;
        }
        // Suena a lo que es (Matter).
        switch (obj.Substance)
        {
            case Substance.Metal: PlayAt(SfxId.Metal, p, vol, Jitter(0.08f) * (mass > 100f ? 0.8f : mass > 10f ? 1.1f : 1.45f), null, 3, 40f, -1f); return;
            case Substance.Cloth: case Substance.Paper: case Substance.Plant: vol *= 0.3f; break;
        }
        float pitch = Mathf.Clamp(1.45f - 0.22f * Mathf.Log(mass + 1f, 2f), 0.45f, 1.5f);
        PlayAt(SfxId.Impact, p, vol, pitch * Jitter(0.06f), null, 1, -1f, -1f);
    }

    /// <summary>Ruidos de mecanismos y criaturas: suena según quién lo ha hecho.</summary>
    void OnNoise(Noise.Event e)
    {
        var src = e.source;
        if (src == null || e.kind == NoiseKind.Step || e.kind == NoiseKind.Explosion) return;
        Vector3 p = e.position;
        if (src.TryGetComponent<PressurePlate>(out var plate))
            PlayAt(SfxId.PlateClick, p, 0.8f, plate.Pressed ? 1f : 0.82f, null, 3, 22f, -1f);
        else if (src.TryGetComponent<SpikeTrap>(out var spikes))
        {
            PlayAt(SfxId.PlateClick, p, 0.4f, 1.4f, null, 2, -1f, -1f);
            Later(SfxId.Spikes, p, spikes.warning, 1f, Jitter());
        }
        else if (src.TryGetComponent<DartTrap>(out _))
        {
            PlayAt(SfxId.Dart, p, 0.9f, Jitter(), null, 3, -1f, -1f);
            Later(SfxId.Dart, p, 0.12f, 0.8f, 1.1f);
            Later(SfxId.Dart, p, 0.24f, 0.7f, 0.95f);
        }
        else if (src.TryGetComponent<FireJet>(out var jet))
        {
            PlayAt(SfxId.PlateClick, p, 0.4f, 0.7f, null, 2, -1f, -1f);
            PlayAt(SfxId.FireJet, p + jet.transform.forward * 1.5f, 1f, Jitter(0.04f), null, 4, 36f, jet.warning + jet.duration + 0.4f);
        }
        else if (src.TryGetComponent<Lever>(out _))
            PlayAt(SfxId.Lever, p, 0.9f, Jitter(), null, 3, -1f, -1f);
        else if (src.TryGetComponent<WaterJar>(out _))
        {
            PlayAt(SfxId.Shatter, p, 0.9f, 0.85f * Jitter(), null, 3, -1f, -1f);
            PlayAt(SfxId.Splash, p, 1f, Jitter(), null, 3, -1f, -1f);
        }
        else if (src.TryGetComponent<GuillotineDoor>(out _))
        {
            PlayAt(SfxId.Metal, p, 1f, 0.75f * Jitter(), null, 4, 40f, -1f);
            PlayAt(SfxId.DoorBang, p, 0.8f, 0.7f, null, 3, -1f, -1f);
        }
        else if (src.TryGetComponent<Mimic>(out _))
            PlayAt(SfxId.Bite, p + Vector3.up * 0.5f, 1f, Jitter(), null, 4, -1f, -1f);
        else if (src.TryGetComponent<SnufferTraits>(out _))
            PlayAt(SfxId.Hiss, p + Vector3.up * 1.5f, 0.7f, 0.85f * Jitter(), null, 2, -1f, -1f);
    }

    void OnExploded(Vector3 c, float radius, float damage, float force, GameObject src)
    {
        PlayAt(SfxId.Explosion, c, Mathf.Clamp(radius / 4.5f, 0.5f, 1.2f), Jitter(0.08f), null, 10, 70f, -1f);
        if (_listener != null && (c - _listener.position).magnitude < 25f)
            Later(SfxId.Rumble, c, 0.3f, 0.6f, 1.3f);
    }

    void OnBurningChanged(Flammable f)
    {
        if (f == null || !f.IsBurning || !Application.isPlaying) return;
        if (_listener == null || (f.FirePosition - _listener.position).sqrMagnitude > 18f * 18f) return;
        _ignited.Add(f);
    }

    void OnFireStarted(OnFire f)
    {
        if (f == null) return;
        _onFire.Add(f);
        if (Time.time >= _quietUntil) PlayAt(SfxId.Ignite, f.transform.position + Vector3.up * 0.5f, 0.6f, 0.9f * Jitter(), null, 2, 20f, -1f);
    }

    void OnFireEnded(OnFire f) => _onFire.Remove(f);

    void OnFloorBroken(FragileFloor f)
    {
        if (f == null) return;
        PlayAt(SfxId.FloorCrack, f.transform.position, 1f, Jitter(0.05f), null, 8, 50f, -1f);
        Later(SfxId.Rumble, f.transform.position, 0.5f, 0.8f, 1.2f);
    }

    void OnCageDropped(HangingCage c)
    {
        if (c == null) return;
        Vector3 p = c.transform.position + Vector3.up;
        PlayAt(SfxId.RopeSnap, p, 1f, 0.9f * Jitter(), null, 4, -1f, -1f);
        PlayAt(SfxId.Chains, p, 0.8f, 0.85f, c.transform, 3, -1f, -1f);
    }

    void OnChestOpened(LootChest chest, GameObject item)
    {
        if (chest == null) return;
        PlayAt(SfxId.ChestOpen, chest.transform.position + Vector3.up * 0.5f, 0.85f, Jitter(0.08f), null, 3, -1f, -1f);
    }

    void OnPickedUp(LootItem item, Interactor who)
    {
        if (item == null) return;
        Vector3 p = item.transform.position;
        if (item.itemId == "gold") PlayAt(SfxId.Coins, p, 0.8f, Jitter(0.08f), null, 3, -1f, -1f);
        else PlayAt(SfxId.Pickup, p, 0.7f, Jitter(0.1f), null, 3, -1f, -1f);
    }

    void OnJarBroken(OilJar jar, Vector3 p)
    {
        PlayAt(SfxId.Shatter, p, 1f, Jitter(0.08f), null, 3, -1f, -1f);
        PlayAt(SfxId.Splash, p, 0.45f, 0.7f, null, 2, -1f, -1f);   // aceite: más espeso
    }

    void OnDoused(Vector3 c, int n)
    {
        if (Time.time < _quietUntil || Time.time < _nextHiss) return;   // los charcos y pilones apagan cada frame
        _nextHiss = Time.time + 0.4f;
        PlayAt(SfxId.Hiss, c, Mathf.Clamp(0.4f + n * 0.15f, 0.4f, 1f), Jitter(0.1f), null, 2, -1f, -1f);
    }
}
