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

    void Awake()
    {
        _builder = GetComponent<MapBuilder>();
        _placer = GetComponent<TorchPlacer>();
        _culling = GetComponent<MapCulling>();
        if (_builder.player != null) _playerHealth = _builder.player.GetComponent<Health>();
    }

    void OnEnable() => _builder.Generated += OnGenerated;
    void OnDisable() => _builder.Generated -= OnGenerated;

    /// <summary>Mapa nuevo = expedición nueva: el jugador revive (para pruebas).</summary>
    void OnGenerated(MapBuilder b)
    {
        if (_playerHealth != null && Application.isPlaying) _playerHealth.Revive();
    }

    void Update()
    {
        var kb = Keyboard.current;
        if (kb == null) return;
        if (kb.f5Key.wasPressedThisFrame) _builder.Generate(MapBuilder.NewSeed());
        if (kb.f6Key.wasPressedThisFrame) _builder.Generate(_builder.seed);
        if (kb.f1Key.wasPressedThisFrame) show = !show;
    }

    void OnGUI()
    {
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
            info += _playerHealth.IsDead ? "  ·  MUERTO (F5/F6 para revivir)" : $"  ·  vida {Mathf.CeilToInt(_playerHealth.Current)}/{Mathf.CeilToInt(_playerHealth.max)}";
        Shadowed(new Rect(10, 10, 1200, 22), info);
        Shadowed(new Rect(10, 30, 1200, 22), "Tab ver el mapa · F2 descubrirlo todo · F5 mapa nuevo · F6 repetir semilla · F1 ocultar · Esc soltar ratón");
        Shadowed(new Rect(10, 50, 1200, 22), "Antorcha: clic izq. alzar · Q lanzar · G soltar · R guardar/sacar   |   E coger / abrir puertas (mantener en manivelas)   |   Objetos: clic der. agarrar (+ clic izq. lanzar)");
    }

    void Shadowed(Rect r, string text)
    {
        var c = _style.normal.textColor;
        _style.normal.textColor = Color.black;
        GUI.Label(new Rect(r.x + 1, r.y + 1, r.width, r.height), text, _style);
        _style.normal.textColor = c;
        GUI.Label(r, text, _style);
    }
}
