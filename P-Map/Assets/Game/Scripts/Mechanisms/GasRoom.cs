using System.Collections.Generic;
using ProcGen;
using UnityEngine;

/// <summary>
/// Sala llena de gas. Sale de la tubería rajada de un lanzallamas viejo (<see cref="OldTrap"/>).
/// 2026-12-23 (el usuario: "te tienes que acercar demasiado; debería notarse a medio camino de llegar a la siguiente sala, y al
/// entrar a la sala con la antorcha, explotar; y no sé cómo desactivar esa trampa"). Antes iba por distancia a la fuga; ahora:
/// - por cada puerta, el gas se cuela hasta la mitad del camino a la sala de al lado (<see cref="Reach"/>, andando por los pasillos,
///   entre <see cref="minWarn"/> y <see cref="maxWarn"/> m): ahí la llama empieza a crecer y a chasquear, cada vez más hasta la puerta
///   (el gas no se ve: solo se nota en la llama y se oye sisear);
/// - cualquier llama dentro de la sala la hace explotar entera (una vez): antorcha, bola de fuego, algo ardiendo, el Cinder.
/// Dos formas de quitarla de en medio:
/// - entrar con la antorcha tapada (agachado o con R, <see cref="HandTorch.Ember"/>) y cerrar la válvula roja de la tubería
///   (<see cref="GasValve"/>, mantener F): el gas se va y la sala queda segura con su botín;
/// - volarla desde fuera, lanzando la antorcha o una bola de fuego (el botín se quema).
/// Los fuegos del mapa de la sala empiezan apagados.
/// </summary>
public class GasRoom : MonoBehaviour
{
    [Tooltip("Cercanía (0-1) desde la que chisporrotea.")]
    [Range(0f, 1f)] public float sputterFrom = 0.12f;
    [Tooltip("El aviso llega hasta la mitad del camino a la siguiente sala, entre estos metros.")]
    public float minWarn = 4f, maxWarn = 9f;
    [Tooltip("Metros dentro de la sala a los que una llama la prende (en el umbral todavía no).")]
    public float inside = 0.6f;
    [Tooltip("Con la válvula cerrada, segundos que tarda el gas en irse.")]
    public float clearTime = 4f;
    [Tooltip("En la fuga; baja con la distancia. Con las llamas de después, con la vida llena se sobrevive.")]
    public float damage = 60f;
    public float force = 14f;

    public RoomArea Room { get; private set; }
    /// <summary>De dónde sale el gas (en el suelo, junto a una pared).</summary>
    public Vector3 Leak { get; private set; }
    /// <summary>Hasta dónde se nota por la puerta que más lejos llega (m).</summary>
    public float Outer { get; private set; }
    /// <summary>Ya no hay gas: ha explotado o se ha cerrado la válvula.</summary>
    public bool Spent { get; private set; }
    /// <summary>La han desactivado cerrando la válvula.</summary>
    public bool Disarmed { get; private set; }
    /// <summary>Válvula cerrada, el gas aún se está yendo.</summary>
    public bool Clearing => _clearAt > 0f && !Spent;
    /// <summary>Lo cerca que está el fuego más cercano: 0 = no se nota, 1 = explota.</summary>
    public float Closeness { get; private set; }
    /// <summary>Qué lo hizo explotar (registro).</summary>
    public string Cause { get; private set; } = "-";

    BoxCollider _reserve;
    float _nextCrackle, _clearAt;
    MapBuilder _map;
    static bool _toldFlame, _toldValve;

    /// <summary>Por dónde se cuela el gas fuera de la sala: un módulo, por dónde se entra en él y a cuántos metros de la puerta.</summary>
    struct Way { public int module; public Vector3 entry; public float dist, warn; }
    readonly List<Way> _ways = new List<Way>();
    TorchLighting _torch;

