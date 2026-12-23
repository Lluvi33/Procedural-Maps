using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// TESTEO: salida de la mazmorra = el sitio donde empiezas (2026-12-22, petición: "que la salida sea el mismo sitio donde
/// empiezas"). Es un círculo que brilla en el suelo, sin collider (no estorba al aparecer ni a los monstruos).
/// - Entrar en él con el objeto del encargo en brazos: sales con él (lo hace <see cref="Expedition"/>).
/// - Dentro, sin mirar nada que se use con F: mantener F <see cref="holdTime"/> s sale. Si el objeto está en el círculo, cuenta.
///   Solo después de haberse alejado: al empezar apareces dentro (playtest 5: salió sin querer a los 4 s).
/// </summary>
public class ExpeditionExit : MonoBehaviour
{
    [Tooltip("Radio del círculo (m).")]
    public float radius = 1.8f;

    Expedition _exp;
    public float holdTime = 1.2f;
    float _held;
    bool _left;
    Interactor _interactor;
    PhysicsGrabber _grabber;
    GUIStyle _style;

    public static ExpeditionExit Create(Vector3 pos, float radius, Transform parent, Expedition exp)
    {
        var go = new GameObject("TEST_Exit");
        go.transform.position = pos;
        go.transform.SetParent(parent, true);
        var t = go.transform;
        // Anillo que brilla (borde) y disco tenue (dentro), a ras de suelo, sin colliders.
        Expedition.Part(t, PrimitiveType.Cylinder, new Vector3(0f, 0.012f, 0f), new Vector3(radius * 2f, 0.006f, radius * 2f), exp.glowMaterial);
        Expedition.Part(t, PrimitiveType.Cylinder, new Vector3(0f, 0.016f, 0f), new Vector3(radius * 2f - 0.25f, 0.006f, radius * 2f - 0.25f), exp.woodMaterial);
        var lightGo = new GameObject("Glow");
        lightGo.transform.SetParent(t, false);
        lightGo.transform.localPosition = new Vector3(0f, 0.6f, 0f);
        var l = lightGo.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = new Color(0.55f, 0.85f, 1f);
        l.intensity = 1.2f;
        l.range = radius + 1.5f;
        l.shadows = LightShadows.None;
        var e = go.AddComponent<ExpeditionExit>();
        e._exp = exp;
        e.radius = radius;
        return e;
    }

    /// <summary>¿Está dentro del círculo (en planta y a menos de 2 m de altura)?</summary>
    public bool Contains(Vector3 p, float margin = 0f)
    {
        var d = p - transform.position;
        if (Mathf.Abs(d.y) > 2f) return false;
        d.y = 0f;
        return d.magnitude <= radius + margin;
    }

    bool PlayerInside(out Transform player)
    {
        player = _exp != null ? _exp.Player : null;
        return player != null && Contains(player.position);
    }

    bool FFree()
    {
        var player = _exp.Player;
        if (_interactor == null && player != null) _interactor = player.GetComponentInChildren<Interactor>();
        if (_grabber == null && player != null) _grabber = player.GetComponentInChildren<PhysicsGrabber>();
        return (_interactor == null || _interactor.Current == null) && (_grabber == null || (_grabber.Held == null && _grabber.LookingAt == null));
    }

    void Update()
    {
        if (_exp == null || _exp.Ended || !FirstPersonController.InputLocked) return;
        var kb = Keyboard.current;
        bool inside = PlayerInside(out var player);
        if (player != null && !Contains(player.position, 2f)) _left = true;
        bool hold = kb != null && kb.fKey.isPressed && inside && _left && FFree();
        _held = hold ? _held + Time.deltaTime : 0f;
        if (_held < holdTime) return;
        _held = 0f;
        _exp.Leave();
    }

    void OnGUI()
    {
        if (_exp == null || _exp.Ended || !_left || !PlayerInside(out _)) return;
        var obj = _exp.Objective;
        if (obj != null && obj.IsCarried) return;   // con él en brazos se sale solo al entrar
        if (_style == null)
        {
            _style = new GUIStyle(GUI.skin.label) { fontSize = 16, alignment = TextAnchor.MiddleCenter };
            _style.normal.textColor = new Color(0.7f, 0.9f, 1f);
        }
        _style.fontSize = Ui.Font(15f);
        bool withIt = obj != null && Contains(obj.transform.position, 0.5f);
        string what = withIt ? $"con: {obj.displayName}" : obj != null ? $"SIN el objetivo ({obj.displayName})" : "";
        string text = _held > 0.05f ? $"Saliendo {what}… {Mathf.CeilToInt(100f * _held / holdTime)} %" : $"SALIDA · mantén [F] para salir {what} · bolsa {_exp.BagValue} oro";
        GUI.Label(new Rect(0f, Screen.height * 0.5f + 60f * Ui.S, Screen.width, 30f * Ui.S), text, _style);
    }
}
