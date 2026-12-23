using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Ficha de monstruo (2026-12-23, el usuario: "hay mucho enemigo y no sé ni qué hacen"): la primera vez que tienes delante cada tipo,
/// a un lado de la pantalla sale su nombre, qué hace y cómo tratarlo. Una vez por tipo y por partida. Se añade sola al jugador.
/// </summary>
[RequireComponent(typeof(FirstPersonController))]
public class MonsterCards : MonoBehaviour
{
    public float range = 16f;
    public float showTime = 8f;

    static readonly HashSet<string> Known = new HashSet<string>();

    static readonly Dictionary<string, (string title, string does, string tip)> Texts = new Dictionary<string, (string, string, string)>
    {
        ["Golem"] = ("Golem", "Lento y fuerte. Va a por ti si te ve o te oye.", "Rómpele la vista: puertas, esquinas y escondites."),
        ["Cinder"] = ("Cinder", "Está en llamas: prende todo lo que toca, también a ti.", "El agua le apaga y le duele. Aléjalo del aceite y los barriles."),
        ["Sentinel"] = ("Sentinel", "Parece una armadura expuesta. Se mueve cuando no la tienes a la vista.", "Aléjate andando hacia atrás: mientras salga en pantalla, no se mueve."),
        ["Gloom"] = ("Gloom", "Huye de la luz y ataca a oscuras.", "Con la antorcha encendida no se acerca. Tapada, sí."),
        ["Snuffer"] = ("Snuffer", "Apaga todos los fuegos que encuentra; de un golpe, también el tuyo.", "Recuerda dónde queda un brasero. Es lento."),
        ["Listener"] = ("Listener", "Ciego: te sigue solo por el ruido.", "Agáchate y no corras. Tira algo lejos para despistarlo."),
        ["Guardian"] = ("Guardián", "Ronda lejos del tesoro, pero lo nota si alguien lo coge.", "Con el objeto en brazos te alcanza si andas, no si corres: guarda stamina."),
        ["Screamer"] = ("Screamer", "Si te ve de cerca grita: caen las rejas y viene quien lo oiga.", "Que no te vea de cerca. Si abre la boca, sal antes de que caigan las rejas."),
        ["Brutus"] = ("Brutus", "Se planta, bufa y carga en línea recta: rompe todo lo que pilla.", "Apártate de su línea. Contra una pared se queda aturdido."),
        ["Dozer"] = ("Dozer", "Anda dormido. Si lo despiertas, corre más que tú y pega muy fuerte.", "Pasa agachado y no lo toques."),
        ["Boomer"] = ("Boomer", "Se hincha y suelta una onda que tira al suelo y lanza los objetos.", "Cuando zumbe, ponte detrás de una pared."),
        ["Mimic"] = ("Mimic", "Era un cofre. Muerde y te persigue a saltos.", "Es de madera: el fuego le hace daño. Suelta buen botín."),
    };

    readonly Queue<string> _queue = new Queue<string>();
    string _show;
    float _t, _next;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetKnown() => Known.Clear();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void AutoAdd()
    {
        foreach (var p in FindObjectsByType<FirstPersonController>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (p.GetComponent<MonsterCards>() == null) p.gameObject.AddComponent<MonsterCards>();
    }

    void Update()
    {
        if (_show != null && (_t += Time.deltaTime) > showTime) _show = null;
        if (_show == null && _queue.Count > 0) { _show = _queue.Dequeue(); _t = 0f; }
        if (Time.time < _next) return;
        _next = Time.time + 0.25f;
        var cam = Camera.main;
        if (cam == null) return;
        foreach (var m in MonsterAI.All)
        {
            if (m == null || !m.isActiveAndEnabled || m.Current == MonsterAI.State.Dead) continue;
            string kind = m.KindName;
            if (Known.Contains(kind) || !Texts.ContainsKey(kind)) continue;
            if (m.TryGetComponent<Mimic>(out var mimic) && !mimic.IsAwake) continue;   // que no lo delate
            if (m.TryGetComponent<SentinelTraits>(out var statue) && statue.Posed) continue;
            var p = m.transform.position + Vector3.up * 1.2f;
            var v = cam.WorldToViewportPoint(p);
            if (v.z <= 0f || v.z > range || v.x < 0.08f || v.x > 0.92f || v.y < 0f || v.y > 1f) continue;
            if (!FireSystem.Clear(cam.transform.position, p, this, m)) continue;
            Known.Add(kind);
            _queue.Enqueue(kind);
            PlaytestLog.Write("MONSTRUO", $"Primera vez que ve a {kind}, a {v.z:0} m (sale su ficha).");
        }
    }

    void OnGUI()
    {
        if (_show == null || !FirstPersonController.InputLocked || Event.current.type != EventType.Repaint) return;
        var c = Texts[_show];
        float s = Ui.S, w = 300f * s, h = 128f * s;
        float a = Mathf.Clamp01(Mathf.Min(_t / 0.25f, (showTime - _t) / 0.6f));
        var r = new Rect(Screen.width - w - 16f * s + (1f - a) * 24f * s, Screen.height * 0.3f, w, h);
        Color Fade(Color k) { k.a *= a; return k; }
        Ui.Box(r, Fade(Ui.Back), 8f * s);
        Ui.Box(new Rect(r.x, r.y + 10f * s, 4f * s, h - 20f * s), Fade(Ui.Bad), 2f * s);
        float x = r.x + 16f * s, tw = w - 28f * s;
        Ui.Label(new Rect(x, r.y + 8f * s, tw, 24f * s), c.title, 18f * s, Fade(Ui.Accent), TextAnchor.MiddleLeft, true);
        Ui.Label(new Rect(x, r.y + 36f * s, tw, 40f * s), c.does, 13f * s, Fade(Ui.Text), TextAnchor.UpperLeft, false, true);
        Ui.Label(new Rect(x, r.y + 80f * s, tw, 40f * s), c.tip, 13f * s, Fade(Ui.Dim), TextAnchor.UpperLeft, false, true);
    }
}
