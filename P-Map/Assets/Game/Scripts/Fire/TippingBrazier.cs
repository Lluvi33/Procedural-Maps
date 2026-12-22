using System;
using UnityEngine;

/// <summary>
/// Brasero que se puede tumbar: es un objeto físico de pie (centro de masas alto) que cae con un golpe,
/// un empujón, una puerta que se abre contra él o una explosión.
/// Si cae ardiendo, el cuenco suelta sus carbones encendidos (<see cref="Ember"/>): salen despedidos con la inercia
/// de la caída, en cono hacia donde se vuelca, ruedan y se reparten; queman lo que pisan y prenden lo inflamable.
/// El brasero se apaga.
/// Online: lo decide el host (<see cref="SpillRequest"/>).
/// </summary>
[RequireComponent(typeof(Flammable), typeof(Rigidbody))]
public class TippingBrazier : MonoBehaviour
{
    public static Func<TippingBrazier, bool> SpillRequest = b => { b.Spill(); return true; };

    public Ember emberPrefab;
    [Tooltip("Inclinación (grados) a partir de la que se considera caído.")]
    public float tipAngle = 55f;
    [Tooltip("Carbones que suelta.")]
    public int emberCount = 16;
    [Tooltip("Abertura del cono (± grados) hacia donde se vuelca.")]
    public float emberCone = 40f;
    [Tooltip("Velocidad de salida de los carbones (mín-máx), además de la de la caída.")]
    public Vector2 emberSpeed = new Vector2(0.5f, 2.4f);
    [Tooltip("Segundos que arde cada carbón (±30 %).")]
    public float emberBurnTime = 10f;
    [Tooltip("Centro del cuenco (local), de donde salen los carbones.")]
    public Vector3 bowlPoint = new Vector3(0f, 0.86f, 0f);

    [Tooltip("Centro de masas (local). Alto = se vuelca con facilidad.")]
    public Vector3 centerOfMass = new Vector3(0f, 0.55f, 0f);

    public bool Spilled { get; private set; }
    /// <summary>Los carbones que soltó (para tests).</summary>
    public EmberGroup Embers { get; private set; }

    UnityEngine.AI.NavMeshObstacle _obstacle;

    void Awake()
    {
        GetComponent<Rigidbody>().centerOfMass = centerOfMass;
        if (!Application.isPlaying) return;
        // Los monstruos lo rodean en vez de volcarlo al pasar (2026-12-22, playtest 3: se quemaban solos con sus brasas).
        _obstacle = gameObject.AddComponent<UnityEngine.AI.NavMeshObstacle>();
        _obstacle.shape = UnityEngine.AI.NavMeshObstacleShape.Capsule;
        _obstacle.center = new Vector3(0f, 0.5f, 0f);
        _obstacle.radius = 0.5f;
        _obstacle.height = 1f;
        _obstacle.carving = true;
    }

    Flammable _fire;
    public Flammable Fire => _fire != null ? _fire : (_fire = GetComponent<Flammable>());

    void FixedUpdate()
    {
        if (_obstacle != null && _obstacle.enabled && Vector3.Angle(transform.up, Vector3.up) >= tipAngle) _obstacle.enabled = false;
        Check();
    }

    /// <summary>Si está tumbado y ardiendo, se vuelca (público para los tests).</summary>
    public bool Check()
    {
        if (Spilled || !Fire.IsBurning) return false;
        if (Vector3.Angle(transform.up, Vector3.up) < tipAngle) return false;
        return SpillRequest(this);
    }

    public void Spill()
    {
        if (Spilled) return;
        Spilled = true;
        Fire.SetBurning(false);
        Fire.canIgnite = false;   // tumbado ya no se puede volver a encender
        var coals = transform.Find("Coals");
        if (coals != null) coals.gameObject.SetActive(false);   // el cuenco se queda vacío

        // Salen hacia donde apunta el cuenco (el "arriba" del brasero), con la velocidad que lleva al caer.
        var rb = GetComponent<Rigidbody>();
        var bowl = transform.TransformPoint(bowlPoint);
        var vel = rb.GetPointVelocity(bowl);
        Vector3 dir = transform.up;
        dir.y = 0f;
        if (dir.sqrMagnitude < 1e-4f) dir = new Vector3(vel.x, 0f, vel.z);
        int seed = Mathf.RoundToInt(bowl.x * 100f) * 73856093 ^ Mathf.RoundToInt(bowl.z * 100f) * 19349663;
        Embers = EmberGroup.Scatter(emberPrefab, bowl + transform.up * 0.06f, vel, dir, emberCount, seed,
            emberCone, emberSpeed, emberBurnTime, transform.parent, GetComponentsInChildren<Collider>());
    }
}
