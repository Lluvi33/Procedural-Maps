using UnityEngine;

/// <summary>
/// Animación del monstruo, rápida y sin pretensiones (2026-12-16; el golem trae solo un clip, "Armature|Run"):
/// - Moviéndose: el clip de correr (Animator) a una velocidad según lo rápido que va.
/// - Parado: mezcla hacia la postura de reposo del modelo (la de cuando se creó), con algo de respiración.
/// - Golpe (<see cref="MonsterAI.AttackPhase"/>): por código, después del Animator: levanta los dos brazos por encima de la
///   cabeza y los baja de golpe, inclinando el cuerpo.
/// - Muerto: el modelo cae de bruces.
/// - Brazos recogidos (2026-12-16): el golem viene con los brazos abiertos (3,2 m de ancho a 2,4 de alto) y no cabía por
///   las puertas de 2,6 m. Se calculan con el esqueleto los grados que hay que bajarlos (sobre el eje de delante) para
///   que queden a <see cref="armSpread"/>° de la vertical, y se aplican siempre (algo menos al correr).
/// Los huesos se buscan por nombre (Spine, Spine2, LeftArm, RightArm, Head); si no están, eso no se anima.
/// </summary>
[RequireComponent(typeof(MonsterAI))]
public class MonsterRig : MonoBehaviour
{
    [Tooltip("Hijo con el modelo (se tumba al morir; pivote en los pies).")]
    public Transform model;
    public Animator animator;
    [Tooltip("Velocidad (m/s) a la que el clip de correr va a su ritmo normal.")]
    public float clipSpeed = 3.2f;
    [Tooltip("Ángulo de los brazos arriba al preparar el golpe (grados).")]
    public float raiseAngle = 150f;
    [Tooltip("Brazos recogidos: grados respecto a la vertical (hacia fuera) en reposo.")]
    public float armSpread = 4f;
    [Tooltip("Antebrazos doblados hacia dentro en reposo (grados): los puños quedan delante de los muslos, no a los lados.")]
    public float elbowBend = 35f;

    [Header("Sensación (2026-12-18, queja: \"movimientos ortopédicos\")")]
    [Tooltip("Inclinación hacia delante a toda velocidad (grados).")]
    public float runLean = 9f;
    [Tooltip("Inclinación hacia dentro al girar (grados por cada 100°/s de giro, con tope 12).")]
    public float turnLean = 5f;
    [Tooltip("Lo rápido que el cuerpo sigue el giro del agente (más = más seco). Sin esto el modelo gira a saltos.")]
    public float turnFollow = 9f;
    [Tooltip("Gira la cabeza hacia el jugador que persigue o investiga (grados como mucho).")]
    public float headLook = 55f;

    MonsterAI _ai;
    Transform[] _bones = new Transform[0];
    Quaternion[] _rest = new Quaternion[0];
    Quaternion[] _last = new Quaternion[0];   // lo que se puso el frame anterior (para no acumular en huesos sin clip)
    Transform _spine, _chest, _leftArm, _rightArm, _head;
    float _move, _death, _hit;
    Vector3 _modelPos;
    Quaternion _modelRot;
    Health _health;
    float _tuckL, _tuckR, _bendL, _bendR;
    float _speed, _yawRate, _lastYaw, _look;
    Quaternion _bodyRot;
    bool _hasBody;
    Transform _leftHand, _rightHand;
    bool _init;

    void Awake() => Init();
    void Start() => MonsterLook.Dress(this, _ai.KindName);   // su silueta (ya con el nombre y los rasgos puestos)

    /// <summary>De pie y quieto, con los brazos recogidos (para engancharle las piezas).</summary>
    public void RestPose()
    {
        Init();
        for (int i = 0; i < _bones.Length; i++) if (_bones[i] != null) _bones[i].localRotation = _rest[i];
        TuckArms(1f);
    }

    public Transform Bone(string name) => Find(model, name, true);

    void Init()
    {
        if (_init) return;
        _init = true;
        _ai = GetComponent<MonsterAI>();
        _health = GetComponent<Health>();
        if (model == null && transform.childCount > 0) model = transform.GetChild(0);
        if (animator == null) animator = GetComponentInChildren<Animator>();
        if (model != null) { _modelPos = model.localPosition; _modelRot = model.localRotation; }
        // Postura de reposo: la de los huesos antes de que el Animator los mueva.
        var armature = model != null ? Find(model, "Armature") : null;
        _bones = armature != null ? armature.GetComponentsInChildren<Transform>(true) : new Transform[0];
        _rest = new Quaternion[_bones.Length];
        for (int i = 0; i < _bones.Length; i++) _rest[i] = _bones[i].localRotation;
        _last = (Quaternion[])_rest.Clone();
        _spine = Find(model, "Spine");
        _chest = Find(model, "Spine2");
        _leftArm = Find(model, "LeftArm");
        _rightArm = Find(model, "RightArm");
        _head = Find(model, "Head", true);
        _leftHand = Find(model, "LeftHand");
        _rightHand = Find(model, "RightHand");
        var endL = Find(model, "LeftHand_end") ?? _leftHand;
        var endR = Find(model, "RightHand_end") ?? _rightHand;
        _tuckL = Tuck(_leftArm, endL, -1f);
        _tuckR = Tuck(_rightArm, endR, 1f);
        _bendL = Bend(_leftHand, endL, _tuckL, -1f);
        _bendR = Bend(_rightHand, endR, _tuckR, 1f);
    }

