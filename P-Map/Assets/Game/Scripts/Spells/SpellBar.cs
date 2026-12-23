using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Barra del jugador (en la cámara).
/// 2026-12-23 (elegido por el usuario: "preparar y lanzar", quemando el pergamino, y pociones en la misma barra): la mano derecha va
/// vacía. Mantener el clic derecho saca lo elegido (pergamino o poción) y al soltarlo se guarda sin gastar nada. Con ello en la mano, el
/// clic izquierdo lo usa: la antorcha se acerca al papel, lo prende y sale el hechizo (<see cref="Burning"/>: mientras, la antorcha no
/// sirve para otra cosa). Hace falta tu antorcha encendida (tapada se destapa sola) u otro fuego muy cerca (<see cref="fireReach"/>); si se
/// apaga a medias, no se gasta. Sin nada en la mano derecha, mantener el clic izquierdo aprieta la antorcha contra lo que miras
/// (<see cref="TorchPress"/>). Los huecos no se corren al gastarse: el elegido se queda vacío.
/// <see cref="swordMode"/> vuelve a lo de antes, que es lo que cuenta el resto de este texto:
/// 2026-12-16 (petición: "en el primer slot el arma melee (espada); en los siguientes, los
/// pergaminos, que se acumulan según la cantidad que tienes de cada uno (sale el número abajo); son de un solo uso y se
/// encuentran por el mapa igual que el loot"):
/// - Hueco 1: el arma (la espada, <see cref="HandSword"/>). Siempre está.
/// - Huecos 2-9: un montón por tipo de pergamino (<see cref="Spell"/>) con su cantidad. Cada uso gasta uno; al acabarse
///   el montón desaparece y los de la derecha se corren.
/// Controles: rueda o 1-9 eligen; clic izquierdo usa lo elegido (espadazo o leer el pergamino). Con algo agarrado (F
/// mantenida) la rueda acerca/aleja el objeto y el clic lo lanza. F8 (pruebas) da un pergamino de cada <see cref="testScrolls"/>.
/// Antes: barra de hechizos que se aprendían (sin gastarse) y se lanzaban con E; la espada iba siempre en el clic izquierdo.
/// Enganches para la lógica de juego (Jordi): <see cref="CastRequest"/>, <see cref="Changed"/>, <see cref="Casted"/>.
/// </summary>
public class SpellBar : MonoBehaviour
{
    public const int Slots = 9;
    /// <summary>Hueco del arma (el primero).</summary>
    public const int MeleeSlot = 0;

    /// <summary>Qué pasa al pedir usar el pergamino del hueco 'slot'. Por defecto: se lee en local.</summary>
    public static Func<SpellBar, int, bool> CastRequest = (b, slot) => b.CastSlot(slot);

    [Tooltip("Pergaminos con los que empieza (uno por entrada). En el juego se encuentran por el mapa.")]
    public List<Spell> startingSpells = new List<Spell>();
    [Tooltip("Pruebas: F8 da uno de cada.")]
    public List<Spell> testScrolls = new List<Spell>();
    [Tooltip("Marcado: el reparto de antes (espada en el primer hueco, todo con el clic izquierdo, antorcha en la derecha). " +
             "Sin marcar: antorcha a la izquierda, pergaminos y pociones a la derecha.")]
    public bool swordMode;
    [Tooltip("Segundos en sacar lo elegido (clic derecho).")]
    public float drawTime = 0.18f;
    [Tooltip("Segundos que tarda la antorcha en llegar al pergamino (o el pergamino al fuego de al lado).")]
    public float touchTime = 0.3f;
    [Tooltip("A qué distancia de los ojos vale un fuego que no es tu antorcha (brasero, antorcha de pared, mueble ardiendo).")]
    public float fireReach = 1.4f;
    [Tooltip("Nombre del arma del primer hueco.")]
    public string meleeName = "Espada";
    [Tooltip("Raíz del jugador. Vacío = la raíz de la jerarquía.")]
    public Transform owner;

    public event Action<SpellBar> Changed;
    public event Action<SpellBar, Spell> Casted;
    /// <summary>Empieza a usarse: el papel prende, o el primer trago.</summary>
    public event Action<SpellBar, Spell> Started;

