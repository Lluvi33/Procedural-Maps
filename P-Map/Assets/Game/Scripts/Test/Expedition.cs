using System.Collections.Generic;
using ProcGen;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;

/// <summary>
/// TESTEO (2026-12-16, petición: "el sistema de entrar, lootear, salir, entregar, volver a entrar; SUPER simple, mínimo
/// código, solo testeo"). La versión de verdad (encargos, economía, gremio) es de la lógica de juego (Jordi): esto solo
/// sirve para probar el mapa con un objetivo. Va en el MapBuilder; solo actúa en Play.
///
/// Bucle:
///  1. Entrar: cada mapa generado es una expedición nueva (F5/F6 también: la anterior cuenta como abandonada).
///  2. Lootear: lo que se coge con F (<see cref="LootItem"/>) va a la bolsa con su valor. La poción cura 30 si te falta vida.
///  3. Encargo: un cáliz pesado (<see cref="QuestItem"/>) en la sala más lejana; se lleva agarrado (mantén F).
///  4. Entregar: el cofre del gremio (<see cref="GuildChest"/>) de la sala inicial asegura la bolsa. Con el cáliz al lado,
///     encargo completado.
///  5. Salir: la salida (<see cref="ExpeditionExit"/>, F dos veces) termina la expedición; lo que llevas encima también
///     cuenta. Si mueres, pierdes la bolsa (lo asegurado se queda).
///  6. Volver a entrar: en el resumen, Intro genera otro mapa. El oro del gremio se conserva mientras dure el Play.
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
    [Tooltip("Vida que cura la poción al cogerla (si te falta; si no, va a la bolsa).")]
    public float potionHeal = 30f;

    [Header("Cáliz del encargo")]
    public float chaliceMass = 14f;
    [Tooltip("Distancia al cofre (o a la salida) a la que cuenta como entregado.")]
    public float deliverRadius = 3.5f;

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
    public int Secured { get; private set; }
    public bool QuestDone { get; private set; }
    public bool Ended { get; private set; }
    // 2026-12-16: si el jugador tiene bolsa (Inventory), es esta: con capacidad, peso, objetos que se sueltan y lo maldito vale más.
    Inventory Bag => _builder != null && _builder.player != null ? _builder.player.GetComponent<Inventory>() : null;
    public int BagValue { get { var inv = Bag; if (inv != null) return inv.Value; int v = 0; foreach (var b in _bag) v += b.value; return v; } }
    public int BagCount => Bag != null ? Bag.Items.Count : _bag.Count;
    void ClearBag() { _bag.Clear(); var inv = Bag; if (inv != null) inv.Clear(); }
    public float RunTime => Time.time - _runStart;
    public QuestItem Chalice { get; private set; }
    public GuildChest Chest { get; private set; }
    public ExpeditionExit Exit { get; private set; }

    readonly List<(string name, int value)> _bag = new List<(string, int)>();
    MapBuilder _builder;
    Health _playerHealth;
    float _runStart;
    int _runLooted, _runDeaths;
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
        Secured = 0;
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
                                   $"Cáliz en el módulo {(Chalice != null ? b.ModuleIndexAt(Chalice.transform.position).ToString() : "-")}, " +
                                   $"a {(Chalice != null && b.player != null ? Vector3.Distance(Chalice.transform.position, b.player.position).ToString("0") : "?")} m en línea recta.");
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
        var h = who != null ? who.GetComponentInParent<Health>() : null;
        if (item.itemId == "potion" && h != null && h.Current < h.max - 1f)
        {
            float before = h.Current;
            h.Heal(potionHeal);
            PlaytestLog.Write("BUCLE", $"Poción bebida: vida {before:0} → {h.Current:0}.");
            return;
        }
        int v = Mathf.RoundToInt(ValueOf(item.itemId) * item.ValueMultiplier);
        var inv = who != null ? who.GetComponentInParent<Inventory>() : null;
        if (inv != null) inv.Add(item, v); else _bag.Add((item.displayName, v));
        _runLooted += v;
        PlaytestLog.Write("BUCLE", $"Botín: {item.displayName} (+{v}) en el módulo {_builder.ModuleIndexAt(item.transform.position)}. Bolsa: {BagValue} oro, {BagCount} objetos.");
    }

    /// <summary>El cofre del gremio: asegura la bolsa y, con el cáliz al lado, completa el encargo.</summary>
    public void Deliver()
    {
        if (Ended) return;
        int v = BagValue;
        if (v > 0)
        {
            Secured += v;
            PlaytestLog.Write("BUCLE", $"Entrega en el cofre: {BagCount} objetos, {v} oro. Asegurado en esta expedición: {Secured}.");
            ClearBag();
        }
        CheckChalice(Chest != null ? Chest.transform.position : transform.position);
    }

    void CheckChalice(Vector3 at)
    {
        if (QuestDone || Chalice == null) return;
        if (Vector3.Distance(Chalice.transform.position, at) > deliverRadius) return;
        QuestDone = true;
        PlaytestLog.Write("BUCLE", $"¡Encargo completado! Cáliz entregado a los {RunTime:0} s.");
        Destroy(Chalice.gameObject);
        Chalice = null;
    }

    /// <summary>La salida: termina la expedición con éxito.</summary>
    public void Leave()
    {
        if (Ended) return;
        if (Exit != null) CheckChalice(Exit.transform.position);
        if (Chest != null) CheckChalice(Chest.transform.position);
        int carried = BagValue;
        int total = Secured + carried + (QuestDone ? questReward : 0);
        GuildGold += total;
        PlaytestLog.Write("BUCLE", $"Sale de la expedición {Run} a los {RunTime:0} s: asegurado {Secured} + encima {carried} + encargo {(QuestDone ? questReward : 0)} = {total}. Gremio: {GuildGold}.");
        End($"EXPEDICIÓN {Run} COMPLETADA\n\nAsegurado en el cofre: {Secured}\nLo que llevabas encima: {carried}\n" +
            $"Encargo (cáliz): {(QuestDone ? "+" + questReward : "no entregado")}\n\nTotal: {total} oro   ·   Gremio: {GuildGold} oro\nTiempo: {RunTime:0} s");
    }

    void OnPlayerDied(Health h, DamageInfo d)
    {
        if (Ended) return;
        _runDeaths++;
        int lost = BagValue;
        int total = Secured + (QuestDone ? questReward : 0);
        GuildGold += total;
        string cause = d.source != null ? $"{d.type} de {d.source.name}" : d.type.ToString();
        PlaytestLog.Write("BUCLE", $"Muere en la expedición {Run} a los {RunTime:0} s ({cause}). Pierde la bolsa: {lost} oro. Se queda lo asegurado: {total}. Gremio: {GuildGold}.");
        ClearBag();
        End($"HAS MUERTO ({cause})\n\nBolsa perdida: {lost} oro\nAsegurado: {Secured}   ·   Encargo: {(QuestDone ? "+" + questReward : "no")}\n\nGremio: {GuildGold} oro\nTiempo: {RunTime:0} s");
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
        var kb = Keyboard.current;
        if (!Ended || kb == null) return;
        if (!kb.enterKey.wasPressedThisFrame && !kb.numpadEnterKey.wasPressedThisFrame) return;
        if (_playerHealth != null && _playerHealth.IsDead) _playerHealth.Revive();
        if (_playerHealth != null) _playerHealth.invulnerable = false;
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
        _builder.Generate(MapBuilder.NewSeed());
    }

    // ------------------------------------------------------------------ colocar cofre, salida y cáliz

    void PlaceObjects(MapBuilder b)
    {
        var layout = b.CurrentLayout;
        if (layout == null || b.Instances.Count == 0) return;
        var rng = new PcgRandom(PcgRandom.Mix(layout.seed, 9500 + layout.attempt));
        var start = b.Instances[0];
        var startShape = b.Shapes[layout.modules[0].def];
        Physics.SyncTransforms();   // el mapa recién montado: que los rayos vean las paredes donde están
        var taken = new List<Vector3>();
        for (int i = 0; i < 4; i++) { var sp = b.GetSpawnPoint(i); if (sp != null) taken.Add(sp.position); }

        // Cajas (centro y medio tamaño, en local: +Z hacia la sala) que tienen que quedar libres de paredes y objetos.
        if (FindWallSpot(b, start, startShape, rng, taken, new Vector3(0f, 0.55f, 0f), new Vector3(0.65f, 0.45f, 0.4f), out var pos, out var rot))
        {
            Chest = GuildChest.Create(pos, rot, b.MapRoot, this);
            taken.Add(pos);
        }
        else PlaytestLog.Write("AVISO", "No cabe el cofre del gremio en la sala inicial.");
        if (FindWallSpot(b, start, startShape, rng, taken, new Vector3(0f, 1.35f, -0.3f), new Vector3(0.9f, 1.2f, 0.18f), out pos, out rot))
            Exit = ExpeditionExit.Create(pos, rot, b.MapRoot, this);
        else PlaytestLog.Write("AVISO", "No cabe la salida en la sala inicial.");

        // Cáliz: en la sala de un piso más lejana (por saltos de módulo).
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
        int best = -1;
        for (int m = 1; m < n; m++)
        {
            var s = b.Shapes[layout.modules[m].def];
            if (!s.def.HasTag("Room") || s.Floors != 1 || hops[m] < 0) continue;
            if (best < 0 || hops[m] > hops[best]) best = m;
        }
        if (best < 0) return;
        var center = b.Instances[best].transform.TransformPoint(WallSpots.LocalBounds(b.Shapes[layout.modules[best].def]).center);
        if (NavMesh.SamplePosition(center, out var hit, 4f, NavMesh.AllAreas))
            Chalice = QuestItem.Create(hit.position + Vector3.up * 0.05f, b.MapRoot, this);
    }

    bool FindWallSpot(MapBuilder b, Module inst, ModuleShape shape, PcgRandom rng, List<Vector3> taken, Vector3 boxCenter, Vector3 boxHalf,
                      out Vector3 pos, out Quaternion rot)
    {
        var doors = new List<Vector3>();
        foreach (var c in inst.GetConnectors()) doors.Add(c.transform.position);
        for (int tries = 0; tries < 80; tries++)
        {
            if (!WallSpots.Find(inst, shape, rng, 0.55f, out pos, out rot, out _)) continue;
            // Altura: la del suelo andable (2026-12-16, playtest: "se quedaba a media pared").
            if (!NavMesh.SamplePosition(pos, out var nav, 1.5f, NavMesh.AllAreas) || Vector3.Distance(Flat(nav.position), Flat(pos)) > 0.8f) continue;
            pos.y = nav.position.y;
            bool ok = true;
            foreach (var d in doors) if (Vector3.Distance(Flat(d), Flat(pos)) < 2.8f) { ok = false; break; }
            foreach (var t in taken) if (ok && Vector3.Distance(Flat(t), Flat(pos)) < 2.2f) ok = false;
            if (!ok) continue;
            // Nada donde va: ni paredes ni objetos (la caja empieza a 10 cm del suelo).
            if (ok && Physics.CheckBox(pos + rot * boxCenter + Vector3.up * 0.05f, boxHalf, rot, ~0, QueryTriggerInteraction.Ignore)) ok = false;
            if (ok) return true;
        }
        pos = default;
        rot = Quaternion.identity;
        return false;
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
        string quest = QuestDone ? "entregado" : Chalice == null ? "-" : Chest != null && Vector3.Distance(Chalice.transform.position, Chest.transform.position) <= deliverRadius ? "junto al cofre (entrégalo)" : "en la sala más lejana";
        string text = $"Expedición {Run}  ·  {RunTime:0} s\nBolsa: {BagValue} oro ({BagCount})  ·  Asegurado: {Secured}\nEncargo — cáliz: {quest}\nGremio: {GuildGold} oro";
        var r = new Rect(Screen.width - 520, 10, 510, 80);
        var old = _hud.normal.textColor;
        _hud.normal.textColor = Color.black;
        GUI.Label(new Rect(r.x + 1, r.y + 1, r.width, r.height), text, _hud);
        _hud.normal.textColor = old;
        GUI.Label(r, text, _hud);
        if (_summary != null)
        {
            var box = new Rect(Screen.width * 0.5f - 280, Screen.height * 0.5f - 170, 560, 340);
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
