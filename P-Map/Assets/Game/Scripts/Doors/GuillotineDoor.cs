using System;
using UnityEngine;

/// <summary>
/// Puerta de guillotina (reja) en un hueco de 2 × 2,5 m. Empieza subida, sujeta por cuerdas (una a cada lado).
/// - Quemar cualquiera de las cuerdas la hace caer de golpe: aplasta (daño Crush) y empuja lo que haya debajo.
///   Un objeto suelto pesado (≥ 'jamMass') la atasca a medio caer.
/// - Con las manivelas (mantener E, a ambos lados) se sube despacio; arriba del todo se vuelven a atar las cuerdas.
/// Online: lo decide el host. <see cref="DropRequest"/> y <see cref="RaiseRequest"/> se sustituyen por peticiones;
/// el host envía la altura (<see cref="Height"/>) y si está cayendo.
/// </summary>
public class GuillotineDoor : MonoBehaviour
{
    public static Func<GuillotineDoor, bool> DropRequest = d => { d.Drop(); return true; };
    public static Func<GuillotineDoor, float, bool> RaiseRequest = (d, dt) => { d.Raise(dt); return true; };

    [Tooltip("La reja: sube y baja en Y local. Su collider tapa todo el hueco.")]
    public Transform gate;
    public Rigidbody gateBody;
    [Tooltip("Cuerdas (Flammable). Si se consume cualquiera, la reja cae.")]
    public Flammable[] ropes = new Flammable[0];
    [Tooltip("Ruedas de las manivelas (giran al subirla). Solo visual.")]
    public Transform[] crankWheels = new Transform[0];
    [Tooltip("Cajón sobre el marco (hasta el techo) que esconde la reja subida. Caja de 1 m escalada.")]
    public Transform housing;
    public float housingBottom = ProcGen.DoorSize.Height + 0.08f;

    [Header("Medidas")]
    public float doorWidth = ProcGen.DoorSize.Width - 0.04f;
    [Tooltip("Altura del borde inferior de la reja subida (2026-12-16: 3,05 con puertas de 3,2 m; antes 2,35).")]
    public float openHeight = ProcGen.DoorSize.Height - 0.15f;
    public float gateDepth = 0.1f;

    [Header("Caída")]
    public float fallAcceleration = 30f;
    public float crushDamage = 70f;
    public float crushPush = 4f;
    [Tooltip("Un objeto suelto de esta masa o más la atasca.")]
    public float jamMass = 15f;

    [Header("Manivela")]
    [Tooltip("Metros por segundo al subirla con la manivela.")]
    public float raiseSpeed = 0.3f;

    public int Id { get; set; } = -1;
    public float Height { get; private set; } = -1f;
    public bool IsFalling { get; private set; }
    public bool IsJammed { get; private set; }
    public bool IsOpen => Height >= openHeight - 0.01f;
    public bool IsClosed => Height <= 0.001f;

    /// <summary>Desplazamiento en Z de todo el mecanismo para que la reja subida quede dentro de la pared.</summary>
    public float PlaneOffset { get; private set; }

    float _velocity;
    readonly System.Collections.Generic.HashSet<Health> _crushed = new System.Collections.Generic.HashSet<Health>();
    static readonly Collider[] Overlap = new Collider[32];

    void Awake()
    {
        if (Height < 0f) SetHeight(openHeight);
        HookRopes();
    }

    void OnEnable() => HookRopes();

    void Start() { if (Application.isPlaying) foreach (var r in ropes) if (r != null) FireSystem.IgnoreMapFires(r); }

    void OnDisable()
    {
        foreach (var r in ropes) if (r != null) r.BurnedOut -= OnRopeBurned;
    }

    /// <summary>Engancha las cuerdas (los tests lo llaman fuera de Play).</summary>
    public void HookRopes()
    {
        foreach (var r in ropes)
        {
            if (r == null) continue;
            r.BurnedOut -= OnRopeBurned;
            r.BurnedOut += OnRopeBurned;
            var mesh = r.transform.Find("RopeMesh");
            if (mesh != null) r.strands = new[] { mesh };
        }
        if (Height < 0f) SetHeight(openHeight);
    }

    /// <summary>
    /// Mueve en Z todo el mecanismo (reja, cuerdas, manivelas) para centrarlo en la pared que hay sobre el hueco.
    /// Si solo un lado tiene pared (sala + pasillo), la reja subida asomaría por el otro.
    /// </summary>
    public void SetPlaneOffset(float z)
    {
        float dz = z - PlaneOffset;
        PlaneOffset = z;
        foreach (Transform child in transform) child.localPosition += new Vector3(0f, 0f, dz);
        if (Height >= 0f) SetHeight(Height);   // en Play, un MovePosition pendiente la devolvería al sitio viejo
    }

    /// <summary>Ajusta el cajón para que llegue del marco al techo (altura local del techo sobre el hueco).</summary>
    public void FitHousing(float ceiling) => DoorFitting.FitBox(housing, housingBottom, ceiling);

    void OnRopeBurned(Flammable rope)
    {
        CutRopes();
        DropRequest(this);
    }

    /// <summary>Las cuerdas quemadas desaparecen hasta que se vuelva a subir la reja.</summary>
    void CutRopes()
    {
        foreach (var r in ropes)
        {
            if (r == null) continue;
            r.SetBurning(false);
            r.canIgnite = false;
            r.gameObject.SetActive(false);
        }
    }

