using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace ProcGen.EditorTools
{
    public struct Issue
    {
        public bool isError;
        public string message;
        public Object context;
        public Issue(bool err, string msg, Object ctx = null) { isError = err; message = msg; context = ctx; }
    }

    public static class ModuleTools
    {
        const float Eps = 0.1f;        // tolerancia horizontal (m)
        const float EpsY = 0.5f;       // tolerancia vertical: absorbe losas y techos

        // ---------- Bake ----------

        public static List<Vector3Int> BakeCells(Module m)
        {
            var set = new HashSet<Vector3Int>();
            foreach (var r in m.GetComponentsInChildren<Renderer>(true))
                foreach (var c in CellsOf(RendererLocalBounds(m.transform, r)))
                    set.Add(c);
            if (set.Count == 0) set.Add(Vector3Int.zero);
            return set.OrderBy(c => c.y).ThenBy(c => c.x).ThenBy(c => c.z).ToList();
        }

        static IEnumerable<Vector3Int> CellsOf(Bounds b)
        {
            int x0 = ProcGrid.IndexXZ(b.min.x + Eps), x1 = ProcGrid.IndexXZ(b.max.x - Eps);
            int z0 = ProcGrid.IndexXZ(b.min.z + Eps), z1 = ProcGrid.IndexXZ(b.max.z - Eps);
            int y0 = ProcGrid.IndexY(b.min.y + EpsY), y1 = ProcGrid.IndexY(b.max.y - EpsY);
            if (x1 < x0) x1 = x0;
            if (z1 < z0) z1 = z0;
            // Losa fina (suelo [-0.2, 0] o techo [3.6, 3.8] / [4.6, 4.8]): cuenta por su cara superior.
            if (y1 < y0) y0 = y1 = ProcGrid.IndexY(b.max.y + 0.1f);
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                    for (int z = z0; z <= z1; z++)
                        yield return new Vector3Int(x, y, z);
        }

        /// <summary>
        /// Caja del renderer en espacio local del módulo. Usa la malla + matrices (Renderer.bounds
        /// puede estar desactualizado en objetos recién creados o en batchmode).
        /// </summary>
        static Bounds RendererLocalBounds(Transform root, Renderer r)
        {
            var mf = r.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null)
                return TransformBounds(root.worldToLocalMatrix * r.transform.localToWorldMatrix, mf.sharedMesh.bounds);
            return TransformBounds(root.worldToLocalMatrix, r.bounds);
        }

        static Bounds TransformBounds(Matrix4x4 m, Bounds src)
        {
            Vector3 c = src.center, e = src.extents;
            var b = new Bounds(m.MultiplyPoint3x4(c), Vector3.zero);
            for (int i = 0; i < 8; i++)
            {
                var corner = c + new Vector3((i & 1) == 0 ? -e.x : e.x, (i & 2) == 0 ? -e.y : e.y, (i & 4) == 0 ? -e.z : e.z);
                b.Encapsulate(m.MultiplyPoint3x4(corner));
            }
            return b;
        }

        // ---------- Validate ----------

        public static List<Issue> Validate(Module m)
        {
            var issues = new List<Issue>();
            var root = m.transform;

            if (root.localRotation != Quaternion.identity || root.localScale != Vector3.one)
                issues.Add(new Issue(false, "El root debería tener rotación 0 y escala 1.", m));

            if (m.cells == null || m.cells.Count == 0)
            {
                issues.Add(new Issue(true, "El módulo no tiene celdas. Pulsa 'Bake cells'.", m));
                return issues;
            }

            var cellSet = new HashSet<Vector3Int>(m.cells);
            if (cellSet.Count != m.cells.Count)
                issues.Add(new Issue(true, "Hay celdas duplicadas.", m));

            var connectors = m.GetConnectors();
            if (connectors.Length == 0)
                issues.Add(new Issue(true, "El módulo no tiene ningún Connector.", m));

            var used = new HashSet<(Vector3Int, Vector3Int)>();
            foreach (var con in connectors)
                ValidateConnector(root, con, cellSet, used, issues);

            foreach (var r in m.GetComponentsInChildren<Renderer>(true))
                if (CellsOf(RendererLocalBounds(root, r)).Any(c => !cellSet.Contains(c)))
                    issues.Add(new Issue(false, $"'{r.name}' se sale de las celdas declaradas.", r));

            foreach (var s in m.GetSlots())
            {
                if (!cellSet.Contains(ProcGrid.LocalToCell(root.InverseTransformPoint(s.transform.position))))
                    issues.Add(new Issue(false, $"Slot '{s.name}' fuera de las celdas del módulo.", s));
                if (s.type == SlotType.Torch && Mathf.Abs(s.transform.forward.y) > 0.2f)
                    issues.Add(new Issue(false, $"Slot de antorcha '{s.name}': su eje Z (azul) debe mirar en horizontal, hacia fuera de la pared.", s));
            }

            return issues;
        }

        /// <summary>Comprobaciones que solo aplican al módulo inicial.</summary>
        public static List<Issue> ValidateStart(Module m)
        {
            var issues = new List<Issue>();
            if (m != null && !m.GetSlots().Any(s => s.type == SlotType.Spawn))
                issues.Add(new Issue(false, "El módulo inicial no tiene ningún PlacementSlot de tipo Spawn: los jugadores aparecerán en su pivote.", m));
            return issues;
        }

        static void ValidateConnector(Transform root, Connector con, HashSet<Vector3Int> cells,
                                      HashSet<(Vector3Int, Vector3Int)> used, List<Issue> issues)
        {
            string n = $"Conector '{con.name}'";
            Vector3 f = root.InverseTransformDirection(con.transform.forward);
            Vector3Int d = con.LocalDirection(root);

            if ((f - (Vector3)d).sqrMagnitude > 0.001f || d.sqrMagnitude != 1)
            {
                issues.Add(new Issue(true, $"{n}: forward no alineado a un eje (gira en pasos de 90°).", con));
                return;
            }

            Vector3 p = root.InverseTransformPoint(con.transform.position);
            bool yOk = ProcGrid.IsMultiple(p.y, ProcGrid.FloorHeight);

            if (con.IsVertical)
            {
                if (d.y == 0) { issues.Add(new Issue(true, $"{n}: un conector vertical debe mirar arriba o abajo.", con)); return; }
                if (con.type == ConnectorType.DropDown && d.y > 0)
                    issues.Add(new Issue(true, $"{n}: DropDown debe mirar hacia abajo.", con));
                if (con.type == ConnectorType.DropLanding && d.y < 0)
                    issues.Add(new Issue(true, $"{n}: DropLanding debe mirar hacia arriba.", con));
                if (!ProcGrid.IsMultiple(p.x, ProcGrid.CellSize) || !ProcGrid.IsMultiple(p.z, ProcGrid.CellSize) || !yOk)
                    issues.Add(new Issue(true, $"{n}: debe estar en el centro de la celda, a altura de suelo o techo.", con));
            }
            else
            {
                if (d.y != 0) { issues.Add(new Issue(true, $"{n}: una puerta debe mirar en horizontal.", con)); return; }
                float along = d.x != 0 ? p.x : p.z;     // eje hacia el que mira: en el borde
                float across = d.x != 0 ? p.z : p.x;    // eje lateral: centro del hueco, en una esquina de celda
                bool posOk = ProcGrid.IsMultiple(along + ProcGrid.HalfCell, ProcGrid.CellSize)
                             && ProcGrid.IsMultiple(across + ProcGrid.HalfCell, ProcGrid.CellSize) && yOk;
                if (!posOk)
                    issues.Add(new Issue(true, $"{n}: debe estar en el centro del hueco, en el borde del módulo (esquina de celda), a nivel de suelo. Posición local {p}.", con));
            }

            Vector3Int owner = con.OwnerCell(root);
            if (!cells.Contains(owner))
                issues.Add(new Issue(true, $"{n}: su celda {owner} no pertenece al módulo.", con));
            else if (cells.Contains(owner + d))
                issues.Add(new Issue(true, $"{n}: apunta hacia dentro del propio módulo.", con));

            if (!used.Add((owner, d)))
                issues.Add(new Issue(true, $"{n}: hay otro conector en el mismo borde.", con));
        }

        // ---------- Menú: validar todo ----------

        [MenuItem("Tools/ProcGen/Validar todos los módulos")]
        public static void ValidateAll()
        {
            int errors = 0, warnings = 0;
            var ids = new Dictionary<string, ModuleDefinition>();

            foreach (var guid in AssetDatabase.FindAssets("t:ModuleDefinition"))
            {
                var def = AssetDatabase.LoadAssetAtPath<ModuleDefinition>(AssetDatabase.GUIDToAssetPath(guid));
                if (def == null) continue;

                var list = new List<Issue>();
                if (string.IsNullOrEmpty(def.id)) list.Add(new Issue(true, "Sin id.", def));
                else if (ids.TryGetValue(def.id, out var other)) list.Add(new Issue(true, $"Id '{def.id}' repetido (también en {other.name}).", def));
                else ids.Add(def.id, def);

                if (def.weight <= 0f) list.Add(new Issue(false, "Weight 0: nunca saldrá.", def));
                if (def.prefab == null) list.Add(new Issue(true, "Sin prefab asignado.", def));
                else list.AddRange(Validate(def.prefab));

                foreach (var i in list)
                {
                    string msg = $"[ProcGen] {def.name}: {i.message}";
                    var ctx = i.context != null ? i.context : def;
                    if (i.isError) { Debug.LogError(msg, ctx); errors++; }
                    else { Debug.LogWarning(msg, ctx); warnings++; }
                }
            }

            foreach (var guid in AssetDatabase.FindAssets("t:ModuleSet"))
            {
                var set = AssetDatabase.LoadAssetAtPath<ModuleSet>(AssetDatabase.GUIDToAssetPath(guid));
                if (set == null) continue;
                if (set.startModule == null) { Debug.LogError($"[ProcGen] {set.name}: sin módulo inicial.", set); errors++; continue; }
                foreach (var i in ValidateStart(set.startModule.prefab))
                { Debug.LogWarning($"[ProcGen] {set.name}: {i.message}", set); warnings++; }
                if (set.doorPrefab == null) { Debug.LogWarning($"[ProcGen] {set.name}: sin prefab de puerta.", set); warnings++; }
                if (set.plugPrefab == null) { Debug.LogWarning($"[ProcGen] {set.name}: sin prefab de tapón.", set); warnings++; }
            }
            Debug.Log($"[ProcGen] Validación terminada: {errors} errores, {warnings} avisos.");
        }
    }
}