    public static GasRoom Create(RoomArea room, PcgRandom rng, DungeonEvents ev, Transform parent)
    {
        var go = new GameObject($"GasRoom_{room.module}");
        go.transform.SetParent(parent, true);
        go.transform.position = room.Center;
        var g = go.AddComponent<GasRoom>();
        g.Room = room;
        // La fuga, en la pared más apartada de las puertas: se puede cruzar la sala sin pasar por encima.
        var leak = room.Center;
        var normal = Vector3.zero;
        float far = room.DistanceToDoor(leak);
        for (int i = 0; i < 25; i++)
        {
            if (!room.WallSpot(rng, 1.5f, out var wp, out var n)) continue;
            var p = wp + n * 0.4f;
            float d = room.DistanceToDoor(p);
            if (normal != Vector3.zero && d <= far) continue;
            far = d;
            leak = p;
            normal = n;
        }
        // Sin sitio lejos de las puertas: donde se pueda. Sin tubería no habría válvula que cerrar.
        for (int i = 0; i < 40 && normal == Vector3.zero; i++)
            if (room.WallSpot(rng, 0.8f, out var wp, out var n)) { normal = n; leak = wp + n * 0.4f; far = room.DistanceToDoor(leak); }
        leak.y = room.floorY;
        g.Leak = leak;
        g._map = ev.GetComponent<MapBuilder>();
        g.FindWays();
        if (normal != Vector3.zero) g.OldTrap(leak - normal * 0.4f, normal, ev);
        // Reserva el sitio mientras se colocan los muebles (después, este mismo fotograma): que ninguno tape la fuga. Se quita en Start.
        g._reserve = go.AddComponent<BoxCollider>();
        g._reserve.center = go.transform.InverseTransformPoint(leak + Vector3.up * 0.8f);
        g._reserve.size = new Vector3(1.4f, 1.2f, 1.4f);   // que se llegue a la válvula
        // Sus fuegos del mapa, apagados.
        int off = 0;
        foreach (var f in Flammable.All.ToArray())
        {
            if (f == null || !room.Contains(f.FirePosition)) continue;
            var torch = f.GetComponentInParent<TorchItem>();
            if (torch != null && torch.Holder != null) continue;
            f.startBurning = false;
            if (f.IsBurning) { f.SetBurning(false, true); off++; }
        }
        PlaytestLog.Write("GAS", $"Sala con gas en el módulo {room.module}: fuga en {leak:F1}, a {far:0.0} m de la puerta más cercana. Se nota hasta a {g.Outer:0.0} m de la puerta y explota con fuego dentro ({off} fuego(s) del mapa apagado(s)).");
        return g;
    }

