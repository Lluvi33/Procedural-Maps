using UnityEngine;

/// <summary>
/// Marcas de carbón con la antorcha, para orientarse (va junto a <see cref="HandTorch"/>): con la antorcha en la mano
/// (encendida o no), al apretarla (mantener clic izquierdo) contra lo que miras a ≤ 'reach' m (pared, suelo o techo) la antorcha
/// lo toca y dibuja. Alzada al aire, solo se alza (para alumbrar).
/// - La cabeza de la antorcha va al punto que se dibuja (solo visual).
/// - No se dibuja en lo que se mueve (puertas, objetos sueltos): la marca se quedaría flotando. Si es de algo que arde
///   (<see cref="BurnableWood"/>) o un inflamable, la antorcha lo toca igual y lo prende.
/// - Una esquina, un escalón o un hueco empiezan otro trazo: la marca nunca cruza por el aire.
/// - Ojo: encendida, la llama toca la superficie; dibujando en el suelo puede prender aceite o una mecha.
/// - Contra un monstruo, encendida: lo quema un momento y se aparta (no es un ataque: 1,2 s cada 7 s).
/// - Prendiendo un pergamino (<see cref="HandTorch.Feeding"/>): la llama va al papel y no dibuja ni quema nada.
/// Las marcas las guarda <see cref="TorchMarks"/> (el online, allí).
/// </summary>
public class TorchMarker : MonoBehaviour
{
    [Tooltip("Hasta dónde llega la antorcha desde los ojos (m). Con 2 m llega al suelo hasta 1,2 m de los pies.")]
    public float reach = 2f;
    [Tooltip("Distancia entre puntos del trazo (m).")]
    public float spacing = 0.015f;
    [Tooltip("Una esquina de más de estos grados empieza otro trazo.")]
    public float cornerAngle = 25f;
    [Tooltip("Un salto de más de esto entre dos frames empieza otro trazo (m).")]
    public float maxJump = 0.4f;
    [Tooltip("Separación entre la cabeza de la antorcha y la superficie al dibujar (m).")]
    public float tipGap = 0.03f;
    [Tooltip("Segundos que tarda la mano en llegar a la superficie (y en volver).")]
    public float reachTime = 0.12f;
    [Tooltip("De dónde sale el brazo (espacio de la cámara): al dibujar, la antorcha apunta de aquí al punto.")]
    public Vector3 shoulder = new Vector3(0.3f, -0.5f, 0.05f);
    [Tooltip("Segundos en llamas que le deja a un monstruo, y cada cuánto puede volver a quemar al mismo.")]
    public float scorch = 1.2f, scorchAgain = 7f;
    [Tooltip("Id del jugador (para el online).")]
    public int owner;

    HandTorch _hand;
    Health _health;
    PhysicsGrabber _grabber;
    bool _found;
    TorchMarks.Stroke _stroke;
    Vector3 _target;
    bool _hasTarget;
    float _blend;

    public bool IsDrawing => _stroke != null;
    /// <summary>Dónde va la cabeza de la antorcha mientras dibuja.</summary>
    public Vector3 Target => _target;
    HandTorch Hand => _hand != null ? _hand : (_hand = GetComponent<HandTorch>());
    Transform Eye => transform.parent != null ? transform.parent : transform;

    void Update()
    {
        var h = Hand;
        if (h != null && h.Feeding) { EndStroke(); _hasTarget = true; return; }   // el punto, en PoseHand
        Step(h != null && h.RaiseHeld);   // HandTorch decide la tecla y si se puede alzar
    }

    void LateUpdate() => PoseHand(Time.deltaTime);   // después de que HandTorch coloque la mano

    void OnDisable()
    {
        EndStroke();
        _hasTarget = false;
        _blend = 0f;
    }

    /// <summary>Un frame de dibujo, con la antorcha alzada o no (público para tests y capturas).</summary>
    public void Step(bool pressed)
    {
        if (_stroke != null && _stroke.Finished) _stroke = null;   // un mapa nuevo borró las marcas
        _hasTarget = false;
        if (pressed && CanDraw() && Interactor.Nearest(Eye.position, Eye.forward, reach, transform.root, out var body) &&
            body.collider.GetComponentInParent<MonsterAI>() is MonsterAI ai && ai.isActiveAndEnabled)
        {
            EndStroke();
            _target = body.point + body.normal * tipGap;
            _hasTarget = true;
            Scorch(ai);
            return;
        }
        if (pressed && CanDraw() && Aim(Eye.position, Eye.forward, reach, out var hit))
        {
            Draw(hit.point, hit.normal);
            var sealedDoor = hit.collider.GetComponentInParent<SealedDoor>();
            if (sealedDoor != null) sealedDoor.Tap(hit.point);   // la pared falsa suena hueca
            _target = hit.point + hit.normal * tipGap;
            _hasTarget = true;
        }
        else
        {
            EndStroke();
            // Un mueble u objeto que arde: la antorcha alzada llega hasta él (sin pintar), y así prende.
            if (pressed && CanDraw() && Interactor.Nearest(Eye.position, Eye.forward, reach, transform.root, out var obj) && Burnable(obj.collider))
            {
                _target = obj.point + obj.normal * tipGap;
                _hasTarget = true;
            }
        }
    }

    readonly System.Collections.Generic.Dictionary<MonsterAI, float> _scorched = new System.Collections.Generic.Dictionary<MonsterAI, float>();

