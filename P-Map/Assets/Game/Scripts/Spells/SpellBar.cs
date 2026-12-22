using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Barra del jugador (en la cámara). 2026-12-16 (petición: "en el primer slot el arma melee (espada); en los siguientes, los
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
    [Tooltip("Nombre del arma del primer hueco.")]
    public string meleeName = "Espada";
    [Tooltip("Raíz del jugador. Vacío = la raíz de la jerarquía.")]
    public Transform owner;

    public event Action<SpellBar> Changed;
    public event Action<SpellBar, Spell> Casted;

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
    GUIStyle _style, _countStyle, _nameStyle;

    void Awake()
    {
        _health = GetComponentInParent<Health>();
        _grabber = GetComponent<PhysicsGrabber>();
        _sword = GetComponentInChildren<HandSword>(true);
        foreach (var s in startingSpells) Add(s);
        Selected = MeleeSlot;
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
        Changed?.Invoke(this);
        return true;
    }

    public void Select(int slot)
    {
        if (slot < 0 || slot >= Slots || slot == Selected) return;
        if (slot != MeleeSlot && _spells[slot] == null) return;   // hueco vacío: no se elige
        Selected = slot;
        Changed?.Invoke(this);
    }

    /// <summary>Siguiente / anterior hueco con algo (la rueda): el arma y los montones.</summary>
    public void Cycle(int dir)
    {
        for (int i = 1; i <= Slots; i++)
        {
            int s = ((Selected + dir * i) % Slots + Slots) % Slots;
            if (s == MeleeSlot || _spells[s] != null) { Select(s); return; }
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
        for (int i = slot; i < Slots - 1; i++) { _spells[i] = _spells[i + 1]; _counts[i] = _counts[i + 1]; _ready[i] = _ready[i + 1]; }
        _spells[Slots - 1] = null; _counts[Slots - 1] = 0; _ready[Slots - 1] = 0f;
        if (Selected > slot) Selected--;
        else if (Selected == slot) Selected = MeleeSlot;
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
        if (!alive || mouse == null || kb == null || !FirstPersonController.InputLocked) return;
        bool grabbing = _grabber != null && _grabber.Held != null;
        if (!grabbing)
        {
            float scroll = mouse.scroll.ReadValue().y;
            if (scroll > 0.01f) Cycle(-1);
            else if (scroll < -0.01f) Cycle(1);
            if (mouse.leftButton.wasPressedThisFrame) UseCurrent();   // con algo agarrado, el clic lo lanza (PhysicsGrabber)
        }
        for (int i = 0; i < Slots; i++)
            if (kb[Key.Digit1 + i].wasPressedThisFrame) Select(i);
        if (kb.f8Key.wasPressedThisFrame) foreach (var s in testScrolls) Add(s);
    }

    void OnGUI()
    {
        if (!FirstPersonController.InputLocked) return;
        if (_style == null)
        {
            _style = new GUIStyle(GUI.skin.label) { fontSize = 11, alignment = TextAnchor.UpperCenter, wordWrap = true };
            _style.normal.textColor = Color.white;
            _countStyle = new GUIStyle(GUI.skin.label) { fontSize = 15, fontStyle = FontStyle.Bold, alignment = TextAnchor.LowerCenter };
            _countStyle.normal.textColor = Color.white;
        }
        const float size = 54f, gap = 6f;
        float w = Slots * size + (Slots - 1) * gap;
        float x0 = (Screen.width - w) * 0.5f, y = Screen.height - size - 24f;
        var old = GUI.color;
        if (!MeleeSelected && Current != null)
        {
            // Lo que se va a lanzar, con su color.
            if (_nameStyle == null) _nameStyle = new GUIStyle(_countStyle) { fontSize = 19 };
            string what = $"{Current.displayName} ×{_counts[Selected]}";
            GUI.color = Color.black;
            GUI.Label(new Rect(x0 + 1.5f, y - 57.5f, w, 28), what, _nameStyle);
            GUI.color = Color.Lerp(Current.color, Color.white, 0.25f);
            GUI.Label(new Rect(x0, y - 59f, w, 28), what, _nameStyle);
        }
        for (int i = 0; i < Slots; i++)
        {
            var r = new Rect(x0 + i * (size + gap), y, size, size);
            bool sel = i == Selected;
            GUI.color = sel ? new Color(1f, 0.9f, 0.5f, 0.95f) : new Color(0f, 0f, 0f, 0.55f);
            GUI.DrawTexture(new Rect(r.x - 2, r.y - 2, r.width + 4, r.height + 4), Texture2D.whiteTexture);
            GUI.color = new Color(0.08f, 0.08f, 0.1f, 0.85f);
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            if (i == MeleeSlot)
            {
                // La espada: una hoja en diagonal (gris) y la espera entre golpes.
                GUI.color = new Color(0.75f, 0.77f, 0.82f, 0.95f);
                var m = GUI.matrix;
                GUIUtility.RotateAroundPivot(-45f, r.center);
                GUI.DrawTexture(new Rect(r.center.x - 3, r.y + 8, 6, r.height - 22), Texture2D.whiteTexture);
                GUI.color = new Color(0.6f, 0.45f, 0.2f, 0.95f);
                GUI.DrawTexture(new Rect(r.center.x - 10, r.y + r.height - 18, 20, 4), Texture2D.whiteTexture);
                GUI.matrix = m;
                float cd = _sword != null && _sword.cooldown > 0f ? _sword.Cooldown / _sword.cooldown : 0f;
                if (cd > 0f)
                {
                    GUI.color = new Color(0f, 0f, 0f, 0.55f);
                    GUI.DrawTexture(new Rect(r.x, r.y, r.width, r.height * cd), Texture2D.whiteTexture);
                }
                GUI.color = Color.white;
                GUI.Label(new Rect(r.x - 8, r.y + r.height - 16, r.width + 16, 16), meleeName, _style);
            }
            else if (_spells[i] != null)
            {
                var s = _spells[i];
                var c = s.color;
                // Pergamino: rollo del color del hechizo.
                GUI.color = new Color(0.86f, 0.78f, 0.6f, 0.95f);
                GUI.DrawTexture(new Rect(r.x + 9, r.y + 14, r.width - 18, 14), Texture2D.whiteTexture);
                GUI.color = new Color(c.r, c.g, c.b, 0.95f);
                GUI.DrawTexture(new Rect(r.center.x - 3, r.y + 12, 6, 18), Texture2D.whiteTexture);
                float cd = s.cooldown > 0f ? CooldownLeft(i) / s.cooldown : 0f;
                if (cd > 0f)
                {
                    GUI.color = new Color(0f, 0f, 0f, 0.65f);
                    GUI.DrawTexture(new Rect(r.x, r.y, r.width, r.height * cd), Texture2D.whiteTexture);
                }
                GUI.color = Color.white;
                GUI.Label(new Rect(r.x - 8, r.y + 30, r.width + 16, 14), s.displayName, _style);
                // Cantidad, abajo.
                GUI.Label(new Rect(r.x, r.y + r.height - 6, r.width, 22), $"×{_counts[i]}", _countStyle);
            }
            GUI.color = new Color(1f, 1f, 1f, 0.6f);
            GUI.Label(new Rect(r.x + 3, r.y + 1, 14, 14), (i + 1).ToString());
        }
        GUI.color = old;
    }
}
