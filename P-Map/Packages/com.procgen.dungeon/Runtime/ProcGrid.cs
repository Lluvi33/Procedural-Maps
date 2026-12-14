using UnityEngine;

namespace ProcGen
{
    /// <summary>
    /// Convenciones de la rejilla. Pivote del módulo = centro de la celda (0,0,0), a nivel de suelo.
    /// Celdas de 0,5 m (2026-12-14): las salas y pasillos tienen medidas de medio metro (5, 6, 8, 12 m...).
    /// Los conectores van en el centro del hueco, que cae siempre en una esquina de celda; su celda "dueña" es la de dentro
    /// a la izquierda del hueco (mirando hacia fuera), y la del módulo de enfrente es <see cref="Partner"/>.
    /// </summary>
    public static class ProcGrid
    {
        public const float CellSize = 0.5f;
        public const float FloorHeight = 5f;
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

        /// <summary>Derecha de una dirección horizontal (como transform.right con ese forward). Vertical → cero.</summary>
        public static Vector3Int Right(Vector3Int d) => new Vector3Int(d.z, 0, -d.x);

        /// <summary>
        /// Celda dueña del conector que encaja con uno cuya celda dueña es 'owner' y mira hacia 'dir'.
        /// El hueco está en la esquina entre las dos: la de enfrente queda delante y a la derecha.
        /// </summary>
        public static Vector3Int Partner(Vector3Int owner, Vector3Int dir) => owner + dir + Right(dir);

        public static bool IsMultiple(float v, float step, float eps = 0.01f)
        {
            float r = Mathf.Repeat(v, step);
            return r < eps || step - r < eps;
        }
    }
}
