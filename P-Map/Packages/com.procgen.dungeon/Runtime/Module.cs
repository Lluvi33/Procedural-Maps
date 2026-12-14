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
            // Una caja por piso con los límites de sus celdas (con celdas de 0,5 m, una por celda sería ilegible).
            var min = new Dictionary<int, Vector3Int>();
            var max = new Dictionary<int, Vector3Int>();
            foreach (var c in cells)
            {
                min[c.y] = min.TryGetValue(c.y, out var a) ? Vector3Int.Min(a, c) : c;
                max[c.y] = max.TryGetValue(c.y, out var b) ? Vector3Int.Max(b, c) : c;
            }
            foreach (var kv in min)
            {
                Vector3 lo = ProcGrid.CellToLocal(kv.Value), hi = ProcGrid.CellToLocal(max[kv.Key]);
                var size = new Vector3(hi.x - lo.x + ProcGrid.CellSize, ProcGrid.FloorHeight, hi.z - lo.z + ProcGrid.CellSize);
                Gizmos.DrawWireCube((lo + hi) * 0.5f + Vector3.up * ProcGrid.FloorHeight * 0.5f, size);
            }
            Gizmos.matrix = Matrix4x4.identity;
        }
    }
}