    readonly Spell[] _spells = new Spell[Slots];   // el 0 siempre vacío: es el arma
    readonly int[] _counts = new int[Slots];
    readonly float[] _ready = new float[Slots];
    public int Selected { get; private set; }
    public bool MeleeSelected => Selected == MeleeSlot;
    /// <summary>Pergamino elegido (null si está elegida el arma).</summary>
    public Spell Current => _spells[Selected];
    /// <summary>Tipos de pergamino distintos que lleva.</summary>
    public int Count { get { int n = 0; foreach (var s in _spells) if (s != null) n++; return n; } }
    public Spell Get(int slot) => slot >= 0 && slot < Slots ? _spells[slot] : null;
    public int CountAt(int slot) => slot >= 0 && slot < Slots ? _counts[slot] : 0;
    /// <summary>Cuántos pergaminos de este tipo lleva.</summary>
    public int Total(Spell s) { int i = Array.IndexOf(_spells, s); return s != null && i >= 0 ? _counts[i] : 0; }
    public bool Has(Spell s) => Total(s) > 0;
    public float CooldownLeft(int slot) => Mathf.Max(0f, _ready[slot]);
    public Transform Owner => owner != null ? owner : transform.root;

    Health _health;
    PhysicsGrabber _grabber;
    HandSword _sword;
    HandTorch _hand;
    float _use = -1f, _hintUntil;
    bool _started, _ownFire;
    Flammable _otherFire;
    string _hint;

    /// <summary>Mantiene el clic derecho con algo elegido: lo tiene en la mano.</summary>
    public bool Aiming { get; private set; }
    /// <summary>0 = guardado, 1 = en la mano.</summary>
    public float Drawn { get; private set; }
    public bool Using => _use >= 0f;
    /// <summary>La antorcha está ocupada prendiendo el pergamino: no pinta, no quema, no se lanza ni se tapa.</summary>
    public bool Burning => Using && _ownFire;
    /// <summary>El fuego de al lado con el que se quema (null = la propia antorcha, o no hace falta).</summary>
    public Flammable OtherFire => Using ? _otherFire : null;
    /// <summary>Se aprieta la antorcha contra lo que se mira (clic izquierdo sin nada en la derecha).</summary>
    public bool TorchPress { get; private set; }
    /// <summary>0-1: la llama y el papel se acercan.</summary>
    public float Touch => !Using ? 0f : !NeedsTouch ? 1f : Mathf.Clamp01(_use / Mathf.Max(0.01f, touchTime));
    /// <summary>0-1: el papel se consume, o el trago.</summary>
    public float UseProgress => !Using || Current == null ? 0f : Mathf.Clamp01((_use - (NeedsTouch ? touchTime : 0f)) / Mathf.Max(0.01f, Current.UseTime));
    bool NeedsTouch => Current != null && Current.NeedsFire;

    void Awake()
    {
        _health = GetComponentInParent<Health>();
        _grabber = GetComponent<PhysicsGrabber>();
        _sword = GetComponentInChildren<HandSword>(true);
        foreach (var s in startingSpells) Add(s);
        Selected = swordMode ? MeleeSlot : 1;
    }

    /// <summary>¿Cabe uno más de este pergamino? (ya lleva alguno, o queda un hueco libre)</summary>
    public bool CanAdd(Spell s) => s != null && (Has(s) || FreeSlot() >= 0);

    int FreeSlot()
    {
        for (int i = 1; i < Slots; i++) if (_spells[i] == null) return i;
        return -1;
    }

    /// <summary>Suma 'n' pergaminos: a su montón si ya lo hay, si no en el primer hueco libre. Devuelve si cabían.</summary>
    public bool Add(Spell s, int n = 1)
    {
        if (s == null || n <= 0) return false;
        int i = Array.IndexOf(_spells, s);
        if (i < 0)
        {
            i = FreeSlot();
            if (i < 0) return false;
            _spells[i] = s;
            _counts[i] = 0;
            _ready[i] = 0f;
        }
        _counts[i] += n;
        if (!swordMode && !Using && Current == null) Selected = i;   // con la mano vacía, queda elegido lo que coges
        Changed?.Invoke(this);
        return true;
    }

