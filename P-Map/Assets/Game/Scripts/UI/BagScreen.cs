using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// La pantalla de la bolsa (2026-12-23, el usuario: "el inventario es super rudimentario; crea interfaz y gestión de items con iconos").
/// <see cref="Inventory"/> tiene los objetos y las reglas; aquí solo se ven y se manejan. I la abre (suelta el ratón) y el juego sigue.
/// - Cuadrícula de iconos: lo igual y sin efecto se apila (×n); marco dorado = bendito, violeta = maldito.
/// - A la derecha, lo elegido (o lo que tengas bajo el ratón): valor, peso, huecos, efecto y botones. Debajo, los efectos activos.
/// - Clic elige, clic derecho suelta uno, arrastrar dentro cambia de sitio y arrastrar fuera suelta. Ordena por valor,
///   peso o tipo. Teclado: flechas, X soltar. Pergaminos y pociones no están aquí: van en la barra de acción (<see cref="SpellBar"/>).
/// Con la bolsa cerrada: resumen en la esquina y avisos de lo que coges.
/// El ratón se lee del Input System en Update (el proyecto no usa el antiguo, y sin él OnGUI no recibe clics): las cajas se calculan
/// igual para dibujar y para pulsar.
/// </summary>
[RequireComponent(typeof(Inventory))]
public class BagScreen : MonoBehaviour
{
    const int Cols = 8, Rows = 6;
    const float W = 940f, H = 540f, CellSize = 62f, Gap = 6f;

    class Stack
    {
        public Inventory.Entry entry;
        public readonly List<int> index = new List<int>();
        public string key;
    }

    enum Act { None, Close, SortValue, SortWeight, SortKind, Drop, DropAll }

