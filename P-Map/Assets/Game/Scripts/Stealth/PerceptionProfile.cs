using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Sentidos de un tipo de monstruo (2026-12-22). Uno por tipo en Assets/Game/Resources/Stealth/PP_(tipo) (los crea StealthSetup al
/// abrir Unity); si falta, valen los de <see cref="Fill"/>. El radio de oído y los tiempos de persecución siguen en MonsterAI.
/// </summary>
[CreateAssetMenu(menuName = "Dungeon Looter/Sentidos de un monstruo")]
public class PerceptionProfile : ScriptableObject
{
    [Header("Vista (0 = lo que diga su MonsterAI: el ciego, el dormido)")]
    public float visionDistance = 9f;
    public float visionAngle = 120f;
    [Tooltip("Lo deprisa que se da cuenta. 1 = normal.")]
    public float visionSensitivity = 1f;
    [Tooltip("0 = la oscuridad te esconde de él; 1 = ve igual a oscuras.")]
    [Range(0f, 1f)] public float darkVision;
    public float proximityScale = 1f;

    [Header("Oído")]
    public float hearingSensitivity = 1f;

    [Header("Memoria y búsqueda")]
    [Tooltip("Lo que se le olvida por segundo cuando deja de verte.")]
    public float detectionDecay = 0.25f;
    public float searchDuration = 12f;
    [Tooltip("Al buscarte, probabilidad de mirar en cada escondite cercano. Si te ha visto meterte, va seguro.")]
    [Range(0f, 1f)] public float inspectChance = 0.35f;
    [Tooltip("Si oye ruido en un escondite, va a mirarlo.")]
    public bool inspectsNoise = true;

    public static readonly string[] Kinds = { "Golem", "Guardian", "Cinder", "Sentinel", "Gloom", "Snuffer", "Listener", "Mimic", "Screamer", "Brutus", "Dozer", "Boomer" };
    static readonly Dictionary<string, PerceptionProfile> Cache = new Dictionary<string, PerceptionProfile>();

    public static PerceptionProfile For(string kind)
    {
        if (Cache.TryGetValue(kind, out var p) && p != null) return p;
        p = Resources.Load<PerceptionProfile>("Stealth/PP_" + kind);
        if (p == null) { p = CreateInstance<PerceptionProfile>(); p.Fill(kind); }
        return Cache[kind] = p;
    }

    /// <summary>Valores de partida de cada tipo.</summary>
    public void Fill(string kind)
    {
        void V(float dist, float angle, float sens, float dark, float hear, float search, float inspect, bool noise)
        {
            visionDistance = dist; visionAngle = angle; visionSensitivity = sens; darkVision = dark;
            hearingSensitivity = hear; searchDuration = search; inspectChance = inspect; inspectsNoise = noise;
        }
        switch (kind)
        {
            case "Guardian": V(8f, 120f, 1f, 0f, 1f, 10f, 0.5f, true); break;
            case "Cinder": V(8f, 120f, 1f, 0f, 1f, 10f, 0.2f, false); break;
            case "Sentinel": V(12f, 160f, 1.2f, 0.3f, 1f, 14f, 0.5f, true); break;
            case "Gloom": V(10f, 200f, 1.2f, 1f, 1.2f, 8f, 0f, false); break;       // vive a oscuras; no mira debajo de nada
            case "Snuffer": V(7f, 120f, 0.9f, 0.3f, 1f, 10f, 0.2f, false); break;
            case "Listener": V(0f, 0f, 1f, 0f, 1.5f, 14f, 0f, true); break;        // ciego: solo por el ruido
            case "Mimic": V(7f, 220f, 1f, 0.2f, 1f, 8f, 0.25f, false); break;
            case "Screamer": V(10f, 150f, 1.1f, 0f, 1f, 8f, 0.2f, false); break;
            case "Brutus": V(10f, 150f, 0.9f, 0f, 1f, 8f, 0.1f, false); break;
            case "Dozer": V(0f, 0f, 1f, 0f, 1f, 10f, 0f, false); break;            // su vista la pone DozerTraits al despertar
            case "Boomer": V(9f, 180f, 0.8f, 0f, 1f, 8f, 0.1f, false); break;
            default: V(9f, 120f, 1f, 0f, 1f, 12f, 0.35f, true); break;             // golem
        }
    }
}
