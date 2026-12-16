using System.Collections.Generic;
using UnityEngine;

namespace ProcGen
{
    /// <summary>
    /// Muestra solo los módulos a menos de 'viewDistance' metros recorriendo puertas desde el observador,
    /// y pone niebla lineal que termina en esa distancia (lo que se oculta ya no se vería).
    /// Solo apaga renderers y luces: colliders, NavMesh y lógica siguen funcionando.
    /// </summary>
    [RequireComponent(typeof(MapBuilder))]
    public class MapCulling : MonoBehaviour
    {
        [Tooltip("Cámara del jugador local. Vacío = Camera.main.")]
        public Transform viewer;
        [Min(4f)] public float viewDistance = 32f;
        [Min(0.02f)] public float updateInterval = 0.15f;
        public bool cullingEnabled = true;

        [Header("Niebla")]
        public bool fog = true;
        public Color fogColor = new Color(0.02f, 0.02f, 0.03f);
        [Tooltip("Dónde empieza la niebla, en tanto por uno de viewDistance. 2026-12-16: 0,5 (antes 0,35: oscurecía desde los 11 m).")]
        [Range(0f, 1f)] public float fogStartFraction = 0.5f;
        [Tooltip("Otro componente (DistanceFog) pone la niebla: aquí solo se ajusta el plano lejano de la cámara.")]
        public bool externalFog;

        MapBuilder _builderField;
        MapBuilder _builder => _builderField != null ? _builderField : (_builderField = GetComponent<MapBuilder>());
        bool _dirty;
        float _timer;
        int _lastModule = -1;
        Renderer[][] _renderers;
        Light[][] _lights;
        bool[] _visible;
        bool[] _done;
        float[] _dist;
        Vector3[] _entry;
        List<(int other, Vector3 door)>[] _adj;

        public int VisibleCount { get; private set; }
        public int CurrentModule => _lastModule;

        /// <summary>Si el módulo i se ve ahora (true si no hay culling o i no es un módulo). Para lo que se crea después
        /// de recoger los renderers y no cuelga del módulo (las marcas de carbón).</summary>
        public bool IsVisible(int i) => _visible == null || i < 0 || i >= _visible.Length || _visible[i];

        void OnEnable()
        {
            _builder.Generated += OnGenerated;
            ApplyFog();
        }

        void OnDisable()
        {
            if (_builderField != null) _builderField.Generated -= OnGenerated;
            // Al desactivar el culling, que se vuelva a ver todo.
            if (_renderers != null)
                for (int i = 0; i < _renderers.Length; i++) SetVisible(i, true, true);
        }

        void OnGenerated(MapBuilder _) => _dirty = true;

        void OnValidate() { if (Application.isPlaying) ApplyFog(); }

        public void ApplyFog()
        {
            if (externalFog)
            {
                var c = viewer != null ? viewer.GetComponentInChildren<Camera>() : Camera.main;
                if (c != null) c.farClipPlane = Mathf.Max(c.nearClipPlane + 1f, viewDistance + 2f);
                return;
            }
            RenderSettings.fog = fog;
            if (!fog) return;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = fogColor;
            RenderSettings.fogStartDistance = viewDistance * fogStartFraction;
            RenderSettings.fogEndDistance = viewDistance;
            var cam = viewer != null ? viewer.GetComponentInChildren<Camera>() : Camera.main;
            if (cam != null)
            {
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = fogColor;
                cam.farClipPlane = Mathf.Max(cam.nearClipPlane + 1f, viewDistance + 2f);
            }
        }

        /// <summary>Recoge renderers y luces de cada módulo (incluye lo que se añadió después: antorchas, puertas...).</summary>
        public void Rebuild()
        {
            _dirty = false;
            int n = _builder.Instances.Count;
            _renderers = new Renderer[n][];
            _lights = new Light[n][];
            _visible = new bool[n];
            _done = new bool[n];
            _dist = new float[n];
            _entry = new Vector3[n];
            _adj = new List<(int, Vector3)>[n];
            for (int i = 0; i < n; i++)
            {
                _renderers[i] = _builder.Instances[i].GetComponentsInChildren<Renderer>(true);
                _lights[i] = _builder.Instances[i].GetComponentsInChildren<Light>(true);
                _visible[i] = true;
                _adj[i] = new List<(int, Vector3)>();
            }
            if (_builder.CurrentLayout != null)
                foreach (var l in _builder.CurrentLayout.links)
                {
                    var door = _builder.Instances[l.moduleA].GetConnectors()[l.connA].transform.position;
                    _adj[l.moduleA].Add((l.moduleB, door));
                    _adj[l.moduleB].Add((l.moduleA, door));   // se ve en los dos sentidos aunque solo se pueda bajar
                }
            _lastModule = -1;
            ApplyFog();
            Refresh(true);
        }

        void LateUpdate()
        {
            if (_dirty) Rebuild();
            if (_renderers == null) return;
            _timer -= Time.deltaTime;
            if (_timer > 0f) return;
            _timer = updateInterval;
            Refresh(false);
        }

        /// <summary>Recalcula qué se ve. Público para tests/herramientas.</summary>
        public void Refresh(bool force)
        {
            if (_renderers == null) return;
            int n = _renderers.Length;
            var v = viewer != null ? viewer : (Camera.main != null ? Camera.main.transform : null);
            if (!cullingEnabled || v == null)
            {
                for (int i = 0; i < n; i++) SetVisible(i, true, force);
                VisibleCount = n;
                return;
            }

            int cur = _builder.ModuleIndexAt(v.position);
            if (cur < 0) cur = _lastModule;          // en el hueco de una puerta, por ejemplo
            if (cur < 0) { for (int i = 0; i < n; i++) SetVisible(i, true, force); VisibleCount = n; return; }
            _lastModule = cur;

            // Dijkstra sencillo (n pequeño): distancia recorriendo puertas.
            for (int i = 0; i < n; i++) { _dist[i] = float.MaxValue; _done[i] = false; }
            var done = _done;
            _dist[cur] = 0f;
            _entry[cur] = v.position;
            while (true)
            {
                int best = -1;
                for (int i = 0; i < n; i++)
                    if (!done[i] && _dist[i] < viewDistance && (best < 0 || _dist[i] < _dist[best])) best = i;
                if (best < 0) break;
                done[best] = true;
                foreach (var (other, door) in _adj[best])
                {
                    float d = _dist[best] + Vector3.Distance(_entry[best], door);
                    if (d < _dist[other]) { _dist[other] = d; _entry[other] = door; }
                }
            }

            int count = 0;
            for (int i = 0; i < n; i++)
            {
                bool vis = _dist[i] < viewDistance;
                if (vis) count++;
                SetVisible(i, vis, force);
            }
            VisibleCount = count;
        }

        void SetVisible(int i, bool vis, bool force)
        {
            if (!force && _visible[i] == vis) return;
            _visible[i] = vis;
            // Lo que ha salido del módulo (una antorcha que alguien se ha llevado) ya no se oculta con él.
            var inst = _builder.Instances.Count > i ? _builder.Instances[i] : null;
            var root = inst != null ? inst.transform : null;
            foreach (var r in _renderers[i]) if (r != null) r.enabled = vis || Left(r, root);
            foreach (var l in _lights[i]) if (l != null) l.enabled = vis || Left(l, root);
        }

        static bool Left(Component c, Transform root) => root != null && !c.transform.IsChildOf(root);
    }
}