    /// <summary>Grados (sobre el eje de delante del monstruo) que hay que girar el brazo para dejarlo a armSpread° de la vertical.</summary>
    float Tuck(Transform arm, Transform end, float side)
    {
        if (arm == null || end == null) return 0f;
        var f = transform.forward;
        var d = Vector3.ProjectOnPlane(end.position - arm.position, f);
        if (d.sqrMagnitude < 1e-6f) return 0f;
        var target = Quaternion.AngleAxis(side * armSpread, f) * Vector3.down;   // un poco hacia fuera de su lado
        // SignedAngle gira al revés que AngleAxis (comprobado con el golem: con el signo directo abría más los brazos).
        return -Vector3.SignedAngle(d, target, f);
    }

    /// <summary>Antebrazo: tras recoger el brazo ('armTuck'), lo que hay que girarlo para que apunte hacia dentro (elbowBend°).</summary>
    float Bend(Transform hand, Transform end, float armTuck, float side)
    {
        if (hand == null || end == null || hand == end) return 0f;
        var f = transform.forward;
        var d = Quaternion.AngleAxis(armTuck, f) * Vector3.ProjectOnPlane(end.position - hand.position, f);
        if (d.sqrMagnitude < 1e-6f) return 0f;
        var target = Quaternion.AngleAxis(-side * elbowBend, f) * Vector3.down;   // hacia el centro del cuerpo
        return -Vector3.SignedAngle(d, target, f);
    }

    /// <summary>Recoge los brazos 'k' (0-1). Público para los tests (fuera de Play no hay Awake ni LateUpdate).</summary>
    public void TuckArms(float k)
    {
        Init();
        var f = transform.forward;
        if (_leftArm != null) _leftArm.rotation = Quaternion.AngleAxis(_tuckL * k, f) * _leftArm.rotation;
        if (_rightArm != null) _rightArm.rotation = Quaternion.AngleAxis(_tuckR * k, f) * _rightArm.rotation;
        // Antebrazos: siguen girando hacia el cuerpo (mismo sentido que al recoger el brazo).
        if (_leftHand != null) _leftHand.rotation = Quaternion.AngleAxis(_bendL * k, f) * _leftHand.rotation;
        if (_rightHand != null) _rightHand.rotation = Quaternion.AngleAxis(_bendR * k, f) * _rightHand.rotation;
    }

    void OnEnable() { if (_health != null) _health.Damaged += OnHit; }
    void OnDisable() { if (_health != null) _health.Damaged -= OnHit; }
    void OnHit(Health h, DamageInfo d) => _hit = 1f;

    /// <summary>Busca un hijo por nombre en toda la jerarquía (con 'bone', solo huesos: el modelo tiene una malla "Head").</summary>
    static Transform Find(Transform root, string name, bool bone = false)
    {
        if (root == null) return null;
        foreach (var t in root.GetComponentsInChildren<Transform>(true))
            if (t.name == name && (!bone || t.GetComponent<Renderer>() == null)) return t;
        return null;
    }

    void Update()
    {
        if (animator == null) return;
        var v = _ai.Velocity;
        // Velocidad suavizada: la del agente da tirones (frena en esquinas, repath) y el clip cambiaba de ritmo a saltos.
        _speed = Mathf.Lerp(_speed, new Vector2(v.x, v.z).magnitude, 1f - Mathf.Exp(-Time.deltaTime * 6f));
        animator.speed = _ai.Current == MonsterAI.State.Dead ? 0f : Mathf.Clamp(_speed / Mathf.Max(0.1f, clipSpeed), 0.35f, 2f);
    }

    void LateUpdate()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        float speed = _speed;
        bool dead = _ai.Current == MonsterAI.State.Dead;
        // Entra y sale del clip con curva (antes a velocidad fija: arrancaba y paraba en seco).
        _move = Mathf.Lerp(_move, dead ? 0f : Mathf.Clamp01(speed / 0.8f), 1f - Mathf.Exp(-dt * 5f));

        // Muerto: cae de bruces (gira sobre los pies). Va primero: los huesos se ajustan ya con el cuerpo girado.
        if (model != null)
        {
            _death = Mathf.MoveTowards(_death, dead ? 1f : 0f, dt * 1.4f);
            // Cae acelerando (como por su peso) y rebota un poco al dar en el suelo.
            float t = _death;
            float k = t < 0.8f ? (t / 0.8f) * (t / 0.8f) : 1f - Mathf.Sin((t - 0.8f) / 0.2f * Mathf.PI) * 0.07f;
            // El cuerpo sigue el giro del agente con un poco de retraso (el agente gira a saltos).
            if (!_hasBody) { _bodyRot = transform.rotation; _hasBody = true; _lastYaw = transform.eulerAngles.y; }
            _bodyRot = Quaternion.Slerp(_bodyRot, transform.rotation, 1f - Mathf.Exp(-dt * turnFollow));
            if (Quaternion.Angle(_bodyRot, transform.rotation) > 60f) _bodyRot = Quaternion.RotateTowards(transform.rotation, _bodyRot, 60f);
            model.localRotation = Quaternion.Inverse(transform.rotation) * _bodyRot * Quaternion.Euler(85f * k, 0f, 0f) * _modelRot;
            model.localPosition = _modelPos;
        }

