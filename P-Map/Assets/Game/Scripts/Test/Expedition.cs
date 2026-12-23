using System.Collections.Generic;
using ProcGen;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;

/// <summary>
/// TESTEO (2026-12-16; 2026-12-22 rehecho como base de la mazmorra, petición: "entrar a por un objeto que aparezca random,
/// lotear objetos con bendiciones o maldiciones y pergaminos y añadirlos al inventario; el objeto final no va al
/// inventario, es más grande, se lleva a mano y te hace ir más lento; el objetivo es salir de la dungeon con o sin el
/// objeto"). La versión de verdad (encargos, economía, gremio) es de la lógica de juego (Jordi). Va en el MapBuilder;
/// solo actúa en Play.
///
/// Bucle:
///  1. Entrar: cada mapa generado es una expedición nueva (F5/F6 también: la anterior cuenta como abandonada).
///  2. Lootear: lo que se coge con F (<see cref="LootItem"/>, benditos y malditos) va a la bolsa (<see cref="Inventory"/>)
///     con su valor; los pergaminos (<see cref="SpellPickup"/>) a la barra. La poción cura 30.
///  3. Objetivo: un objeto grande al azar (<see cref="QuestItem"/>) en una sala lejana; se lleva agarrado (mantén F) y frena.
///  4. Salir (<see cref="ExpeditionExit"/>: el círculo donde empiezas): entrar en él con el objeto en brazos, o dentro
///     mantener F. Con el objeto (en brazos o dejado en el círculo) = encargo completado: bolsa + recompensa.
///     Sin él = retirada: te quedas la bolsa. Si mueres, Intro te levanta ahí mismo (solo en las pruebas).
///  5. Volver a entrar: en el resumen, Intro genera otro mapa. El oro total se conserva mientras dure el Play.
/// </summary>
[RequireComponent(typeof(MapBuilder))]
public class Expedition : MonoBehaviour, IGeneratedOrder
{
    /// <summary>Tras los objetos (60) y antes de los monstruos (70): se aparta de lo ya puesto.</summary>
    public int GeneratedOrder => 65;

    public static Expedition Instance { get; private set; }

    [Header("Valores (oro)")]
    public int questReward = 200;
    [Tooltip("Valor por itemId. Lo que no esté vale 'defaultValue'.")]
    public List<ItemValue> values = new List<ItemValue>
    {
        new ItemValue { itemId = "gold", value = 10 },
        new ItemValue { itemId = "gem", value = 25 },
        new ItemValue { itemId = "potion", value = 15 },
        new ItemValue { itemId = "crown", value = 60 },
        new ItemValue { itemId = "sword", value = 40 },
        new ItemValue { itemId = "staff", value = 50 },
    };
    public int defaultValue = 10;
    [Tooltip("Vida que cura una poción (2026-12-23: va a la barra de acción, PotionSpell; antes se bebía sola al cogerla).")]
    public float potionHeal = 30f;

    [Header("Salida (donde empiezas)")]
    [Tooltip("Radio mínimo del círculo de salida; crece para abarcar todos los puntos de aparición.")]
    public float exitRadius = 1.8f;

    [Header("Objeto del encargo")]
    [Tooltip("La sala del objeto se sortea entre las que están a al menos esta parte de la distancia (en salas) de la más lejana.")]
    [Range(0f, 1f)] public float minFarShare = 0.6f;

    [Header("Materiales (los pone el setup)")]
    public Material goldMaterial;
    public Material woodMaterial;
    public Material ironMaterial;
    public Material glowMaterial;

    [System.Serializable]
    public struct ItemValue { public string itemId; public int value; }

