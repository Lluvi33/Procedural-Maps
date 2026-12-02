using UnityEngine;

namespace ProcGen
{
    /// <summary>Convenciones de la rejilla. Pivote del módulo = centro de la celda (0,0,0), a nivel de suelo.</summary>
    public static class ProcGrid
    {
        public const float CellSize = 4f;
        public const float FloorHeight = 4f;
        public const float HalfCell = CellSize * 0.5f;

        /// <summary>Centro de la celda a nivel de suelo, en espacio local del módulo.</summary>
        public static Vector3 CellToLocal(Vector3Int c) =>
            new Vector3(c.x * CellSize, c.y * FloorHeight, c.z * CellSize);

        public static int IndexXZ(float v) => Mathf.FloorToInt((v + HalfCell) / CellSize);
        public static int IndexY(float v) => Mathf.FloorToInt(v / FloorHeight);

        public static Vector3Int LocalToCell(Vector3 p) =>
            new Vector3Int(IndexXZ(p.x), IndexY(p.y + 0.01f), IndexXZ(p.z));

        /// <summary>Gira una celda 'rot' pasos de 90°, igual que Quaternion.Euler(0, 90 * rot, 0).</summary>
        public static Vector3Int Rotate(Vector3Int c, int rot)
        {
            switch (((rot % 4) + 4) % 4)
            {
                case 1: return new Vector3Int(c.z, c.y, -c.x);
                case 2: return new Vector3Int(-c.x, c.y, -c.z);
                case 3: return new Vector3Int(-c.z, c.y, c.x);
                default: return c;
            }
        }

        public static bool IsMultiple(float v, float step, float eps = 0.01f)
        {
            float r = Mathf.Repeat(v, step);
            return r < eps || step - r < eps;
        }
    }
}