    Inventory _inv;
    HandTorch _hand;
    PhysicsGrabber _grabber;
    Health _hp;
    readonly List<Stack> _stacks = new List<Stack>();
    readonly List<(Rect r, Act act, string text, bool on)> _buttons = new List<(Rect, Act, string, bool)>();
    bool _dirty = true;
    int _scroll;
    Vector2 _mouse, _pressAt;
    int _press = -1;
    bool _dragging;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void AutoAdd()
    {
        FirstPersonController.UiOpen = false;
        foreach (var i in FindObjectsByType<Inventory>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (i.GetComponent<BagScreen>() == null) i.gameObject.AddComponent<BagScreen>();
    }

    void Awake()
    {
        _inv = GetComponent<Inventory>();
        _hand = GetComponentInChildren<HandTorch>(true);
        _grabber = GetComponentInChildren<PhysicsGrabber>(true);
        _hp = GetComponent<Health>();
    }

    void OnEnable() { _inv.Changed += OnChanged; _dirty = true; }
    void OnDisable()
    {
        _inv.Changed -= OnChanged;
        if (_inv.IsOpen) { _inv.IsOpen = false; FirstPersonController.UiOpen = false; }
    }
    void OnChanged(Inventory i) => _dirty = true;

    // ------------------------------------------------------------------ abrir y cerrar

    bool Ended => Expedition.Instance != null && Expedition.Instance.Ended;

    void Open()
    {
        if (_grabber != null && _grabber.Held != null) { _inv.Say("Suelta lo que llevas en brazos para abrir la bolsa"); return; }
        _inv.IsOpen = true;
        FirstPersonController.UiOpen = true;
        FirstPersonController.SetCursorLocked(false);
        _press = -1;
        _dragging = false;
        _scroll = 0;
        _dirty = true;
    }

    bool _closing;

    /// <summary>Se cierra en el siguiente fotograma: si no, el mismo clic (o Esc) que la cierra le llegaría también al juego.</summary>
    void Close() => _closing = true;

    void CloseNow()
    {
        _closing = false;
        _inv.IsOpen = false;
        FirstPersonController.UiOpen = false;
        _press = -1;
        _dragging = false;
        if (!Ended) FirstPersonController.SetCursorLocked(true);   // en el resumen final el ratón se queda suelto
    }

    // ------------------------------------------------------------------ montones

    static string KeyOf(Inventory.Entry e)
    {
        string id = e.item != null ? e.item.itemId : e.name;
        return e.effect == ItemEffect.None ? $"{id}|{e.name}|{e.value}" : null;   // con efecto, cada uno el suyo
    }

    void Rebuild()
    {
        _dirty = false;
        _stacks.Clear();
        for (int i = 0; i < _inv.Items.Count; i++)
        {
            var e = _inv.Items[i];
            string key = KeyOf(e);
            var s = key == null ? null : _stacks.Find(x => x.key == key);
            if (s == null) _stacks.Add(s = new Stack { entry = e, key = key });
            s.index.Add(i);
        }
        _scroll = Mathf.Clamp(_scroll, 0, Mathf.Max(0, (_stacks.Count + Cols - 1) / Cols - Rows));
    }

    int SelectedStack => _inv.Selected < 0 ? -1 : _stacks.FindIndex(s => s.index.Contains(_inv.Selected));

    // ------------------------------------------------------------------ dónde está cada cosa (en píxeles)

    float S => Mathf.Min(Ui.S, Mathf.Min(Screen.width / (W + 20f), Screen.height / (H + 20f)));
    Rect Win { get { float s = S; return new Rect((Screen.width - W * s) * 0.5f, (Screen.height - H * s) * 0.5f, W * s, H * s); } }
    Rect At(float x, float y, float w, float h) { float s = S; var r = Win; return new Rect(r.x + x * s, r.y + y * s, w * s, h * s); }
    Rect CellAt(int k) => At(24f + k % Cols * (CellSize + Gap), 64f + k / Cols * (CellSize + Gap), CellSize, CellSize);

    void Layout()
    {
        _buttons.Clear();
        void Add(Rect r, Act a, string t, bool on = true) => _buttons.Add((r, a, t, on));
        Add(At(W - 46f, 16f, 28f, 28f), Act.Close, "×");
        bool any = _stacks.Count > 1;
        Add(At(334f, 18f, 70f, 26f), Act.SortValue, "Valor", any);
        Add(At(410f, 18f, 70f, 26f), Act.SortWeight, "Peso", any);
        Add(At(486f, 18f, 70f, 26f), Act.SortKind, "Tipo", any);
        int sel = SelectedStack;
        if (sel < 0) return;
        var st = _stacks[sel];
        bool drop = st.entry.effect != ItemEffect.Avaricia;
        float x = 586f, y = 262f;
        Add(At(x, y, 100f, 30f), Act.Drop, "Soltar", drop);
        if (st.index.Count > 1) Add(At(x + 108f, y, 110f, 30f), Act.DropAll, $"Soltar los {st.index.Count}", drop);
    }

    int StackUnder(Vector2 p)
    {
        for (int k = 0; k < Cols * Rows; k++)
            if (CellAt(k).Contains(p)) { int i = k + _scroll * Cols; return i < _stacks.Count ? i : -1; }
        return -1;
    }

    // ------------------------------------------------------------------ manejo

    void Update()
    {
        var kb = Keyboard.current;
        var mouse = Mouse.current;
        if (kb == null || mouse == null) return;
        bool dead = _hp != null && _hp.IsDead;
        if (_closing) { CloseNow(); return; }
        if (_inv.IsOpen && (dead || Ended)) { Close(); return; }
        if (dead || Ended) return;
        if (!_inv.IsOpen)
        {
            if (kb.iKey.wasPressedThisFrame && FirstPersonController.InputLocked) Open();
            return;
        }
        if (kb.iKey.wasPressedThisFrame || kb.escapeKey.wasPressedThisFrame) { Close(); return; }

        if (_dirty) Rebuild();
        Layout();
        var mp = mouse.position.ReadValue();
        _mouse = new Vector2(mp.x, Screen.height - mp.y);

        int sel = SelectedStack, n = _stacks.Count;
        if (n > 0)
        {
            int to = sel;
            if (kb.leftArrowKey.wasPressedThisFrame) to = sel - 1;
            if (kb.rightArrowKey.wasPressedThisFrame) to = sel + 1;
            if (kb.upArrowKey.wasPressedThisFrame) to = sel - Cols;
            if (kb.downArrowKey.wasPressedThisFrame) to = sel + Cols;
            if (to != sel && to >= 0 && to < n) Pick(to);
            if (kb.xKey.wasPressedThisFrame) { DropFrom(SelectedStack, false); return; }
        }
        float wheel = mouse.scroll.ReadValue().y;
        if (Mathf.Abs(wheel) > 0.01f) _scroll = Mathf.Clamp(_scroll - (int)Mathf.Sign(wheel), 0, Mathf.Max(0, (n + Cols - 1) / Cols - Rows));

        if (mouse.leftButton.wasPressedThisFrame && Press()) return;
        if (_press >= 0 && _press < _stacks.Count)
        {
            if (!_dragging && (_mouse - _pressAt).magnitude > 8f * S) _dragging = true;
            if (mouse.leftButton.wasReleasedThisFrame) { Release(); return; }
        }
        else _press = -1;
        if (mouse.rightButton.wasPressedThisFrame && !_dragging)
        {
            int k = StackUnder(_mouse);
            if (k >= 0) { Pick(k); DropFrom(k, false); }
        }
    }

    bool Press()
    {
        foreach (var b in _buttons)
            if (b.on && b.r.Contains(_mouse)) { Do(b.act); return true; }
        int k = StackUnder(_mouse);
        if (k < 0) return false;
        Pick(k);
        _press = k;
        _pressAt = _mouse;
        _dragging = false;
        return false;
    }

    void Release()
    {
        int from = _press;
        bool drag = _dragging;
        _press = -1;
        _dragging = false;
        if (!drag) return;
        if (!Win.Contains(_mouse)) { DropFrom(from, false); return; }
        int to = StackUnder(_mouse);
        if (to < 0 || to == from) return;
        _inv.Move(_stacks[from].index, _stacks[to].index[0], to > from);
    }

    void Pick(int k)
    {
        _inv.Select(_stacks[k].index[0]);
        int row = k / Cols;
        _scroll = Mathf.Clamp(_scroll, row - Rows + 1, row);
    }

    void DropFrom(int k, bool all)
    {
        if (k < 0 || k >= _stacks.Count) return;
        var idx = new List<int>(_stacks[k].index);
        for (int i = idx.Count - 1; i >= 0; i--)   // del último al primero: los índices de delante no cambian
            if (!_inv.Drop(idx[i], false, all) || !all) break;
    }

    void Do(Act a)
    {
        int sel = SelectedStack;
        switch (a)
        {
            case Act.Close: Close(); break;
            case Act.SortValue: _inv.Sort((x, y) => y.value.CompareTo(x.value)); break;
            case Act.SortWeight: _inv.Sort((x, y) => y.mass.CompareTo(x.mass)); break;
            case Act.SortKind: _inv.Sort((x, y) => string.CompareOrdinal(x.name, y.name)); break;
            case Act.Drop: DropFrom(sel, false); break;
            case Act.DropAll: DropFrom(sel, true); break;
        }
    }

    // ------------------------------------------------------------------ dibujo

    static Color EffectColor(ItemEffect e) => e == ItemEffect.None ? Ui.Line : ItemEffects.IsBlessing(e) ? Ui.Blessed : Ui.Cursed;

    void OnGUI()
    {
        if (Event.current.type != EventType.Repaint || Ended) return;
        if (_dirty) { Rebuild(); if (_inv.IsOpen) Layout(); }
        if (_inv.IsOpen) Window();
        else if (FirstPersonController.InputLocked) Corner();
        if (_inv.IsOpen || FirstPersonController.InputLocked) Notices();
    }

    void Corner()
    {
        float s = Ui.S, h = 46f * s, w = 176f * s;
        var r = new Rect(16f * s, Screen.height - 18f * s - h, w, h);
        Ui.Box(r, new Color(Ui.Back.r, Ui.Back.g, Ui.Back.b, 0.78f), 8f * s);
        Ui.Icon(new Rect(r.x + 6f * s, r.y + 6f * s, 34f * s, 34f * s), ItemIcons.Of("bag"));
        float x = r.x + 46f * s, bw = 88f * s;
        bool over = _inv.Weight > _inv.comfortableWeight;
        Ui.Label(new Rect(x, r.y + 5f * s, bw, 16f * s), $"{_inv.Used}/{_inv.capacity}", 13f * s, Ui.Text, TextAnchor.MiddleLeft, true);
        Ui.Label(new Rect(x, r.y + 5f * s, bw, 16f * s), $"{_inv.Weight:0.0} kg", 12f * s, over ? Ui.Bad : Ui.Dim, TextAnchor.MiddleRight);
        Ui.Bar(new Rect(x, r.y + 23f * s, bw, 5f * s), _inv.Used / (float)_inv.capacity, Ui.Accent);
        Ui.Bar(new Rect(x, r.y + 32f * s, bw, 5f * s), _inv.Weight / Mathf.Max(0.1f, _inv.comfortableWeight), over ? Ui.Bad : Ui.Dim);
        Ui.Key(new Rect(r.xMax - 28f * s, r.y + 14f * s, 18f * s, 18f * s), "I", 12f * s);
    }

    /// <summary>Avisos: lo que coges (con su icono), lo que sueltas, lo que no cabe...</summary>
    void Notices()
    {
        float s = Ui.S, h = 34f * s, y = Screen.height - 78f * s;
        for (int i = _inv.Notices.Count - 1; i >= 0; i--)
        {
            var n = _inv.Notices[i];
            float left = n.until - Time.time;
            if (left <= 0f) continue;
            float a = Mathf.Clamp01(left / 0.5f);
            y -= h + 4f * s;
            float tx = n.icon != null ? 40f * s : 12f * s;
            var c = n.effect == ItemEffect.None ? Ui.Text : EffectColor(n.effect);
            float w = tx + Mathf.Max(Ui.Width(n.text, 14f * s, true), n.detail != null ? Ui.Width(n.detail, 11f * s) : 0f) + 14f * s;
            var r = new Rect(16f * s, y, w, h);
            Ui.Box(r, new Color(Ui.Back.r, Ui.Back.g, Ui.Back.b, 0.8f * a), 7f * s);
            Ui.Icon(new Rect(r.x + 5f * s, r.y + 3f * s, 28f * s, 28f * s), n.icon, a);
            Ui.Label(new Rect(r.x + tx, r.y + (n.detail != null ? 2f : 0f) * s, w, (n.detail != null ? 17f : 34f) * s), n.text, 14f * s, new Color(c.r, c.g, c.b, a), TextAnchor.MiddleLeft, true);
            if (n.detail != null) Ui.Label(new Rect(r.x + tx, r.y + 17f * s, w, 14f * s), n.detail, 11f * s, new Color(Ui.Dim.r, Ui.Dim.g, Ui.Dim.b, a));
        }
    }

    void Window()
    {
        float s = S;
        Ui.Box(new Rect(0f, 0f, Screen.width, Screen.height), new Color(0f, 0f, 0f, 0.35f), 0f);
        var win = Win;
        Ui.Box(win, Ui.Back, 12f * s);
        Ui.Frame(win, Ui.Line, 1.5f * s, 12f * s);

        Ui.Icon(At(20f, 12f, 38f, 38f), ItemIcons.Of("bag"));
        Ui.Label(At(66f, 14f, 200f, 34f), "Bolsa", 22f * s, Ui.Accent, TextAnchor.MiddleLeft, true);
        Ui.Label(At(250f, 18f, 78f, 26f), "Ordenar", 12f * s, Ui.Dim, TextAnchor.MiddleRight);
        Ui.Icon(At(W - 190f, 18f, 24f, 24f), ItemIcons.Of("coin"));
        Ui.Label(At(W - 162f, 16f, 110f, 28f), $"{_inv.Value} oro", 16f * s, Ui.Blessed, TextAnchor.MiddleLeft, true);

        int over = _dragging ? -1 : StackUnder(_mouse), sel = SelectedStack;
        for (int k = 0; k < Cols * Rows; k++)
        {
            int i = k + _scroll * Cols;
            var r = CellAt(k);
            if (i >= _stacks.Count) { Ui.Box(r, new Color(0f, 0f, 0f, 0.28f), 6f * s); continue; }
            Cell(r, _stacks[i], i == over, i == sel, _dragging && i == _press ? 0.25f : 1f, s);
        }
        if (_stacks.Count == 0) Ui.Label(At(24f, 64f, 538f, 402f), "La bolsa está vacía.\nCoge objetos con F.", 15f * s, Ui.Dim, TextAnchor.MiddleCenter);
        int rows = (_stacks.Count + Cols - 1) / Cols;
        if (rows > Rows) Ui.Label(At(24f, 466f, 538f, 11f), $"Rueda: filas {_scroll + 1}-{_scroll + Rows} de {rows}", 11f * s, Ui.Dim, TextAnchor.MiddleCenter);

        // Huecos y peso.
        bool heavy = _inv.Weight > _inv.comfortableWeight;
        Ui.Label(At(24f, 480f, 130f, 16f), $"Huecos {_inv.Used}/{_inv.capacity}", 12f * s, Ui.Text);
        Ui.Bar(At(24f, 499f, 262f, 7f), _inv.Used / (float)_inv.capacity, Ui.Accent);
        Ui.Label(At(300f, 480f, 262f, 16f), $"Peso {_inv.Weight:0.0} / {_inv.comfortableWeight:0} kg" + (heavy ? " · te frena" : ""), 12f * s, heavy ? Ui.Bad : Ui.Text);
        Ui.Bar(At(300f, 499f, 262f, 7f), _inv.Weight / Mathf.Max(0.1f, _inv.comfortableWeight), heavy ? Ui.Bad : Ui.Dim);

        Details(over >= 0 ? over : sel, s);
        Effects(s);

        foreach (var b in _buttons)
        {
            if (over >= 0 && over != sel && (b.act == Act.Drop || b.act == Act.DropAll)) continue;   // son de lo elegido, no de lo que miras
            bool hot = b.on && b.r.Contains(_mouse);
            Ui.Box(b.r, hot ? Ui.CellHover : Ui.Cell, 6f * s);
            Ui.Frame(b.r, hot ? Ui.Accent : Ui.Line, 1.2f * s, 6f * s);
            Ui.Label(b.r, b.text, (b.act == Act.Close ? 18f : 13f) * s, b.on ? Ui.Text : new Color(1f, 1f, 1f, 0.25f), TextAnchor.MiddleCenter, b.act == Act.Close);
        }

        if (_dragging && _press >= 0 && _press < _stacks.Count)
        {
            float d = CellSize * s;
            Ui.Icon(new Rect(_mouse.x - d * 0.5f, _mouse.y - d * 0.5f, d, d), ItemIcons.Of(_stacks[_press].entry), 0.9f);
            if (!win.Contains(_mouse)) Ui.Label(new Rect(_mouse.x - 100f * s, _mouse.y + d * 0.5f, 200f * s, 20f * s), "Soltar", 14f * s, Ui.Text, TextAnchor.MiddleCenter, true);
        }
    }

    void Cell(Rect r, Stack st, bool hover, bool sel, float alpha, float s)
    {
        var e = st.entry;
        Ui.Box(r, hover ? Ui.CellHover : Ui.Cell, 6f * s);
        if (e.effect != ItemEffect.None) { var g = EffectColor(e.effect); Ui.Box(r, new Color(g.r, g.g, g.b, 0.13f), 6f * s); }
        float pad = 7f * s;
        Ui.Icon(new Rect(r.x + pad, r.y + pad, r.width - 2f * pad, r.height - 2f * pad), ItemIcons.Of(e), alpha);
        Ui.Frame(r, sel ? Ui.Accent : EffectColor(e.effect), (sel ? 2.5f : e.effect != ItemEffect.None ? 1.8f : 1f) * s, 6f * s);
        if (st.index.Count > 1) Ui.Label(new Rect(r.x, r.yMax - 19f * s, r.width - 5f * s, 17f * s), $"×{st.index.Count}", 14f * s, Ui.Text, TextAnchor.MiddleRight, true);
        for (int i = 0; i < e.size && e.size > 1; i++) Ui.Box(new Rect(r.x + (5f + i * 6f) * s, r.y + 5f * s, 4f * s, 4f * s), Ui.Dim, 2f * s);   // los huecos que ocupa
    }

    void Details(int k, float s)
    {
        Ui.Box(At(578f, 64f, 338f, 240f), new Color(0f, 0f, 0f, 0.28f), 8f * s);
        if (k < 0 || k >= _stacks.Count) { Ui.Label(At(578f, 64f, 338f, 240f), "Elige un objeto para ver qué es", 13f * s, Ui.Dim, TextAnchor.MiddleCenter); return; }
        var st = _stacks[k];
        var e = st.entry;
        int n = st.index.Count;
        Ui.Box(At(590f, 76f, 88f, 88f), Ui.Cell, 8f * s);
        Ui.Frame(At(590f, 76f, 88f, 88f), EffectColor(e.effect), 1.6f * s, 8f * s);
        Ui.Icon(At(598f, 84f, 72f, 72f), ItemIcons.Of(e));
        Ui.Label(At(692f, 76f, 216f, 44f), e.name + (n > 1 ? $" ×{n}" : ""), 17f * s, Ui.Text, TextAnchor.UpperLeft, true, true);
        string kind = e.effect == ItemEffect.None ? "Normal" : ItemEffects.IsBlessing(e.effect) ? "Bendito" : "Maldito";
        Ui.Label(At(692f, 122f, 216f, 18f), kind, 13f * s, e.effect == ItemEffect.None ? Ui.Dim : EffectColor(e.effect), TextAnchor.MiddleLeft, true);
        if (n > 1) Ui.Label(At(692f, 142f, 216f, 18f), $"En total {e.value * n} oro · {e.mass * n:0.0} kg", 12f * s, Ui.Dim);

        Ui.Icon(At(592f, 172f, 18f, 18f), ItemIcons.Of("coin"));
        Ui.Label(At(614f, 171f, 80f, 20f), $"{e.value} oro", 13f * s, Ui.Text);
        Ui.Icon(At(696f, 172f, 18f, 18f), ItemIcons.Of("weight"));
        Ui.Label(At(718f, 171f, 80f, 20f), $"{e.mass:0.0} kg", 13f * s, Ui.Text);
        Ui.Icon(At(796f, 172f, 18f, 18f), ItemIcons.Of("bag"));
        Ui.Label(At(818f, 171f, 96f, 20f), e.size == 1 ? "1 hueco" : $"{e.size} huecos", 13f * s, Ui.Text);

        string text = e.effect != ItemEffect.None ? $"{ItemEffects.Name(e.effect)}: {ItemEffects.Describe(e.effect)}, mientras lo lleves"
                    : "Se vende al salir";
        Ui.Label(At(592f, 200f, 314f, 54f), text, 13f * s, e.effect != ItemEffect.None ? EffectColor(e.effect) : Ui.Dim, TextAnchor.UpperLeft, false, true);
    }

    readonly List<(ItemEffect fx, int n)> _active = new List<(ItemEffect, int)>();

    void Effects(float s)
    {
        Ui.Label(At(586f, 312f, 320f, 20f), "Efectos activos", 13f * s, Ui.Accent, TextAnchor.MiddleLeft, true);
        _active.Clear();
        foreach (var e in _inv.Items)
        {
            if (e.effect == ItemEffect.None) continue;
            int i = _active.FindIndex(a => a.fx == e.effect);
            if (i < 0) _active.Add((e.effect, 1)); else _active[i] = (e.effect, _active[i].n + 1);
        }
        const int max = 6;
        if (_active.Count == 0) Ui.Label(At(586f, 334f, 320f, 18f), "Ninguno", 12f * s, Ui.Dim);
        for (int i = 0; i < _active.Count && i < max; i++)
        {
            var (fx, n) = _active[i];
            float y = 334f + i * 19f;
            if (i == max - 1 && _active.Count > max) { Ui.Label(At(586f, y, 320f, 18f), $"y {_active.Count - max + 1} más", 12f * s, Ui.Dim); break; }
            string name = ItemEffects.Name(fx) + (n > 1 ? $" ×{n}" : "");
            Ui.Label(At(586f, y, 320f, 18f), name, 12f * s, EffectColor(fx), TextAnchor.MiddleLeft, true);
            Ui.Label(At(586f + Ui.Width(name, 12f * s, true) / s + 8f, y, 320f, 18f), ItemEffects.Describe(fx), 12f * s, Ui.Dim);
        }
        // Lo que llevas fuera de la bolsa.
        bool has = _hand != null && _hand.IsHolding, lit = has && _hand.Current.IsLit, ember = has && _hand.Ember;
        Ui.Icon(At(586f, 456f, 40f, 40f), ItemIcons.Of(lit ? "torch_lit" : ember ? "torch_ember" : has ? "torch_out" : "hand"));
        Ui.Label(At(632f, 456f, 130f, 40f), lit ? "Antorcha encendida" : ember ? "Antorcha tapada" : has ? "Antorcha apagada" : "Sin antorcha", 12f * s, Ui.Text, TextAnchor.MiddleLeft, false, true);
        if (KeyItem.Held > 0)
        {
            Ui.Icon(At(772f, 456f, 40f, 40f), ItemIcons.Of("key"));
            Ui.Label(At(816f, 456f, 96f, 40f), "Llave de hierro" + (KeyItem.Held > 1 ? $" ×{KeyItem.Held}" : ""), 12f * s, Ui.Text, TextAnchor.MiddleLeft, false, true);
        }
        Ui.Label(At(586f, 504f, 330f, 24f), "Clic der. o X soltar · I cerrar", 11f * s, Ui.Dim, TextAnchor.MiddleLeft);
    }
}
