using UnityEngine;

/// <summary>
/// El cuerpo del Sentinel (2026-12-23, el usuario: "hazlo más pequeño, delgado, humanoide, como si fuese una armadura expuesta"). El golem
/// de los demás monstruos es ancho y corto de piernas, así que aquí se esconde y se monta una armadura de placas de 1,85 m con
/// primitivas y articulaciones propias (cadera, rodillas, pecho, cabeza, hombros y codos), animada por código:
/// - Expuesta (<see cref="Display"/>): firme, con las dos manos sobre el pomo del mandoble clavado delante, y los ojos apagados.
/// - Despierta: anda y corre a zancadas con el mandoble bajo y la otra mano hacia ti; para golpear lo levanta con las dos.
/// Con el componente desactivado se queda en la postura que tenga (así se congela). Medidas en metros, mirando a +Z.
/// </summary>
public class SentinelBody : MonoBehaviour
{
    /// <summary>Lo que se levanta del suelo sobre la peana.</summary>
    public float lift = 0.12f;
    public bool Display { get; private set; }

    const float Upper = 0.29f, Fore = 0.3f, Thigh = 0.44f, Shin = 0.43f, Hip = 0.94f;

    MonsterAI _ai;
    Transform _root, _pelvis, _chest, _head, _sword;
    readonly Transform[] _shoulder = new Transform[2], _elbow = new Transform[2], _hip = new Transform[2], _knee = new Transform[2];
    Material _steel, _dark, _red, _eyes;
    float _phase, _move, _fall, _reach;

    void Awake()
    {
        _ai = GetComponent<MonsterAI>();
        Material src = null;
        foreach (var r in GetComponentsInChildren<Renderer>(true))
        {
            if (r.name == "Body") foreach (var m in r.sharedMaterials) if (m != null && !m.name.Contains("Outline")) src = m;
            r.gameObject.SetActive(false);
        }
        _steel = RoomArea.Tint(src, new Color(0.17f, 0.185f, 0.21f));
        if (_steel != null && _steel.HasProperty("_Metallic")) { _steel.SetFloat("_Metallic", 0.45f); _steel.SetFloat("_Smoothness", 0.62f); }
        _dark = RoomArea.Tint(src, new Color(0.025f, 0.025f, 0.03f));
        _red = RoomArea.Tint(src, new Color(0.2f, 0.02f, 0.02f));
        _eyes = RoomArea.Tint(src, new Color(0.05f, 0.01f, 0.01f));
        if (_eyes != null) _eyes.EnableKeyword("_EMISSION");
        Build();
        Pose(0f);
    }

    void OnDestroy() { foreach (var m in new[] { _steel, _dark, _red, _eyes }) if (m != null) Destroy(m); }

    // ------------------------------------------------------------------ montaje

    static Transform Joint(string name, Transform parent, float x, float y, float z)
    {
        var t = new GameObject(name).transform;
        t.SetParent(parent, false);
        t.localPosition = new Vector3(x, y, z);
        return t;
    }

    static void Box(Transform p, Material m, float x, float y, float z, float sx, float sy, float sz, float rx = 0f, float ry = 0f, float rz = 0f) =>
        Prims.Part(p, PrimitiveType.Cube, new Vector3(x, y, z), new Vector3(sx, sy, sz), m, false, new Vector3(rx, ry, rz));
    static void Ball(Transform p, Material m, float x, float y, float z, float sx, float sy, float sz) =>
        Prims.Part(p, PrimitiveType.Sphere, new Vector3(x, y, z), new Vector3(sx, sy, sz), m);
    static void Tube(Transform p, Material m, float x, float y, float z, float sx, float h, float sz, float rx = 0f, float ry = 0f, float rz = 0f) =>
        Prims.Part(p, PrimitiveType.Cylinder, new Vector3(x, y, z), new Vector3(sx, h * 0.5f, sz), m, false, new Vector3(rx, ry, rz));

