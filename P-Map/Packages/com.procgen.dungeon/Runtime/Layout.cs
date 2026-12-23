using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProcGen
{
    [Serializable]
    public struct PlacedModule
    {
        public int def;          // índice en ModuleSet.GetAll()
        public Vector3Int cell;  // celda del pivote (x, piso, z)
        public int rot;          // pasos de 90° (Quaternion.Euler(0, 90 * rot, 0))
    }

    [Serializable]
    public struct ModuleLink
    {
        public int moduleA, connA, moduleB, connB;   // conn = índice en Module.GetConnectors()
        public bool oneWay;                          // true = solo se puede ir de A a B (A tiene el DropDown)
        public bool fragile;                         // el agujero de A es de los que empiezan siempre tapados (Connector.fragileFloor)
    }

    [Serializable]
    public struct ConnectorRef
    {
        public int module, conn;
    }

    /// <summary>Resultado de la generación: solo datos. Con la misma semilla + versión sale idéntico en todas las máquinas.</summary>
    [Serializable]
    public class Layout
    {
        public int seed;
        public int version;
        public int attempt;
        [Tooltip("Todo alcanzable desde el inicio (y con camino de vuelta si se exige).")]
        public bool valid = true;
        public List<PlacedModule> modules = new List<PlacedModule>();
        public List<ModuleLink> links = new List<ModuleLink>();
        public List<ConnectorRef> plugs = new List<ConnectorRef>();

        /// <summary>Pisos bajados desde la entrada (0 = el nivel de la sala inicial, 1 = primer piso...). Una escalera cuenta en el de abajo.</summary>
        public int Depth(int module) => modules[0].cell.y - modules[module].cell.y;

        public int MaxDepth()
        {
            int max = 0;
            for (int m = 0; m < modules.Count; m++) max = Mathf.Max(max, Depth(m));
            return max;
        }

        /// <summary>Huella del layout. Host y clientes pueden compararla para detectar mapas distintos.</summary>
        public uint ComputeHash(IList<ModuleDefinition> defs)
        {
            uint h = 2166136261u;
            Add(ref h, version);
            Add(ref h, seed);
            foreach (var m in modules)
            {
                AddString(ref h, defs[m.def].id);
                Add(ref h, m.cell.x); Add(ref h, m.cell.y); Add(ref h, m.cell.z); Add(ref h, m.rot);
            }
            foreach (var l in links) { Add(ref h, l.moduleA); Add(ref h, l.connA); Add(ref h, l.moduleB); Add(ref h, l.connB); Add(ref h, l.oneWay ? 1 : 0); }
            foreach (var p in plugs) { Add(ref h, p.module); Add(ref h, p.conn); }
            return h;
        }

        static void Add(ref uint h, int v)
        {
            unchecked
            {
                for (int i = 0; i < 4; i++) { h ^= (byte)(v >> (8 * i)); h *= 16777619u; }
            }
        }

        static void AddString(ref uint h, string s)
        {
            if (s == null) { Add(ref h, -1); return; }
            foreach (char c in s) Add(ref h, c);
            Add(ref h, s.Length);
        }
    }
}
