using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Bolsa del jugador (2026-12-16, de la guía, sección 4; andamio de pruebas: el inventario de verdad es de Jordi).
/// - Capacidad en huecos (<see cref="capacity"/> 40; 12 hasta el 2026-12-22: "casi no puedes llevar items, lotear se acaba en 30
///   segundos"): cada objeto ocupa según su tamaño (lo más largo de su caja: &lt; 0,45 m = 1, &lt; 0,8 = 2, &lt; 1,1 = 3, más = 4).
/// - Peso: por encima de <see cref="comfortableWeight"/> kg vas más lento (hasta −35 %).
/// - Lo bendito y lo maldito (<see cref="ItemEffects"/>) actúa mientras está en la bolsa y se acumula (con topes).
/// - I abre la bolsa, ↑/↓ eligen, X suelta lo elegido delante de ti (lo maldito de Avaricia no se suelta).
/// Lo cogido se guarda como una copia desactivada del objeto (al soltarlo vuelve al mundo tal cual). Lo usa la expedición
/// (<see cref="Expedition"/>): su bolsa es esta. Va en la raíz del jugador.
/// </summary>
[DisallowMultipleComponent]
public class Inventory : MonoBehaviour
{
    public static Inventory Local { get; private set; }

    [Min(1)] public int capacity = 40;
    [Tooltip("Hasta este peso (kg) no frena.")]
    public float comfortableWeight = 15f;
    [Tooltip("Lo que frena cada kg de más (0,02 = 2 %).")]
    public float slowPerKg = 0.02f;
    [Range(0f, 0.8f)] public float maxSlow = 0.35f;

    public class Entry
    {
        public GameObject stored;
        public LootItem item;
        public string name;
        public int size, value;
        public float mass;
        public ItemEffect effect;
    }

    readonly List<Entry> _items = new List<Entry>();
    public IReadOnlyList<Entry> Items => _items;
    public int Used { get { int n = 0; foreach (var e in _items) n += e.size; return n; } }
    public float Weight { get { float w = 0f; foreach (var e in _items) w += e.mass; return w; } }
    public int Value { get { int v = 0; foreach (var e in _items) v += e.value; return v; } }
    public bool IsOpen { get; set; }
    /// <summary>Índice del objeto elegido en la bolsa (-1 = vacía). Lo usa el altar.</summary>
    public int Selected => _items.Count == 0 ? -1 : Mathf.Clamp(_sel, 0, _items.Count - 1);
    public float SpeedMultiplier { get; private set; } = 1f;
    public event Action<Inventory> Changed;

    Transform _holder;
    FirstPersonController _fpc;
    Health _hp;
    PlayerNoise _noise;
    TorchLighting _torch;
    float _baseMax = -1f, _protReady, _clumsyAt;
    int _sel;
    string _msg;
    float _msgUntil;
    GUIStyle _style;

    void OnEnable()
    {
        if (Local == null) Local = this;
        LootItem.CanTake = CanTake;
        Init();
    }

    void OnDisable()
    {
        if (Local == this) Local = null;
        if (_hp != null) { _hp.modifyIncoming = null; _hp.preventDeath = null; }
    }

    void Init()
    {
        if (_holder == null)
        {
            var h = transform.Find("Bag");
            if (h == null) { h = new GameObject("Bag").transform; h.SetParent(transform, false); }
            _holder = h;
        }
        _fpc = GetComponent<FirstPersonController>();
        _hp = GetComponent<Health>();
        _noise = GetComponent<PlayerNoise>();
        _torch = GetComponentInChildren<TorchLighting>(true);
        if (_hp != null)
        {
            if (_baseMax < 0f) _baseMax = _hp.max;
            _hp.modifyIncoming = Modify;
            _hp.preventDeath = Ward;
        }
    }

    // ------------------------------------------------------------------ coger y soltar

    static bool CanTake(LootItem item, Interactor who)
    {
        var inv = who != null ? who.GetComponentInParent<Inventory>() : null;
        if (inv == null || inv.Fits(item)) return true;
        inv.Say($"La bolsa está llena ({inv.Used}/{inv.capacity}): {item.displayName} ocupa {SizeOf(item)}");
        return false;
    }

