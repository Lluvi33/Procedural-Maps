using ProcGen;
using UnityEngine;

/// <summary>
/// Sala con gas (2026-12-22). El gas sale de la tubería rajada de un lanzallamas viejo (<see cref="OldTrap"/>, <see cref="Leak"/>) y es más denso cuanto más cerca. Va por
/// proximidad, no por tiempo (petición: "te vas acercando y lo vas notando progresivamente en la antorcha hasta que es demasiado
/// tarde: pasas de una distancia donde ya hace conexión con el resto del gas y explota"):
/// - desde <see cref="Outer"/> m (se nota ya llegando a la puerta) tu antorcha brilla cada vez más (<see cref="Closeness"/> 0 → 1);
/// - desde <see cref="sputterFrom"/> chisporrotea: chispas, chasquidos y tirones de luz, más cuanto más cerca;
/// - a <see cref="Core"/> m de la fuga, el gas prende y explota toda la sala (una vez). Quieto a la misma distancia no pasa nada:
///   se puede rodear, o entrar a oscuras.
/// Lo mismo vale para cualquier fuego (una antorcha tirada, madera ardiendo, el Cinder). Una bola de fuego que pase cerca o una
/// explosión dentro también lo prenden. Los fuegos del mapa de la sala empiezan apagados.
/// </summary>
public class GasRoom : MonoBehaviour
{
    [Tooltip("Cercanía (0-1) desde la que chisporrotea.")]
    [Range(0f, 1f)] public float sputterFrom = 0.4f;
    [Tooltip("En la fuga; baja con la distancia. Con las llamas de después, con la vida llena se sobrevive.")]
    public float damage = 60f;
    public float force = 14f;

    public RoomArea Room { get; private set; }
    /// <summary>De dónde sale el gas (en el suelo, junto a una pared).</summary>
    public Vector3 Leak { get; private set; }
    /// <summary>Con fuego a menos de esto de la fuga, explota.</summary>
    public float Core { get; private set; }
    /// <summary>Desde aquí se empieza a notar.</summary>
    public float Outer { get; private set; }
    public bool Spent { get; private set; }
    /// <summary>Lo cerca que está el fuego más cercano: 0 = no se nota, 1 = explota.</summary>
    public float Closeness { get; private set; }
    /// <summary>Qué lo hizo explotar (registro).</summary>
    public string Cause { get; private set; } = "-";

