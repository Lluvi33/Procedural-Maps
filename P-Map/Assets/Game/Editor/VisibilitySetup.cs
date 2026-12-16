using System.Collections.Generic;
using ProcGen;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Visibilidad estilo R.E.P.O. (2026-12-16): añade a la escena <see cref="DistanceFog"/> (en el MapBuilder) y
/// <see cref="TorchLighting"/> (en la mano con la antorcha). Se hace solo al compilar y al abrir una escena, una vez
/// (si luego se quitan, no vuelven solos). Menú Tools → ProcGen → 12 para hacerlo a mano.
/// </summary>
[InitializeOnLoad]
public static class VisibilitySetup
{
    public const string ShaderPath = "Assets/Game/Scripts/Visibility/DistanceFog.shader";
    const string DoneKey = "ProcGen.VisibilitySetup.Done.";

    static VisibilitySetup()
    {
        EditorApplication.delayCall += () =>
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || Application.isBatchMode) return;
            for (int i = 0; i < SceneManager.sceneCount; i++) AutoScene(SceneManager.GetSceneAt(i), false);
            EditorSceneManager.sceneOpened -= OnOpened;
            EditorSceneManager.sceneOpened += OnOpened;
        };
    }

    static void OnOpened(Scene s, OpenSceneMode mode) => AutoScene(s, false);

    [MenuItem("Tools/ProcGen/12. Visibilidad estilo R.E.P.O. (antorcha + niebla)")]
    public static void Menu()
    {
        for (int i = 0; i < SceneManager.sceneCount; i++) AutoScene(SceneManager.GetSceneAt(i), true);
    }

    static void AutoScene(Scene s, bool force)
    {
        if (!s.isLoaded || string.IsNullOrEmpty(s.path)) return;
        string key = DoneKey + AssetDatabase.AssetPathToGUID(s.path);
        if (!force && EditorPrefs.GetBool(key, false)) return;
        var notes = ApplyScene(s);
        bool hasBuilder = false;
        foreach (var root in s.GetRootGameObjects())
            if (root.GetComponentInChildren<MapBuilder>(true) != null) hasBuilder = true;
        if (hasBuilder) EditorPrefs.SetBool(key, true);
        if (notes.Count == 0)
        {
            if (force) Debug.Log($"[Visibilidad] '{s.name}': ya estaba todo.");
            return;
        }
        bool wasDirty = s.isDirty;
        EditorSceneManager.MarkSceneDirty(s);
        if (!wasDirty) EditorSceneManager.SaveScene(s);
        Debug.Log($"[Visibilidad] '{s.name}': {string.Join(", ", notes)}" + (wasDirty ? " (guarda la escena con Ctrl+S)." : "."));
    }

    public static List<string> ApplyScene(Scene s)
    {
        var notes = new List<string>();
        var shader = AssetDatabase.LoadAssetAtPath<Shader>(ShaderPath);
        foreach (var root in s.GetRootGameObjects())
        {
            foreach (var b in root.GetComponentsInChildren<MapBuilder>(true))
            {
                var fog = b.GetComponent<DistanceFog>();
                if (fog == null)
                {
                    fog = Undo.AddComponent<DistanceFog>(b.gameObject);
                    notes.Add("niebla radial (DistanceFog) en " + b.name);
                }
                if (fog.fogShader == null && shader != null)
                {
                    fog.fogShader = shader;
                    EditorUtility.SetDirty(fog);
                }
            }
            foreach (var hand in root.GetComponentsInChildren<HandTorch>(true))
            {
                if (hand.GetComponent<TorchLighting>() != null) continue;
                Undo.AddComponent<TorchLighting>(hand.gameObject);
                notes.Add("luz de antorcha (TorchLighting) en " + hand.name);
            }
        }
        return notes;
    }
}
