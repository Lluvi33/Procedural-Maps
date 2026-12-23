using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Jaula colgada del techo (2026-12-14, petición: "suspendidas del techo con una cuerda que va hacia la pared; la cuerda se
/// quema y la jaula cae; con fuerza para romper el suelo si es de los que se rompen").
/// La cuerda baja de la jaula a una polea del techo y de ahí, en diagonal, a una cornamusa en la pared (a la altura de la
/// antorcha). Esa cuerda es un Flammable: al consumirse, la jaula cae con física, aplasta lo que tiene vida (Crush), empuja lo
/// suelto y, si da en un suelo frágil, lo rompe.
/// Pivote del prefab = centro de la base de la jaula. Lo monta <see cref="Rig"/> (lo llama HangingCagePlacer).
/// Online: lo decide el host (<see cref="DropRequest"/>).
/// Es [ExecuteAlways] solo para engancharse a su cuerda también fuera de Play (tests); la caída solo avanza en Play.
/// </summary>
[ExecuteAlways]
public class HangingCage : MonoBehaviour
{
    public static Func<HangingCage, bool> DropRequest = c => { c.Drop(); return true; };
    public static readonly List<HangingCage> All = new List<HangingCage>();
    public static event Action<HangingCage> AnyDropped;

    [Header("Piezas (las pone el setup)")]
    public Rigidbody body;           // la jaula (cinemática mientras cuelga)
    public Flammable rope;           // cuerda diagonal, de la polea a la pared
    public Transform ropeMesh;       // cilindro (alto 2, diámetro 1) que se estira entre dos puntos
    public Transform hanger;         // cuerda vertical, de la jaula a la polea (cuelga de la jaula)
    public Transform pulley, cleat, tail;
    [Tooltip("Ancho x, alto y, fondo z de la jaula.")]
    public Vector3 size = new Vector3(1f, 1.5f, 0.8f);
    public float ropeRadius = 0.022f;

    [Header("Caída")]
    public float crushDamage = 90f;
    public float crushPush = 5f;
    [Tooltip("Velocidad al chocar a partir de la cual rompe un suelo frágil (m/s). Desde 2 m de altura llega a ~6.")]
    public float breakFloorSpeed = 3f;

    public bool IsHanging { get; private set; } = true;
    public bool IsFalling { get; private set; }
    public event Action<HangingCage> Dropped;

    readonly HashSet<UnityEngine.Object> _crushed = new HashSet<UnityEngine.Object>();   // lo ya golpeado en esta caída
    float _still;

    void OnEnable()
    {
        if (!All.Contains(this)) All.Add(this);
        if (rope != null) { rope.BurnedOut -= OnRopeBurned; rope.BurnedOut += OnRopeBurned; rope.strands = new[] { ropeMesh, tail, hanger }; }
    }

    void OnDisable()
    {
        All.Remove(this);
        if (rope != null) rope.BurnedOut -= OnRopeBurned;
    }

    /// <summary>Monta las cuerdas: polea en el techo ('pulleyPos') y cornamusa en la pared ('cleatPos', 'wallNormal' hacia la sala).</summary>
    public void Rig(Vector3 pulleyPos, Vector3 cleatPos, Vector3 wallNormal)
    {
        var top = body.transform.TransformPoint(Vector3.up * size.y);
        Stretch(hanger, top, pulleyPos, ropeRadius);
        if (pulley != null) { pulley.position = pulleyPos; pulley.rotation = Quaternion.LookRotation(wallNormal); }
        Stretch(ropeMesh, pulleyPos, cleatPos, ropeRadius);
        if (rope != null && rope.firePoint != null)
            rope.firePoint.position = cleatPos + (pulleyPos - cleatPos).normalized * 0.3f;   // donde llega la antorcha
        if (cleat != null) { cleat.position = cleatPos; cleat.rotation = Quaternion.LookRotation(wallNormal); }
        Stretch(tail, cleatPos, cleatPos + Vector3.down * 0.45f + wallNormal * 0.02f, ropeRadius);
        IsHanging = true;
        if (body != null) body.isKinematic = true;
    }

    /// <summary>Estira un cilindro de Unity (alto 2, diámetro 1) entre a y b.</summary>
    public static void Stretch(Transform t, Vector3 a, Vector3 b, float radius)
    {
        if (t == null) return;
        var d = b - a;
        t.position = (a + b) * 0.5f;
        t.rotation = d.sqrMagnitude > 1e-6f ? Quaternion.FromToRotation(Vector3.up, d) : Quaternion.identity;
        var ps = t.parent != null ? t.parent.lossyScale : Vector3.one;
        t.localScale = new Vector3(radius * 2f / ps.x, d.magnitude * 0.5f / ps.y, radius * 2f / ps.z);
    }

    void Start() { if (Application.isPlaying && rope != null) FireSystem.IgnoreMapFires(rope); }

    void OnRopeBurned(Flammable f) => DropRequest(this);

    /// <summary>Suelta la jaula (si aún cuelga). La cuerda quemada desaparece; queda el cabo de la pared.</summary>
    public void Drop()
    {
        if (!IsHanging) return;
        IsHanging = false;
        if (rope != null)
        {
            rope.SetBurning(false);
            rope.canIgnite = false;
            rope.gameObject.SetActive(false);
        }
        // De la cuerda vertical queda un trozo atado a la jaula.
        if (hanger != null && body != null)
        {
            var top = body.transform.TransformPoint(Vector3.up * size.y);
            Stretch(hanger, top, top + Vector3.up * 0.25f, ropeRadius);
        }
        if (body != null)
        {
            body.isKinematic = false;
            body.useGravity = true;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;   // cae deprisa: que no atraviese el suelo
            body.WakeUp();
        }
        IsFalling = true;
        _still = 0f;
        _crushed.Clear();
        Dropped?.Invoke(this);
        AnyDropped?.Invoke(this);
    }

    static readonly Collider[] Overlap = new Collider[32];

    void FixedUpdate()
    {
        if (!IsFalling || body == null) return;
        float down = -body.linearVelocity.y;
        // Lo que queda debajo mientras cae: aplastado una vez y empujado hacia fuera.
        if (down > 1f)
        {
            var half = size * 0.5f;
            var center = body.position + body.rotation * (Vector3.up * half.y) + Vector3.down * (down * Time.fixedDeltaTime + 0.1f);
            int n = Physics.OverlapBoxNonAlloc(center, half, Overlap, body.rotation, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var c = Overlap[i];
                if (c.transform.IsChildOf(transform)) continue;
                var side = c.bounds.center - body.position;
                side.y = 0f;
                side = side.sqrMagnitude > 1e-4f ? side.normalized : Vector3.forward;
                var rb = c.attachedRigidbody;
                var h = c.GetComponentInParent<Health>();
                var key = h != null ? (UnityEngine.Object)h : rb;
                if (key == null || !_crushed.Add(key)) continue;
                // Lo ligero, con menos fuerza: si no, una moneda saldría disparada.
                var push = side * (rb != null && !rb.isKinematic ? Mathf.Min(crushPush, rb.mass * 3f) : crushPush);
                if (h != null)
                    Hazards.Hit(c, new DamageInfo(crushDamage * Mathf.Clamp(down / 6f, 0.4f, 1f), DamageType.Crush, c.bounds.center, push, gameObject));
                else Hazards.Push(c, push);
            }
        }
        // Parada: deja de vigilar.
        _still = body.linearVelocity.sqrMagnitude < 0.04f ? _still + Time.fixedDeltaTime : 0f;
        if (_still > 0.5f) { IsFalling = false; Block(); }
    }

    /// <summary>En el suelo estorba de verdad: los monstruos la rodean (playtest 11: el Sentinel la atravesaba andando).</summary>
    void Block()
    {
        if (body.GetComponent<UnityEngine.AI.NavMeshObstacle>() != null) return;
        var o = body.gameObject.AddComponent<UnityEngine.AI.NavMeshObstacle>();
        o.shape = UnityEngine.AI.NavMeshObstacleShape.Box;
        o.center = Vector3.up * size.y * 0.5f;
        o.size = size;
        o.carving = true;
        o.carveOnlyStationary = true;
    }

    /// <summary>Choque de la jaula (lo avisa CageBody): si cae con fuerza sobre un suelo frágil, lo rompe.</summary>
    public void OnBodyCollision(Collision c)
    {
        if (IsHanging || c.relativeVelocity.magnitude < breakFloorSpeed) return;
        var floor = c.collider.GetComponentInParent<FragileFloor>();
        if (floor == null || floor.IsBroken) return;
        var point = c.contactCount > 0 ? c.GetContact(0).point : body.position;
        FragileFloor.BreakRequest(floor, point, c.relativeVelocity.magnitude * 2f);
    }
}
