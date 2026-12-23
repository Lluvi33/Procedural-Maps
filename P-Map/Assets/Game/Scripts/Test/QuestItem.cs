using ProcGen;
using UnityEngine;

/// <summary>
/// TESTEO: el objeto del encargo (2026-12-22, petición: "entrar a por un objeto que aparezca random... más grande, se tiene
/// que llevar a mano y te hace ir más lento porque pesa").
/// - Cada mapa sortea uno de <see cref="Kind"/> (con la semilla: igual en todos los equipos) y la sala donde sale.
/// - No va a la bolsa (no es <see cref="LootItem"/>): se agarra manteniendo F, estilo R.E.P.O.
/// - Mientras lo llevas: andas y corres a <see cref="carrySpeed"/> de tu velocidad, sin saltar (2026-12-23: antes tampoco se corría).
/// - Brilla un poco para que se encuentre a oscuras. Cuenta si sales de la mazmorra con él (en brazos o junto a la salida).
/// Qué objetos hay y cuánto valen es de la lógica de juego (Jordi): esto solo da algo que llevar por el mapa.
/// </summary>
public class QuestItem : MonoBehaviour
{
    public enum Kind { Idolo, Caliz, Relicario, Busto, Orbe, Anfora }

    public Kind kind;
    public string displayName;
    [Tooltip("Velocidad del jugador mientras lo lleva (× la normal).")]
    public float carrySpeed = 0.6f;

    Grabbable _grab;
    FirstPersonController _carrier;

    /// <summary>Quién lo lleva en brazos ahora (null = nadie).</summary>
    public FirstPersonController Carrier => _carrier;
    public bool IsCarried => _carrier != null;
    // Para el registro: cuánto se ha llevado en total y cuántas veces se ha soltado.
    public float CarryTime { get; private set; }
    public float CarryDistance { get; private set; }
    public int Drops { get; private set; }
    PhysicsGrabber _by;
    Vector3 _lastPos;
    float _pickedAt, _pickedDist;

    struct Spec { public string name; public float mass, speed; public Vector3 box; public Color glow; }

    static Spec SpecOf(Kind k)
    {
        switch (k)
        {
            case Kind.Idolo: return new Spec { name = "Ídolo de oro", mass = 30f, speed = 0.65f, box = new Vector3(0.5f, 0.95f, 0.5f), glow = new Color(1f, 0.8f, 0.35f) };
            case Kind.Caliz: return new Spec { name = "Gran cáliz", mass = 22f, speed = 0.75f, box = new Vector3(0.6f, 0.95f, 0.6f), glow = new Color(1f, 0.8f, 0.35f) };
            case Kind.Relicario: return new Spec { name = "Relicario", mass = 34f, speed = 0.62f, box = new Vector3(0.9f, 0.65f, 0.6f), glow = new Color(1f, 0.85f, 0.5f) };
            case Kind.Busto: return new Spec { name = "Busto del rey", mass = 36f, speed = 0.62f, box = new Vector3(0.55f, 0.9f, 0.5f), glow = new Color(0.9f, 0.9f, 1f) };
            case Kind.Orbe: return new Spec { name = "Orbe arcano", mass = 20f, speed = 0.75f, box = new Vector3(0.6f, 0.9f, 0.6f), glow = new Color(0.65f, 0.4f, 1f) };
            default: return new Spec { name = "Ánfora sellada", mass = 24f, speed = 0.7f, box = new Vector3(0.55f, 1.05f, 0.55f), glow = new Color(1f, 0.75f, 0.4f) };
        }
    }

