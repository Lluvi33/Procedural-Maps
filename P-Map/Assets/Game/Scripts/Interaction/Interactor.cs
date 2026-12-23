using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>Algo que se usa con F (coger una antorcha, una manivela, una palanca...).</summary>
public interface IInteractable
{
    /// <summary>Texto que se muestra al mirarlo (p. ej. "Coger antorcha").</summary>
    string GetPrompt(Interactor who);
    bool CanInteract(Interactor who);
    void Interact(Interactor who);
}

/// <summary>Algo que se usa manteniendo F (una manivela): recibe cada frame el tiempo que se mantiene.</summary>
public interface IHoldInteractable : IInteractable
{
    void InteractHold(Interactor who, float dt);
}

/// <summary>
/// Un objeto pequeño que se coge (botín, pergamino, antorcha suelta): no hace falta apuntarle exacto y tiene prioridad sobre
/// el mueble o el suelo en el que está.
/// </summary>
public interface IPickup : IInteractable { }

/// <summary>Algo que, cuando no se puede usar, dice por qué al mirarlo ("Ya conoces: ...", "Cofre vacío"). Null = nada.</summary>
public interface IInteractHint
{
    string GetHint(Interactor who);
}

/// <summary>
/// En la cámara del jugador: mira lo que tienes delante (a ≤ 'reach' m) y con un toque de F lo usa.
/// Dibuja el punto de mira y el texto de la acción.
/// Una pulsación de F hace una sola cosa: si ha servido para usar o coger algo (<see cref="PressUsed"/>), el PhysicsGrabber no
/// agarra nada hasta que se suelte (2026-12-14, queja: coger algo de un cofre se liaba con agarrar el cofre).
/// </summary>
public class Interactor : MonoBehaviour
{
    public float reach = 2.5f;
    [Tooltip("Ayuda de puntería para coger objetos pequeños (IPickup): radio alrededor del punto de mira (m).")]
    public float pickupAssist = 0.15f;
    [Tooltip("Raíz del jugador (sus colliders no cuentan). Vacío = la raíz de la jerarquía.")]
    public Transform owner;

    public IInteractable Current { get; private set; }
    /// <summary>La pulsación de F en curso ya ha servido para usar algo.</summary>
    public bool PressUsed { get; private set; }
    string _hint;
    PhysicsGrabber _grabber;
    public Transform Owner => owner != null ? owner : transform.root;
    HandTorch _hand;
    public HandTorch Hand => _hand != null ? _hand : (_hand = GetComponentInChildren<HandTorch>(true));

    static readonly RaycastHit[] Hits = new RaycastHit[16];
    static readonly RaycastHit[] AssistHits = new RaycastHit[32];
    GUIStyle _style;

    void Awake() => _grabber = GetComponent<PhysicsGrabber>();

    void Update()
    {
        var player = Owner.GetComponent<FirstPersonController>();
        bool alive = player == null || player.CanAct;
        bool busy = _grabber != null && _grabber.Held != null;   // con algo agarrado, la F es para sujetarlo
        var target = alive && !busy ? Find() : null;
        Current = target != null && target.CanInteract(this) ? target : null;
        _hint = Current == null && target is IInteractHint h ? h.GetHint(this) : null;
        var kb = Keyboard.current;
        if (kb == null || !kb.fKey.isPressed) PressUsed = false;
        if (Current == null || kb == null || !FirstPersonController.InputLocked) return;
        if (kb.fKey.wasPressedThisFrame)
        {
            PressUsed = true;
            Current.Interact(this);
        }
        if (kb.fKey.isPressed && Current is IHoldInteractable hold) hold.InteractHold(this, Time.deltaTime);
    }