    void Scorch(MonsterAI ai)
    {
        if (_blend < 0.9f || !Hand.Current.IsLit || ai.Current == MonsterAI.State.Dead || ai.GetComponent<CinderTraits>() != null) return;
        if (_scorched.TryGetValue(ai, out float at) && Time.time - at < scorchAgain) return;
        _scorched[ai] = Time.time;
        ai.Push(Eye.forward * 4f);
        OnFire.ApplyRequest(ai.gameObject, scorch);
        PlaytestLog.Write("ANTORCHA", $"Quema a {ai.KindName} con la antorcha.");
    }

    static bool Burnable(Collider c) =>
        c.GetComponentInParent<BurnableWood>() != null || (c.attachedRigidbody != null && c.attachedRigidbody.GetComponentInChildren<Flammable>() != null);

    bool CanDraw()
    {
        if (!_found)
        {
            _found = true;
            _health = GetComponentInParent<Health>();
            _grabber = GetComponentInParent<PhysicsGrabber>();
        }
        var h = Hand;
        if (h == null || !h.IsHolding) return false;
        if (_health != null && _health.IsDead) return false;
        return _grabber == null || _grabber.Held == null;
    }

    /// <summary>Lo primero que se ve (sin el propio jugador ni triggers), si es algo fijo.</summary>
    bool Aim(Vector3 from, Vector3 dir, float dist, out RaycastHit hit) =>
        Interactor.Nearest(from, dir, dist, transform.root, out hit) && hit.collider.attachedRigidbody == null;

    void Draw(Vector3 p, Vector3 n)
    {
        var marks = TorchMarks.Get();
        if (marks == null) return;
        if (_stroke == null) { Begin(marks, p, n); return; }
        Vector3 last = _stroke.Last, ln = _stroke.LastNormal;
        float d = Vector3.Distance(p, last);
        // Otra superficie (esquina, escalón, una pared más adelante) o un salto: trazo nuevo.
        if (Vector3.Angle(n, ln) > cornerAngle || d > maxJump || Mathf.Abs(Vector3.Dot(p - last, ln)) > 0.01f)
        {
            EndStroke();
            Begin(marks, p, n);
            return;
        }
        if (d < spacing) return;
        int steps = Mathf.Clamp(Mathf.FloorToInt(d / spacing), 1, 40);   // nunca más juntos que 'spacing'
        Vector3 eye = Eye.position;
        for (int i = 1; i <= steps; i++)
        {
            Vector3 q = Vector3.Lerp(last, p, (float)i / steps);
            if (i < steps)
            {
                // Entre medias tiene que seguir habiendo superficie (ni un hueco ni algo delante).
                Vector3 dir = q - eye;
                float len = dir.magnitude;
                if (!Aim(eye, dir / len, len + 0.05f, out var h) || (h.point - q).sqrMagnitude > 0.0004f)
                {
                    EndStroke();
                    Begin(marks, p, n);
                    return;
                }
            }
            if (_stroke.Count >= marks.maxStrokePoints)
            {
                // Trazo largo: sigue en otro, así la malla del que se está dibujando es pequeña.
                Vector3 lp = _stroke.Last, lpn = _stroke.LastNormal;
                marks.End(_stroke);
                _stroke = marks.Begin(owner);
                marks.Add(_stroke, lp, lpn);
            }
            marks.Add(_stroke, q, n);
        }
    }

    void Begin(TorchMarks marks, Vector3 p, Vector3 n)
    {
        _stroke = marks.Begin(owner);
        marks.Add(_stroke, p, n);
    }

    void EndStroke()
    {
        if (_stroke == null) return;
        var marks = TorchMarks.Get();
        if (marks != null && !_stroke.Finished)
        {
            if (_stroke.Count == 1)
            {
                // Un toque: un puntito.
                Vector3 n = _stroke.LastNormal;
                Vector3 t = Vector3.ProjectOnPlane(Eye.right, n);
                if (t.sqrMagnitude < 1e-6f) t = Vector3.ProjectOnPlane(Eye.up, n);
                marks.Add(_stroke, _stroke.Last + t.normalized * spacing, n);
            }
            marks.End(_stroke);
        }
        _stroke = null;
    }

    /// <summary>
    /// Lleva la cabeza de la antorcha al punto que se dibuja: el palo apunta del hombro al punto, así nunca cruza
    /// la cámara aunque la pared esté muy cerca.
    /// </summary>
    public void PoseHand(float dt)
    {
        var h = Hand;
        if (h == null || !h.IsHolding) { _blend = 0f; return; }
        _blend = Mathf.MoveTowards(_blend, _hasTarget ? 1f : 0f, dt / Mathf.Max(h.Feeding ? h.FeedTime : reachTime, 1e-3f));
        if (_blend <= 0f) return;
        if (h.Feeding) _target = Eye.TransformPoint(h.FeedPoint);
        Vector3 hp = transform.position, stick = h.Current.Fire.FirePosition - hp;
        float len = stick.magnitude;
        Vector3 axis = _target - Eye.TransformPoint(h.Mirror(shoulder));
        if (len < 1e-4f || axis.sqrMagnitude < 1e-6f) return;
        axis.Normalize();
        var rot = Quaternion.FromToRotation(stick / len, axis) * transform.rotation;
        float k = Mathf.SmoothStep(0f, 1f, _blend);
        transform.SetPositionAndRotation(Vector3.Lerp(hp, _target - axis * len, k), Quaternion.Slerp(transform.rotation, rot, k));
    }
}