    public void Select(int slot)
    {
        if (slot < 0 || slot >= Slots || slot == Selected) return;
        if (swordMode ? slot != MeleeSlot && _spells[slot] == null : slot == MeleeSlot) return;   // sin espada, un hueco vacío = mano vacía
        Selected = slot;
        Changed?.Invoke(this);
    }

    /// <summary>Siguiente / anterior hueco con algo (la rueda): el arma y los montones.</summary>
    public void Cycle(int dir)
    {
        for (int i = 1; i <= Slots; i++)
        {
            int s = ((Selected + dir * i) % Slots + Slots) % Slots;
            if ((s == MeleeSlot && swordMode) || _spells[s] != null) { Select(s); return; }
        }
    }

    /// <summary>Lee (lanza) un pergamino del hueco 'slot' si lo hay y no está en espera, y lo gasta.</summary>
    public bool CastSlot(int slot)
    {
        var s = Get(slot);
        if (slot == MeleeSlot || s == null || _counts[slot] <= 0 || _ready[slot] > 0f) return false;
        var fpc = Owner.GetComponent<FirstPersonController>();
        var caster = new SpellCaster { eye = transform, owner = Owner, velocity = fpc != null ? fpc.Velocity : Vector3.zero };
        if (!s.Cast(caster)) return false;
        _ready[slot] = s.cooldown;
        _counts[slot]--;
        if (_counts[slot] <= 0) RemoveSlot(slot);
        Casted?.Invoke(this, s);
        Changed?.Invoke(this);
        return true;
    }

    /// <summary>
    /// Quita el montón vacío y corre los de la derecha. Si era el elegido, vuelve a la espada (2026-12-22: antes quedaba elegido el
    /// pergamino de al lado y el siguiente clic lo gastaba sin querer).
    /// </summary>
    void RemoveSlot(int slot)
    {
        if (!swordMode) { _spells[slot] = null; _ready[slot] = 0f; return; }   // cada cosa sigue en su número
        for (int i = slot; i < Slots - 1; i++) { _spells[i] = _spells[i + 1]; _counts[i] = _counts[i + 1]; _ready[i] = _ready[i + 1]; }
        _spells[Slots - 1] = null; _counts[Slots - 1] = 0; _ready[Slots - 1] = 0f;
        if (Selected > slot) Selected--;
        else if (Selected == slot)
        {
            Selected = MeleeSlot;
        }
    }

    /// <summary>Usa lo elegido: espadazo (hueco 1) o leer el pergamino.</summary>
    public bool UseCurrent()
    {
        if (_sword == null) _sword = GetComponentInChildren<HandSword>(true);   // fuera de Play (tests) no hay Awake
        if (MeleeSelected) return _sword != null && HandSword.SwingRequest(_sword);
        return CastRequest(this, Selected);
    }

    /// <summary>Compatibilidad: lanzar el pergamino elegido.</summary>
    public bool CastCurrent() => CastRequest(this, Selected);

    /// <summary>Pasa el tiempo de espera (público para los tests).</summary>
    public void Tick(float dt)
    {
        for (int i = 0; i < Slots; i++) if (_ready[i] > 0f) _ready[i] -= dt;
    }

    void Update()
    {
        Tick(Time.deltaTime);
        var mouse = Mouse.current;
        var kb = Keyboard.current;
        bool alive = _health == null || (!_health.IsDead && !(_health.TryGetComponent<FirstPersonController>(out var fpc) && fpc.IsDown));
        bool grabbing = _grabber != null && _grabber.Held != null;
        bool input = alive && mouse != null && kb != null && FirstPersonController.InputLocked;
        if (!swordMode) Hands(input && !grabbing, mouse, Time.deltaTime);
        if (!input) return;
        if (!grabbing && !Using)
        {
            float scroll = mouse.scroll.ReadValue().y;
            if (scroll > 0.01f) Cycle(-1);
            else if (scroll < -0.01f) Cycle(1);
            // Con algo agarrado, el clic lo lanza (PhysicsGrabber).
            if (swordMode && mouse.leftButton.wasPressedThisFrame) UseCurrent();
        }
        int off = swordMode ? 0 : 1;   // sin espada, el 1 es el primer hueco
        if (!Using)
            for (int i = 0; i + off < Slots; i++)
                if (kb[Key.Digit1 + i].wasPressedThisFrame) Select(i + off);
        if (kb.f8Key.wasPressedThisFrame) foreach (var s in testScrolls) Add(s);
    }

