using UnityEngine;

/// <summary>
/// Lleva a las manos el movimiento del cuerpo (<see cref="BodyMotion"/>): cada brazo se balancea al revés que su pierna, se
/// queda atrás al mirar y al arrancar, cae al aterrizar y sube al respirar. Va en el CameraPivot; lo añaden solas la espada
/// (izquierda) y la antorcha (derecha) con <see cref="For"/>. Solo visual y local.
/// </summary>
public class ViewSway : MonoBehaviour
{
    [Tooltip("Cuánto se mueven las manos (0 = quietas, 1 = normal).")]
    [Range(0f, 2f)] public float amount = 1f;

    FirstPersonController _fpc;

    /// <summary>El ViewSway de la cámara de esta mano (lo crea si no hay).</summary>
    public static ViewSway For(Transform hand)
    {
        var cam = hand != null ? hand.parent : null;
        if (cam == null) return null;
        var s = cam.GetComponent<ViewSway>();
        return s != null ? s : cam.gameObject.AddComponent<ViewSway>();
    }

    /// <summary>Lo que se suma a la postura de una mano: 'side' −1 izquierda, 1 derecha; 'free' 1 suelta, 0 sujeta.</summary>
    public void Get(int side, float free, out Vector3 position, out Quaternion rotation)
    {
        if (_fpc == null) _fpc = GetComponentInParent<FirstPersonController>();
        if (_fpc == null || _fpc.Body == null) { position = Vector3.zero; rotation = Quaternion.identity; return; }
        _fpc.Body.Hand(side, free, out position, out var euler);
        position *= amount;
        rotation = Quaternion.Euler(euler * amount);
    }
}
