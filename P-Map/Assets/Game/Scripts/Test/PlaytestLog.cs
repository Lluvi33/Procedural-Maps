using System;
using System.IO;
using UnityEngine;

/// <summary>
/// TESTEO: registro de partida en un archivo de texto, para analizarlo después de jugar.
/// Un archivo por Play en P-Map/Playtest/playtest_AAAAMMDD_HHMMSS.txt (carpeta fuera de git). Cada línea:
///   [  123.45] CATEGORÍA  mensaje
/// Categorías: MAPA, BUCLE, MONSTRUO, PERSECUCIÓN, ATASCO, FOTO, JUGADOR, SALA, PERGAMINO, RENDIMIENTO, PICO, SUELO,
/// MECANISMOS, TRAMPA, AGUA, FUEGO, AVISO, RESUMEN; y de los eventos (EventsLogger): ERROR, AJUSTES, EVENTOS, GAS, VIENTO,
/// ALTAR, REGISTRO (muebles), SELLADA (llave y sala secreta), MARCA (F4, con captura al lado) y EXPEDICIÓN.
/// Solo escribe en Play.
/// </summary>
public static class PlaytestLog
{
    static StreamWriter _w;
    static bool _failed, _closed;
    static float _lastTime;

    public static string FilePath { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        Close();
        _failed = false;
        _closed = false;
        _lastTime = 0f;
        FilePath = null;
    }

    public static void Write(string category, string message)
    {
        if (!Application.isPlaying || _failed || _closed) return;   // cerrado: no abre otro archivo hasta el siguiente Play
        if (_w == null && !Open()) return;
        float t = Time.time;
        if (t <= 0f && _lastTime > 0f) t = _lastTime;   // al salir de Play Unity da 0: la hora de la última línea
        _lastTime = t;
        _w.WriteLine($"[{t,8:0.00}] {category,-12} {message}");
    }

    static bool Open()
    {
        try
        {
            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Playtest"));
            Directory.CreateDirectory(dir);
            FilePath = Path.Combine(dir, $"playtest_{DateTime.Now:yyyyMMdd_HHmmss}.txt");
            _w = new StreamWriter(FilePath, false, new System.Text.UTF8Encoding(false)) { AutoFlush = true };
            _w.WriteLine($"Playtest {DateTime.Now:yyyy-MM-dd HH:mm:ss} · Unity {Application.unityVersion} · {SystemInfo.graphicsDeviceName} · {Screen.width}×{Screen.height}");
            Debug.Log("[Playtest] Registro en " + FilePath);
            return true;
        }
        catch (Exception e)
        {
            _failed = true;
            Debug.LogWarning("[Playtest] No se puede escribir el registro: " + e.Message);
            return false;
        }
    }

    /// <summary>Cierra el archivo (lo hace PlaytestLogger tras el resumen). Cada línea ya se guarda al escribirla.</summary>
    public static void Close()
    {
        if (_w == null) return;
        _closed = true;
        try { _w.Flush(); _w.Dispose(); } catch { }
        _w = null;
    }
}