    /// <summary>Sortea el tipo con 'rng' y lo crea en 'pos' (suelo).</summary>
    public static QuestItem Create(Vector3 pos, Quaternion rot, Transform parent, Expedition exp, PcgRandom rng)
    {
        var kind = (Kind)rng.Range(0, System.Enum.GetValues(typeof(Kind)).Length);
        var spec = SpecOf(kind);
        var go = new GameObject("TEST_Quest_" + kind);
        go.transform.SetPositionAndRotation(pos, rot);
        go.transform.SetParent(parent, true);
        var t = go.transform;

        var gold = exp.goldMaterial;
        var stone = Tint(exp.ironMaterial, new Color(0.55f, 0.53f, 0.5f));
        var gem = Tint(exp.glowMaterial, spec.glow);
        switch (kind)
        {
            case Kind.Idolo:
                Expedition.Part(t, PrimitiveType.Cube, new Vector3(0f, 0.08f, 0f), new Vector3(0.5f, 0.16f, 0.5f), stone);
                Expedition.Part(t, PrimitiveType.Capsule, new Vector3(0f, 0.45f, 0f), new Vector3(0.34f, 0.3f, 0.28f), gold);
                Expedition.Part(t, PrimitiveType.Sphere, new Vector3(0f, 0.8f, 0f), new Vector3(0.26f, 0.28f, 0.26f), gold);
                Expedition.Part(t, PrimitiveType.Sphere, new Vector3(-0.06f, 0.83f, 0.12f), Vector3.one * 0.05f, gem);
                Expedition.Part(t, PrimitiveType.Sphere, new Vector3(0.06f, 0.83f, 0.12f), Vector3.one * 0.05f, gem);
                foreach (float x in new[] { -0.2f, 0.2f })
                    Expedition.Part(t, PrimitiveType.Capsule, new Vector3(x, 0.5f, 0.04f), new Vector3(0.09f, 0.16f, 0.09f), gold, false, new Vector3(0f, 0f, x > 0 ? -25f : 25f));
                break;
            case Kind.Caliz:
                Expedition.Part(t, PrimitiveType.Cylinder, new Vector3(0f, 0.04f, 0f), new Vector3(0.55f, 0.04f, 0.55f), gold);
                Expedition.Part(t, PrimitiveType.Cylinder, new Vector3(0f, 0.32f, 0f), new Vector3(0.13f, 0.28f, 0.13f), gold);
                Expedition.Part(t, PrimitiveType.Sphere, new Vector3(0f, 0.32f, 0f), Vector3.one * 0.2f, gold);
                Expedition.Part(t, PrimitiveType.Sphere, new Vector3(0f, 0.74f, 0f), new Vector3(0.6f, 0.45f, 0.6f), gold);
                Expedition.Part(t, PrimitiveType.Cylinder, new Vector3(0f, 0.92f, 0f), new Vector3(0.58f, 0.03f, 0.58f), gold);
                Expedition.Part(t, PrimitiveType.Sphere, new Vector3(0f, 0.72f, 0.29f), Vector3.one * 0.09f, gem);
                break;
            case Kind.Relicario:
                Expedition.Part(t, PrimitiveType.Cube, new Vector3(0f, 0.25f, 0f), new Vector3(0.9f, 0.5f, 0.6f), exp.woodMaterial);
                Expedition.Part(t, PrimitiveType.Cube, new Vector3(0f, 0.55f, 0f), new Vector3(0.94f, 0.12f, 0.64f), gold);
                foreach (float x in new[] { -0.42f, 0f, 0.42f })
                    Expedition.Part(t, PrimitiveType.Cube, new Vector3(x, 0.26f, 0f), new Vector3(0.05f, 0.52f, 0.62f), gold);
                Expedition.Part(t, PrimitiveType.Sphere, new Vector3(0f, 0.64f, 0f), new Vector3(0.16f, 0.12f, 0.16f), gem);
                break;
            case Kind.Busto:
                Expedition.Part(t, PrimitiveType.Cube, new Vector3(0f, 0.1f, 0f), new Vector3(0.55f, 0.2f, 0.5f), stone);
                Expedition.Part(t, PrimitiveType.Sphere, new Vector3(0f, 0.35f, 0f), new Vector3(0.55f, 0.32f, 0.4f), stone);
                Expedition.Part(t, PrimitiveType.Cylinder, new Vector3(0f, 0.52f, 0f), new Vector3(0.14f, 0.06f, 0.14f), stone);
                Expedition.Part(t, PrimitiveType.Sphere, new Vector3(0f, 0.7f, 0f), new Vector3(0.28f, 0.32f, 0.3f), stone);
                // Corona de oro.
                Expedition.Part(t, PrimitiveType.Cylinder, new Vector3(0f, 0.85f, 0f), new Vector3(0.27f, 0.04f, 0.27f), gold);
                for (int i = 0; i < 5; i++)
                {
                    float a = i * Mathf.PI * 2f / 5f;
                    Expedition.Part(t, PrimitiveType.Cube, new Vector3(Mathf.Sin(a) * 0.12f, 0.9f, Mathf.Cos(a) * 0.12f), new Vector3(0.04f, 0.07f, 0.04f), gold, false, new Vector3(0f, a * Mathf.Rad2Deg, 45f));
                }
                break;
            case Kind.Orbe:
                Expedition.Part(t, PrimitiveType.Cylinder, new Vector3(0f, 0.05f, 0f), new Vector3(0.45f, 0.05f, 0.45f), exp.ironMaterial);
                foreach (float a in new[] { 0f, 120f, 240f })
                    Expedition.Part(t, PrimitiveType.Cube, Quaternion.Euler(0f, a, 0f) * new Vector3(0f, 0.22f, 0.15f), new Vector3(0.05f, 0.36f, 0.05f), exp.ironMaterial, false, new Vector3(-15f, a, 0f));
                Expedition.Part(t, PrimitiveType.Sphere, new Vector3(0f, 0.62f, 0f), Vector3.one * 0.5f, gem);
                break;
            default:   // Ánfora
                Expedition.Part(t, PrimitiveType.Cylinder, new Vector3(0f, 0.04f, 0f), new Vector3(0.28f, 0.04f, 0.28f), stone);
                Expedition.Part(t, PrimitiveType.Sphere, new Vector3(0f, 0.42f, 0f), new Vector3(0.52f, 0.7f, 0.52f), Clay(exp.woodMaterial));
                Expedition.Part(t, PrimitiveType.Cylinder, new Vector3(0f, 0.85f, 0f), new Vector3(0.18f, 0.12f, 0.18f), Clay(exp.woodMaterial));
                Expedition.Part(t, PrimitiveType.Cylinder, new Vector3(0f, 0.99f, 0f), new Vector3(0.22f, 0.03f, 0.22f), gold);
                Expedition.Part(t, PrimitiveType.Cylinder, new Vector3(0f, 0.45f, 0f), new Vector3(0.53f, 0.03f, 0.53f), gold);
                break;
        }

        var col = go.AddComponent<BoxCollider>();
        col.center = new Vector3(0f, spec.box.y * 0.5f, 0f);
        col.size = spec.box;
        var rb = go.AddComponent<Rigidbody>();
        rb.mass = spec.mass;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        var g = go.AddComponent<Grabbable>();
        g.handlingMass = 8f;   // la mano lo sigue; lo lento es el jugador (carrySpeed)
        ImpactNoise.Ensure(go);
        // Los monstruos lo rodean (quieto en el suelo; en brazos no estorba al que te persigue).
        var ob = go.AddComponent<UnityEngine.AI.NavMeshObstacle>();
        ob.shape = UnityEngine.AI.NavMeshObstacleShape.Box;
        ob.center = col.center;
        ob.size = spec.box;
        ob.carving = true;

        // Destello (sin sombras: barato).
        var lightGo = new GameObject("Glint");
        lightGo.transform.SetParent(t, false);
        lightGo.transform.localPosition = new Vector3(0f, spec.box.y + 0.3f, 0f);
        var l = lightGo.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = spec.glow;
        l.intensity = 1f;
        l.range = 3f;
        l.shadows = LightShadows.None;

        var q = go.AddComponent<QuestItem>();
        q.kind = kind;
        q.displayName = spec.name;
        q.carrySpeed = spec.speed;
        return q;
    }

