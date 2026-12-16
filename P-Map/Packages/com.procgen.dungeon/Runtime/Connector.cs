using UnityEngine;

namespace ProcGen
{
    public enum ConnectorType
    {
        Normal,       // puerta estándar (2 m)
        Large,        // unión ancha de pasillo con pasillo (4 m, sin marco ni puerta)
        DropDown,     // agujero en el suelo (forward hacia abajo), solo bajada
        DropLanding,  // zona de caída en el techo de la sala de abajo (forward hacia arriba)
        Ladder        // conexión vertical de ida y vuelta
    }

    /// <summary>Hueco de conexión. Va en el centro del hueco, en el borde del módulo (una esquina de celda), a nivel de suelo, forward hacia fuera.</summary>
    public class Connector : MonoBehaviour
    {
        public ConnectorType type = ConnectorType.Normal;

        [Tooltip("El módulo vecino debe tener alguno de estos tags. Vacío = cualquiera.")]
        public string[] allowedTags = new string[0];

        [Tooltip("Tags obligatorios en el vecino (p. ej. 'Corridor_X'). Vacío = sin requisito.")]
        public string[] requiredTags = new string[0];

        [Tooltip("Agujeros grandes (DropDown / DropLanding): la sala de aterrizaje va con el mismo giro que la del agujero, " +
                 "así su techo abierto queda justo debajo (las dos con las mismas celdas y el agujero en la misma celda). " +
                 "En un DropLanding, además, la sala solo sale debajo de su agujero: nunca sola, porque su techo abierto no tiene tapa.")]
        public bool alignLanding;

        [Tooltip("Solo en un DropDown: el agujero empieza siempre tapado con un suelo frágil (la sala entera se hunde con una explosión). " +
                 "En los demás agujeros lo decide la probabilidad del FragileFloorPlacer.")]
        public bool fragileFloor;

        public bool IsVertical =>
            type == ConnectorType.DropDown || type == ConnectorType.DropLanding || type == ConnectorType.Ladder;

        public bool IsOneWay => type == ConnectorType.DropDown || type == ConnectorType.DropLanding;

        public static bool AreCompatible(ConnectorType a, ConnectorType b)
        {
            if (a == ConnectorType.DropDown) return b == ConnectorType.DropLanding;
            if (a == ConnectorType.DropLanding) return b == ConnectorType.DropDown;
            return a == b;
        }

        /// <summary>Dirección (ejes enteros) en espacio local del módulo.</summary>
        public Vector3Int LocalDirection(Transform moduleRoot)
        {
            Vector3 f = moduleRoot.InverseTransformDirection(transform.forward);
            return new Vector3Int(Mathf.RoundToInt(f.x), Mathf.RoundToInt(f.y), Mathf.RoundToInt(f.z));
        }

        /// <summary>Celda del módulo a la que pertenece este conector: la de dentro, a la izquierda del centro del hueco.</summary>
        public Vector3Int OwnerCell(Transform moduleRoot)
        {
            Vector3 p = moduleRoot.InverseTransformPoint(transform.position);
            Vector3Int d = LocalDirection(moduleRoot);
            Vector3 right = ProcGrid.Right(d);
            return ProcGrid.LocalToCell(p - (Vector3)d * ProcGrid.HalfCell - right * ProcGrid.HalfCell);
        }

        /// <summary>Medio ancho del hueco (m).</summary>
        public float HalfWidth => type == ConnectorType.Large ? 2f : DoorSize.Width / 2f;

        void OnDrawGizmos()
        {
            Gizmos.color = GizmoColor(type);
            Gizmos.DrawSphere(transform.position, 0.15f);
            Gizmos.DrawRay(transform.position, transform.forward * 1.5f);
            if (!IsVertical)
            {
                float half = HalfWidth;
                Vector3 a = transform.position - transform.right * half;
                Vector3 b = transform.position + transform.right * half;
                Gizmos.DrawLine(a, b);
                Gizmos.DrawLine(a, a + Vector3.up * 2.5f);
                Gizmos.DrawLine(b, b + Vector3.up * 2.5f);
            }
        }

        public static Color GizmoColor(ConnectorType t)
        {
            switch (t)
            {
                case ConnectorType.Large: return new Color(1f, 0.6f, 0f);
                case ConnectorType.DropDown:
                case ConnectorType.DropLanding: return Color.red;
                case ConnectorType.Ladder: return Color.magenta;
                default: return Color.cyan;
            }
        }
    }
}
