using UnityEngine;

/// <summary>
/// Animación del monstruo, rápida y sin pretensiones (2026-12-16; el golem trae solo un clip, "Armature|Run"):
/// - Moviéndose: el clip de correr (Animator) a una velocidad según lo rápido que va.
/// - Parado: mezcla hacia la postura de reposo del modelo (la de cuando se creó), con algo de respiración.
/// - Golpe (<see cref="MonsterAI.AttackPhase"/>): por código, después del Animator: levanta los dos brazos por encima de la
///   cabeza y los baja de golpe, inclinando el cuerpo.
/// - Muerto: el modelo cae de bruces.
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

    MonsterAI _ai;
    Transform[] _bones = new Transform[0];
    Quaternion[] _rest = new Quaternion[0];
    Quaternion[] _last = new Quaternion[0];   // lo que se puso el frame anterior (para no acumular en huesos sin clip)
    Transform _spine, _chest, _leftArm, _rightArm, _head;
    float _move, _death, _hit;
    Vector3 _modelPos;
    Quaternion _modelRot;
    Health _health;

    void Awake()
    {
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
        float speed = new Vector2(v.x, v.z).magnitude;
        animator.speed = _ai.Current == MonsterAI.State.Dead ? 0f : Mathf.Clamp(speed / Mathf.Max(0.1f, clipSpeed), 0.35f, 2f);
    }

    void LateUpdate()
    {
        float dt = Time.deltaTime;
        var v = _ai.Velocity;
        float speed = new Vector2(v.x, v.z).magnitude;
        bool dead = _ai.Current == MonsterAI.State.Dead;
        _move = Mathf.MoveTowards(_move, dead ? 0f : Mathf.Clamp01(speed / 0.8f), dt * 4f);

        // Parado → postura de reposo; andando → el clip.
        for (int i = 0; i < _bones.Length; i++)
        {
            if (_bones[i] == null) continue;
            var cur = _bones[i].localRotation;
            if (cur == _last[i]) cur = _rest[i];   // el Animator no lo ha tocado este frame
            _bones[i].localRotation = Quaternion.Slerp(_rest[i], cur, _move);
        }

        var right = transform.right;
        // Respiración (parado) y sacudida al recibir un golpe.
        _hit = Mathf.MoveTowards(_hit, 0f, dt * 3f);
        if (_chest != null)
        {
            float breathe = Mathf.Sin(Time.time * 1.7f) * 3f * (1f - _move);
            _chest.rotation = Quaternion.AngleAxis(breathe - _hit * 18f, right) * _chest.rotation;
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

        // Muerto: cae de bruces (gira sobre los pies).
        if (model != null)
        {
            _death = Mathf.MoveTowards(_death, dead ? 1f : 0f, dt * 1.4f);
            float k = _death * _death;
            model.localRotation = Quaternion.Euler(85f * k, 0f, 0f) * _modelRot;
            model.localPosition = _modelPos;
        }
    }
}