    public static int SizeOf(LootItem it)
    {
        var c = it.GetComponent<BoxCollider>();
        float len = 0.25f;
        if (c != null) { var s = it.transform.lossyScale; len = Mathf.Max(c.size.x * Mathf.Abs(s.x), c.size.y * Mathf.Abs(s.y), c.size.z * Mathf.Abs(s.z)); }
        return len < 0.45f ? 1 : len < 0.8f ? 2 : len < 1.1f ? 3 : 4;
    }

    public bool Fits(LootItem it) => Used + SizeOf(it) <= capacity;

    /// <summary>Mete el objeto (una copia desactivada: el original lo destruye LootItem). Lo llama la expedición al cogerlo.</summary>
    public Entry Add(LootItem it, int value)
    {
        if (_holder == null) Init();
        var copy = Instantiate(it.gameObject, _holder);
        copy.name = it.gameObject.name;
        copy.SetActive(false);
        var rb = it.GetComponent<Rigidbody>();
        var e = new Entry
        {
            stored = copy, item = copy.GetComponent<LootItem>(), name = it.displayName, size = SizeOf(it), value = value,
            mass = rb != null ? rb.mass : 0.5f, effect = it.effect,
        };
        _items.Add(e);
        Recompute();
        string fx = e.effect == ItemEffect.None ? "" : $" — {(ItemEffects.IsBlessing(e.effect) ? "bendito" : "maldito")}: {ItemEffects.Name(e.effect)} ({ItemEffects.Describe(e.effect)})";
        Say($"{e.name}{fx}");
        PlaytestLog.Write("BOLSA", $"Coge {e.name} ({e.size} huecos, {e.mass:0.0} kg, {e.value} oro{fx}). Bolsa {Used}/{capacity}, {Weight:0.0} kg.");
        Changed?.Invoke(this);
        return e;
    }

