using UnityEngine;

/// <summary>
/// El jugador empuja lo que tiene física al chocar andando (un CharacterController no lo hace solo):
/// vasijas, braseros, barriles... Empuja a la altura de la cadera, así que lo alto y estrecho se vuelca.
/// Va en el mismo objeto que el CharacterController. Online: cada uno empuja en su equipo y la física la sincroniza el host.
/// </summary>
[RequireComponent(typeof(CharacterController))]
public class BodyPusher : MonoBehaviour
{
    [Tooltip("Fuerza máxima con la que empuja (N).")]
    public float maxForce = 320f;
    [Tooltip("Altura del empujón desde los pies (m).")]
    public float pushHeight = 0.8f;
    [Tooltip("Fracción de la velocidad del jugador que intenta dar a lo que empuja.")]
    public float speedFactor = 0.9f;

    FirstPersonController _fpc;
    int _frame = -1;
    readonly System.Collections.Generic.HashSet<Rigidbody> _pushed = new System.Collections.Generic.HashSet<Rigidbody>();

    void Awake() => _fpc = GetComponent<FirstPersonController>();

    void OnControllerColliderHit(ControllerColliderHit hit)
    {
        var rb = hit.collider.attachedRigidbody;
        if (rb != null && rb.isKinematic)
        {
            // Puertas batientes: se abren al empujarlas andando.
            var door = hit.collider.GetComponentInParent<SwingDoor>();
            if (door != null && hit.moveDirection.y > -0.5f)
                door.PushBy(hit.point, _fpc != null ? _fpc.Velocity : GetComponent<CharacterController>().velocity);
            return;
        }
        if (rb == null) return;
        // Metido en un escondite o arrastrándose no mueve el mueble que le tapa.
        if ((_fpc != null && _fpc.IsProne) || HidingSpot.At(transform.position + Vector3.up * 0.3f) != null) return;
        if (hit.moveDirection.y < -0.5f) return;   // está encima
        var g = rb.GetComponent<Grabbable>();
        if (g != null && g.IsHeld) return;
        if (_frame != Time.frameCount) { _frame = Time.frameCount; _pushed.Clear(); }
        if (!_pushed.Add(rb)) return;               // una vez por objeto y fotograma
        var v = _fpc != null ? _fpc.Velocity : GetComponent<CharacterController>().velocity;
        v.y = 0f;
        var dir = new Vector3(hit.moveDirection.x, 0f, hit.moveDirection.z);
        if (dir.sqrMagnitude < 1e-4f) return;
        dir.Normalize();
        float speed = Mathf.Max(0f, Vector3.Dot(v, dir));
        if (speed < 0.2f) return;
        PushBody(rb, dir, speed * speedFactor, hit.point, transform.position.y + pushHeight, maxForce, Time.deltaTime);
    }

    /// <summary>
    /// Empuja 'rb' en 'dir' hasta que vaya a 'speed', con como mucho 'force' N durante 'dt'.
    /// El empujón se aplica a la altura 'height' (dentro del objeto): por encima del centro de masas lo hace volcar.
    /// </summary>
    public static void PushBody(Rigidbody rb, Vector3 dir, float speed, Vector3 point, float height, float force, float dt)
    {
        float along = Vector3.Dot(rb.linearVelocity, dir);
        float dv = speed - along;
        if (dv <= 0f) return;
        var b = Bounds(rb);
        point.y = Mathf.Clamp(height, b.min.y + 0.05f, b.max.y - 0.05f);
        float impulse = Mathf.Min(rb.mass * dv, force * dt);
        rb.AddForceAtPosition(dir * impulse, point, ForceMode.Impulse);
    }

    static Bounds Bounds(Rigidbody rb)
    {
        Bounds b = default;
        bool has = false;
        foreach (var c in rb.GetComponentsInChildren<Collider>())
        {
            if (c.isTrigger || c.attachedRigidbody != rb) continue;
            if (has) b.Encapsulate(c.bounds); else { b = c.bounds; has = true; }
        }
        return has ? b : new Bounds(rb.worldCenterOfMass, Vector3.one * 0.2f);
    }
}