    static Material Clay(Material src) { var m = Tint(src, new Color(0.62f, 0.32f, 0.18f)); if (m != null) m.name = "M_Clay"; return m; }
    static Material Tint(Material src, Color c)
    {
        if (src == null) return null;
        var m = new Material(src);
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        if (m.HasProperty("_Color")) m.SetColor("_Color", c);
        if (m.HasProperty("_EmissionColor") && m.IsKeywordEnabled("_EMISSION")) m.SetColor("_EmissionColor", c * 1.5f);
        return m;
    }

    void Awake() => _grab = GetComponent<Grabbable>();

    void Update()
    {
        var holder = _grab != null && _grab.HeldBy != null ? _grab.HeldBy.Owner.GetComponent<FirstPersonController>() : null;
        if (holder != null && holder == _carrier)
        {
            CarryTime += Time.deltaTime;
            CarryDistance += RoomArea.Flat(holder.transform.position - _lastPos).magnitude;
            _lastPos = holder.transform.position;
        }
        if (holder == _carrier) return;
        if (holder != null) { _by = _grab.HeldBy; _lastPos = holder.transform.position; }
        SetCarrier(holder);
    }

    void SetCarrier(FirstPersonController c)
    {
        if (_carrier != null) { _carrier.carrySpeedMultiplier = 1f; _carrier.carryHeavy = false; }
        if (c != null) { c.carrySpeedMultiplier = carrySpeed; c.carryHeavy = true; }
        Bump(_carrier, true);
        Bump(c, false);
        bool picked = _carrier == null && c != null;
        var ob = GetComponent<UnityEngine.AI.NavMeshObstacle>();
        if (ob != null) ob.enabled = c == null;
        _carrier = c;
        if (picked)
        {
            _pickedAt = Time.time;
            _pickedDist = CarryDistance;
            PlaytestLog.Write("BUCLE", $"Coge el objeto del encargo ({displayName}): velocidad ×{carrySpeed:0.00} (anda a {c.walkSpeed * carrySpeed:0.0} y corre a {c.runSpeed * carrySpeed:0.0} m/s).");
        }
        else if (c == null)
        {
            Drops++;
            float t = Time.time - _pickedAt, d = CarryDistance - _pickedDist;
            PlaytestLog.Write("BUCLE", $"Suelta el objeto del encargo ({displayName}): {(_by != null ? _by.LastRelease : "desaparece (sale con él o mapa nuevo)")}, tras {t:0.0} s y {d:0} m ({d / Mathf.Max(0.1f, t):0.0} m/s).");
        }
    }

    /// <summary>En brazos no choca con quien lo lleva (sí con todo lo demás).</summary>
    void Bump(FirstPersonController p, bool on)
    {
        var body = p != null ? p.GetComponent<CharacterController>() : null;
        if (body == null) return;
        foreach (var col in GetComponentsInChildren<Collider>()) if (col.enabled && col.gameObject.activeInHierarchy) Physics.IgnoreCollision(body, col, !on);
    }

    void OnDisable() { if (_carrier != null) { _by = null; SetCarrier(null); } }
}