    /// <summary>Suelta el objeto 'i' delante (vuelve al mundo). Lo de Avaricia no, salvo 'forced'.</summary>
    public bool Drop(int i, bool forced = false)
    {
        if (i < 0 || i >= _items.Count) return false;
        var e = _items[i];
        if (!forced && e.effect == ItemEffect.Avaricia) { Say($"{e.name} no se puede soltar (maldito: Avaricia)"); return false; }
        var cam = Camera.main != null ? Camera.main.transform : transform;
        var eye = cam.position;
        var fwd = cam.forward;
        var pos = eye + fwd * 0.8f;
        if (Physics.Raycast(eye, fwd, out var hit, 1f, ~0, QueryTriggerInteraction.Ignore) && !hit.collider.transform.IsChildOf(transform))
            pos = hit.point - fwd * 0.3f;
        Transform parent = null;
        var b = FindAnyObjectByType<ProcGen.MapBuilder>();
        if (b != null) { int m = b.ModuleIndexAt(transform.position + Vector3.up * 0.3f); parent = m >= 0 ? b.Instances[m].transform : b.MapRoot; }
        e.stored.transform.SetParent(parent, true);
        e.stored.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, cam.eulerAngles.y, 0f));
        e.stored.SetActive(true);
        var rb = e.stored.GetComponent<Rigidbody>();
        if (rb != null) rb.linearVelocity = fwd * 1.5f + (_fpc != null ? _fpc.Velocity : Vector3.zero);
        _items.RemoveAt(i);
        _sel = Mathf.Clamp(_sel, 0, Mathf.Max(0, _items.Count - 1));
        Recompute();
        PlaytestLog.Write("BOLSA", $"Suelta {e.name}. Bolsa {Used}/{capacity}.");
        Changed?.Invoke(this);
        return true;
    }

    /// <summary>Vacía la bolsa (entrega, muerte, mapa nuevo): lo de dentro desaparece.</summary>
    public void Clear()
    {
        foreach (var e in _items) if (e.stored != null) Destroy(e.stored);
        _items.Clear();
        _sel = 0;
        Recompute();
        Changed?.Invoke(this);
    }

    // ------------------------------------------------------------------ efectos

    int Count(ItemEffect fx) { int n = 0; foreach (var e in _items) if (e.effect == fx) n++; return n; }

    /// <summary>Recalcula lo que hacen el peso y los efectos (al coger, soltar o gastar algo).</summary>
    public void Recompute()
    {
        float slow = Mathf.Clamp((Weight - comfortableWeight) * slowPerKg, 0f, maxSlow);
        SpeedMultiplier = Mathf.Clamp((1f - slow) * (1f + 0.15f * Count(ItemEffect.Ligereza)) * Mathf.Pow(0.8f, Count(ItemEffect.Pesadez)), 0.45f, 1.6f);
        if (_fpc != null)
        {
            _fpc.speedMultiplier = SpeedMultiplier;
            _fpc.invertMovement = Count(ItemEffect.Confusion) % 2 == 1;
            int vigor = Count(ItemEffect.Vigor);
            _fpc.staminaCostMultiplier = Mathf.Pow(0.6f, vigor);
            _fpc.staminaRegenMultiplier = Mathf.Pow(1.25f, vigor);
        }
        if (_hp != null && _baseMax > 0f)
        {
            _hp.max = _baseMax + 25f * Count(ItemEffect.Vitalidad);
        }
        if (_noise != null) _noise.loudnessMultiplier = Mathf.Clamp(Mathf.Pow(0.5f, Count(ItemEffect.Sigilo)) * Mathf.Pow(2f, Count(ItemEffect.Atraccion)), 0.25f, 4f);
        if (_torch != null)
        {
            _torch.rangeBonus = 2f * Count(ItemEffect.Vision) - 2.5f * Count(ItemEffect.Oscuridad);
            _torch.ambientMultiplier = Mathf.Clamp(1f + 0.6f * Count(ItemEffect.Vision) - 0.45f * Count(ItemEffect.Oscuridad), 0.25f, 2.5f);
        }
    }

    DamageInfo Modify(DamageInfo d)
    {
        if (Count(ItemEffect.Proteccion) > 0 && Time.time >= _protReady)
        {
            _protReady = Time.time + 20f;
            Say("Protección: has parado el golpe");
            PlaytestLog.Write("BOLSA", $"Protección para un golpe de {d.amount:0} ({d.type}).");
            d.amount = 0f;
            return d;
        }
        d.amount *= Mathf.Pow(0.75f, Count(ItemEffect.Fortaleza)) * Mathf.Pow(1.3f, Count(ItemEffect.Fragilidad));
        return d;
    }

    bool Ward(DamageInfo d)
    {
        foreach (var e in _items)
        {
            if (e.effect != ItemEffect.Salvacion) continue;
            e.effect = ItemEffect.None;
            if (e.item != null) e.item.effect = ItemEffect.None;
            Recompute();
            Say($"¡Salvación! {e.name} pierde su bendición y sigues vivo");
            PlaytestLog.Write("BOLSA", $"Salvación: evita la muerte ({d.type}); {e.name} se queda sin bendición.");
            Changed?.Invoke(this);
            return true;
        }
        return false;
    }

    void Update()
    {
        if (!Application.isPlaying) return;
        bool dead = _hp != null && _hp.IsDead;
        int regen = Count(ItemEffect.Regeneracion);
        if (regen > 0 && !dead && _hp.Current < _hp.max) _hp.Heal(regen * Time.deltaTime);
        int clumsy = Count(ItemEffect.Torpeza);
        if (clumsy > 0 && !dead)
        {
            if (_clumsyAt <= 0f) _clumsyAt = Time.time + UnityEngine.Random.Range(30f, 50f) / clumsy;
            else if (Time.time >= _clumsyAt)
            {
                _clumsyAt = 0f;
                var can = new List<int>();
                for (int i = 0; i < _items.Count; i++) if (_items[i].effect != ItemEffect.Avaricia) can.Add(i);
                if (can.Count > 0)
                {
                    int i = can[UnityEngine.Random.Range(0, can.Count)];
                    string n = _items[i].name;
                    if (Drop(i, true)) Say($"¡Torpeza! Se te ha caído {n}");
                }
            }
        }
        else _clumsyAt = 0f;

        var kb = Keyboard.current;
        if (kb == null || dead || !FirstPersonController.InputLocked) return;
        if (kb.iKey.wasPressedThisFrame) IsOpen = !IsOpen;
        if (!IsOpen || _items.Count == 0) return;
        if (kb.upArrowKey.wasPressedThisFrame) _sel = (_sel - 1 + _items.Count) % _items.Count;
        if (kb.downArrowKey.wasPressedThisFrame) _sel = (_sel + 1) % _items.Count;
        if (kb.xKey.wasPressedThisFrame) Drop(_sel);
    }

    public void Say(string m)
    {
        _msg = m;
        _msgUntil = Time.time + 3.5f;
    }

    // ------------------------------------------------------------------ pantalla

    void OnGUI()
    {
        if (!FirstPersonController.InputLocked && !IsOpen) return;
        if (_style == null)
        {
            _style = new GUIStyle(GUI.skin.label) { fontSize = 13, richText = true };
            _style.normal.textColor = Color.white;
        }
        float y = Screen.height - 120f;
        string slow = SpeedMultiplier < 0.99f || SpeedMultiplier > 1.01f ? $" · velocidad ×{SpeedMultiplier:0.00}" : "";
        Shadow(new Rect(14f, y, 600f, 20f), $"Bolsa {Used}/{capacity} · {Weight:0.0} kg · {Value} oro{slow}   <color=#aaaaaa>[I]</color>");
        if (_msg != null && Time.time < _msgUntil) Shadow(new Rect(14f, y - 22f, 900f, 20f), _msg);
        if (!IsOpen) return;
        const int rows = 16;   // las que se ven; la lista sigue a lo elegido
        int shown = Mathf.Min(rows, _items.Count), first = Mathf.Clamp(Selected - rows / 2, 0, Mathf.Max(0, _items.Count - rows));
        float h = 26f + Mathf.Max(1, shown) * 20f + 24f;
        var r = new Rect(14f, y - 30f - h, 520f, h);
        var old = GUI.color;
        GUI.color = new Color(0f, 0f, 0f, 0.75f);
        GUI.DrawTexture(r, Texture2D.whiteTexture);
        GUI.color = old;
        Shadow(new Rect(r.x + 8f, r.y + 4f, 500f, 20f), "<b>Bolsa</b>   ↑/↓ elegir · X soltar · I cerrar");
        if (_items.Count == 0) Shadow(new Rect(r.x + 8f, r.y + 26f, 500f, 20f), "<color=#888888>(vacía)</color>");
        if (_items.Count > rows) Shadow(new Rect(r.x + 8f, r.yMax - 22f, 500f, 20f), $"<color=#888888>{first + 1}-{first + shown} de {_items.Count}</color>");
        for (int i = first; i < first + shown; i++)
        {
            var e = _items[i];
            string fx = e.effect == ItemEffect.None ? "" :
                ItemEffects.IsBlessing(e.effect) ? $"  <color=#ffd35a>bendito: {ItemEffects.Name(e.effect)} ({ItemEffects.Describe(e.effect)})</color>"
                                                  : $"  <color=#c07bff>maldito: {ItemEffects.Name(e.effect)} ({ItemEffects.Describe(e.effect)})</color>";
            string sel = i == _sel ? "▶ " : "   ";
            Shadow(new Rect(r.x + 8f, r.y + 26f + (i - first) * 20f, 510f, 20f), $"{sel}{e.name}  <color=#aaaaaa>{e.size} {(e.size == 1 ? "hueco" : "huecos")} · {e.mass:0.0} kg · {e.value} oro</color>{fx}");
        }
    }

    void Shadow(Rect r, string text)
    {
        var c = _style.normal.textColor;
        _style.normal.textColor = Color.black;
        GUI.Label(new Rect(r.x + 1, r.y + 1, r.width, r.height), text, _style);
        _style.normal.textColor = c;
        GUI.Label(r, text, _style);
    }
}