    /// <summary>
    /// De dónde sale el gas (2026-12-22, el usuario: "la fuga puede ser de trampas antiguas averiadas"): un lanzallamas viejo. La
    /// tubería baja del techo, está rajada a la altura de la rodilla y por ahí se escapa; la boquilla cuelga, la placa que lo
    /// disparaba está hundida y rota, y quedan el hollín y los huesos del último que la pisó.
    /// </summary>
    void OldTrap(Vector3 wall, Vector3 normal, DungeonEvents ev)
    {
        var t = new GameObject("BrokenFireTrap").transform;
        t.SetParent(transform, true);
        t.SetPositionAndRotation(wall, Quaternion.LookRotation(normal));
        var iron = ev.ironMaterial;
        var rust = RoomArea.Tint(iron, new Color(0.34f, 0.17f, 0.08f));
        var soot = RoomArea.Tint(ev.stoneMaterial, new Color(0.07f, 0.065f, 0.06f));
        // Hollín: abanico en la pared y mancha en el suelo.
        Prims.Part(t, PrimitiveType.Cylinder, new Vector3(0f, 1.15f, 0.006f), new Vector3(1.1f, 0.005f, 1.5f), soot, false, new Vector3(90f, 0f, 0f), false);
        Prims.Part(t, PrimitiveType.Cylinder, new Vector3(0f, 0.006f, 1.1f), new Vector3(1.2f, 0.005f, 1.9f), soot, false, default, false);
        // Tubería desde el techo, con abrazaderas; el último tramo, partido y torcido.
        Prims.Part(t, PrimitiveType.Cylinder, new Vector3(-0.35f, 2.7f, 0.09f), new Vector3(0.13f, 1.9f, 0.13f), rust);
        for (int i = 0; i < 3; i++)
            Prims.Part(t, PrimitiveType.Cube, new Vector3(-0.35f, 1.3f + i * 1.3f, 0.07f), new Vector3(0.26f, 0.07f, 0.17f), iron);
        Prims.Part(t, PrimitiveType.Cylinder, new Vector3(-0.29f, 0.38f, 0.13f), new Vector3(0.13f, 0.32f, 0.13f), rust, false, new Vector3(-9f, 0f, 11f));
        Prims.Part(t, PrimitiveType.Cube, new Vector3(-0.34f, 0.75f, 0.12f), new Vector3(0.09f, 0.14f, 0.09f), ev.darkMaterial, false, new Vector3(0f, 30f, 20f), false);   // la raja
        // Boquilla: su placa en la pared, y ella colgando de un tornillo.
        Prims.Part(t, PrimitiveType.Cube, new Vector3(0.1f, 0.95f, 0.03f), new Vector3(0.42f, 0.42f, 0.05f), rust, false, new Vector3(0f, 0f, 14f));
        Prims.Part(t, PrimitiveType.Cylinder, new Vector3(0.12f, 0.86f, 0.16f), new Vector3(0.2f, 0.14f, 0.2f), iron, false, new Vector3(140f, 0f, 12f));
        Prims.Part(t, PrimitiveType.Cylinder, new Vector3(-0.12f, 0.98f, 0.1f), new Vector3(0.07f, 0.2f, 0.07f), rust, false, new Vector3(0f, 0f, 78f));
        // La placa de presión, partida en dos y hundida, y los huesos del que la pisó.
        Prims.Part(t, PrimitiveType.Cube, new Vector3(-0.26f, 0.02f, 1.25f), new Vector3(0.48f, 0.05f, 0.9f), ev.stoneMaterial, false, new Vector3(3f, 0f, -5f));
        Prims.Part(t, PrimitiveType.Cube, new Vector3(0.27f, 0.025f, 1.28f), new Vector3(0.5f, 0.05f, 0.88f), ev.stoneMaterial, false, new Vector3(-4f, 7f, 6f));
        var bone = ev.boneMaterial;
        Prims.Part(t, PrimitiveType.Sphere, new Vector3(0.72f, 0.1f, 1.5f), new Vector3(0.2f, 0.19f, 0.24f), bone);
        for (int i = 0; i < 5; i++)
            Prims.Part(t, PrimitiveType.Capsule, new Vector3(0.45f + (i % 3) * 0.16f, 0.035f, 1.75f + i * 0.1f), new Vector3(0.05f, 0.17f, 0.05f), bone, false, new Vector3(90f, i * 47f, 0f));
        // Se oye escapar.
        var hiss = SoundFX.Loop(SoundFX.WaterRush, t, new Vector3(-0.34f, 0.75f, 0.15f), 0.16f, 9f);
        if (hiss != null) hiss.pitch = 2.3f;
        // Válvula roja en la tubería, a la altura del pecho: se cierra y se acabó el gas.
        GasValve.Create(this, t, new Vector3(-0.35f, 1.28f, 0.24f), iron);
        _hiss = hiss;
        _out = normal;
    }

    Vector3 _out;
    AudioSource _hiss;

    /// <summary>
    /// Por cada puerta, sigue los pasillos hasta la primera sala y se queda con la mitad de ese camino.
    /// </summary>
    void FindWays()
    {
        _ways.Clear();
        Outer = minWarn;
        if (_map == null || _map.CurrentLayout == null) return;
        var layout = _map.CurrentLayout;
        foreach (var first in layout.links)
        {
            if (first.moduleA != Room.module && first.moduleB != Room.module) continue;
            var door = Conn(first, Room.module);
            var found = new List<Way> { new Way { module = first.moduleA == Room.module ? first.moduleB : first.moduleA, entry = door } };
            float next = maxWarn * 2f;   // metros hasta la siguiente sala
            for (int i = 0; i < found.Count; i++)
            {
                var w = found[i];
                if (IsRoom(w.module)) { next = Mathf.Min(next, w.dist); continue; }
                foreach (var l in layout.links)
                {
                    int to = l.moduleA == w.module ? l.moduleB : l.moduleB == w.module ? l.moduleA : -1;
                    if (to < 0 || to == Room.module) continue;
                    var at = Conn(l, w.module);
                    float d = w.dist + (at - w.entry).magnitude;
                    if (d > maxWarn * 2f || found.Exists(f => f.module == to && f.dist <= d)) continue;
                    found.Add(new Way { module = to, entry = at, dist = d });
                }
            }
            // Si la sala de al lado está pegada, se nota igualmente desde 'minWarn'.
            float warn = Mathf.Clamp(next * 0.5f, minWarn, maxWarn);
            Outer = Mathf.Max(Outer, warn);
            foreach (var w in found) if (w.dist < warn) { var k = w; k.warn = warn; _ways.Add(k); }
        }
    }

    bool IsRoom(int m) => _map.Shapes[_map.CurrentLayout.modules[m].def].def.HasTag("Room");