    void Build()
    {
        _root = Joint("Armor", transform, 0f, 0f, 0f);
        _pelvis = Joint("Pelvis", _root, 0f, Hip, 0f);
        Tube(_pelvis, _dark, 0f, 0.02f, 0f, 0.26f, 0.18f, 0.19f);
        Tube(_pelvis, _red, 0f, 0.1f, 0f, 0.285f, 0.045f, 0.215f);
        for (int i = -1; i <= 1; i += 2)
        {
            Box(_pelvis, _steel, 0.1f * i, -0.06f, 0.095f, 0.15f, 0.2f, 0.025f, -10f, 12f * i, 0f);   // faldones
            Box(_pelvis, _steel, 0.165f * i, -0.05f, 0f, 0.025f, 0.19f, 0.17f, 0f, 0f, 10f * i);
        }
        Box(_pelvis, _steel, 0f, -0.05f, -0.1f, 0.24f, 0.19f, 0.025f, 10f, 0f, 0f);
        Box(_pelvis, _red, 0f, -0.17f, 0.118f, 0.1f, 0.46f, 0.012f, -4f, 0f, 0f);   // paño

        _chest = Joint("Chest", _pelvis, 0f, 0.12f, 0f);
        Tube(_chest, _dark, 0f, 0.05f, 0f, 0.24f, 0.14f, 0.18f);
        Ball(_chest, _steel, 0f, 0.25f, 0.005f, 0.37f, 0.44f, 0.275f);
        Box(_chest, _steel, 0f, 0.25f, 0.125f, 0.025f, 0.3f, 0.05f, 4f, 0f, 0f);   // arista del peto
        Tube(_chest, _steel, 0f, 0.4f, 0f, 0.3f, 0.07f, 0.2f);
        Tube(_chest, _steel, 0f, 0.46f, 0f, 0.165f, 0.09f, 0.165f);   // gola

        _head = Joint("Head", _chest, 0f, 0.51f, 0f);
        Tube(_head, _steel, 0f, 0.09f, 0f, 0.195f, 0.2f, 0.225f);
        Ball(_head, _steel, 0f, 0.19f, 0f, 0.195f, 0.17f, 0.225f);
        Box(_head, _steel, 0f, 0.06f, 0.085f, 0.13f, 0.13f, 0.1f, 0f, 45f, 0f);   // visera en pico
        Box(_head, _dark, 0f, 0.145f, 0.103f, 0.15f, 0.028f, 0.03f);
        Box(_head, _eyes, 0.036f, 0.145f, 0.112f, 0.034f, 0.012f, 0.018f);
        Box(_head, _eyes, -0.036f, 0.145f, 0.112f, 0.034f, 0.012f, 0.018f);
        Box(_head, _steel, 0f, 0.25f, -0.01f, 0.014f, 0.07f, 0.2f);
        Box(_head, _red, 0f, 0.275f, -0.06f, 0.028f, 0.06f, 0.17f, 14f, 0f, 0f);   // penacho corto
        Box(_head, _red, 0f, 0.19f, -0.15f, 0.028f, 0.2f, 0.06f, 14f, 0f, 0f);

        for (int k = 0; k < 2; k++)
        {
            float s = k == 0 ? -1f : 1f;
            _shoulder[k] = Joint(k == 0 ? "ShoulderL" : "ShoulderR", _chest, 0.215f * s, 0.385f, 0f);
            Ball(_shoulder[k], _steel, 0f, 0.01f, 0f, 0.17f, 0.15f, 0.18f);
            Ball(_shoulder[k], _steel, 0f, -0.05f, 0f, 0.14f, 0.12f, 0.15f);
            Tube(_shoulder[k], _dark, 0f, -Upper * 0.5f, 0f, 0.075f, Upper, 0.075f);
            Tube(_shoulder[k], _steel, 0f, -0.17f, 0f, 0.09f, 0.12f, 0.09f);
            _elbow[k] = Joint("Elbow", _shoulder[k], 0f, -Upper, 0f);
            Ball(_elbow[k], _steel, 0f, 0f, 0f, 0.105f, 0.105f, 0.105f);
            Tube(_elbow[k], _steel, 0f, -0.14f, 0f, 0.08f, 0.2f, 0.08f);
            Tube(_elbow[k], _steel, 0f, -0.225f, 0f, 0.105f, 0.05f, 0.105f);   // puño del guantelete
            Box(_elbow[k], _dark, 0f, -Fore, 0f, 0.07f, 0.1f, 0.085f);

            _hip[k] = Joint(k == 0 ? "HipL" : "HipR", _pelvis, 0.09f * s, 0f, 0f);
            Tube(_hip[k], _dark, 0f, -Thigh * 0.5f, 0f, 0.115f, Thigh, 0.115f);
            Tube(_hip[k], _steel, 0f, -0.25f, 0.008f, 0.135f, 0.26f, 0.135f);
            _knee[k] = Joint("Knee", _hip[k], 0f, -Thigh, 0f);
            Ball(_knee[k], _steel, 0f, 0f, 0.015f, 0.125f, 0.13f, 0.13f);
            Tube(_knee[k], _steel, 0f, -0.21f, 0f, 0.105f, 0.32f, 0.11f);
            Tube(_knee[k], _dark, 0f, -Shin * 0.5f, 0f, 0.085f, Shin, 0.085f);
            Box(_knee[k], _steel, 0f, -Shin - 0.025f, 0.045f, 0.095f, 0.07f, 0.2f);
            Box(_knee[k], _steel, 0f, -Shin - 0.035f, 0.15f, 0.065f, 0.05f, 0.09f);
        }

        // Mandoble: la mano va en el origen y la hoja hacia +Y.
        _sword = Joint("Sword", _root, 0f, 0f, 0f);
        Tube(_sword, _dark, 0f, -0.02f, 0f, 0.035f, 0.26f, 0.035f);
        Ball(_sword, _red, 0f, -0.16f, 0f, 0.06f, 0.06f, 0.06f);
        Box(_sword, _steel, 0f, 0.12f, 0f, 0.3f, 0.035f, 0.045f);
        Box(_sword, _steel, 0f, 0.56f, 0f, 0.06f, 0.86f, 0.016f);
        Box(_sword, _dark, 0f, 0.42f, 0f, 0.014f, 0.54f, 0.019f);
        Box(_sword, _steel, 0f, 0.99f, 0f, 0.0425f, 0.0425f, 0.0155f, 0f, 0f, 45f);
    }

