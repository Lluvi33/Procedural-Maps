using System.Collections.Generic;
using UnityEngine;

namespace ProcGen
{
    /// <summary>Va en el root del prefab de cada sala/pasillo. Guarda las celdas que ocupa.</summary>
    [DisallowMultipleComponent]
    public class Module : MonoBehaviour
    {
        [Tooltip("Celdas ocupadas (x, piso, z) relativas al pivote. Usa 'Bake cells' y edita a mano si hace falta.")]
        public List<Vector3Int> cells = new List<Vector3Int> { Vector3Int.zero };

        public Connector[] GetConnectors() => GetComponentsInChildren<Connector>(true);
        public PlacementSlot[] GetSlots() => GetComponentsInChildren<PlacementSlot>(true);

        void OnDrawGizmos()
        {
            if (cells == null) return;
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.color = new Color(1f, 0.9f, 0.2f, 0.6f);
            var size = new Vector3(ProcGrid.CellSize, ProcGrid.FloorHeight, ProcGrid.CellSize);
            foreach (var c in cells)
                Gizmos.DrawWireCube(ProcGrid.CellToLocal(c) + Vector3.up * ProcGrid.FloorHeight * 0.5f, size);
            Gizmos.matrix = Matrix4x4.identity;
        }
    }
}
