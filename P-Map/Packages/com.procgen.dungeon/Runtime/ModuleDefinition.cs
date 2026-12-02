using UnityEngine;

namespace ProcGen
{
    /// <summary>Reglas de un módulo. Un asset por sala/pasillo.</summary>
    [CreateAssetMenu(menuName = "ProcGen/Module Definition", fileName = "MD_NewModule")]
    public class ModuleDefinition : ScriptableObject
    {
        [Tooltip("Id estable. Se usa en red y en los layouts exportados: no lo cambies una vez en uso.")]
        public string id;
        public Module prefab;

        [Header("Clasificación")]
        public string[] tags = new string[0];   // "Room", "Corridor", "Boss"...

        [Header("Reglas")]
        [Min(0f)] public float weight = 1f;
        [Tooltip("-1 = sin límite")] public int maxCount = -1;
        [Tooltip("Saltos de grafo mínimos entre dos copias de este módulo. 0 = sin regla.")]
        [Min(0)] public int minDistanceSameType = 0;
        public string[] forbiddenNeighborTags = new string[0];
        [Tooltip("Pisos permitidos. Vacío = todos.")]
        public int[] allowedFloors = new int[0];

        public bool HasTag(string tag) => System.Array.IndexOf(tags, tag) >= 0;

        public bool HasAnyTag(string[] list)
        {
            foreach (var t in list) if (HasTag(t)) return true;
            return false;
        }

        public bool IsFloorAllowed(int floor) =>
            allowedFloors == null || allowedFloors.Length == 0 || System.Array.IndexOf(allowedFloors, floor) >= 0;

        void OnValidate()
        {
            if (string.IsNullOrEmpty(id)) id = name;
        }
    }
}
