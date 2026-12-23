using ProcGen;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Visibilidad estilo R.E.P.O., parte 2 (distancia): niebla radial de pantalla completa, independiente de la luz.
/// Valores de referencia del mod BetterFog para R.E.P.O.: empieza a 10 m y a 18 m es opaca.
/// Por mucha luz que haya (antorcha, brasero), a más de 'fogEndDistance' no se ve nada.
///
/// Cómo funciona (URP, RenderGraph; no hace falta tocar el Renderer: el pase se mete por script en cada frame):
/// - Opacos: después de pintarlos, un shader de pantalla completa (DistanceFog.shader) lee la profundidad,
///   reconstruye la posición de cada píxel, mide la distancia radial a la cámara y lo funde con 'fogColor'.
/// - Transparentes y partículas (no escriben profundidad): usan la niebla lineal de Unity con los mismos valores,
///   activada solo mientras se pintan (si no, los opacos tendrían niebla dos veces). Esta mide la profundidad, no la
///   distancia radial: en los bordes de la pantalla un fuego lejano se ve un poco más. Los shaders que no usan la niebla
///   de Unity (algunos de partículas) no se oscurecen: lo emisivo puede seguir viéndose.
/// Va en el MapBuilder (junto a MapCulling, al que le quita la niebla). Solo actúa en Play.
/// </summary>
[DisallowMultipleComponent]
public class DistanceFog : MonoBehaviour
{
    [Tooltip("Shader Hidden/ProcGen/DistanceFog (asignado para que entre en la build).")]
    public Shader fogShader;

    [Header("Niebla por distancia (radial)")]
    [Tooltip("Fog Start Distance (m): hasta aquí, sin niebla.")]
    [Min(0f)] public float fogStartDistance = 10f;
    [Tooltip("Fog End Distance (m): desde aquí, niebla opaca.")]
    [Min(0.1f)] public float fogEndDistance = 31f;   // 2026-12-22: 18 → 31, para que un fuego lejano se vea
    [Tooltip("Fog Color: negro o negro ligeramente cálido.")]
    public Color fogColor = new Color(0.014f, 0.010f, 0.007f);
    [Tooltip("Niebla también en transparentes y partículas (niebla de Unity con los mismos valores).")]
    public bool fogTransparents = true;

    [Header("Lejos se pierde definición (2026-12-16)")]
    [Tooltip("Desenfoque con la distancia: las siluetas se difuminan antes de desaparecer (0 = nada; 1 ≈ 2,5 px dentro de la niebla).")]
    [Range(0f, 1f)] public float distanceSoftening = 0.6f;
    [Tooltip("Pérdida de color con la distancia, antes de que se la coma la niebla (0 = nada).")]
    [Range(0f, 1f)] public float distanceDesaturation = 0.5f;
    [Tooltip("El plano lejano de la cámara justo detrás del final de la niebla: lo que no usa la niebla de Unity (partículas " +
             "del fuego, emisivos transparentes) tampoco se ve más allá.")]
    public bool clipBeyondFog = true;

    [Tooltip("Cámara con niebla. Vacío = la cámara con tag MainCamera.")]
    public Camera targetCamera;

    Material _material;
    FogPass _fogPass;
    FogParamsPass _transparentFogOn, _transparentFogOff;

    static readonly int FogRangeId = Shader.PropertyToID("_FogRange");
    static readonly int FogColorId = Shader.PropertyToID("_FogColorLin");
    static readonly int FogFrustumId = Shader.PropertyToID("_FogFrustum");
    static readonly int FogSoftId = Shader.PropertyToID("_FogSoft");

    /// <summary>Niebla de Unity sin efecto (factor 1): z·0 + 1.</summary>
    static readonly Vector4 NoFog = new Vector4(0f, 0f, 0f, 1f);

    void OnEnable()
    {
        if (fogShader == null) fogShader = Shader.Find("Hidden/ProcGen/DistanceFog");
        if (fogShader == null || !fogShader.isSupported)
        {
            Debug.LogWarning("[DistanceFog] No se encuentra el shader Hidden/ProcGen/DistanceFog: sin niebla radial.");
            enabled = false;
            return;
        }
        _material = CoreUtils.CreateEngineMaterial(fogShader);
        _fogPass = new FogPass(_material);
        _transparentFogOn = new FogParamsPass("Distance Fog (transparentes)", RenderPassEvent.BeforeRenderingTransparents);
        _transparentFogOff = new FogParamsPass("Distance Fog (fin)", RenderPassEvent.AfterRenderingTransparents);
        _transparentFogOff.fogParams = NoFog;
        SetCullingFog(true);
        ApplyRenderSettings();
        RenderPipelineManager.beginCameraRendering += OnBeginCamera;
    }

    void OnDisable()
    {
        RenderPipelineManager.beginCameraRendering -= OnBeginCamera;
        CoreUtils.Destroy(_material);
        _material = null;
        SetCullingFog(false);
    }

    void LateUpdate() => ApplyRenderSettings();   // por si otro (MapCulling, tests) la cambia

    void OnValidate()
    {
        if (fogEndDistance < fogStartDistance + 0.1f) fogEndDistance = fogStartDistance + 0.1f;
    }

