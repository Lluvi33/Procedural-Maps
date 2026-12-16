using UnityEngine;

/// <summary>
/// Medidas del hueco de puerta en el mapa ya montado, para ajustar las puertas a los módulos del usuario.
/// Hay que medir ANTES de crear la puerta (su geometría taparía los rayos).
/// </summary>
public static class DoorFitting
{
    /// <summary>
    /// Pared encima del hueco (a 'height' m): devuelve si hay pared a los dos lados del plano de la puerta
    /// y el centro en Z local del conector de lo que haya. En la unión de dos pasillos no hay pared: centro 0.
    /// </summary>
    public static bool WallAbove(Transform connector, out float center, float height = -1f, float probe = 1f)
    {
        if (height < 0f) height = ProcGen.DoorSize.Height + 0.2f;   // justo encima del hueco (antes 3 m con puertas de 2,5)
        center = 0f;
        Vector3 o = connector.position + Vector3.up * height;
        Vector3 f = connector.forward;
        bool front = Physics.Raycast(o + f * probe, -f, out var a, probe * 2f, ~0, QueryTriggerInteraction.Ignore);
        bool back = Physics.Raycast(o - f * probe, f, out var b, probe * 2f, ~0, QueryTriggerInteraction.Ignore);
        if (!front || !back) return false;
        float zFront = probe - a.distance, zBack = -probe + b.distance;
        if (zFront <= zBack) return false;
        center = (zFront + zBack) * 0.5f;
        return true;
    }

    /// <summary>Altura (local) del techo sobre el hueco: lo más bajo a ambos lados. 'fallback' si no encuentra.</summary>
    public static float CeilingAbove(Transform connector, float fallback = 3.6f)
    {
        float best = float.MaxValue;
        foreach (float side in new[] { -0.3f, 0.3f })
        {
            var o = connector.position + Vector3.up * 2.7f + connector.forward * side;
            if (Physics.Raycast(o, Vector3.up, out var hit, 3f, ~0, QueryTriggerInteraction.Ignore))
                best = Mathf.Min(best, hit.point.y - connector.position.y);
        }
        return best < float.MaxValue ? best : fallback;
    }

    /// <summary>Estira en Y una caja de 1 m (escalada) para que vaya de 'bottom' a 'top' (alturas locales).</summary>
    public static void FitBox(Transform box, float bottom, float top)
    {
        if (box == null) return;
        float h = Mathf.Max(0.1f, top - bottom);
        var s = box.localScale;
        box.localScale = new Vector3(s.x, h, s.z);
        var p = box.localPosition;
        box.localPosition = new Vector3(p.x, bottom + h * 0.5f, p.z);
    }
}