        // Parado → postura de reposo; andando → el clip.
        for (int i = 0; i < _bones.Length; i++)
        {
            if (_bones[i] == null) continue;
            var cur = _bones[i].localRotation;
            if (cur == _last[i]) cur = _rest[i];   // el Animator no lo ha tocado este frame
            _bones[i].localRotation = Quaternion.Slerp(_rest[i], cur, _move);
        }

        TuckArms(1f - 0.4f * _move);
        var right = transform.right;
        // Respiración (parado) y sacudida al recibir un golpe.
        _hit = Mathf.MoveTowards(_hit, 0f, dt * 3f);
        if (_chest != null)
        {
            float breathe = Mathf.Sin(Time.time * 1.7f) * 3f * (1f - _move);
            _chest.rotation = Quaternion.AngleAxis(breathe - _hit * 18f, right) * _chest.rotation;
        }

        // Giro del cuerpo (grados/s) para inclinarse hacia dentro en las curvas.
        float yaw = transform.eulerAngles.y;
        float rate = Mathf.DeltaAngle(_lastYaw, yaw) / dt;
        _lastYaw = yaw;
        _yawRate = Mathf.Lerp(_yawRate, Mathf.Clamp(rate, -400f, 400f), 1f - Mathf.Exp(-dt * 6f));
        if (!dead && _spine != null)
        {
            var fwd = transform.forward;
            float pitch = runLean * Mathf.Clamp01(speed / Mathf.Max(0.5f, clipSpeed * 1.4f));
            float roll = Mathf.Clamp(_yawRate / 100f * turnLean, -12f, 12f) * Mathf.Clamp01(speed / 1.5f);
            _spine.rotation = Quaternion.AngleAxis(roll, fwd) * Quaternion.AngleAxis(pitch, right) * _spine.rotation;
        }

        // Cabeza hacia el jugador que persigue o investiga (con tope y suave).
        var target = _ai.Target;
        bool look = !dead && target != null && (_ai.Current == MonsterAI.State.Chase || _ai.Current == MonsterAI.State.Investigate || _ai.Current == MonsterAI.State.Attack);
        _look = Mathf.MoveTowards(_look, look ? 1f : 0f, dt * 2.5f);
        if (_head != null && _look > 0.001f && target != null)
        {
            Vector3 to = target.position + Vector3.up * 1.4f - _head.position;
            Vector3 flat = Vector3.ProjectOnPlane(to, Vector3.up);
            if (flat.sqrMagnitude > 0.01f)
            {
                float yawTo = Mathf.Clamp(Vector3.SignedAngle(transform.forward, flat, Vector3.up), -headLook, headLook);
                float pitchTo = Mathf.Clamp(-Mathf.Atan2(to.y, flat.magnitude) * Mathf.Rad2Deg, -30f, 30f);
                float kLook = Mathf.SmoothStep(0f, 1f, _look);
                _head.rotation = Quaternion.AngleAxis(yawTo * kLook, Vector3.up) * Quaternion.AngleAxis(pitchTo * kLook, right) * _head.rotation;
            }
        }

        // Golpe: brazos arriba (preparación) y abajo de golpe (golpe), y el cuerpo se inclina.
        float p = _ai.AttackPhase;
        if (p >= 0f)
        {
            float arm = p < 1f ? Mathf.SmoothStep(0f, raiseAngle, p) : Mathf.Lerp(raiseAngle, -10f, Mathf.Clamp01((p - 1f) * 3.5f)) * (1f - Mathf.Clamp01((p - 1.6f) / 0.4f));
            float lean = p < 1f ? -10f * p : Mathf.Lerp(-10f, 25f, Mathf.Clamp01((p - 1f) * 3.5f)) * (1f - Mathf.Clamp01((p - 1.5f) / 0.5f));
            if (_spine != null) _spine.rotation = Quaternion.AngleAxis(lean, right) * _spine.rotation;
            // Brazos hacia delante y arriba: giro sobre el eje derecho del monstruo (brazo hacia abajo → hacia delante → arriba).
            if (_leftArm != null) _leftArm.rotation = Quaternion.AngleAxis(-arm, right) * _leftArm.rotation;
            if (_rightArm != null) _rightArm.rotation = Quaternion.AngleAxis(-arm, right) * _rightArm.rotation;
        }

        for (int i = 0; i < _bones.Length; i++) if (_bones[i] != null) _last[i] = _bones[i].localRotation;
    }
}
