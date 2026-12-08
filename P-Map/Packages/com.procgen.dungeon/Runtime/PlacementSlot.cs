using UnityEngine;

namespace ProcGen
{
    // Añade valores siempre al final: el número de cada uno va guardado en los prefabs.
    public enum SlotType { Spawn, Escape, Loot, Prop, Enemy, Custom, Torch, Brazier, Barrel, OilJar, OilSpill }

    /// <summary>Hueco donde el generador puede colocar algo (spawn, salida, loot...).</summary>
    public class PlacementSlot : MonoBehaviour
    {
        public SlotType type = SlotType.Prop;
        public string[] tags = new string[0];

        void OnDrawGizmos()
        {
            switch (type)
            {
                case SlotType.Spawn: Gizmos.color = Color.green; break;
                case SlotType.Escape: Gizmos.color = Color.yellow; break;
                case SlotType.Loot: Gizmos.color = new Color(0.6f, 0.4f, 1f); break;
                case SlotType.Enemy: Gizmos.color = Color.red; break;
                case SlotType.Torch: Gizmos.color = new Color(1f, 0.55f, 0.1f); break;
                case SlotType.Brazier: Gizmos.color = new Color(1f, 0.25f, 0.05f); break;
                case SlotType.Barrel: Gizmos.color = new Color(0.55f, 0.35f, 0.15f); break;
                default: Gizmos.color = Color.gray; break;
            }
            Gizmos.DrawWireCube(transform.position + Vector3.up * 0.25f, Vector3.one * 0.5f);
            Gizmos.DrawRay(transform.position + Vector3.up * 0.25f, transform.forward * 0.6f);
        }
    }
}
