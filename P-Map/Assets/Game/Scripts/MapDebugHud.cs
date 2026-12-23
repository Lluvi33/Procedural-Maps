using ProcGen;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Muestra semilla/hash del mapa, antorchas y culling. F5 = mapa nuevo, F6 = repetir la misma semilla, F1 = ocultar,
/// F7 = ir a una sala cuyo suelo se hunde entero (busca un mapa que la tenga) con un barril de pólvora en medio, para probarlo.
/// </summary>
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

    float _safeUntil = -1f;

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
        if (kb.f7Key.wasPressedThisFrame) GoToFragileFloor();
        if (_playerHealth != null && _playerHealth.IsDead && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame))
        {
            RevivePlayer();
            _playerHealth.invulnerable = true;   // unos segundos para apartarse de lo que te ha matado
            _safeUntil = Time.time + 3f;
        }
        if (_safeUntil > 0f && Time.time >= _safeUntil) { _safeUntil = -1f; if (_playerHealth != null) _playerHealth.invulnerable = false; }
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
        var fragile = GetComponent<FragileFloorPlacer>();
        if (fragile != null && fragile.Floors.Count > 0)
        {
            int whole = 0;
            foreach (var f in fragile.Floors) if (f != null && !f.IsBroken) whole++;
            info += $"  ·  suelos frágiles {whole}/{fragile.Floors.Count}";
        }
        if (_playerHealth != null)
            info += _playerHealth.IsDead ? "  ·  MUERTO (Intro para levantarte)" : $"  ·  vida {Mathf.CeilToInt(_playerHealth.Current)}/{Mathf.CeilToInt(_playerHealth.max)}";
        Shadowed(new Rect(10, 10, 1200, 22), info);
        Shadowed(new Rect(10, 30, 1200, 22), "Tab ver el mapa · F2 descubrirlo todo · F3 viento · F4 marcar momento · F5 mapa nuevo · F6 repetir semilla · F7 ir a un suelo que se hunde · F8 pergaminos · F9 golem · F10 Cinder · F11 Sentinel... · F12 Brutus, Dozer, Boomer · C tumbarse · V sentidos de los monstruos · F1 ocultar · Esc soltar ratón");
        Shadowed(new Rect(10, 50, 1200, 22), "Mantén clic der. sacar pergamino o poción (rueda / 1-8 elegir) · con ello en la mano, clic izq. usarlo (el pergamino se quema: hace falta fuego)   |   Antorcha: mantén clic izq. pintar y quemar · R taparla · Q lanzar · G soltar · agachado se tapa sola   |   F usar / abrir · mantén F agarrar (+ clic izq. lanzar)   |   I bolsa");
    }

    /// <summary>
    /// Pruebas: lleva al jugador al borde de una sala cuyo suelo se hunde entero, con un barril de pólvora en medio
    /// (acércale la antorcha y corre al borde o a una puerta). Si el mapa no tiene ninguna sin romper, busca una semilla que
    /// la tenga (solo con datos) y la monta. Cada vez que se pulsa sin romperlo, pasa al siguiente suelo frágil del mapa.
    /// </summary>
    void GoToFragileFloor()
    {
        var placer = GetComponent<FragileFloorPlacer>();
        var player = _builder.player;
        if (placer == null || player == null) return;
        var target = NextFragile(placer);
        if (target == null && _builder.moduleSet != null)
        {
            var shapes = LayoutGenerator.BuildShapes(_builder.moduleSet, _builder.settings.corridorTag);
            for (int i = 0; i < 400 && target == null; i++)
            {
                int s = MapBuilder.NewSeed();
                var l = LayoutGenerator.Generate(shapes, _builder.settings, s, _builder.moduleSet.version, false);
                if (!FragileFloorPlacer.Planned(l, placer.chance).Exists(k => l.links[k].fragile)) continue;
                _builder.Generate(s);
                target = NextFragile(placer);
            }
        }
        if (target == null) { Debug.Log("[Suelo frágil] No he encontrado ningún mapa con suelo frágil (¿el mapa tiene un solo piso?)."); return; }
        _lastFragile = target;

        var host = target.transform.parent;
        var r = target.Rects[0];
        var center = target.transform.TransformPoint(new Vector3(r.center.x, 0f, r.center.y));
        if (StandBeside(target, out var stand))
        {
            var fpc = player.GetComponent<FirstPersonController>();
            if (fpc != null) fpc.Teleport(stand + Vector3.up * 0.05f);
            else player.position = stand + Vector3.up * 0.05f;
            var look = center - stand;
            look.y = 0f;
            player.rotation = Quaternion.LookRotation(look.normalized, Vector3.up);
        }

        // El barril de prueba, en medio de la losa.
        var props = GetComponent<PropPlacer>();
        var entry = props != null ? props.entries.Find(e => e.prefab != null && e.prefab.GetComponent<PowderBarrel>() != null) : null;
        if (entry != null) Instantiate(entry.prefab, center + Vector3.up * 0.02f, Quaternion.identity, host);
        Debug.Log($"[Suelo frágil] Semilla {_builder.seed}: estás junto al suelo frágil de {(host != null ? host.name : "?")} ({target.Area:0} m²). " +
                  "Prende el barril con la antorcha y corre al borde o a una puerta.");
    }

    FragileFloor _lastFragile;

    /// <summary>El suelo frágil sin romper más grande; si ya se está en él, el siguiente. Null si no hay ninguno grande.</summary>
    FragileFloor NextFragile(FragileFloorPlacer placer)
    {
        var list = placer.Floors.FindAll(f => f != null && !f.IsBroken);
        list.Sort((a, b) => a.Area != b.Area ? b.Area.CompareTo(a.Area) : a.Id.CompareTo(b.Id));
        int last = list.IndexOf(_lastFragile);
        if (last >= 0) return list[(last + 1) % list.Count];
        return list.Count > 0 && list[0].Area > 10f ? list[0] : null;
    }

    /// <summary>Un sitio de suelo firme de su sala (no la losa) pegado a ella, donde quepa el jugador: cuanto más lejos del borde, mejor.</summary>
    static bool StandBeside(FragileFloor f, out Vector3 stand)
    {
        var host = f.transform.parent;
        var r = f.Rects[0];
        foreach (float off in new[] { 1.5f, 1f, 0.6f, 0.3f, 0.2f })
            foreach (float t in new[] { 0.5f, 0.25f, 0.75f, 0.05f, 0.95f })
                for (int side = 0; side < 4; side++)
                {
                    float x = side == 0 ? r.xMin - off : side == 1 ? r.xMax + off : Mathf.Lerp(r.xMin, r.xMax, t);
                    float z = side == 2 ? r.yMin - off : side == 3 ? r.yMax + off : Mathf.Lerp(r.yMin, r.yMax, t);
                    var p = f.transform.TransformPoint(new Vector3(x, 1f, z));
                    if (!Physics.Raycast(p, Vector3.down, out var hit, 2f, ~0, QueryTriggerInteraction.Ignore)) continue;
                    if (host != null && !hit.collider.transform.IsChildOf(host)) continue;
                    if (hit.collider.transform.IsChildOf(f.transform) || Mathf.Abs(hit.point.y - f.transform.position.y) > 0.05f) continue;
                    if (Physics.CheckCapsule(hit.point + Vector3.up * 0.45f, hit.point + Vector3.up * 1.7f, 0.27f, ~0, QueryTriggerInteraction.Ignore)) continue;
                    stand = hit.point;
                    return true;
                }
        stand = default;
        return false;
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
