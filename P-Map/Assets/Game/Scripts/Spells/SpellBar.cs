using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Barra de hechizos del jugador (en la cámara): rueda del ratón o 1-9 eligen, E lanza el elegido.
/// Se llena con los hechizos que se encuentran por el mapa (<see cref="SpellPickup"/>). Dibuja las ranuras abajo.
/// Con un objeto agarrado (F mantenida), la rueda acerca/aleja el objeto y no cambia de hechizo.
/// Enganches para la lógica de juego (Jordi): <see cref="CastRequest"/> (maná, online...), <see cref="Changed"/>, <see cref="Casted"/>.
/// </summary>
public class SpellBar : MonoBehaviour
{
    public const int Slots = 9;

    /// <summary>Qué pasa al pedir lanzar la ranura 'slot'. Por defecto: se lanza en local.</summary>
    public static Func<SpellBar, int, bool> CastRequest = (b, slot) => b.CastSlot(slot);

    [Tooltip("Hechizos con los que empieza (pruebas). En el juego se encuentran por el mapa.")]
    public List<Spell> startingSpells = new List<Spell>();
    [Tooltip("Raíz del jugador. Vacío = la raíz de la jerarquía.")]
    public Transform owner;

    public event Action<SpellBar> Changed;
    public event Action<SpellBar, Spell> Casted;

    readonly Spell[] _spells = new Spell[Slots];
    readonly float[] _ready = new float[Slots];
    public int Selected { get; private set; }
    public Spell Current => _spells[Selected];
    public int Count { get { int n = 0; foreach (var s in _spells) if (s != null) n++; return n; } }
    public Spell Get(int slot) => slot >= 0 && slot < Slots ? _spells[slot] : null;
    public float CooldownLeft(int slot) => Mathf.Max(0f, _ready[slot]);
    public Transform Owner => owner != null ? owner : transform.root;

    Health _health;
    PhysicsGrabber _grabber;
    GUIStyle _style;

    void Awake()
    {
        _health = GetComponentInParent<Health>();
        _grabber = GetComponent<PhysicsGrabber>();
        foreach (var s in startingSpells) Add(s);
        Selected = 0;
    }

    /// <summary>Mete un hechizo en la primera ranura libre (si ya lo tiene, no). Devuelve si cabía.</summary>
    public bool Add(Spell s)
    {
        if (s == null) return false;
        if (Array.IndexOf(_spells, s) >= 0) return false;
        int free = Array.IndexOf(_spells, null);
        if (free < 0) return false;
        _spells[free] = s;
        if (_spells[Selected] == null) Selected = free;
        Changed?.Invoke(this);
        return true;
    }

    public bool Has(Spell s) => Array.IndexOf(_spells, s) >= 0;

    public void Select(int slot)
    {
        if (slot < 0 || slot >= Slots || slot == Selected) return;
        Selected = slot;
        Changed?.Invoke(this);
    }

    /// <summary>Siguiente / anterior ranura con hechizo (la rueda). Si no hay ninguno, no se mueve.</summary>
    public void Cycle(int dir)
    {
        for (int i = 1; i <= Slots; i++)
        {
            int s = ((Selected + dir * i) % Slots + Slots) % Slots;
            if (_spells[s] != null) { Select(s); return; }
        }
    }

    /// <summary>Lanza el hechizo de 'slot' si lo hay y no está en espera.</summary>
    public bool CastSlot(int slot)
    {
        var s = Get(slot);
        if (s == null || _ready[slot] > 0f) return false;
        var fpc = Owner.GetComponent<FirstPersonController>();
        var caster = new SpellCaster { eye = transform, owner = Owner, velocity = fpc != null ? fpc.Velocity : Vector3.zero };
        if (!s.Cast(caster)) return false;
        _ready[slot] = s.cooldown;
        Casted?.Invoke(this, s);
        return true;
    }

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
        bool alive = _health == null || !_health.IsDead;
        if (!alive || mouse == null || kb == null || !FirstPersonController.InputLocked) return;
        bool grabbing = _grabber != null && _grabber.Held != null;
        if (!grabbing)
        {
            float scroll = mouse.scroll.ReadValue().y;
            if (scroll > 0.01f) Cycle(-1);
            else if (scroll < -0.01f) Cycle(1);
        }
        for (int i = 0; i < Slots; i++)
            if (kb[Key.Digit1 + i].wasPressedThisFrame) Select(i);
        if (kb.eKey.wasPressedThisFrame) CastCurrent();
    }

    void OnGUI()
    {
        if (!FirstPersonController.InputLocked) return;
        if (_style == null)
        {
            _style = new GUIStyle(GUI.skin.label) { fontSize = 12, alignment = TextAnchor.LowerCenter, wordWrap = true };
            _style.normal.textColor = Color.white;
        }
        const float size = 54f, gap = 6f;
        float w = Slots * size + (Slots - 1) * gap;
        float x0 = (Screen.width - w) * 0.5f, y = Screen.height - size - 14f;
        var old = GUI.color;
        for (int i = 0; i < Slots; i++)
        {
            var r = new Rect(x0 + i * (size + gap), y, size, size);
            var s = _spells[i];
            bool sel = i == Selected;
            GUI.color = sel ? new Color(1f, 0.9f, 0.5f, 0.95f) : new Color(0f, 0f, 0f, 0.55f);
            GUI.DrawTexture(new Rect(r.x - 2, r.y - 2, r.width + 4, r.height + 4), Texture2D.whiteTexture);
            GUI.color = new Color(0.08f, 0.08f, 0.1f, 0.85f);
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            if (s != null)
            {
                var c = s.color;
                GUI.color = new Color(c.r, c.g, c.b, 0.9f);
                GUI.DrawTexture(new Rect(r.x + 12, r.y + 6, r.width - 24, r.height - 24), Texture2D.whiteTexture);
                float cd = s.cooldown > 0f ? CooldownLeft(i) / s.cooldown : 0f;
                if (cd > 0f)
                {
                    GUI.color = new Color(0f, 0f, 0f, 0.65f);
                    GUI.DrawTexture(new Rect(r.x, r.y, r.width, r.height * cd), Texture2D.whiteTexture);
                }
                GUI.color = Color.white;
                GUI.Label(new Rect(r.x - 8, r.y, r.width + 16, r.height - 1), s.displayName, _style);
            }
            GUI.color = new Color(1f, 1f, 1f, 0.6f);
            GUI.Label(new Rect(r.x + 3, r.y + 1, 14, 14), (i + 1).ToString());
        }
        GUI.color = old;
    }
}
