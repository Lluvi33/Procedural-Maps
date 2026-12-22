using System;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Sonido (2026-12-18). El sonido funciona solo (DungeonAudio se crea al entrar en Play); esto es para cambiar los sonidos
/// sintetizados por grabaciones.
/// </summary>
public static class AudioSetup
{
    const string LibPath = "Assets/Resources/SfxLibrary.asset";

    /// <summary>Crea Assets/Resources/SfxLibrary.asset con un hueco por sonido (vacíos = siguen sintetizados).</summary>
    [MenuItem("Tools/ProcGen/17. Sonido: biblioteca para grabaciones")]
    public static void CreateLibrary()
    {
        var lib = AssetDatabase.LoadAssetAtPath<SfxLibrary>(LibPath);
        if (lib == null)
        {
            Directory.CreateDirectory("Assets/Resources");
            lib = ScriptableObject.CreateInstance<SfxLibrary>();
            AssetDatabase.CreateAsset(lib, LibPath);
        }
        foreach (SfxId id in Enum.GetValues(typeof(SfxId)))
        {
            bool has = false;
            foreach (var e in lib.entries) if (e != null && e.id == id) has = true;
            if (!has) lib.entries.Add(new SfxLibrary.Entry { id = id });
        }
        EditorUtility.SetDirty(lib);
        AssetDatabase.SaveAssets();
        Selection.activeObject = lib;
        Debug.Log("[Sonido] " + LibPath + ": arrastra clips a los sonidos que quieras cambiar; los vacíos siguen sintetizados.");
    }

    /// <summary>Guarda los sintetizados como WAV en Assets/Audio/Synth (para escucharlos o editarlos).</summary>
    [MenuItem("Tools/ProcGen/18. Sonido: exportar los sintetizados a WAV")]
    public static void ExportWavs()
    {
        const string dir = "Assets/Audio/Synth";
        Directory.CreateDirectory(dir);
        foreach (SfxId id in Enum.GetValues(typeof(SfxId)))
            for (int v = 0; v < SfxSynth.Variants(id); v++)
                WriteWav(Path.Combine(dir, $"{id}_{v}.wav"), SfxSynth.Generate(id, v));
        AssetDatabase.Refresh();
        Debug.Log("[Sonido] Exportados a " + dir);
    }

    static void WriteWav(string path, float[] s)
    {
        using var w = new BinaryWriter(File.Create(path));
        int n = s.Length;
        w.Write("RIFF".ToCharArray()); w.Write(36 + n * 2); w.Write("WAVE".ToCharArray());
        w.Write("fmt ".ToCharArray()); w.Write(16); w.Write((short)1); w.Write((short)1);
        w.Write(SfxSynth.Rate); w.Write(SfxSynth.Rate * 2); w.Write((short)2); w.Write((short)16);
        w.Write("data".ToCharArray()); w.Write(n * 2);
        foreach (var x in s) w.Write((short)Mathf.RoundToInt(Mathf.Clamp(x, -1f, 1f) * 32000f));
    }
}