    Vector3 Conn(ModuleLink l, int module) =>
        _map.Instances[module].GetConnectors()[l.moduleA == module ? l.connA : l.connB].transform.position;

    /// <summary>Metros andando de 'p' a la puerta más cercana del gas (0 = dentro) y hasta dónde llega el aviso por ahí. Infinito si no llega.</summary>
    public float Reach(Vector3 p, out float warn)
    {
        warn = minWarn;
        if (Room.Contains(p)) return 0f;
        float best = float.PositiveInfinity;
        int m = _map != null ? _map.ModuleIndexAt(p) : -1;
        if (m < 0) return best;
        if (m == Room.module) return p.y < Room.floorY + 4.4f ? 0f : best;
        foreach (var w in _ways)
        {
            if (w.module != m) continue;
            var to = p - w.entry;
            to.y = Mathf.Max(0f, Mathf.Abs(to.y) - 2f);   // la altura a la que se lleva no cuenta; otro piso sí
            float d = w.dist + to.magnitude;
            if (d / w.warn >= best / warn) continue;
            best = d;
            warn = w.warn;
        }
        return best;
    }

    /// <summary>Dentro de la sala, pasado el umbral (pegado a una pared también cuenta).</summary>
    bool Within(Vector3 p) => Room.Contains(p) && Room.DistanceToDoor(p) > inside;

    /// <summary>0 = no se nota, casi 1 = en la puerta, 1 = dentro (explota).</summary>
    public float Near(Vector3 p)
    {
        if (Within(p)) return 1f;
        float d = Reach(p, out float warn);
        return float.IsInfinity(d) ? 0f : 0.95f * Mathf.Clamp01(1f - d / warn);
    }

    /// <summary>Se ha cerrado la válvula: el gas tarda un poco en irse (mientras, sigue ardiendo).</summary>
    public void Shut()
    {
        if (Spent || Clearing) return;
        _clearAt = Time.time + clearTime;
        if (_hiss != null) _hiss.Stop();
        DungeonEvents.Notify("Válvula cerrada: espera a que se vaya el gas", clearTime);
        PlaytestLog.Write("GAS", $"Cierra la válvula del módulo {Room.module}.");
    }

    void Cleared()
    {
        Spent = true;
        Disarmed = true;
        Closeness = 0f;
        if (_torch != null) _torch.intensityMultiplier = 1f;
        SoundFX.Play(SoundFX.Chime, Room.Center + Vector3.up * 1.5f, 0.5f, 1.1f, 25f);
        DungeonEvents.Notify("El gas se ha ido: ya puedes encender fuego aquí", 4f);
        PlaytestLog.Write("GAS", $"Sala del módulo {Room.module} desactivada.");
    }

    void Start() { if (_reserve != null) Destroy(_reserve); }
    void OnEnable() => Hazards.Exploded += OnExploded;
    void OnDisable() => Hazards.Exploded -= OnExploded;

    void OnExploded(Vector3 at, float radius, float dmg, float push, GameObject source)
    {
        if (!Spent && Room != null && Room.Contains(at)) Explode("otra explosión (" + Prims.Who(source) + ")");
    }

