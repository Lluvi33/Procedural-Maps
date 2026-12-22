using UnityEngine;

/// <summary>
/// Reglas de ocultación del jugador (2026-12-22, petición: "no existe mecánica de ocultación... inspírate en el sistema de REPO").
/// Lo visible que es según la postura y la luz. Se ajusta en Assets/Game/Resources/Stealth/StealthSettings (lo crea StealthSetup
/// al abrir Unity; sin él valen los valores de aquí).
/// </summary>
[CreateAssetMenu(menuName = "Dungeon Looter/Ocultación (jugador)")]
public class StealthSettings : ScriptableObject
{
    [System.Serializable]
    public class Stance
    {
        [Tooltip("Hasta dónde le ven, respecto a la vista del monstruo.")]
        public float range = 1f;
        [Tooltip("Segundos a la vista para que le detecten (cerca, con luz normal y el cuerpo entero a la vista).")]
        public float detectionTime = 1f;
        [Tooltip("A menos de estos metros le notan enseguida aunque no miren (sin nada en medio).")]
        public float proximity = 3.5f;
    }

    public Stance standing = new Stance { range = 1f, detectionTime = 1f, proximity = 3.5f };
    public Stance crouching = new Stance { range = 0.8f, detectionTime = 2.5f, proximity = 2f };
    public Stance prone = new Stance { range = 0.6f, detectionTime = 3.5f, proximity = 1.4f };
    [Tooltip("Dentro de un escondite. Proximidad menor que en la referencia (2 m): si no, un monstruo que pasa al lado te encontraría siempre.")]
    public Stance hidden = new Stance { range = 0.4f, detectionTime = 5f, proximity = 0.8f };

    [Header("Luz (multiplica la detección)")]
    public float darkness = 0.15f;
    public float dim = 0.4f;
    public float lit = 1f;
    public float ownTorch = 1.3f;

    [Header("Detección")]
    [Tooltip("Por la espalda, la proximidad cuenta esto.")]
    public float behind = 0.6f;
    [Tooltip("Con contacto visual real, como mucho tarda esto en detectarte (que no se pueda ser invisible).")]
    public float slowestDetection = 20f;
    public float suspicionAt = 0.25f;
    [Tooltip("Con esto va a mirar.")]
    public float investigateAt = 0.6f;
    [Tooltip("Segundos tras golpear o usar un pergamino en los que no cuenta como escondido.")]
    public float actionReveals = 1.5f;
    public bool showHud = true;

    static StealthSettings _current;
    public static StealthSettings Current
    {
        get
        {
            if (_current == null) _current = Resources.Load<StealthSettings>("Stealth/StealthSettings");
            if (_current == null) _current = CreateInstance<StealthSettings>();
            return _current;
        }
    }

    public Stance Of(PlayerVisibility.Stance s) => s switch
    {
        PlayerVisibility.Stance.Crouching => crouching,
        PlayerVisibility.Stance.Prone => prone,
        PlayerVisibility.Stance.Hidden => hidden,
        _ => standing,
    };
}