    // ---- estado
    public int Run { get; private set; }
    public int GuildGold { get; private set; }
    public bool QuestDone { get; private set; }
    public bool Ended { get; private set; }
    // 2026-12-16: si el jugador tiene bolsa (Inventory), es esta: con capacidad, peso, objetos que se sueltan y lo maldito vale más.
    Inventory Bag => _builder != null && _builder.player != null ? _builder.player.GetComponent<Inventory>() : null;
    public int BagValue { get { var inv = Bag; if (inv != null) return inv.Value; int v = 0; foreach (var b in _bag) v += b.value; return v; } }
    public int BagCount => Bag != null ? Bag.Items.Count : _bag.Count;
    void ClearBag() { _bag.Clear(); var inv = Bag; if (inv != null) inv.Clear(); }
    public float RunTime => Time.time - _runStart;
    /// <summary>El objeto del encargo de este mapa (null si no se pudo colocar).</summary>
    public QuestItem Objective { get; private set; }
    public ExpeditionExit Exit { get; private set; }
    public Transform Player => _builder != null ? _builder.player : null;
    int _objectiveFloor;

    readonly List<(string name, int value)> _bag = new List<(string, int)>();
    MapBuilder _builder;
    Health _playerHealth;
    float _runStart;
    int _runLooted, _runDeaths;
    /// <summary>Muertes en esta expedición.</summary>
    public int Deaths => _runDeaths;
    string _summary;
    GUIStyle _hud, _big;

    void OnEnable()
    {
        Instance = this;
        _builder = GetComponent<MapBuilder>();
        _builder.Generated += OnGenerated;
        LootItem.PickedUp += OnPickedUp;
    }

    void OnDisable()
    {
        if (Instance == this) Instance = null;
        if (_builder != null) _builder.Generated -= OnGenerated;
        LootItem.PickedUp -= OnPickedUp;
        if (_playerHealth != null) _playerHealth.Died -= OnPlayerDied;
    }

    // ------------------------------------------------------------------ expedición

    void OnGenerated(MapBuilder b)
    {
        if (Run > 0 && !Ended) PlaytestLog.Write("BUCLE", $"Expedición {Run} abandonada (mapa nuevo con F5/F6): se pierde la bolsa ({BagValue} oro).");
        Run++;
        ClearBag();
        QuestDone = false;
        Ended = false;
        _summary = null;
        _runStart = Time.time;
        _runLooted = 0;
        _runDeaths = 0;
        HookPlayer();
        if (_playerHealth != null) _playerHealth.invulnerable = false;
        PlaceObjects(b);
        PlaytestLog.Write("BUCLE", $"Entra en la expedición {Run} (semilla {b.seed}, {b.Instances.Count} módulos). Gremio: {GuildGold} oro. " +
                                   $"Objetivo: {(Objective != null ? Objective.displayName : "-")} en el módulo {(Objective != null ? b.ModuleIndexAt(Objective.transform.position).ToString() : "-")}, " +
                                   $"a {(Objective != null && b.player != null ? Vector3.Distance(Objective.transform.position, b.player.position).ToString("0") : "?")} m en línea recta.");
    }

    void HookPlayer()
    {
        var h = _builder.player != null ? _builder.player.GetComponent<Health>() : null;
        if (h == _playerHealth) return;
        if (_playerHealth != null) _playerHealth.Died -= OnPlayerDied;
        _playerHealth = h;
        if (_playerHealth != null) _playerHealth.Died += OnPlayerDied;
    }

    int ValueOf(string id)
    {
        foreach (var v in values) if (v.itemId == id) return v.value;
        return defaultValue;
    }

    void OnPickedUp(LootItem item, Interactor who)
    {
        if (Ended) return;
        var inv = who != null ? who.GetComponentInParent<Inventory>() : null;
        if (inv != null && inv.TakePotion(item)) return;   // a la barra de acción: se bebe, no se vende
        int v = Mathf.RoundToInt(ValueOf(item.itemId) * item.ValueMultiplier);
        if (inv != null) inv.Add(item, v); else _bag.Add((item.displayName, v));
        _runLooted += v;
        PlaytestLog.Write("BUCLE", $"Botín: {item.displayName} (+{v}) en el módulo {_builder.ModuleIndexAt(item.transform.position)}. Bolsa: {BagValue} oro, {BagCount} objetos.");
    }