    BoxCollider _reserve;
    float _nextMote, _nextCrackle;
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
        leak.y = room.floorY;
        g.Leak = leak;
        g.Core = Mathf.Clamp(far - 1.2f, 1.2f, 2.2f);
        g.Outer = Mathf.Max(far + 2.5f, g.Core + 3.5f);
        if (normal != Vector3.zero) g.OldTrap(leak - normal * 0.4f, normal, ev);
        // Reserva el sitio mientras se colocan los muebles (después, este mismo fotograma): que ninguno tape la fuga. Se quita en Start.
        g._reserve = go.AddComponent<BoxCollider>();
        g._reserve.center = go.transform.InverseTransformPoint(leak + Vector3.up * 0.8f);
        g._reserve.size = new Vector3(1f, 1.2f, 1f);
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
        PlaytestLog.Write("GAS", $"Sala con gas en el módulo {room.module}: fuga en {leak:F1}, a {far:0.0} m de la puerta más cercana. Se nota a {g.Outer:0.0} m y explota a {g.Core:0.0} m ({off} fuego(s) del mapa apagado(s)).");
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
        _split = t.TransformPoint(new Vector3(-0.32f, 0.75f, 0.2f));
        _hiss = hiss;
        _out = normal;
    }

    Vector3 _split, _out;
    AudioSource _hiss;

    /// <summary>
    /// Metros de 'p' a la fuga: en línea recta dentro de la sala y, desde fuera, pasando por la puerta (el gas no atraviesa paredes).
    /// Infinito si está lejos de la sala.
    /// </summary>
    public float DistanceToLeak(Vector3 p)
    {
        if (p.y < Room.floorY - 0.7f || p.y > Room.floorY + 4.4f) return float.PositiveInfinity;
        if (Room.Contains(p, -0.25f)) return RoomArea.Flat(p - Leak).magnitude;
        float best = float.PositiveInfinity;
        foreach (var d in Room.doors)
        {
            var to = RoomArea.Flat(p - d.pos);
            if (to.magnitude > 5f || Vector3.Dot(to, d.outward) < -0.3f) continue;
            best = Mathf.Min(best, to.magnitude + RoomArea.Flat(d.pos - Leak).magnitude);
        }
        return best;
    }

    float Near(Vector3 p) => Mathf.Clamp01(Mathf.InverseLerp(Outer, Core, DistanceToLeak(p)));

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
        foreach (var bolt in Firebolt.All)
            if (bolt != null && DistanceToLeak(bolt.transform.position) <= Core + 0.8f) { Explode("una bola de fuego"); return; }

        // El chorro que sale por la raja de la tubería, y las motas sueltas alrededor.
        if (_out != Vector3.zero && Random.value < 14f * Time.deltaTime)
            Motes.Emit(_split, _out * Random.Range(0.7f, 1.3f) + Random.insideUnitSphere * 0.25f + Vector3.up * 0.15f, 1.3f, 0.03f, Motes.gasMaterial);
        if (Time.time >= _nextMote)
        {
            _nextMote = Time.time + 0.3f;
            var o = Random.insideUnitCircle * (Random.value < 0.7f ? 1f : 2.6f);
            var p = Leak + new Vector3(o.x, Random.Range(0.1f, 1.6f), o.y);
            if (Room.Contains(p)) Motes.Emit(p, Vector3.up * 0.1f + Random.insideUnitSphere * 0.06f, 2.5f, 0.018f, Motes.gasMaterial);
        }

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
            if (k <= best) continue;
            best = k;
            at = f.FirePosition;
            what = held ? "la antorcha del jugador" : "un fuego cerca de la fuga";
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
        Closeness = best;

        // Tu antorcha: brilla más cuanto más cerca y, al chisporrotear, da tirones de luz.
        var player = DungeonEvents.Player;
        if (_torch == null && player != null) _torch = player.GetComponentInChildren<TorchLighting>();
        float sputter = Mathf.Clamp01((best - sputterFrom) / (1f - sputterFrom));
        if (_torch != null)
        {
            float mine = Mathf.Clamp01((hand - sputterFrom) / (1f - sputterFrom));
            float want = 1f + 0.8f * hand;
            _torch.intensityMultiplier = mine > 0f && Random.value < 0.12f + 0.3f * mine
                ? want * Random.Range(1f - 0.8f * mine, 1f + 0.5f * mine)
                : Mathf.MoveTowards(_torch.intensityMultiplier, want, Time.deltaTime * 4f);
        }
        if (best >= 1f) { Explode(what); return; }
        if (sputter <= 0f) return;
        if (Random.value < (4f + 50f * sputter * sputter) * Time.deltaTime) Motes.Sparks(at, 1 + Mathf.RoundToInt(4f * sputter));
        if (Time.time < _nextCrackle) return;
        _nextCrackle = Time.time + Mathf.Lerp(0.9f, 0.12f, sputter);
        SoundFX.Play(SoundFX.Crackle, at, 0.15f + 0.65f * sputter, 0.85f + 0.4f * sputter + Random.value * 0.1f, 15f);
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
        Hazards.Explosion(center, r + 1.5f, damage, force, gameObject, r);
        SoundFX.Play(SoundFX.Slam, center, 1f, 0.5f, 60f);
        Noise.Emit(center, 3f, NoiseKind.Explosion, gameObject);
        PlaytestLog.Write("GAS", $"¡Explota el gas del módulo {Room.module}! ({cause})");
    }

    void OnDestroy() { if (_torch != null) _torch.intensityMultiplier = 1f; }
}
