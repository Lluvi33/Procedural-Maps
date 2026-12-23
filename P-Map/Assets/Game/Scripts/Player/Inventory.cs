using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Bolsa del jugador (2026-12-16, de la guía, sección 4; andamio de pruebas: el inventario de verdad es de Jordi).
/// - Capacidad en huecos (<see cref="capacity"/> 40; 12 hasta el 2026-12-22: "casi no puedes llevar items, lotear se acaba en 30
///   segundos"): cada objeto ocupa según su tamaño (lo más largo de su caja: &lt; 0,45 m = 1, &lt; 0,8 = 2, &lt; 1,1 = 3, más = 4).
/// - Peso: por encima de <see cref="comfortableWeight"/> kg vas más lento (hasta −35 %).
/// - Lo bendito y lo maldito (<see cref="ItemEffects"/>) actúa mientras está en la bolsa y se acumula (con topes).
/// - Se maneja en <see cref="BagScreen"/> (I). Lo maldito de Avaricia no se suelta. Las pociones no entran aquí: van a la barra de
///   acción (<see cref="PotionSpell"/>).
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
        if (inv == null) return true;
        if (IsPotion(item) && inv.Bar != null)
        {
            if (inv.Bar.CanAdd(PotionSpell.Healing)) return true;
            inv.Say("No caben más cosas distintas en la barra", ItemIcons.Of(item.itemId));
            return false;
        }
        if (inv.Fits(item)) return true;
        inv.Say($"No cabe: {item.displayName}", ItemIcons.Of(item.itemId), $"Ocupa {SizeOf(item)} y quedan {inv.capacity - inv.Used} huecos");
        return false;
    }

    public static bool IsPotion(LootItem it) => it != null && it.itemId == "potion";
    SpellBar _bar;
    public SpellBar Bar => _bar != null ? _bar : (_bar = GetComponentInChildren<SpellBar>(true));

    /// <summary>Una poción va a la barra de acción. Devuelve si lo era y ha ido.</summary>
    public bool TakePotion(LootItem it)
    {
        if (!IsPotion(it) || Bar == null || !Bar.Add(PotionSpell.Healing)) return false;
        Say(PotionSpell.Healing.displayName, ItemIcons.Of("potion"), "Clic der. sacarla · clic izq. beber");
        PlaytestLog.Write("POCIÓN", $"Coge una poción. Tiene {Bar.Total(PotionSpell.Healing)}.");
        return true;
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
        Say(e.name, ItemIcons.Of(it.itemId),
            e.effect != ItemEffect.None ? $"{ItemEffects.Name(e.effect)}: {ItemEffects.Describe(e.effect)}" : $"{e.value} oro", e.effect);
        PlaytestLog.Write("BOLSA", $"Coge {e.name} ({e.size} huecos, {e.mass:0.0} kg, {e.value} oro{fx}). Bolsa {Used}/{capacity}, {Weight:0.0} kg.");
        Changed?.Invoke(this);
        return e;
    }

    /// <summary>Suelta el objeto 'i' delante (vuelve al mundo). Lo de Avaricia no, salvo 'forced'.</summary>
    /// <param name="spread">Al soltar varios seguidos: cada uno en un sitio algo distinto, que no salgan unos dentro de otros.</param>
    public bool Drop(int i, bool forced = false, bool spread = false)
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
        if (spread) pos += cam.right * UnityEngine.Random.Range(-0.3f, 0.3f) + Vector3.up * UnityEngine.Random.Range(-0.1f, 0.25f);
        Transform parent = null;
        var b = FindAnyObjectByType<ProcGen.MapBuilder>();
        if (b != null) { int m = b.ModuleIndexAt(transform.position + Vector3.up * 0.3f); parent = m >= 0 ? b.Instances[m].transform : b.MapRoot; }
        e.stored.transform.SetParent(parent, true);
        e.stored.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, cam.eulerAngles.y, 0f));
        e.stored.SetActive(true);
        var rb = e.stored.GetComponent<Rigidbody>();
        if (rb != null) rb.linearVelocity = fwd * 1.5f + (_fpc != null ? _fpc.Velocity : Vector3.zero);
        Remove(i);
        PlaytestLog.Write("BOLSA", $"Suelta {e.name}. Bolsa {Used}/{capacity}.");
        Changed?.Invoke(this);
        return true;
    }

    /// <summary>Quita el objeto de la lista, con lo elegido siguiendo en su sitio.</summary>
    void Remove(int i)
    {
        _items.RemoveAt(i);
        if (i < _sel) _sel--;
        _sel = Mathf.Clamp(_sel, 0, Mathf.Max(0, _items.Count - 1));
        Recompute();
    }

    // ------------------------------------------------------------------ gestión

    public void Select(int i) => _sel = Mathf.Clamp(i, 0, Mathf.Max(0, _items.Count - 1));

    /// <summary>Ordena (lo que empata se queda como estaba) sin perder lo elegido.</summary>
    public void Sort(Comparison<Entry> by)
    {
        var sel = Selected >= 0 ? _items[Selected] : null;
        var old = new List<Entry>(_items);
        _items.Sort((a, b) => { int c = by(a, b); return c != 0 ? c : old.IndexOf(a).CompareTo(old.IndexOf(b)); });
        if (sel != null) _sel = _items.IndexOf(sel);
        Changed?.Invoke(this);
    }

    /// <summary>Mueve esos objetos justo antes (o después) del que está en 'target'.</summary>
    public void Move(List<int> from, int target, bool after)
    {
        if (target < 0 || target >= _items.Count || from.Contains(target)) return;
        var goal = _items[target];
        var sel = Selected >= 0 ? _items[Selected] : null;
        var moved = new List<Entry>();
        foreach (int i in from) if (i >= 0 && i < _items.Count) moved.Add(_items[i]);
        _items.RemoveAll(moved.Contains);
        _items.InsertRange(_items.IndexOf(goal) + (after ? 1 : 0), moved);
        if (sel != null) _sel = _items.IndexOf(sel);
        Changed?.Invoke(this);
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
    }

    /// <summary>Un aviso en pantalla (lo dibuja <see cref="BagScreen"/>).</summary>
    public class Notice { public string text, detail; public Texture icon; public ItemEffect effect; public float until; }
    readonly List<Notice> _notices = new List<Notice>();
    public IReadOnlyList<Notice> Notices => _notices;

    public void Say(string m, Texture icon = null, string detail = null, ItemEffect effect = ItemEffect.None)
    {
        _notices.RemoveAll(n => n.until <= Time.time || (n.text == m && n.detail == detail && n.icon == null));
        _notices.Add(new Notice { text = m, icon = icon, detail = detail, effect = effect, until = Time.time + (effect != ItemEffect.None ? 6f : 3.5f) });
        while (_notices.Count > 5) _notices.RemoveAt(0);
    }
}