    /// <summary>¿El objeto sale con el jugador? En brazos, o dejado junto a la salida.</summary>
    bool ObjectiveOut()
    {
        if (Objective == null) return false;
        if (Objective.IsCarried) return true;
        return Exit != null && Exit.Contains(Objective.transform.position, 0.5f);
    }

    /// <summary>La salida: termina la expedición. Con el objeto, encargo completado; sin él, retirada con la bolsa.</summary>
    public void Leave()
    {
        if (Ended) return;
        QuestDone = ObjectiveOut();
        string objName = Objective != null ? Objective.displayName : "objeto";
        if (QuestDone && Objective != null) { Destroy(Objective.gameObject); Objective = null; }
        int carried = BagValue;
        int reward = QuestDone ? questReward : 0;
        int total = carried + reward;
        GuildGold += total;
        PlaytestLog.Write("BUCLE", $"Sale de la expedición {Run} a los {RunTime:0} s {(QuestDone ? "CON" : "SIN")} el objetivo: bolsa {carried} ({BagCount} objetos) + encargo {reward} = {total}. Total: {GuildGold}.");
        End((QuestDone ? $"ENCARGO COMPLETADO\n\nHas sacado: {objName} (+{questReward})" : $"RETIRADA\n\nTe dejas: {objName} (sin recompensa del encargo)") +
            $"\nBotín de la bolsa: {carried} oro ({BagCount} objetos)\n\nTotal: {total} oro   ·   Acumulado: {GuildGold} oro\nTiempo: {RunTime:0} s");
    }

    void OnPlayerDied(Health h, DamageInfo d)
    {
        if (Ended) return;
        _runDeaths++;
        // En las pruebas la expedición sigue: Intro te levanta donde has caído (MapDebugHud), con la bolsa. En el juego de verdad se
        // perdería (petición del 2026-12-22: "Intro no revive en el sitio"; antes generaba otro mapa).
        string cause = d.source != null ? $"{d.type} de {d.source.name}" : d.type.ToString();
        PlaytestLog.Write("BUCLE", $"Muere en la expedición {Run} a los {RunTime:0} s ({cause}), {_runDeaths}.ª vez. Lleva {BagValue} oro en la bolsa.");
    }