    void Update()
    {
        if (Spent) return;
        if (Clearing && Time.time >= _clearAt) { Cleared(); return; }
        var player = DungeonEvents.Player;
        // Lejos de todos no pasa nada: que no explote sin que nadie lo vea.
        if (player == null || RoomArea.Flat(player.position - Room.Center).magnitude > 40f) return;
        foreach (var bolt in Firebolt.All)
            if (bolt != null && Room.Contains(bolt.transform.position)) { Explode("una bola de fuego"); return; }

        // El gas no se ve (2026-12-23, el usuario: "el gas no se ve, se nota en la antorcha"): se oye salir y lo cuenta la llama.

        // El fuego que más cerca está de la fuga.
        float best = 0f, hand = 0f;
        Vector3 at = default;
        string what = null;
        foreach (var f in Flammable.All)
        {
            if (f == null || !f.IsBurning) continue;
            float k = Near(f.FirePosition);
            if (k <= 0f) continue;
            var t = f.GetComponent<TorchItem>();
            bool held = t != null && t.Holder != null;
            if (held) hand = Mathf.Max(hand, k);
            if (!held && k < 1f) k *= 0.4f;   // un brasero del pasillo da alguna chispa, sin tapar el aviso de la tuya
            if (k <= best) continue;
            best = k;
            at = f.FirePosition;
            what = held ? "la antorcha del jugador" : t != null ? "una antorcha tirada" : "un fuego dentro de la sala";
        }
        foreach (var m in MonsterAI.All)
        {
            if (m == null || m.Current == MonsterAI.State.Dead || !m.TryGetComponent<CinderTraits>(out var cinder) || cinder.IsDoused) continue;
            float k = Near(m.transform.position);
            if (k <= best) continue;
            best = k;
            at = m.transform.position + Vector3.up;
            what = "el Cinder";
        }
        foreach (var fire in OnFire.All)
        {
            if (fire == null || best >= 1f || !Within(fire.transform.position + Vector3.up * 0.5f)) continue;
            best = 1f;
            at = fire.transform.position + Vector3.up;
            what = $"{fire.name} en llamas";
        }
        Closeness = best;

        // Tu antorcha, sin exagerar (2026-12-23: "hazlo más sutil"): brilla algo más cuanto más cerca, con algún temblor y alguna chispa.
        if (_torch == null) _torch = player.GetComponentInChildren<TorchLighting>();
        float sputter = Mathf.Clamp01((best - sputterFrom) / (1f - sputterFrom));
        if (_torch != null)
        {
            float mine = Mathf.Clamp01((hand - sputterFrom) / (1f - sputterFrom));
            float want = 1f + 0.4f * hand;
            _torch.intensityMultiplier = mine > 0f && Random.value < (1.5f + 9f * mine) * Time.deltaTime
                ? want * Random.Range(1f - 0.45f * mine, 1f - 0.1f * mine)
                : Mathf.MoveTowards(_torch.intensityMultiplier, want, Time.deltaTime * 4f);
        }
        if (best >= 1f) { Explode(what); return; }
        Hints(player, hand);
        if (sputter <= 0f) return;
        if (Random.value < (0.6f + 7f * sputter * sputter) * Time.deltaTime) Motes.Sparks(at, 1);
        if (Time.time < _nextCrackle) return;
        _nextCrackle = Time.time + Mathf.Lerp(1.8f, 0.4f, sputter);
        SoundFX.Play(SoundFX.Crackle, at, 0.08f + 0.3f * sputter, 0.85f + 0.4f * sputter + Random.value * 0.1f, 15f);
    }

    /// <summary>La primera vez, qué está pasando y qué se puede hacer.</summary>
    void Hints(Transform player, float hand)
    {
        if (!_toldFlame && hand > 0.25f)
        {
            _toldFlame = true;
            DungeonEvents.Notify("Tu llama tiembla y chasquea: hay gas más adelante. Tápala (agáchate o R) antes de entrar", 6f);
        }
        if (!_toldValve && _out != Vector3.zero && !Clearing && Room.Contains(player.position + Vector3.up * 0.5f, 0.5f))
        {
            _toldValve = true;
            DungeonEvents.Notify("El gas sale de una tubería rota: cierra su válvula roja", 6f);
        }
    }

    void Explode(string cause)
    {
        if (Spent) return;
        Spent = true;
        if (_hiss != null) _hiss.Stop();
        Cause = cause;
        if (_torch != null) _torch.intensityMultiplier = 1f;
        // Desde la fuga hasta el último rincón de la sala.
        float r = 0f;
        var b = Room.bounds;
        foreach (float x in new[] { b.min.x, b.max.x })
            foreach (float z in new[] { b.min.z, b.max.z })
                r = Mathf.Max(r, RoomArea.Flat(new Vector3(x, 0f, z) - Leak).magnitude);
        var center = Leak + (Room.Center - Leak).normalized * 0.6f + Vector3.up * 1.3f;   // algo separada de la pared
        var player = DungeonEvents.Player;
        var hp = player != null ? player.GetComponent<Health>() : null;
        float before = hp != null ? hp.Current : 0f;
        Hazards.Explosion(center, r + 1.5f, damage, force, gameObject, r);
        // La llamarada llena la sala y sale por las puertas (playtest 11: desde el umbral, la esquina tapaba el centro y no hacía nada).
        if (hp != null && !hp.IsDead && hp.Current >= before && Room.Contains(player.position + Vector3.up * 0.5f, -1.2f))
        {
            var away = RoomArea.Flat(player.position - Room.Center).normalized;
            float k = Mathf.Max(0.5f, 1f - RoomArea.Flat(player.position - Leak).magnitude / (r + 1.5f));
            hp.Damage(new DamageInfo(damage * k, DamageType.Explosion, player.position + Vector3.up, (away + Vector3.up * 0.4f).normalized * force * k, gameObject));
        }
        SoundFX.Play(SoundFX.Slam, center, 1f, 0.5f, 60f);
        Noise.Emit(center, 3f, NoiseKind.Explosion, gameObject);
        PlaytestLog.Write("GAS", $"¡Explota el gas del módulo {Room.module}! ({cause})");
    }

