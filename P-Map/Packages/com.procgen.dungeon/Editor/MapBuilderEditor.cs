using UnityEditor;
using UnityEngine;

namespace ProcGen.EditorTools
{
    [CustomEditor(typeof(MapBuilder))]
    public class MapBuilderEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            var b = (MapBuilder)target;

            EditorGUILayout.Space();
            if (GUILayout.Button("Abrir el generador de mapas (con vista previa)")) MapGeneratorWindow.Open();
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Generar")) Run(b, b.seed);
            if (GUILayout.Button("Semilla nueva + Generar")) Run(b, MapBuilder.NewSeed());
            if (GUILayout.Button("Borrar mapa"))
            {
                b.Clear();
                if (!Application.isPlaying) UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(b.gameObject.scene);
            }
            EditorGUILayout.EndHorizontal();

            var l = b.CurrentLayout;
            if (l == null) return;
            int oneWay = 0, maxFloor = 0;
            foreach (var k in l.links) if (k.oneWay) oneWay++;
            foreach (var m in l.modules) maxFloor = Mathf.Max(maxFloor, m.cell.y);
            string text = $"Semilla {l.seed} · intento {l.attempt} · hash {b.CurrentHash:X8}\n" +
                          $"{l.modules.Count} módulos · {l.links.Count} conexiones ({oneWay} de bajada) · {l.plugs.Count} tapones · pisos 0-{maxFloor}";
            var p = b.CurrentPopulation;
            if (p != null)
                text += $"\nSpawns {p.spawns.Count} · salidas {p.escapes.Count} · loot {p.loot.Count} · enemigos {p.enemies.Count}";
            if (!l.valid) text += "\nNO VÁLIDO: hay zonas inalcanzables o sin camino de vuelta. Revisa los módulos.";
            EditorGUILayout.HelpBox(text, l.valid ? MessageType.Info : MessageType.Error);
        }

        internal static void Run(MapBuilder b, int seed, bool structureOnly = false)
        {
            Undo.RecordObject(b, "Generar mapa");
            b.Generate(seed, structureOnly);
            EditorUtility.SetDirty(b);
            if (!Application.isPlaying) UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(b.gameObject.scene);
        }
    }
}
