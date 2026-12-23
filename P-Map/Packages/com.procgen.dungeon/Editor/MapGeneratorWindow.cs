using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProcGen.EditorTools
{
    /// <summary>
    /// Tools → ProcGen → Generador de mapas. Ajusta el MapBuilder de la escena (habitaciones, pasillos, semilla...)
    /// con una vista previa inmediata del plano: solo datos, sin instanciar nada.
    /// </summary>
    public class MapGeneratorWindow : EditorWindow
    {
        const float PanelWidth = 320f;
        const int ManySeeds = 100;

        MapBuilder _builder;
        SerializedObject _so;
        Layout _layout;
        List<ModuleShape> _shapes;
        PopulationPlan _plan;
        LayoutStats _stats;
        Texture2D _preview;
        string _key;              // ajustes con los que se hizo la vista previa
        int _floor;
        Vector2 _scroll;
        string _manyResult;
        bool _manyOk;
        [SerializeField] bool _structureOnly = true;
        [SerializeField] bool _hideCeilings = true;

        [MenuItem("Tools/ProcGen/Generador de mapas", priority = 0)]
        public static void Open()
        {
            var w = GetWindow<MapGeneratorWindow>("Generador de mapas");
            w.minSize = new Vector2(760f, 460f);
        }

        void OnFocus() => _key = null;   // por si han cambiado los módulos o sus reglas

        void OnDisable()
        {
            if (_preview != null) DestroyImmediate(_preview);
        }

        void OnInspectorUpdate()
        {
            if (_builder == null || Key() != _key) Repaint();   // cambios hechos desde el Inspector, con Ctrl+Z o al dar a Play
        }

        string Key() =>
            $"{_builder.GetInstanceID()}|{_builder.seed}|{(_builder.moduleSet != null ? _builder.moduleSet.GetInstanceID() : 0)}|" +
            $"{JsonUtility.ToJson(_builder.settings)}|{JsonUtility.ToJson(_builder.population)}";

        void OnGUI()
        {
            // Los datos solo cambian en Layout: si cambiaran entre Layout y Repaint, la interfaz daría errores.
            if (Event.current.type == EventType.Layout)
            {
                if (_builder == null)
                {
                    _builder = FindFirstObjectByType<MapBuilder>();
                    _so = _builder != null ? new SerializedObject(_builder) : null;
                    _key = null;
                }
                if (_builder != null) Refresh();
            }
            if (_builder == null || _so == null) { NoBuilderGUI(); return; }

            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.BeginVertical(GUILayout.Width(PanelWidth));
            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            float oldLabel = EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth = 140f;
            SettingsGUI();
            if (_layout != null)
            {
                SceneGUI();
                ResultGUI();
                ManySeedsGUI();
            }
            EditorGUIUtility.labelWidth = oldLabel;
            EditorGUILayout.EndScrollView();
            EditorGUILayout.EndVertical();
            PreviewGUI();
            EditorGUILayout.EndHorizontal();
        }

        void NoBuilderGUI()
        {
            EditorGUILayout.HelpBox("La escena abierta no tiene ningún MapBuilder. Abre la escena de pruebas.", MessageType.Info);
            var scene = EditorBuildSettings.scenes.FirstOrDefault(s => s.enabled);
            if (scene == null || Application.isPlaying) return;
            if (GUILayout.Button($"Abrir «{System.IO.Path.GetFileNameWithoutExtension(scene.path)}»", GUILayout.Height(28f))
                && EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                EditorSceneManager.OpenScene(scene.path);
                GUIUtility.ExitGUI();
            }
        }

        // ------------------------------------------------------------------ ajustes

        void SettingsGUI()
        {
            _so.Update();
            var s = _so.FindProperty("settings");
            var seed = _so.FindProperty("seed");
            var randomOnPlay = _so.FindProperty("randomSeedOnPlay");

            if (Application.isPlaying)
                EditorGUILayout.HelpBox("Estás en Play: los cambios se pierden al salir.", MessageType.Warning);

            Title("Tamaño");
            var rooms = s.FindPropertyRelative("targetRooms");
            EditorGUILayout.IntSlider(rooms, 0, 100, new GUIContent("Habitaciones", "Cuántas habitaciones tiene el mapa, contando la inicial. 0 = sin número fijo."));
            if (rooms.intValue == 0)
            {
                EditorGUILayout.HelpBox("0 = sin número fijo: coloca piezas (salas y pasillos mezclados) hasta el máximo.", MessageType.None);
                EditorGUILayout.PropertyField(s.FindPropertyRelative("targetModules"), new GUIContent("Piezas, máximo"));
                EditorGUILayout.PropertyField(s.FindPropertyRelative("minModules"), new GUIContent("Piezas, mínimo"));
            }
            EditorGUILayout.IntSlider(s.FindPropertyRelative("corridorPercent"), 25, 300,
                new GUIContent("Pasillos (%)", "100 = normal. Menos = habitaciones más juntas. Más = recorridos más largos."));
            var floors = s.FindPropertyRelative("depth");
            EditorGUILayout.IntSlider(floors, 1, 5, new GUIContent("Pisos", "Sin contar la entrada. Se empieza arriba y se baja."));
            EditorGUILayout.PropertyField(s.FindPropertyRelative("entrance"), new GUIContent("Entrada arriba", "Una sala sola con una escalera que baja al primer piso."));
            if ((floors.intValue > 1 || s.FindPropertyRelative("entrance").boolValue) && _shapes != null && !HasVerticalModules())
                EditorGUILayout.HelpBox("El ModuleSet no tiene ningún módulo de escalera ni de agujero: el mapa saldrá en un solo piso.", MessageType.Warning);

            Title("Forma");
            EditorGUILayout.PropertyField(s.FindPropertyRelative("connectLoops"),
                new GUIContent("Crear bucles", "Une huecos que quedan enfrentados, para que haya más de un camino."));
            EditorGUILayout.PropertyField(s.FindPropertyRelative("pruneDeadEndCorridors"),
                new GUIContent("Quitar callejones", "Elimina los pasillos que no llevan a ninguna parte."));

            Title("Semilla");
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("◀", GUILayout.Width(28f))) SetSeed(seed, seed.intValue - 1);
            seed.intValue = EditorGUILayout.IntField(seed.intValue);   // sin PropertyField: pintaría también su [Header]
            if (GUILayout.Button("▶", GUILayout.Width(28f))) SetSeed(seed, seed.intValue + 1);
            EditorGUILayout.EndHorizontal();
            if (GUILayout.Button("Semilla al azar", GUILayout.Height(24f))) SetSeed(seed, MapBuilder.NewSeed());
            bool keep = EditorGUILayout.ToggleLeft(new GUIContent("Usar esta semilla al dar a Play",
                "Si no, en cada Play sale un mapa distinto con estos mismos ajustes."), !randomOnPlay.boolValue);
            if (keep == randomOnPlay.boolValue) randomOnPlay.boolValue = !keep;

            if (_so.ApplyModifiedProperties()) Repaint();
        }

        static void SetSeed(SerializedProperty seed, int value)
        {
            GUI.FocusControl(null);   // si el campo se está editando, seguiría enseñando el número antiguo
            seed.intValue = value;
        }

        bool HasVerticalModules() => _shapes.Any(sh => sh.ChangesFloor);

        void Refresh()
        {
            string key = Key();
            if (key == _key) return;
            _key = key;
            _manyResult = null;
            _layout = null;
            if (_preview != null) DestroyImmediate(_preview);
            if (_builder.moduleSet == null || _builder.moduleSet.startModule == null) return;

            var s = _builder.settings;
            _shapes = LayoutGenerator.BuildShapes(_builder.moduleSet, s.corridorTag);
            _layout = LayoutGenerator.Generate(_shapes, s, _builder.seed, _builder.moduleSet.version, false);
            _plan = Populator.Plan(_layout, _shapes, _builder.population);
            _stats = LayoutStats.Of(_layout, _shapes, s.roomTag);
            _floor = Mathf.Clamp(_floor, 0, MaxFloor());
            _preview = LayoutPreview.Draw(_layout, _shapes, _plan, _floor);
        }

        int MaxFloor()
        {
            int max = 0;
            foreach (var m in _layout.modules)
                foreach (var c in _shapes[m.def].cells) max = Mathf.Max(max, m.cell.y + c.y);
            return max;
        }

        // ------------------------------------------------------------------ escena, resultado y muchas semillas

        void SceneGUI()
        {
            Title("Construir en 3D");
            using (new EditorGUI.DisabledScope(Application.isPlaying))
            {
                _structureOnly = EditorGUILayout.ToggleLeft(new GUIContent("Solo estructura", "Sin antorchas, puertas ni barriles."), _structureOnly);
                _hideCeilings = EditorGUILayout.ToggleLeft(new GUIContent("Ocultar techos en la vista Scene",
                    "Para ver el mapa desde arriba. No cambia nada en el juego."), _hideCeilings);
            }
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Construir en la escena", GUILayout.Height(28f))) BuildInScene();
            if (GUILayout.Button("Borrar", GUILayout.Width(70f), GUILayout.Height(28f)))
            {
                _builder.Clear();
                if (!Application.isPlaying) EditorSceneManager.MarkSceneDirty(_builder.gameObject.scene);
            }
            EditorGUILayout.EndHorizontal();
        }

        void BuildInScene()
        {
            MapBuilderEditor.Run(_builder, _builder.seed, _structureOnly && !Application.isPlaying);
            if (Application.isPlaying || _builder.MapRoot == null) return;
            if (_hideCeilings)
                foreach (var t in _builder.MapRoot.GetComponentsInChildren<Transform>())
                    if (t.name.StartsWith("Ceiling")) SceneVisibilityManager.instance.Hide(t.gameObject, true);

            var view = SceneView.lastActiveSceneView;
            var renderers = _builder.MapRoot.GetComponentsInChildren<Renderer>();
            if (view == null || renderers.Length == 0) return;
            var bounds = renderers[0].bounds;
            foreach (var r in renderers) bounds.Encapsulate(r.bounds);
            view.LookAt(bounds.center, Quaternion.Euler(60f, 0f, 0f), bounds.extents.magnitude);
        }

        void ResultGUI()
        {
            Title("Este mapa");
            int wanted = _builder.settings.targetRooms;
            if (!_layout.valid)
                EditorGUILayout.HelpBox("No válido: hay zonas a las que no se puede llegar o de las que no se puede volver.", MessageType.Error);
            else if (_stats.rooms < wanted)
                EditorGUILayout.HelpBox($"Con esta semilla solo salen {_stats.rooms} de {wanted} habitaciones. Prueba otra semilla o cambia los pasillos.", MessageType.Warning);

            EditorGUILayout.LabelField("Habitaciones", _stats.rooms.ToString());
            if (_stats.roomsOnFloor.Length > 1)
            {
                EditorGUILayout.LabelField("Por piso (0, 1...)", string.Join(" + ", _stats.roomsOnFloor));
                EditorGUILayout.LabelField("Escaleras", _stats.stairs.ToString());
            }
            EditorGUILayout.LabelField("Pasillos", _stats.corridors.ToString());
            EditorGUILayout.LabelField("Tamaño", $"{_stats.sizeMeters.x} × {_stats.sizeMeters.y} m");
            EditorGUILayout.LabelField("Caminos alternativos", _stats.loops.ToString());
            EditorGUILayout.LabelField("Salas con una puerta", _stats.singleDoorRooms.ToString());
            EditorGUILayout.LabelField("Punto más lejano", $"a {_stats.farthest} piezas del inicio");

            EditorGUILayout.Space(4f);
            var counts = new int[_shapes.Count];
            foreach (var m in _layout.modules) counts[m.def]++;
            for (int i = 0; i < _shapes.Count; i++)
                if (!_shapes[i].isCorridor) Legend(LayoutPreview.ColorOf(_shapes, i), _shapes[i].def.id, counts[i].ToString());
            Legend(LayoutPreview.CorridorColor, "pasillos", _stats.corridors.ToString());
            if (_stats.stairs > 0) Legend(LayoutPreview.LadderColor, "escaleras", _stats.stairs.ToString());
            Legend(Color.white, "punto blanco: inicio", "");
            Legend(LayoutPreview.ExitColor, "punto amarillo: salida", "");
        }

        void ManySeedsGUI()
        {
            Title("Probar estos ajustes");
            if (GUILayout.Button($"Probar {ManySeeds} semillas")) RunManySeeds();
            if (_manyResult != null) EditorGUILayout.HelpBox(_manyResult, _manyOk ? MessageType.Info : MessageType.Warning);
            EditorGUILayout.Space(8f);
        }

        void RunManySeeds()
        {
            var s = _builder.settings;
            int minC = int.MaxValue, maxC = 0, sumC = 0, minR = int.MaxValue, maxR = 0, sumR = 0;
            var bad = new List<int>();
            for (int seed = 1; seed <= ManySeeds; seed++)
            {
                var l = LayoutGenerator.Generate(_shapes, s, seed, _builder.moduleSet.version, false);
                var st = LayoutStats.Of(l, _shapes, s.roomTag);
                if (!l.valid || (s.targetRooms > 0 ? st.rooms < s.targetRooms : l.modules.Count < s.minModules)
                    || (s.floors > 1 && HasVerticalModules() && st.roomsOnFloor.Count(n => n > 0) < Mathf.Min(s.floors, st.rooms))) bad.Add(seed);
                minC = Mathf.Min(minC, st.corridors); maxC = Mathf.Max(maxC, st.corridors); sumC += st.corridors;
                minR = Mathf.Min(minR, st.rooms); maxR = Mathf.Max(maxR, st.rooms); sumR += st.rooms;
            }
            _manyOk = bad.Count == 0;
            _manyResult = $"{ManySeeds - bad.Count} de {ManySeeds} semillas cumplen los ajustes.\n" +
                          $"Habitaciones: de {minR} a {maxR} (media {sumR / ManySeeds})\n" +
                          $"Pasillos: de {minC} a {maxC} (media {sumC / ManySeeds})";
            if (!_manyOk) _manyResult += "\nFallan: " + string.Join(", ", bad.Take(12)) + (bad.Count > 12 ? "..." : "");
        }

        // ------------------------------------------------------------------ dibujo

        void PreviewGUI()
        {
            EditorGUILayout.BeginVertical();
            int maxFloor = _layout != null ? MaxFloor() : 0;
            if (maxFloor > 0)
            {
                int f = GUILayout.Toolbar(_floor, Enumerable.Range(0, maxFloor + 1).Select(i => $"Piso {i}").ToArray());
                if (f != _floor) { _floor = f; _key = null; Repaint(); }
            }
            var rect = GUILayoutUtility.GetRect(100f, 10000f, 100f, 10000f, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            EditorGUI.DrawRect(rect, LayoutPreview.Background);
            if (_preview != null) GUI.DrawTexture(rect, _preview, ScaleMode.ScaleToFit);
            else EditorGUI.LabelField(rect, "El MapBuilder no tiene ModuleSet o módulo inicial.", EditorStyles.centeredGreyMiniLabel);
            EditorGUILayout.EndVertical();
        }

        static void Title(string text)
        {
            EditorGUILayout.Space(6f);
            EditorGUILayout.LabelField(text, EditorStyles.boldLabel);
        }

        static void Legend(Color color, string label, string value)
        {
            var r = EditorGUILayout.GetControlRect(false, 16f);
            EditorGUI.DrawRect(new Rect(r.x + 2f, r.y + 2f, 12f, 12f), color);
            EditorGUI.LabelField(new Rect(r.x + 20f, r.y, r.width - 60f, r.height), label);
            EditorGUI.LabelField(new Rect(r.xMax - 36f, r.y, 36f, r.height), value);
        }
    }
}
