using UnityEngine;

/// <summary>
/// Tapa de un agujero vertical que no se ha usado (ModuleSet.verticalPlugPrefab). Pivote en el conector, forward hacia fuera.
/// Un DropDown (forward abajo) está a nivel de suelo: la tapa rellena la losa del suelo (de 0 a -0,2).
/// Un DropLanding (forward arriba) está a la altura del piso de arriba: la tapa rellena la losa del techo (de 3,6 a 3,8).
/// </summary>
[ExecuteAlways]
public class VerticalPlug : MonoBehaviour
{
    [Tooltip("La losa (hija). Su grosor va en su Z local.")]
    public Transform slab;
    public float thickness = 0.2f;
    [Tooltip("Hueco entre el techo de abajo y el suelo de arriba (m) que deja un DropLanding encima de la losa del techo.")]
    public float ceilingGap = 0.2f;

    void OnEnable() => Fit();

    public void Fit()
    {
        if (slab == null) return;
        bool down = transform.forward.y < 0f;
        slab.localPosition = new Vector3(0f, 0f, down ? thickness / 2f : -(ceilingGap + thickness / 2f));
    }
}
