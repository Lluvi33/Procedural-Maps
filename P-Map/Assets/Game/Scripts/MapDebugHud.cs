using ProcGen;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>Muestra semilla/hash del mapa, antorchas y culling. F5 = mapa nuevo, F6 = repetir la misma semilla, F1 = ocultar.</summary>
[RequireComponent(typeof(MapBuilder))]
public class MapDebugHud : MonoBehaviour
{
    public bool show = true;
    MapBuilder _builder;
    TorchPlacer _placer;
    MapCulling _culling;
    GUIStyle _style;

    Health _playerHealth;
    string _lastHit = "";
    float _lastHitTime = -99f;
    GUIStyle _big;

    /// <summary>Qué le hizo daño por última vez (para saber de qué ha muerto).</summary>
    static string Describe(DamageInfo d) =>
        (d.type switch
        {
            DamageType.Fire => "fuego",
            DamageType.Crush => "aplastado",
            DamageType.Explosion => "explosión",
            DamageType.Impact => "golpe de un objeto",
            DamageType.Fall => "caída",
            DamageType.Slash => "espadazo",
            DamageType.Magic => "hechizo",
            _ => "daño",
        }) + (d.source != null ? $" ({d.source.name})" : "");

    void OnDamaged(Health h, DamageInfo d)
    {
        _lastHit = Describe(d);
        _lastHitTime = Time.time;
    }

    void OnDied(Health h, DamageInfo d) => Debug.Log($"[Jugador] Muerto por {Describe(d)}: {d.amount:0.#} de daño en {d.point}.");

    void Awake()
    {
        _builder = GetComponent<MapBuilder>();
        _placer = GetComponent<TorchPlacer>();
        _culling = GetComponent<MapCulling>();
        if (_builder.player != null) _playerHealth = _builder.player.GetComponent<Health>();
    }

    void OnEnable()
    {
        _builder.Generated += OnGenerated;
        if (_playerHealth != null) { _playerHealth.Damaged += OnDamaged; _playerHealth.Died += OnDied; }
    }

    void OnDisable()
    {
        _builder.Generated -= OnGenerated;
        if (_playerHealth != null) { _playerHealth.Damaged -= OnDamaged; _playerHealth.Died -= OnDied; }
    }

    /// <summary>Levanta al jugador donde está, apagado y con la vida llena (pruebas).</summary>
    public void RevivePlayer()
    {
        if (_playerHealth == null) return;
        var f = _playerHealth.GetComponent<OnFire>();
        if (f != null) f.Extinguish();
        _playerHealth.Revive();
    }

    /// <summary>Mapa nuevo = expedición nueva: el jugador revive (para pruebas).</summary>
    void OnGenerated(MapBuilder b)
    {
        if (Application.isPlaying) RevivePlayer();
    }

    void Update()
    {
        var kb = Keyboard.current;
        if (kb == null) return;
        if (kb.f5Key.wasPressedThisFrame) _builder.Generate(MapBuilder.NewSeed());
        if (kb.f6Key.wasPressedThisFrame) _builder.Generate(_builder.seed);
        if (kb.f1Key.wasPressedThisFrame) show = !show;
        if (_playerHealth != null && _playerHealth.IsDead && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame)) RevivePlayer();
    }

    void OnGUI()
    {
        DeathMessage();
        if (!show) return;
        if (_style == null)
        {
            _style = new GUIStyle(GUI.skin.label) { fontSize = 14 };
            _style.normal.textColor = Color.white;
        }
        var l = _builder.CurrentLayout;
        string info = l == null ? "Sin mapa" :
            $"Semilla {l.seed}  ·  {l.modules.Count} módulos  ·  hash {_builder.CurrentHash:X8}" + (l.valid ? "" : "  ·  ¡NO VÁLIDO!");
        if (_placer != null && _placer.Torches.Count > 0)
        {
            int lit = 0;
            foreach (var t in _placer.Torches) if (t != null && t.IsLit) lit++;
            info += $"  ·  antorchas {lit}/{_placer.Torches.Count}";
        }
        if (_culling != null && _culling.isActiveAndEnabled && _culling.cullingEnabled) info += $"  ·  visibles {_culling.VisibleCount}";
        if (_playerHealth != null)
            info += _playerHealth.IsDead ? "  ·  MUERTO (Intro para levantarte)" : $"  ·  vida {Mathf.CeilToInt(_playerHealth.Current)}/{Mathf.CeilToInt(_playerHealth.max)}";
        Shadowed(new Rect(10, 10, 1200, 22), info);
        Shadowed(new Rect(10, 30, 1200, 22), "Tab ver el mapa · F2 descubrirlo todo · F5 mapa nuevo · F6 repetir semilla · F1 ocultar · Esc soltar ratón");
        Shadowed(new Rect(10, 50, 1200, 22), "Clic izq. espada · E hechizo (rueda / 1-9 elegir)   |   Antorcha: clic der. alzar (contra una pared: marcar) · Q lanzar · G soltar · R guardar   |   F usar / abrir · mantén F agarrar (+ clic izq. lanzar)");
    }

    /// <summary>Al morir, aviso grande en el centro con la causa (siempre, aunque el HUD esté oculto).</summary>
    void DeathMessage()
    {
        if (_playerHealth == null || !_playerHealth.IsDead) return;
        if (_style == null)
        {
            _style = new GUIStyle(GUI.skin.label) { fontSize = 14 };
            _style.normal.textColor = Color.white;
        }
        if (_big == null)
        {
            _big = new GUIStyle(GUI.skin.label) { fontSize = 30, alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            _big.normal.textColor = new Color(1f, 0.35f, 0.3f);
        }
        var r = new Rect(0, Screen.height * 0.4f, Screen.width, 44);
        Shadowed(r, "HAS MUERTO" + (_lastHit.Length > 0 ? $" — {_lastHit}" : ""), _big);
        r.y += 44;
        Shadowed(r, "Intro para levantarte aquí  ·  F6 empezar de nuevo  ·  F5 mapa nuevo", _big, 0.6f);
    }

    void Shadowed(Rect r, string text, GUIStyle style, float scale)
    {
        int size = style.fontSize;
        style.fontSize = Mathf.RoundToInt(size * scale);
        Shadowed(r, text, style);
        style.fontSize = size;
    }

    void Shadowed(Rect r, string text) => Shadowed(r, text, _style);

    void Shadowed(Rect r, string text, GUIStyle style)
    {
        var c = style.normal.textColor;
        style.normal.textColor = Color.black;
        GUI.Label(new Rect(r.x + 1, r.y + 1, r.width, r.height), text, style);
        style.normal.textColor = c;
        GUI.Label(r, text, style);
    }
}
