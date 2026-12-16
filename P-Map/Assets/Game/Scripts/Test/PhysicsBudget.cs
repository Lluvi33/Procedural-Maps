using UnityEngine;

/// <summary>
/// Tope de física por frame (2026-12-16, playtest: al hundirse un suelo el juego se quedó a 7 FPS varios segundos).
/// Con el "Maximum Allowed Timestep" del proyecto (0,333 s) Unity puede hacer hasta ~16 pasos de física en un frame: si un
/// paso tarda, el siguiente frame hace aún más y el juego entra en espiral. Con 0,1 s (5 pasos) un pico pesado se ve como
/// un momento a cámara lenta en vez de congelarse. Se pone al arrancar (no hace falta tocar Project Settings).
/// </summary>
public static class PhysicsBudget
{
    public const float MaxFrameStep = 0.1f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Apply()
    {
        if (Time.maximumDeltaTime > MaxFrameStep) Time.maximumDeltaTime = MaxFrameStep;
    }
}