    void TieRopes()
    {
        foreach (var r in ropes)
        {
            if (r == null) continue;
            r.gameObject.SetActive(true);
            r.SetBurning(false);
            r.canIgnite = true;
        }
    }

    /// <summary>Suelta la reja (si no está ya abajo).</summary>
    public void Drop()
    {
        if (IsClosed || IsFalling) return;
        CutRopes();
        IsFalling = true;
        IsJammed = false;
        _velocity = 0f;
        _crushed.Clear();
    }

    /// <summary>La sube 'dt' segundos de manivela. Arriba del todo, vuelve a atar las cuerdas.</summary>
    public void Raise(float dt)
    {
        if (IsFalling || IsOpen) return;
        bool wasOpen = IsOpen;
        SetHeight(Mathf.Min(openHeight, Height + raiseSpeed * dt));
        IsJammed = false;
        foreach (var w in crankWheels) if (w != null) w.Rotate(0f, 0f, 360f * dt, Space.Self);
        if (!wasOpen && IsOpen) TieRopes();
        UpdateObstacle();
    }

    [Tooltip("Por debajo de esta altura la reja corta el paso a los monstruos (NavMesh, 2026-12-16).")]
    public float blockMonstersBelow = 2.4f;
    UnityEngine.AI.NavMeshObstacle _obstacle;

    /// <summary>Reja bajada (o atascada baja): obstáculo que recorta el NavMesh, para que los monstruos no la atraviesen.</summary>
    void UpdateObstacle()
    {
        if (!Application.isPlaying || gate == null) return;
        bool block = Height < blockMonstersBelow;
        if (_obstacle == null)
        {
            if (!block) return;
            _obstacle = gate.gameObject.AddComponent<UnityEngine.AI.NavMeshObstacle>();
            _obstacle.shape = UnityEngine.AI.NavMeshObstacleShape.Box;
            _obstacle.carving = true;
            _obstacle.carveOnlyStationary = false;
        }
        // En el espacio de la reja (su pie en y = 0); un poco más gruesa para que el recorte se note.
        _obstacle.center = new Vector3(0f, 1.2f - Height, 0f);
        _obstacle.size = new Vector3(doorWidth, 2.4f, gateDepth + 0.5f);
        _obstacle.enabled = block;
    }

    void FixedUpdate() => Step(Time.fixedDeltaTime);

    /// <summary>Avanza la caída (público para los tests).</summary>
    public void Step(float dt)
    {
        if (!IsFalling) return;
        _velocity += fallAcceleration * dt;
        float next = Mathf.Max(0f, Height - _velocity * dt);
        float stop = Sweep(next, Height);
        if (stop > next)
        {
            next = stop;
            IsJammed = true;
            IsFalling = false;
        }
        SetHeight(next);
        if (next <= 0f) IsFalling = false;
        if (!IsFalling)
        {
            Noise.Emit(transform.position + Vector3.up * Mathf.Max(0.3f, next), 1.8f, NoiseKind.Impact, gameObject);   // golpe de la reja (monstruos)
            UpdateObstacle();
        }
    }

    /// <summary>
    /// Mira qué hay en la franja que recorre el borde inferior: aplasta lo que tiene vida, aparta lo ligero
    /// y devuelve la altura a la que la para algo pesado (o 'to' si nada la para).
    /// </summary>
    float Sweep(float to, float from)
    {
        float halfH = (from - to) * 0.5f + 0.05f;
        Vector3 center = transform.TransformPoint(new Vector3(0f, (from + to) * 0.5f, PlaneOffset));
        Vector3 half = new Vector3(doorWidth * 0.5f - 0.02f, halfH, gateDepth * 0.5f + 0.05f);
        int n = Physics.OverlapBoxNonAlloc(center, half, Overlap, transform.rotation, ~0, QueryTriggerInteraction.Ignore);
        float stopAt = to;
        for (int i = 0; i < n; i++)
        {
            var c = Overlap[i];
            if (c.transform.IsChildOf(transform)) continue;
            var rb = c.attachedRigidbody;
            var h = c.GetComponentInParent<Health>();
            Vector3 side = Vector3.Dot(c.bounds.center - transform.position, transform.forward) >= 0f ? transform.forward : -transform.forward;
            if (rb != null && !rb.isKinematic)
            {
                if (rb.mass >= jamMass)
                {
                    float top = transform.InverseTransformPoint(c.bounds.max).y;
                    stopAt = Mathf.Max(stopAt, Mathf.Min(from, top));
                }
                else rb.AddForce(side * crushPush + Vector3.down * crushPush, ForceMode.Impulse);
            }
            if (h != null && _crushed.Add(h))
                Hazards.Hit(c, new DamageInfo(crushDamage, DamageType.Crush, c.bounds.center, side * crushPush, gameObject));
        }
        return stopAt;
    }

    void SetHeight(float h)
    {
        Height = Mathf.Clamp(h, 0f, openHeight);
        if (gate == null) return;
        var world = transform.TransformPoint(new Vector3(0f, Height, PlaneOffset));
        if (Application.isPlaying && gateBody != null) gateBody.MovePosition(world);
        else gate.position = world;
    }
}