    // ------------------------------------------------------------------ las dos manos

    void Hands(bool can, Mouse mouse, float dt)
    {
        if (!can)
        {
            _use = -1f;   // muerto, tirado, con algo en brazos o con la bolsa abierta: se queda sin gastar
            Aiming = TorchPress = false;
            Drawn = Mathf.MoveTowards(Drawn, 0f, dt / Mathf.Max(0.01f, drawTime));
            return;
        }
        if (Using) UseStep(dt);
        Aiming = mouse.rightButton.isPressed && Current != null;
        Drawn = Mathf.MoveTowards(Drawn, Aiming || Using ? 1f : 0f, dt / Mathf.Max(0.01f, drawTime));
        if (mouse.leftButton.wasPressedThisFrame && !Using)
        {
            if (Aiming) StartUse();
            else TorchPress = true;
        }
        if (Aiming || Using || !mouse.leftButton.isPressed) TorchPress = false;
    }

    /// <summary>Empieza a quemar el pergamino o a beber la poción. No se gasta hasta el final.</summary>
    void StartUse()
    {
        var s = Current;
        if (s == null || _ready[Selected] > 0f) return;
        string why = s.WhyNot(Owner);
        if (why != null) { Hint(why); return; }
        _ownFire = false;
        _otherFire = null;
        if (s.NeedsFire && !FindFire()) { Hint("Necesitas fuego: tu antorcha encendida, o una llama muy cerca"); return; }
        _use = 0f;
        _started = false;
    }

    void UseStep(float dt)
    {
        var s = Current;
        if (s == null) { _use = -1f; return; }
        _use += dt;
        if (s.NeedsFire && !FireStill()) { _use = -1f; Hint("Se ha apagado antes de prender el pergamino"); return; }
        if (!_started && Touch >= 1f) { _started = true; Started?.Invoke(this, s); }
        if (UseProgress < 1f) return;
        int slot = Selected;
        CastRequest(this, slot);   // todavía 'Using': quien escucha sabe que se ha quemado
        _use = -1f;
    }

    HandTorch Hand => _hand != null ? _hand : (_hand = GetComponentInChildren<HandTorch>(true));

    /// <summary>La antorcha propia (encendida o tapada), o el fuego más cercano a <see cref="fireReach"/> m, delante y sin pared en medio.</summary>
    bool FindFire()
    {
        if (Hand != null && Hand.IsHolding && (Hand.Current.IsLit || Hand.Ember)) { _ownFire = true; return true; }
        float best = fireReach;
        foreach (var f in Flammable.All)
        {
            if (f == null || !f.IsBurning || f.transform.IsChildOf(Owner)) continue;
            var p = f.ContactPoint(transform.position);
            var to = p - transform.position;
            float d = Mathf.Max(0f, to.magnitude - f.catchRadius);
            if (d >= best || Vector3.Dot(to.normalized, transform.forward) < 0.3f || !FireSystem.Clear(transform.position, p, this, f)) continue;
            best = d;
            _otherFire = f;
        }
        return _otherFire != null;
    }

    bool FireStill()
    {
        if (!_ownFire) return _otherFire != null && _otherFire.IsBurning && Vector3.Distance(_otherFire.ContactPoint(transform.position), transform.position) - _otherFire.catchRadius < fireReach + 0.6f;
        return Hand != null && Hand.IsHolding && (Hand.Current.IsLit || Hand.Ember);
    }

    void Hint(string text) { _hint = text; _hintUntil = Time.time + 2.2f; }

    // ------------------------------------------------------------------ pantalla