    void OnDestroy() { if (_torch != null) _torch.intensityMultiplier = 1f; }
}

/// <summary>Válvula de la tubería del gas: mantén F para cerrarla. Al soltarla a medias se afloja sola.</summary>
public class GasValve : MonoBehaviour, IHoldInteractable, IInteractHint
{
    public float turnTime = 2.5f;

    GasRoom _gas;
    Transform _wheel;
    float _done, _heldAt = -1f, _nextClick;

    public static GasValve Create(GasRoom gas, Transform pipe, Vector3 at, Material iron)
    {
        var go = new GameObject("GasValve");
        go.transform.SetParent(pipe, false);
        go.transform.localPosition = at;
        var v = go.AddComponent<GasValve>();
        v._gas = gas;
        var box = go.AddComponent<BoxCollider>();
        box.size = new Vector3(0.42f, 0.42f, 0.2f);
        // Rojo con un poco de luz propia: hay que encontrarla con la antorcha tapada.
        var red = RoomArea.Tint(iron, new Color(0.75f, 0.09f, 0.05f), 0.35f);
        Prims.Part(go.transform, PrimitiveType.Cylinder, new Vector3(0f, 0f, -0.08f), new Vector3(0.07f, 0.09f, 0.07f), iron, false, new Vector3(90f, 0f, 0f), false);
        v._wheel = new GameObject("Wheel").transform;
        v._wheel.SetParent(go.transform, false);
        for (int i = 0; i < 10; i++)
        {
            float a = i * 36f * Mathf.Deg2Rad;
            Prims.Part(v._wheel, PrimitiveType.Cube, new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f) * 0.17f, new Vector3(0.04f, 0.115f, 0.04f), red, false, new Vector3(0f, 0f, i * 36f), false);
        }
        for (int i = 0; i < 2; i++)
            Prims.Part(v._wheel, PrimitiveType.Cube, Vector3.zero, new Vector3(0.032f, 0.33f, 0.03f), red, false, new Vector3(0f, 0f, i * 90f), false);
        Prims.Part(v._wheel, PrimitiveType.Sphere, Vector3.zero, Vector3.one * 0.075f, red, false, default, false);
        var lg = new GameObject("ValveLight");
        lg.transform.SetParent(go.transform, false);
        lg.transform.localPosition = new Vector3(0f, 0f, 0.25f);
        var l = lg.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = new Color(1f, 0.25f, 0.15f);
        l.range = 2.2f;
        l.intensity = 0.45f;
        l.shadows = LightShadows.None;
        return v;
    }

    public string GetPrompt(Interactor who) => _done > 0f ? $"Mantén F: cerrar la válvula del gas ({Mathf.RoundToInt(100f * _done / turnTime)} %)" : "Mantén F: cerrar la válvula del gas";
    public bool CanInteract(Interactor who) => _gas != null && !_gas.Spent && !_gas.Clearing;
    public string GetHint(Interactor who) => _gas != null && (_gas.Clearing || _gas.Disarmed) ? "Válvula cerrada" : null;
    public void Interact(Interactor who) { }

    public void InteractHold(Interactor who, float dt)
    {
        if (!CanInteract(who)) return;
        _heldAt = Time.time;
        _done += dt;
        if (Time.time >= _nextClick)
        {
            _nextClick = Time.time + 0.35f;
            SoundFX.Play(SoundFX.StoneClick, transform.position, 0.45f, 1.5f + 0.4f * _done / turnTime, 14f);
            Noise.Emit(transform.position, 0.25f, NoiseKind.Other, gameObject);
        }
        if (_done >= turnTime) _gas.Shut();
    }

    void Update()
    {
        if (_done < turnTime && Time.time - _heldAt > 0.15f) _done = Mathf.Max(0f, _done - Time.deltaTime * 0.7f);
        _wheel.localRotation = Quaternion.Euler(0f, 0f, -540f * Mathf.Clamp01(_done / turnTime));
    }
}
