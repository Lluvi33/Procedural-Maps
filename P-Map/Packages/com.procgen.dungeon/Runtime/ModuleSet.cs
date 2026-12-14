using System.Collections.Generic;
using UnityEngine;

namespace ProcGen
{
    /// <summary>Catálogo de módulos con el que se genera un mapa.</summary>
    [CreateAssetMenu(menuName = "ProcGen/Module Set", fileName = "MS_NewSet")]
    public class ModuleSet : ScriptableObject
    {
        [Tooltip("Súbelo cada vez que cambies módulos o reglas: host y clientes deben tener la misma versión.")]
        public int version = 1;

        [Tooltip("Sala inicial (spawn). Siempre es el módulo 0 del mapa.")]
        public ModuleDefinition startModule;
        public List<ModuleDefinition> modules = new List<ModuleDefinition>();

        [Header("Piezas que pone el generador")]
        [Tooltip("Marco/puerta en cada conexión entre dos módulos.")]
        public GameObject doorPrefab;
        [Tooltip("Tapón para los huecos de puerta que no se usan.")]
        public GameObject plugPrefab;
        [Tooltip("Tapón para las uniones anchas de pasillo (conector Large) que no se usan: pared de 4 m.")]
        public GameObject largePlugPrefab;
        [Tooltip("Tapón para agujeros/escalas verticales sin usar (pivote en el conector, forward = hacia fuera). Opcional.")]
        public GameObject verticalPlugPrefab;

        /// <summary>Lista estable: el inicial primero y después 'modules' en orden, sin repetidos ni nulos.</summary>
        public List<ModuleDefinition> GetAll()
        {
            var list = new List<ModuleDefinition>();
            if (startModule != null) list.Add(startModule);
            foreach (var m in modules)
                if (m != null && !list.Contains(m)) list.Add(m);
            return list;
        }
    }
}
