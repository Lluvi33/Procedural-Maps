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
/// En la cámara del jugador: mira lo que tienes delante (a ≤ 'reach' m) y con F lo usa.
/// Dibuja el punto de mira y el texto de la acción.
/// </summary>
public class Interactor : MonoBehaviour
{
    public float reach = 2.5f;
    [Tooltip("Raíz del jugador (sus colliders no cuentan). Vacío = la raíz de la jerarquía.")]
    public Transform owner;

    public IInteractable Current { get; private set; }
    public Transform Owner => owner != null ? owner : transform.root;
    HandTorch _hand;
    public HandTorch Hand => _hand != null ? _hand : (_hand = GetComponentInChildren<HandTorch>(true));

    static readonly RaycastHit[] Hits = new RaycastHit[16];
    GUIStyle _style;

    void Update()
    {
        var player = Owner.GetComponent<FirstPersonController>();
        bool alive = player == null || !player.IsDead;
        Current = alive ? Look(transform.position, transform.forward, reach, Owner, out _) : null;
        if (Current != null && !Current.CanInteract(this)) Current = null;
        if (Current == null) return;
        var kb = Keyboard.current;
        if (kb == null || !FirstPersonController.InputLocked) return;
        if (kb.fKey.wasPressedThisFrame) Current.Interact(this);
        if (kb.fKey.isPressed && Current is IHoldInteractable hold) hold.InteractHold(this, Time.deltaTime);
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
        float cx = Screen.width * 0.5f, cy = Screen.height * 0.5f;
        var old = GUI.color;
        GUI.color = new Color(1f, 1f, 1f, Current != null ? 0.9f : 0.35f);
        GUI.DrawTexture(new Rect(cx - 2f, cy - 2f, 4f, 4f), Texture2D.whiteTexture);
        GUI.color = old;
        if (Current == null) return;
        var r = new Rect(cx - 200f, cy + 18f, 400f, 24f);
        string prompt = Current.GetPrompt(this);
        if (string.IsNullOrEmpty(prompt)) return;
        string text = (prompt.StartsWith("Mantén") ? "" : "[F] ") + prompt;
        _style.normal.textColor = Color.black;
        GUI.Label(new Rect(r.x + 1, r.y + 1, r.width, r.height), text, _style);
        _style.normal.textColor = Color.white;
        GUI.Label(r, text, _style);
    }
}