    /// <summary>
    /// A qué iría la F: lo que está justo en el punto de mira si se puede usar; si no (una mesa, el suelo), el objeto que se
    /// coge más cercano al punto de mira. Si no hay ninguno, lo que se mira aunque ahora no se pueda usar (para el aviso).
    /// </summary>
    IInteractable Find()
    {
        var exact = Look(transform.position, transform.forward, reach, Owner, out _);
        if (exact != null && exact.CanInteract(this)) return exact;
        var near = NearestPickup();
        if (near != null) return near;
        var wall = WallTorch.Aimed(transform.position, transform.forward, reach, 0.25f, Owner);   // no tienen collider
        return wall != null && (exact == null || wall.CanInteract(this)) ? wall : exact;
    }

    /// <summary>Objeto que se coge más cercano al centro de la mira, a ≤ 'pickupAssist' y a la vista.</summary>
    IInteractable NearestPickup()
    {
        Vector3 from = transform.position, dir = transform.forward;
        int n = Physics.SphereCastNonAlloc(from, pickupAssist, dir, AssistHits, reach, ~0, QueryTriggerInteraction.Ignore);
        IInteractable found = null;
        float best = float.MaxValue;
        for (int i = 0; i < n; i++)
        {
            var col = AssistHits[i].collider;
            if (col.transform.IsChildOf(Owner)) continue;
            var p = col.GetComponentInParent<IPickup>();
            if (p == null || !p.CanInteract(this)) continue;
            var to = col.bounds.center - from;
            float off = Vector3.Cross(dir, to).sqrMagnitude;
            if (off >= best) continue;
            // Sin nada en medio: no se coge a través de una pared ni de la tapa de un cofre.
            if (Nearest(from, to.normalized, to.magnitude, Owner, out var h) && h.collider.GetComponentInParent<IPickup>() != p) continue;
            best = off;
            found = p;
        }
        return found;
    }

    /// <summary>Primer objeto que se ve en la dirección dada (ignorando al jugador). Devuelve su IInteractable si lo tiene.</summary>
    public static IInteractable Look(Vector3 from, Vector3 dir, float reach, Transform ignore, out RaycastHit hit)
    {
        hit = default;
        if (!Nearest(from, dir, reach, ignore, out hit)) return null;
        return hit.collider.GetComponentInParent<IInteractable>();
    }

    /// <summary>Golpe más cercano del rayo ignorando la jerarquía 'ignore' y los triggers.</summary>
    public static bool Nearest(Vector3 from, Vector3 dir, float reach, Transform ignore, out RaycastHit hit)
    {
        int n = Physics.RaycastNonAlloc(from, dir, Hits, reach, ~0, QueryTriggerInteraction.Ignore);
        hit = default;
        float best = float.MaxValue;
        for (int i = 0; i < n; i++)
        {
            if (ignore != null && Hits[i].collider.transform.IsChildOf(ignore)) continue;
            if (Hits[i].distance < best) { best = Hits[i].distance; hit = Hits[i]; }
        }
        return best < float.MaxValue;
    }

    void OnGUI()
    {
        if (!FirstPersonController.InputLocked) return;
        if (_style == null)
        {
            _style = new GUIStyle(GUI.skin.label) { fontSize = 16, alignment = TextAnchor.MiddleCenter };
            _style.normal.textColor = Color.white;
        }
        _style.fontSize = Ui.Font(15f);
        float cx = Screen.width * 0.5f, cy = Screen.height * 0.5f;
        var old = GUI.color;
        GUI.color = new Color(1f, 1f, 1f, Current != null ? 0.9f : 0.35f);
        GUI.DrawTexture(new Rect(cx - 2f, cy - 2f, 4f, 4f), Texture2D.whiteTexture);
        GUI.color = old;
        var r = new Rect(0f, cy + 16f * Ui.S, Screen.width, 24f * Ui.S);
        string prompt = Current != null ? Current.GetPrompt(this) : _hint;
        if (string.IsNullOrEmpty(prompt)) return;
        string text = (Current == null || prompt.StartsWith("Mantén") ? "" : "[F] ") + prompt;
        _style.normal.textColor = Color.black;
        GUI.Label(new Rect(r.x + 1, r.y + 1, r.width, r.height), text, _style);
        _style.normal.textColor = Color.white;
        GUI.Label(r, text, _style);
    }
}