    void OnGUI()
    {
        if (!FirstPersonController.InputLocked || Event.current.type != EventType.Repaint) return;
        float s = Ui.S, size = 50f * s, gap = 5f * s, big = 60f * s, split = 18f * s;
        int n = Slots - 1;
        float w = big + split + n * size + (n - 1) * gap;
        float x = (Screen.width - w) * 0.5f, bottom = Screen.height - 18f * s;
        Weapon(new Rect(x, bottom - big, big, big), s);
        float x1 = x + big + split;
        if (Current != null)
        {
            // Lo que se va a lanzar, con su color.
            var c = Color.Lerp(Current.color, Color.white, 0.3f);
            c.a = 1f;
            Ui.Label(new Rect(x1, bottom - size - 34f * s, n * (size + gap), 24f * s), Current.displayName, 17f * s, c, TextAnchor.MiddleLeft, true);
        }
        if (!swordMode)
        {
            string help = Time.time < _hintUntil ? _hint : Aiming && !Using ? $"Clic izq.: {Current.Verb}  ·  suelta para guardarlo" : null;
            if (help != null) Ui.Label(new Rect(0f, Screen.height * 0.5f + 62f * s, Screen.width, 24f * s), help, 15f * s, Time.time < _hintUntil ? Ui.Bad : Ui.Text, TextAnchor.MiddleCenter, true);
        }
        for (int i = 1; i < Slots; i++) Slot(i, new Rect(x1 + (i - 1) * (size + gap), bottom - size, size, size), s);
    }

    void Weapon(Rect r, float s)
    {
        if (_sword == null) _sword = GetComponentInChildren<HandSword>(true);
        if (_hand == null) _hand = GetComponentInChildren<HandTorch>(true);
        bool on = !swordMode || MeleeSelected;
        Ui.Box(r, Ui.Back, 8f * s);
        string id = "sword", label = meleeName;
        if (!swordMode)
        {
            bool has = _hand != null && _hand.IsHolding, lit = has && _hand.Current.IsLit, ember = has && _hand.Ember;
            id = lit ? "torch_lit" : ember ? "torch_ember" : has ? "torch_out" : "hand";
            label = lit ? "" : ember ? "Tapada" : has ? "Apagada" : "Sin antorcha";
        }
        float pad = 7f * s;
        Ui.Icon(new Rect(r.x + pad, r.y + pad, r.width - 2f * pad, r.height - 2f * pad), ItemIcons.Of(id));
        float cd = swordMode && _sword != null ? _sword.Cooldown / Mathf.Max(0.01f, _sword.cooldown) : 0f;
        if (cd > 0f) Ui.Box(new Rect(r.x, r.y + r.height * (1f - cd), r.width, r.height * cd), new Color(0f, 0f, 0f, 0.45f), 8f * s);
        Ui.Frame(r, on ? Ui.Accent : Ui.Line, 2f * s, 8f * s);
        if (label != "") Ui.Label(new Rect(r.x - 30f * s, r.y - 20f * s, r.width + 60f * s, 18f * s), label, 12f * s, Ui.Dim, TextAnchor.MiddleCenter);
    }

    void Slot(int i, Rect r, float s)
    {
        var sp = _spells[i];
        bool sel = i == Selected && (sp != null || !swordMode);
        Ui.Box(r, sp != null ? Ui.Back : new Color(0f, 0f, 0f, 0.32f), 6f * s);
        if (sp != null)
        {
            float pad = 6f * s;
            Ui.Icon(new Rect(r.x + pad, r.y + pad, r.width - 2f * pad, r.height - 2f * pad), ItemIcons.Of(sp), sel ? 1f : 0.75f);
            float cd = sp.cooldown > 0f ? CooldownLeft(i) / sp.cooldown : 0f;
            if (cd > 0f) Ui.Box(new Rect(r.x, r.y + r.height * (1f - Mathf.Min(1f, cd)), r.width, r.height * Mathf.Min(1f, cd)), new Color(0f, 0f, 0f, 0.6f), 6f * s);
            if (_counts[i] > 1) Ui.Label(new Rect(r.x, r.yMax - 19f * s, r.width - 5f * s, 17f * s), $"×{_counts[i]}", 14f * s, Ui.Text, TextAnchor.MiddleRight, true);
            var c = Color.Lerp(sp.color, Color.white, 0.2f);
            c.a = 1f;
            Ui.Frame(r, sel ? c : Ui.Line, (sel ? 2.5f : 1.2f) * s, 6f * s);
        }
        else if (sel) Ui.Frame(r, Ui.Dim, 1.8f * s, 6f * s);   // mano vacía
        Ui.Label(new Rect(r.x + 5f * s, r.y + 2f * s, 14f * s, 14f * s), (swordMode ? i + 1 : i).ToString(), 11f * s, sp != null ? Ui.Dim : new Color(1f, 1f, 1f, 0.25f));
    }
}
