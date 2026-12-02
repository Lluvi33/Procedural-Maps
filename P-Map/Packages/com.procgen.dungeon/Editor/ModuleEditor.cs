using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace ProcGen.EditorTools
{
    [CustomEditor(typeof(Module))]
    public class ModuleEditor : UnityEditor.Editor
    {
        List<Issue> _issues;

        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            var m = (Module)target;

            EditorGUILayout.Space();
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Bake cells"))
            {
                Undo.RecordObject(m, "Bake cells");
                m.cells = ModuleTools.BakeCells(m);
                EditorUtility.SetDirty(m);
                _issues = ModuleTools.Validate(m);
            }
            if (GUILayout.Button("Validate"))
                _issues = ModuleTools.Validate(m);
            EditorGUILayout.EndHorizontal();

            if (_issues == null) return;
            if (_issues.Count == 0)
            {
                EditorGUILayout.HelpBox("Todo correcto.", MessageType.Info);
                return;
            }
            foreach (var i in _issues)
            {
                EditorGUILayout.HelpBox(i.message, i.isError ? MessageType.Error : MessageType.Warning);
                if (i.context != null && i.context != m && GUILayout.Button("Seleccionar", GUILayout.Width(90)))
                    Selection.activeObject = i.context;
            }
        }
    }
}
