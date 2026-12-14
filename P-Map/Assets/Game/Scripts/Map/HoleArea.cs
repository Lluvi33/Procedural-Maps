using UnityEngine;

/// <summary>
/// Zona de un agujero de un módulo: rectángulo horizontal centrado en este transform (tamaño en X y Z locales).
/// En el suelo (sala con agujero) va a ras de suelo; en el techo (sala de aterrizaje) a la altura de la cara de abajo del techo.
/// Solo son datos: el hueco lo hace la geometría del módulo. Lo usan los suelos frágiles (qué tapar) y los que colocan
/// objetos (nada debajo de un agujero del techo). Un módulo puede tener varios (la sala con puente tiene dos agujeros).
/// Sin HoleArea se supone el agujero pequeño de Room_Hole (se mide con rayos o con un radio fijo).
/// </summary>
public class HoleArea : MonoBehaviour
{
    [Tooltip("Lados del agujero (m) en X y Z locales.")]
    public Vector2 size = new Vector2(2.4f, 2.4f);
    [Tooltip("Agujero del techo (sala de aterrizaje) en vez del suelo.")]
    public bool ceiling;

    /// <summary>Ahora mismo lo tapa un suelo frágil entero (lo pone <see cref="FragileFloor"/>): se puede pisar y llevar objetos encima.</summary>
    [System.NonSerialized] public bool covered;

    /// <summary>¿Está el punto (en horizontal) dentro del agujero, ampliado 'margin' metros?</summary>
    public bool Contains(Vector3 world, float margin = 0f)
    {
        var p = transform.InverseTransformPoint(world);
        return Mathf.Abs(p.x) <= size.x / 2f + margin && Mathf.Abs(p.z) <= size.y / 2f + margin;
    }

    /// <summary>Esquinas en el mundo (a la altura del transform).</summary>
    public Vector3 Corner(int i) =>
        transform.TransformPoint(new Vector3((i & 1) == 0 ? -size.x / 2f : size.x / 2f, 0f, (i & 2) == 0 ? -size.y / 2f : size.y / 2f));

    /// <summary>
    /// ¿Está p (en horizontal) bajo un agujero del techo del módulo, con 'margin' de más? Con HoleArea de techo usa sus
    /// rectángulos; si no tiene, el agujero pequeño de siempre: a menos de 'legacyRadius' del conector DropLanding.
    /// </summary>
    public static bool UnderCeilingHole(ProcGen.Module module, Vector3 p, float margin, float legacyRadius)
    {
        bool any = false;
        foreach (var h in module.GetComponentsInChildren<HoleArea>())
        {
            if (!h.ceiling) continue;
            any = true;
            if (h.Contains(p, margin)) return true;
        }
        if (any) return false;
        foreach (var c in module.GetConnectors())
        {
            if (c == null || c.type != ProcGen.ConnectorType.DropLanding) continue;
            Vector3 d = c.transform.position - p;
            d.y = 0f;
            if (d.sqrMagnitude < legacyRadius * legacyRadius) return true;
        }
        return false;
    }

    /// <summary>
    /// ¿Está p (en horizontal) sobre un agujero del suelo marcado con HoleArea, o a menos de 'margin' de su borde?
    /// Si lo tapa un suelo frágil, encima sí vale, pero entero dentro (a 'margin' o más del borde): así, al hundirse, el objeto
    /// cae con el suelo y no se queda estorbando en el borde, que es lo único que queda para pasar.
    /// </summary>
    public static bool OverFloorHole(ProcGen.Module module, Vector3 p, float margin)
    {
        foreach (var h in module.GetComponentsInChildren<HoleArea>())
            if (!h.ceiling && h.Contains(p, margin) && !(h.covered && h.Contains(p, -margin))) return true;
        return false;
    }

    void OnDrawGizmos()
    {
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.color = new Color(1f, 0.2f, 0.1f, 0.8f);
        Gizmos.DrawWireCube(Vector3.zero, new Vector3(size.x, 0.02f, size.y));
        Gizmos.matrix = Matrix4x4.identity;
    }
}
