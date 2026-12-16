using UnityEngine;
using UnityEngine.AI;

/// <summary>TESTEO: cofre del gremio en la sala inicial. F asegura la bolsa; con el cáliz al lado, completa el encargo.</summary>
public class GuildChest : MonoBehaviour, IInteractable
{
    Expedition _exp;

    public static GuildChest Create(Vector3 pos, Quaternion rot, Transform parent, Expedition exp)
    {
        var go = new GameObject("TEST_GuildChest");
        go.transform.SetPositionAndRotation(pos, rot);
        go.transform.SetParent(parent, true);
        var t = go.transform;
        Expedition.Part(t, PrimitiveType.Cube, new Vector3(0f, 0.35f, 0f), new Vector3(1.2f, 0.7f, 0.7f), exp.woodMaterial, true);
        Expedition.Part(t, PrimitiveType.Cube, new Vector3(0f, 0.75f, 0f), new Vector3(1.25f, 0.12f, 0.75f), exp.goldMaterial);
        foreach (float x in new[] { -0.4f, 0.4f })
            Expedition.Part(t, PrimitiveType.Cube, new Vector3(x, 0.4f, 0f), new Vector3(0.08f, 0.72f, 0.72f), exp.ironMaterial);
        // Marca que brilla: se encuentra a oscuras.
        Expedition.Part(t, PrimitiveType.Cube, new Vector3(0f, 0.45f, 0.36f), new Vector3(0.3f, 0.3f, 0.02f), exp.glowMaterial);
        var obstacle = go.AddComponent<NavMeshObstacle>();
        obstacle.carving = true;
        obstacle.center = new Vector3(0f, 0.4f, 0f);
        obstacle.size = new Vector3(1.2f, 0.8f, 0.7f);
        var c = go.AddComponent<GuildChest>();
        c._exp = exp;
        return c;
    }

    public string GetPrompt(Interactor who)
    {
        if (_exp == null || _exp.Ended) return null;
        bool chalice = _exp.Chalice != null && Vector3.Distance(_exp.Chalice.transform.position, transform.position) <= _exp.deliverRadius;
        if (_exp.BagCount == 0 && !chalice) return "Cofre del gremio (trae botín o el cáliz)";
        return $"Entregar al gremio: {_exp.BagValue} oro" + (chalice ? " + CÁLIZ" : "");
    }

    public bool CanInteract(Interactor who) => _exp != null && !_exp.Ended;
    public void Interact(Interactor who) => _exp.Deliver();
}
