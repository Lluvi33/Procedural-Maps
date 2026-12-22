using UnityEditor;
using UnityEngine;

/// <summary>
/// Crea (si faltan, sin pisar lo retocado) los ajustes de ocultación en Assets/Game/Resources/Stealth: StealthSettings (jugador)
/// y un PP_(tipo) por monstruo con sus sentidos.
/// </summary>
[InitializeOnLoad]
public static class StealthSetup
{
    const string Dir = "Assets/Game/Resources/Stealth";

    static StealthSetup()
    {
        EditorApplication.delayCall += () =>
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || Application.isBatchMode) return;
            Create();
        };
    }

    static void Create()
    {
        if (!AssetDatabase.IsValidFolder("Assets/Game/Resources")) return;
        if (!AssetDatabase.IsValidFolder(Dir)) AssetDatabase.CreateFolder("Assets/Game/Resources", "Stealth");
        bool made = false;
        if (AssetDatabase.LoadAssetAtPath<StealthSettings>(Dir + "/StealthSettings.asset") == null)
        {
            AssetDatabase.CreateAsset(ScriptableObject.CreateInstance<StealthSettings>(), Dir + "/StealthSettings.asset");
            made = true;
        }
        foreach (var kind in PerceptionProfile.Kinds)
        {
            string path = $"{Dir}/PP_{kind}.asset";
            if (AssetDatabase.LoadAssetAtPath<PerceptionProfile>(path) != null) continue;
            var p = ScriptableObject.CreateInstance<PerceptionProfile>();
            p.Fill(kind);
            AssetDatabase.CreateAsset(p, path);
            made = true;
        }
        if (!made) return;
        AssetDatabase.SaveAssets();
        Debug.Log("[Setup] Ajustes de ocultación creados en " + Dir);
    }
}