    // ------------------------------------------------------------------ postura

    /// <summary>Se pone firme en su peana (o la deja), al momento.</summary>
    public void SetDisplay(bool on)
    {
        Display = on;
        _move = _phase = _reach = 0f;
        _root.localPosition = Vector3.up * (on ? lift : 0f);
        Pose(0f);
    }

    void LateUpdate() => Pose(Time.deltaTime);

    void Pose(float dt)
    {
        if (_root == null) return;
        bool dead = _ai != null && _ai.Current == MonsterAI.State.Dead;
        float speed = _ai == null || dead || Display ? 0f : new Vector2(_ai.Velocity.x, _ai.Velocity.z).magnitude;
        _move = Mathf.MoveTowards(_move, Mathf.Clamp01(speed / 1.2f), dt * 5f);
        float run = Mathf.InverseLerp(2f, 4.5f, speed);
        _phase += speed * dt / Mathf.Lerp(1.3f, 2.1f, run) * Mathf.PI * 2f;   // una vuelta, dos pasos
        _reach = Mathf.MoveTowards(_reach, _ai != null && _ai.Hunting ? 1f : 0f, dt * 3f);
        if (_eyes != null) _eyes.SetColor("_EmissionColor", new Color(1f, 0.05f, 0.02f) * (dead || Display ? 0f : 2.2f));

        // Muerta: se desploma de frente.
        _fall = Mathf.MoveTowards(_fall, dead ? 1f : 0f, dt * 1.6f);
        _root.localRotation = Quaternion.Euler(86f * _fall * _fall, 0f, 0f);
        if (dead) _root.localPosition = Vector3.up * 0.12f * _fall;

        float swing = Mathf.Lerp(26f, 42f, run) * _move, bend = Mathf.Lerp(38f, 75f, run) * _move;
        for (int k = 0; k < 2; k++)
        {
            float a = _phase + k * Mathf.PI, fwd = Mathf.Sin(a);
            float lift01 = Mathf.Max(0f, Mathf.Cos(a));   // la pierna que va hacia delante, doblada
            _hip[k].localRotation = Quaternion.Euler(-fwd * swing - lift01 * bend * 0.35f, 0f, (k == 0 ? -1f : 1f) * (Display ? 5f : 2f));
            _knee[k].localRotation = Quaternion.Euler(lift01 * bend + 6f * _move, 0f, 0f);
        }
        _pelvis.localPosition = Vector3.up * (Hip - 0.035f * _move + 0.03f * _move * Mathf.Cos(_phase * 2f));
        _pelvis.localRotation = Quaternion.Euler(0f, Mathf.Sin(_phase) * 6f * _move, 0f);

        // Golpe: el mandoble sube con las dos manos y cae.
        float p = _ai != null && !dead ? _ai.AttackPhase : -1f;
        float up = p < 0f ? 0f : p < 1f ? Mathf.SmoothStep(0f, 1f, p) : 1f - Mathf.Clamp01((p - 1f) * 4f);
        float down = p < 1f ? 0f : Mathf.Clamp01((p - 1f) * 4f) * (1f - Mathf.Clamp01((p - 1.6f) / 0.4f));
        _chest.localRotation = Quaternion.Euler(Mathf.Lerp(2f, 13f, run) * _move - 12f * up + 24f * down, -Mathf.Sin(_phase) * 9f * _move, 0f);
        _head.localRotation = Quaternion.Euler(Display ? 7f : -Mathf.Lerp(0f, 10f, run) * _move, 0f, 0f);

        // Manos (en el espacio del cuerpo) y dirección de la hoja.
        Vector3 right, left, blade;
        if (Display)
        {
            right = new Vector3(0.012f, 1.06f, 0.25f);
            left = new Vector3(-0.012f, 1.13f, 0.245f);
            blade = Vector3.down;
        }
        else
        {
            float sw = Mathf.Sin(_phase) * _move;
            right = new Vector3(0.31f, 0.88f, 0.1f + 0.1f * sw);
            left = Vector3.Lerp(new Vector3(-0.3f, 0.88f, 0.08f - 0.14f * sw), new Vector3(-0.13f, 1.36f, 0.5f), _reach);   // cazando, la mano hacia ti
            blade = new Vector3(0.12f, -0.25f, 1f);
            var highR = new Vector3(0.06f, 1.86f, 0.08f);
            var lowR = new Vector3(0.05f, 1.0f, 0.46f);
            right = Vector3.Lerp(Vector3.Lerp(right, highR, up), lowR, down);
            blade = Vector3.Slerp(Vector3.Slerp(blade.normalized, new Vector3(0.1f, 0.55f, -0.85f).normalized, up), new Vector3(0f, -0.35f, 1f).normalized, down);
            left = Vector3.Lerp(left, right - blade.normalized * 0.09f, Mathf.Max(up, down));
        }
        Arm(0, left);
        Arm(1, right);
        _sword.localPosition = _root.InverseTransformPoint(_elbow[1].TransformPoint(0f, -Fore, 0f));
        _sword.localRotation = Quaternion.FromToRotation(Vector3.up, blade.normalized);
        if (Display) _sword.localRotation = Quaternion.Euler(180f, 0f, 0f);
    }

    /// <summary>Hombro y codo para que la mano llegue a 'hand' (en el espacio del cuerpo), con el codo hacia fuera y atrás.</summary>
    void Arm(int k, Vector3 hand)
    {
        var from = _shoulder[k].position;
        var to = _root.TransformPoint(hand) - from;
        float d = Mathf.Clamp(to.magnitude, 0.12f, Upper + Fore - 0.005f);
        var dir = to.normalized;
        var pole = _root.TransformDirection(new Vector3(k == 0 ? -0.8f : 0.8f, -0.35f, -0.6f));
        pole = Vector3.ProjectOnPlane(pole, dir).normalized;
        float cos = Mathf.Clamp((Upper * Upper + d * d - Fore * Fore) / (2f * Upper * d), -1f, 1f);
        var elbow = from + dir * (Upper * cos) + pole * (Upper * Mathf.Sqrt(1f - cos * cos));
        var end = from + dir * d;
        _shoulder[k].rotation = Quaternion.LookRotation(Vector3.Cross(_root.right, from - elbow), from - elbow);
        _elbow[k].rotation = Quaternion.LookRotation(Vector3.Cross(_root.right, elbow - end), elbow - end);
    }
}
