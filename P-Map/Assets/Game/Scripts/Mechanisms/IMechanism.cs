using UnityEngine;

/// <summary>
/// Algo que se dispara desde una placa de presión o una palanca (2026-12-16): pinchos, dardos, chorro de fuego, soltar una
/// jaula, bajar una guillotina... <paramref name="by"/> es quien lo provocó (para el registro y el daño).
/// </summary>
public interface IMechanism
{
    void Activate(GameObject by);
    string Describe { get; }
}

/// <summary>Piezas de primitivas para los mecanismos hechos en runtime (sin prefabs: es testeo).</summary>
public static class Prims
{
    public static GameObject Part(Transform parent, PrimitiveType type, Vector3 localPos, Vector3 scale, Material mat,
                                  bool collider = false, Vector3 euler = default, bool shadows = true)
    {
        var go = GameObject.CreatePrimitive(type);
        var c = go.GetComponent<Collider>();
        if (!collider) Object.Destroy(c);
        else if (type != PrimitiveType.Cube) { Object.Destroy(c); go.AddComponent<BoxCollider>(); }
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = scale;
        go.transform.localRotation = Quaternion.Euler(euler);
        var mr = go.GetComponent<MeshRenderer>();
        if (mat != null) mr.sharedMaterial = mat;
        if (!shadows) mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return go;
    }

    /// <summary>Nombre corto para el registro.</summary>
    public static string Who(GameObject go) => go == null ? "-" : go.name.Replace("PG_", "").Replace("(Clone)", "");
}

/// <summary>Mecanismo: soltar una jaula colgada (cae y aplasta lo de debajo).</summary>
public class CageDrop : IMechanism
{
    readonly HangingCage _cage;
    public CageDrop(HangingCage cage) { _cage = cage; }
    public string Describe => "soltar la jaula";
    public void Activate(GameObject by) { if (_cage != null && _cage.IsHanging) HangingCage.DropRequest(_cage); }
}