    /// <summary>Quita (o devuelve) la niebla del MapCulling: aquí manda esta.</summary>
    void SetCullingFog(bool external)
    {
        var culling = GetComponent<MapCulling>();
        if (culling == null) culling = FindAnyObjectByType<MapCulling>();
        if (culling == null) return;
        culling.externalFog = external;
        culling.ApplyFog();
    }

    /// <summary>
    /// Niebla de Unity encendida (para que los shaders de transparentes la calculen) pero tan lejos que a los opacos
    /// no les hace nada; los valores de verdad se ponen solo durante los transparentes (FogParamsPass).
    /// </summary>
    void ApplyRenderSettings()
    {
        RenderSettings.fog = fogTransparents;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogStartDistance = 100000f;
        RenderSettings.fogEndDistance = 100001f;
        RenderSettings.fogColor = fogColor;
        var cam = Target();
        if (cam != null)
        {
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = fogColor;
            // Un píxel inválido (NaN: una malla con una normal a cero) pasa a negro antes del bloom, que lo convertía en un destello.
            var data = cam.GetUniversalAdditionalCameraData();
            if (data != null) data.stopNaN = true;
            if (clipBeyondFog) cam.farClipPlane = Mathf.Max(cam.nearClipPlane + 1f, fogEndDistance + 1f);
        }
    }

    Camera Target() => targetCamera != null ? targetCamera : Camera.main;

    void OnBeginCamera(ScriptableRenderContext ctx, Camera cam)
    {
        if (_material == null || cam.cameraType != CameraType.Game) return;
        if (targetCamera != null ? cam != targetCamera : !cam.CompareTag("MainCamera")) return;
        var data = cam.GetUniversalAdditionalCameraData();
        if (data == null || data.scriptableRenderer == null) return;

        float start = fogStartDistance, end = Mathf.Max(fogEndDistance, start + 0.1f);
        float tanY = Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
        _material.SetVector(FogRangeId, new Vector4(start, 1f / (end - start), 0f, 0f));
        _material.SetVector(FogColorId, QualitySettings.activeColorSpace == ColorSpace.Linear ? fogColor.linear : fogColor);
        _material.SetVector(FogFrustumId, new Vector4(tanY * cam.aspect, tanY, 0f, 0f));
        _material.SetVector(FogSoftId, new Vector4(distanceSoftening * 2.5f, distanceDesaturation, 0f, 0f));
        data.scriptableRenderer.EnqueuePass(_fogPass);

        if (fogTransparents)
        {
            // Niebla lineal de Unity: factor = saturate(z · (-1/(fin-inicio)) + fin/(fin-inicio)).
            _transparentFogOn.fogParams = new Vector4(0f, 0f, -1f / (end - start), end / (end - start));
            data.scriptableRenderer.EnqueuePass(_transparentFogOn);
            data.scriptableRenderer.EnqueuePass(_transparentFogOff);
        }
    }

    // ------------------------------------------------------------------ pases

    /// <summary>Pinta la niebla sobre los opacos (antes de los transparentes).</summary>
    class FogPass : ScriptableRenderPass
    {
        readonly Material _material;

        class PassData
        {
            public TextureHandle source;
            public Material material;
        }

        public FogPass(Material material)
        {
            _material = material;
            renderPassEvent = RenderPassEvent.BeforeRenderingTransparents;
            requiresIntermediateTexture = true;
            ConfigureInput(ScriptableRenderPassInput.Depth);
            profilingSampler = new ProfilingSampler("Distance Fog");
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            var resources = frameData.Get<UniversalResourceData>();
            if (resources.isActiveTargetBackBuffer) return;
            TextureHandle depth = resources.cameraDepthTexture;
            if (!depth.IsValid()) return;

            TextureHandle source = resources.activeColorTexture;
            var desc = renderGraph.GetTextureDesc(source);
            desc.name = "_DistanceFogColor";
            desc.clearBuffer = false;
            TextureHandle destination = renderGraph.CreateTexture(desc);

            using (var builder = renderGraph.AddRasterRenderPass<PassData>("Distance Fog", out var data, profilingSampler))
            {
                data.source = source;
                data.material = _material;
                builder.UseTexture(source);
                builder.UseTexture(depth);   // _CameraDepthTexture (SampleSceneDepth)
                builder.SetRenderAttachment(destination, 0);
                builder.SetRenderFunc((PassData d, RasterGraphContext ctx) =>
                    Blitter.BlitTexture(ctx.cmd, d.source, new Vector4(1f, 1f, 0f, 0f), d.material, 0));
            }
            resources.cameraColor = destination;   // lo siguiente (transparentes, postproceso) se pinta encima
        }
    }

    /// <summary>Cambia los parámetros de la niebla de Unity (unity_FogParams) para lo que se pinte a continuación.</summary>
    class FogParamsPass : ScriptableRenderPass
    {
        static readonly int FogParamsId = Shader.PropertyToID("unity_FogParams");
        public Vector4 fogParams;
        readonly string _name;

        class PassData { public Vector4 value; }

        public FogParamsPass(string name, RenderPassEvent evt)
        {
            _name = name;
            renderPassEvent = evt;
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            using (var builder = renderGraph.AddUnsafePass<PassData>(_name, out var data))
            {
                data.value = fogParams;
                builder.AllowPassCulling(false);
                builder.AllowGlobalStateModification(true);
                builder.SetRenderFunc((PassData d, UnsafeGraphContext ctx) => ctx.cmd.SetGlobalVector(FogParamsId, d.value));
            }
        }
    }
}