    void End(string summary)
    {
        Ended = true;
        _summary = summary + "\n\n[Intro] Volver a entrar (mapa nuevo)";
        if (_playerHealth != null) _playerHealth.invulnerable = true;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    void Update()
    {
        // Entrar en el círculo de salida con el objeto en brazos = salir con él (con él en brazos la F es para sujetarlo).
        if (!Ended && Exit != null && Objective != null && Objective.IsCarried && Exit.Contains(Objective.Carrier.transform.position))
            Leave();
        var kb = Keyboard.current;
        if (!Ended || kb == null) return;
        if (!kb.enterKey.wasPressedThisFrame && !kb.numpadEnterKey.wasPressedThisFrame) return;
        if (_playerHealth != null && _playerHealth.IsDead) _playerHealth.Revive();
        if (_playerHealth != null) _playerHealth.invulnerable = false;
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
        _builder.Generate(MapBuilder.NewSeed());
    }

    // ------------------------------------------------------------------ colocar salida y objetivo

    /// <summary>El objeto está en su altar de la sala del tesoro.</summary>
    public bool InTreasureRoom { get; private set; }

    void PlaceObjects(MapBuilder b)
    {
        Objective = null;
        Exit = null;
        var layout = b.CurrentLayout;
        if (layout == null || b.Instances.Count == 0) return;
        var rng = new PcgRandom(PcgRandom.Mix(layout.seed, 9500 + layout.attempt));
        Physics.SyncTransforms();   // el mapa recién montado: que los rayos vean las paredes donde están
        var taken = new List<Vector3>();
        for (int i = 0; i < 4; i++) { var sp = b.GetSpawnPoint(i); if (sp != null) taken.Add(sp.position); }

        // Salida: el sitio donde empiezas (2026-12-22): círculo en el suelo que abarca los puntos de aparición.
        if (taken.Count > 0)
        {
            var c = Vector3.zero;
            foreach (var t in taken) c += t;
            c /= taken.Count;
            float r = exitRadius;
            foreach (var t in taken) r = Mathf.Max(r, Vector3.Distance(Flat(t), Flat(c)) + 0.8f);
            if (NavMesh.SamplePosition(c, out var floor, 2f, NavMesh.AllAreas)) c.y = floor.position.y;
            Exit = ExpeditionExit.Create(c, r, b.MapRoot, this);
        }
        else PlaytestLog.Write("AVISO", "No hay punto de aparición para la salida.");

        // Objetivo: sala de un piso al azar entre las lejanas (por saltos de módulo desde la inicial).
        int n = layout.modules.Count;
        var adj = new List<int>[n];
        for (int i = 0; i < n; i++) adj[i] = new List<int>();
        foreach (var l in layout.links) { adj[l.moduleA].Add(l.moduleB); adj[l.moduleB].Add(l.moduleA); }
        var hops = new int[n];
        for (int i = 0; i < n; i++) hops[i] = -1;
        var q = new Queue<int>();
        hops[0] = 0;
        q.Enqueue(0);
        while (q.Count > 0) { int a = q.Dequeue(); foreach (int c in adj[a]) if (hops[c] < 0) { hops[c] = hops[a] + 1; q.Enqueue(c); } }
        var rooms = new List<int>();
        int maxHops = 0, deepest = layout.MaxDepth();
        for (int m = 1; m < n; m++)
        {
            var s = b.Shapes[layout.modules[m].def];
            if (!s.def.HasTag("Room") || s.Floors != 1 || hops[m] < 0 || layout.Depth(m) != deepest) continue;   // siempre abajo del todo
            rooms.Add(m);
            maxHops = Mathf.Max(maxHops, hops[m]);
        }
        var far = new List<int>();
        foreach (int m in rooms) if (hops[m] >= Mathf.Max(1, Mathf.CeilToInt(maxHops * minFarShare))) far.Add(m);   // en orden de módulo: determinista
        if (far.Count == 0) { PlaytestLog.Write("AVISO", "No hay sala para el objeto del encargo."); return; }
        int room = far[rng.Range(far.Count)];
        // En la sala del tesoro, encima del altar (2026-12-23). Sin ella (mapas muy pequeños), como antes: en el suelo de una sala lejana.
        var treasure = b.GetComponent<TreasureRoom>();
        InTreasureRoom = treasure != null && treasure.Room >= 0;
        if (InTreasureRoom)
        {
            Objective = QuestItem.Create(treasure.AltarTop, treasure.Facing, b.MapRoot, this, rng);
            _objectiveFloor = layout.Depth(treasure.Room);
            return;
        }
        var inst = b.Instances[room];
        var bounds = WallSpots.LocalBounds(b.Shapes[layout.modules[room].def]);
        // Un sitio libre de la sala, no pegado a las puertas (así no tapa el paso); si no, el centro.
        var doors = new List<Vector3>();
        foreach (var c in inst.GetConnectors()) doors.Add(c.transform.position);
        Vector3 spot = inst.transform.TransformPoint(bounds.center);
        for (int tries = 0; tries < 40; tries++)
        {
            float hx = Mathf.Max(0f, bounds.extents.x - 1.2f), hz = Mathf.Max(0f, bounds.extents.z - 1.2f);
            var local = bounds.center + new Vector3((rng.Range(2001) / 1000f - 1f) * hx, 0f, (rng.Range(2001) / 1000f - 1f) * hz);
            var p = inst.transform.TransformPoint(local);
            if (!NavMesh.SamplePosition(p, out var nav, 1.5f, NavMesh.AllAreas) || Vector3.Distance(Flat(nav.position), Flat(p)) > 0.5f) continue;
            bool ok = true;
            foreach (var d in doors) if (Vector3.Distance(Flat(d), Flat(nav.position)) < 2.5f) { ok = false; break; }
            if (!ok || Physics.CheckBox(nav.position + Vector3.up * 0.6f, new Vector3(0.45f, 0.5f, 0.45f), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore)) continue;
            spot = nav.position;
            break;
        }
        if (NavMesh.SamplePosition(spot, out var hit, 4f, NavMesh.AllAreas)) spot = hit.position;
        Objective = QuestItem.Create(spot + Vector3.up * 0.05f, Quaternion.Euler(0f, rng.Range(360), 0f), b.MapRoot, this, rng);
        _objectiveFloor = layout.Depth(room);
    }

    static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

    // ------------------------------------------------------------------ HUD

    void OnGUI()
    {
        if (_hud == null)
        {
            _hud = new GUIStyle(GUI.skin.label) { fontSize = 14, alignment = TextAnchor.UpperRight };
            _hud.normal.textColor = new Color(1f, 0.88f, 0.55f);
            _big = new GUIStyle(GUI.skin.box) { fontSize = 20, alignment = TextAnchor.MiddleCenter, wordWrap = true };
            _big.normal.textColor = Color.white;
        }
        float s = Ui.S;
        _hud.fontSize = Ui.Font(13f);
        _big.fontSize = Ui.Font(18f);
        string where = Objective == null ? (QuestDone ? "sacado" : "-")
            : Objective.IsCarried ? "¡en brazos! llévalo a la salida (vas más lento, pero puedes correr)"
            : Exit != null && Exit.Contains(Objective.transform.position, 0.5f) ? "en la salida: mantén [F] para salir con él"
            : $"{(InTreasureRoom ? "en el altar de la sala del tesoro, la más grande" : "en una sala lejana")} {(_objectiveFloor > 0 ? $"(piso {_objectiveFloor}, el más bajo)" : "")}; la salida es donde empezaste, arriba";
        string text = $"Expedición {Run}  ·  {RunTime:0} s\nObjetivo: {(Objective != null ? Objective.displayName : "-")} — {where}\nAcumulado: {GuildGold} oro";
        var r = new Rect(Screen.width - 620f * s, 74f, 608f * s, 80f * s);
        var old = _hud.normal.textColor;
        _hud.normal.textColor = Color.black;
        GUI.Label(new Rect(r.x + 1, r.y + 1, r.width, r.height), text, _hud);
        _hud.normal.textColor = old;
        GUI.Label(r, text, _hud);
        if (_summary != null)
        {
            var box = new Rect(Screen.width * 0.5f - 270f * s, Screen.height * 0.5f - 165f * s, 540f * s, 330f * s);
            GUI.color = new Color(0f, 0f, 0f, 0.85f);
            GUI.DrawTexture(box, Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.Label(box, _summary, _big);
        }
    }

    // ------------------------------------------------------------------ piezas

    /// <summary>Pieza de primitiva sin collider (o con BoxCollider fijo si 'collider').</summary>
    public static GameObject Part(Transform parent, PrimitiveType type, Vector3 pos, Vector3 scale, Material mat, bool collider = false, Vector3 euler = default)
    {
        var go = GameObject.CreatePrimitive(type);
        var c = go.GetComponent<Collider>();
        if (!collider) Destroy(c);
        else if (type != PrimitiveType.Cube) { Destroy(c); go.AddComponent<BoxCollider>(); }
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localScale = scale;
        go.transform.localRotation = Quaternion.Euler(euler);
        if (mat != null) go.GetComponent<MeshRenderer>().sharedMaterial = mat;
        return go;
    }
}
