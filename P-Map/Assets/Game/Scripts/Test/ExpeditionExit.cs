using UnityEngine;
using UnityEngine.AI;

/// <summary>TESTEO: salida de la mazmorra (sala inicial). F dos veces (en 3 s) termina la expedición.</summary>
public class ExpeditionExit : MonoBehaviour, IInteractable
{
    Expedition _exp;
    float _armedUntil = -1f;

    public static ExpeditionExit Create(Vector3 pos, Quaternion rot, Transform parent, Expedition exp)
    {
        var go = new GameObject("TEST_Exit");
        go.transform.SetPositionAndRotation(pos, rot);
        go.transform.SetParent(parent, true);
        var t = go.transform;
        // Marco de madera contra la pared con un "portal" que brilla.
        foreach (float x in new[] { -0.75f, 0.75f })
            Expedition.Part(t, PrimitiveType.Cube, new Vector3(x, 1.2f, -0.35f), new Vector3(0.2f, 2.4f, 0.2f), exp.woodMaterial, true);
        Expedition.Part(t, PrimitiveType.Cube, new Vector3(0f, 2.45f, -0.35f), new Vector3(1.7f, 0.2f, 0.2f), exp.woodMaterial);
        Expedition.Part(t, PrimitiveType.Cube, new Vector3(0f, 1.15f, -0.4f), new Vector3(1.3f, 2.2f, 0.04f), exp.glowMaterial, true);
        var obstacle = go.AddComponent<NavMeshObstacle>();
        obstacle.carving = true;
        obstacle.center = new Vector3(0f, 1.2f, -0.35f);
        obstacle.size = new Vector3(1.7f, 2.4f, 0.3f);
        var e = go.AddComponent<ExpeditionExit>();
        e._exp = exp;
        return e;
    }

    public string GetPrompt(Interactor who)
    {
        if (_exp == null || _exp.Ended) return null;
        return Time.time < _armedUntil ? "¿Seguro? F otra vez: SALIR y terminar la expedición" : $"Salir de la mazmorra (llevas {_exp.BagValue} oro encima)";
    }

    public bool CanInteract(Interactor who) => _exp != null && !_exp.Ended;

    public void Interact(Interactor who)
    {
        if (Time.time < _armedUntil) { _armedUntil = -1f; _exp.Leave(); }
        else _armedUntil = Time.time + 3f;
    }
}
