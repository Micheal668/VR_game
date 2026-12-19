using System;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using static LunarEscape.Editor.LunarToolBuilder;

namespace LunarEscape.Editor
{
    // 第二天（场景 11）：事故中坍塌的三根钢梁堵住了出口通道外端，必须用激光切割器沿红色切割线切断两端。
    // 切割器挂在通道南墙的支架上（泄压开门后才进得去）。同时在开场黑幕上叠加“第二天”标题。
    // 须在 Install Voice Hints and Decompression 之后执行；可重复执行。
    public static class InstallDayTwoCutter
    {
        private const string BlockadeName = "Exit Beam Blockade";
        private const string CutterRackName = "Laser Cutter Bracket";

        [MenuItem("Lunar Escape/Install Day Two: Exit Beams and Laser Cutter (Life Support Scene)")]
        public static void Install()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            BuildRepairScene.RefreshFont();
            EditorSceneManager.OpenScene(BuildLifeSupportScene.ScenePath);
            ApplyToCurrentScene();
            EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();
            Debug.Log("DAY_TWO_CUTTER_INSTALLED");
        }

        [MenuItem("Lunar Escape/Clear Exit Beams (Play Mode)")]
        public static void ClearInPlayMode() { var b = UnityEngine.Object.FindAnyObjectByType<BeamBlockade>(); if (b != null) b.ClearInstantly(); }
        [MenuItem("Lunar Escape/Clear Exit Beams (Play Mode)", true)]
        private static bool CanClear() => Application.isPlaying && UnityEngine.Object.FindAnyObjectByType<BeamBlockade>() != null;

        public static void ApplyToCurrentScene()
        {
            var session = UnityEngine.Object.FindAnyObjectByType<StationMissionSession>(FindObjectsInactive.Include);
            var life = session.GetComponent<LifeSupportMission>();
            if (life == null) throw new InvalidOperationException("请先执行 Install Life Support and Cockpit。");
            var ground = session.GetComponent<FlightScenePresenter>().GroundRoot.transform;
            foreach (var name in new[] { BlockadeName })
            {
                var old = ground.Find(name);
                if (old != null) UnityEngine.Object.DestroyImmediate(old.gameObject);
            }

            var (south, north) = MeasurePassage();
            var rackWall = ground.GetComponentsInChildren<BoxCollider>(true).First(c => c.name == "Exit airlock south");
            var cutters = BuildCutterRack(ground, rackWall.bounds.max.z);
            var blockade = BuildBeams(ground, south, north, session, cutters[0]);
            blockade.ConfigureCutters(cutters);
            var director = session.GetComponentInChildren<MissionVoiceDirector>(true);
            if (director != null) { director.ConfigureBlockade(blockade); EditorUtility.SetDirty(director); }
            BuildDayTitle(session);
            RussianByDefault();
            AddDesktopTrigger();
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        }

        // 出口通道（x 4–8.1，沿 z 方向两侧墙）的内墙面位置：从通道中线向两侧打射线。
        private static (float south, float north) MeasurePassage()
        {
            Physics.SyncTransforms();
            float Cast(Vector3 direction, float fallback)
            {
                var origin = new Vector3(7.4f, 1.2f, 1.7f);
                return Physics.Raycast(origin, direction, out var hit, 3f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ? hit.point.z : fallback;
            }
            float south = Cast(Vector3.back, 0.7f), north = Cast(Vector3.forward, 2.7f);
            Debug.Log($"DAY_TWO_PASSAGE south={south:0.000} north={north:0.000}");
            return (south, north);
        }

        // 只整理枪架，保留现有钢梁与剧情，更新可用的工具引用。
        public static void ArrangeCuttersInCurrentScene()
        {
            var session = UnityEngine.Object.FindAnyObjectByType<StationMissionSession>(FindObjectsInactive.Include);
            var ground = session.GetComponent<FlightScenePresenter>().GroundRoot.transform;
            var wall = ground.GetComponentsInChildren<BoxCollider>(true).FirstOrDefault(c => c.name == "Exit airlock south");
            float south = wall != null ? wall.bounds.max.z : MeasurePassage().south;
            var cutters = BuildCutterRack(ground,south);
            var blockade = ground.GetComponentInChildren<BeamBlockade>(true);
            if (blockade != null) { blockade.ConfigureCutters(cutters); EditorUtility.SetDirty(blockade); }
            var chamberPanel = ground.GetComponentsInChildren<RectTransform>(true)
                .FirstOrDefault(panel => panel.name == "Airlock Panel Chamber");
            if (chamberPanel != null)
            {
                var position = chamberPanel.position;
                position.y = 1.9f;
                chamberPanel.position = position;
                EditorUtility.SetDirty(chamberPanel);
            }
        }

        private static LaserCutter[] BuildCutterRack(Transform ground, float southWall)
        {
            // 保留原来的 01、02 和抓取配置，移除旧版 03、04 连同旧挂点。
            const int count = 2;
            var cutters = ground.GetComponentsInChildren<LaserCutter>(true)
                .OrderBy(c => c.name,StringComparer.Ordinal).ThenBy(c => c.transform.GetSiblingIndex()).ToList();
            foreach (var cutter in cutters) cutter.transform.SetParent(ground,true);
            var old = ground.Find(CutterRackName);
            if (old != null) UnityEngine.Object.DestroyImmediate(old.gameObject);
            while (cutters.Count > count)
            {
                UnityEngine.Object.DestroyImmediate(cutters[^1].gameObject);
                cutters.RemoveAt(cutters.Count - 1);
            }
            while (cutters.Count < count) cutters.Add(BuildCutter(ground,Vector3.zero,Quaternion.identity));
            var rack = Frame(ground,CutterRackName,new Vector3(4.7f,1.24f,southWall+.012f));
            for (int i = 0; i < cutters.Count; i++)
            {
                // 中央竖向结构梁位于 x≈6.05；两把均放在进门一侧。
                float alongWall = i * .62f;
                var mount = Frame(rack,"Cutter Wall Mount " + (i+1),new Vector3(alongWall,0,0));
                Prim(mount,"Bracket Back",PrimitiveType.Cube,new Vector3(.07f,.07f,.01f),new Vector3(.48f,.34f,.02f),"Station Graphite");
                Prim(mount,"Bracket Shelf",PrimitiveType.Cube,new Vector3(.07f,-.082f,.105f),new Vector3(.45f,.016f,.21f),"Station Shell",collider:true);
                Prim(mount,"Bracket Lip",PrimitiveType.Cube,new Vector3(.07f,-.067f,.205f),new Vector3(.45f,.035f,.008f),"Safety Amber");
                var label = Text(mount,"Cutter Label",new Vector3(.07f,.22f,.025f),Quaternion.Euler(0,180,0),new Vector2(.47f,.08f),.27f,new Color(1,.8f,.4f));
                label.gameObject.AddComponent<LocalizedText>().Configure(UnityEngine.Object.FindAnyObjectByType<LocalizationService>(FindObjectsInactive.Include),"day2.cutter.label");
                var number = Text(mount,"Cutter Number",new Vector3(-.13f,.1f,.025f),Quaternion.Euler(0,180,0),new Vector2(.09f,.08f),.24f,Color.white);
                number.text = (i+1).ToString("00");
                Lamp(mount,"Bracket Lamp",new Vector3(.27f,.2f,.025f)).State = LampState.Next;
                cutters[i].name = "Laser Cutter " + (i+1).ToString("00");
                // 枪口沿墙朝出口，握把离墙16cm，两个抓取范围彼此分开。
                BuildHolster(mount,"Cutter Holster " + (i+1),new Vector3(0,0,.16f),Quaternion.LookRotation(Vector3.right,Vector3.up),cutters[i]);
                EditorUtility.SetDirty(cutters[i]);
            }
            // 旧存档模板也记录了工具的变换。缩减挂架时一起清掉已移除工具的引用。
            var prep = ground.GetComponentInChildren<StationPreparation>(true);
            if (prep != null)
            {
                var so = new SerializedObject(prep);
                var tools = so.FindProperty("looseTools");
                for (int i = tools.arraySize - 1; i >= 0; --i)
                    if (tools.GetArrayElementAtIndex(i).objectReferenceValue == null) tools.DeleteArrayElementAtIndex(i);
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            return cutters.ToArray();
        }

        private static BeamBlockade BuildBeams(Transform ground, float south, float north, StationMissionSession session, LaserCutter cutter)
        {
            var root = Frame(ground, BlockadeName, new Vector3(7.75f, 0f, (south + north) * 0.5f));
            float s = south + .025f, n = north - .025f; // 两端插进墙里
            var beams = new[]
            {
                Beam(root, "Lower hatch section", new Vector3(7.76f, .36f, s), new Vector3(7.76f, .36f, n)),
                Beam(root, "Middle hatch section", new Vector3(7.76f, 1.06f, s), new Vector3(7.76f, 1.06f, n)),
                Beam(root, "Upper hatch section", new Vector3(7.76f, 1.76f, s), new Vector3(7.76f, 1.76f, n))
            };
            var blockade = root.gameObject.AddComponent<BeamBlockade>();
            blockade.Configure(beams, session.Mission, cutter, session.Exit.PlayerBody);
            foreach (var beam in beams) EditorUtility.SetDirty(beam);
            EditorUtility.SetDirty(blockade);
            return blockade;
        }

        // 一根工字钢：朝玩家（-X）的翼缘上，靠两端各画一条横跨梁高的红色切割线。
        private static CutBeam Beam(Transform parent, string name, Vector3 a, Vector3 b)
        {
            Vector3 along = (b - a).normalized, facing = Vector3.left;
            var up = Vector3.Cross(facing, along);
            var rotation = Quaternion.LookRotation(facing, up);
            if (Vector3.Dot(rotation * Vector3.right, along) < 0f) rotation = Quaternion.LookRotation(facing, -up);
            float length = Vector3.Distance(a, b);
            var beam = new GameObject(name).transform;
            beam.SetParent(parent, true);
            beam.SetPositionAndRotation((a + b) * 0.5f, rotation);
            Prim(beam, "Beam Web", PrimitiveType.Cube, Vector3.zero, new Vector3(length, .695f, .095f), "Station Graphite");
            Prim(beam, "Beam Front Flange", PrimitiveType.Cube, new Vector3(0f, 0f, 0.055f), new Vector3(length, .64f, .012f), "Station Shell");
            Prim(beam, "Beam Back Flange", PrimitiveType.Cube, new Vector3(0f, 0f, -0.055f), new Vector3(length, .64f, .012f), "Station Shell");
            // 不加警示条纹：红色应急灯下黄色条纹也发红，会和切割线混淆。只在梁面上留几颗深色螺栓。
            for (float x = -length * 0.5f + 0.55f; x < length * 0.5f - 0.5f; x += 0.4f)
                Prim(beam, "Beam Rivet", PrimitiveType.Cylinder, new Vector3(x, 0.05f, 0.063f), new Vector3(0.025f, 0.004f, 0.025f), "Station Graphite", Quaternion.Euler(90f, 0f, 0f));
            var collider = beam.gameObject.AddComponent<BoxCollider>();
            collider.size = new Vector3(length, .69f, .12f);
            var body = beam.gameObject.AddComponent<Rigidbody>();
            body.isKinematic = true; body.mass = 40f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            var cuts = new[] { Cut(beam, "Cut Line A", -length * 0.5f + 0.3f), Cut(beam, "Cut Line B", length * 0.5f - 0.3f) };
            var steel = beam.gameObject.AddComponent<CutBeam>();
            steel.Configure(cuts); steel.ConfigureShutter();
            return steel;
        }

        private static CutLine Cut(Transform beam, string name, float x)
        {
            var line = Frame(beam, name, new Vector3(x, 0f, 0.0625f));
            const int count = 4; const float height = 0.16f;
            var parts = new Renderer[count];
            for (int i = 0; i < count; i++)
            {
                float y = -height * 0.5f + height * (i + 0.5f) / count;
                parts[i] = Prim(line, "Cut Mark " + i, PrimitiveType.Cube, new Vector3(0f, y, 0f), new Vector3(0.03f, height / count * 0.8f, 0.003f), "Cockpit Lamp").GetComponent<Renderer>();
            }
            var cut = line.gameObject.AddComponent<CutLine>();
            cut.Configure(new Vector3(0f, -height * 0.5f, 0f), new Vector3(0f, height * 0.5f, 0f), parts);
            return cut;
        }

        // 俄语是主语言：场景默认俄语（玩家仍可在屏幕上切换中文与英文）。
        public static void RussianByDefault()
        {
            foreach (var language in UnityEngine.Object.FindObjectsByType<LocalizationService>(FindObjectsInactive.Include))
            {
                var serialized = new SerializedObject(language);
                serialized.FindProperty("currentLanguage").enumValueIndex = (int)GameLanguage.Russian;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        // 键鼠模拟器上挂扳机力度调节（- / = 键），在电脑上也能试半按扳机。
        public static void AddDesktopTrigger()
        {
            foreach (var simulator in UnityEngine.Object.FindObjectsByType<CollisionAwareSimulator>(FindObjectsInactive.Include))
                if (simulator.GetComponent<DesktopTriggerLevel>() == null) simulator.gameObject.AddComponent<DesktopTriggerLevel>();
        }

        // 第二天的标题：叠在剧情“睁眼”黑幕之上（黑幕本身由 StationExpansionMission 控制）。
        private static void BuildDayTitle(StationMissionSession session)
        {
            var camera = session.Player.Camera.transform;
            var canvas = camera.Find("Station Eye Effects");
            if (canvas == null) { Debug.LogWarning("没有找到 Station Eye Effects，跳过第二天标题。"); return; }
            foreach (var n in new[] { "Day Title", "Day Subtitle" }) { var old = canvas.Find(n); if (old != null) UnityEngine.Object.DestroyImmediate(old.gameObject); }
            var fade = canvas.GetComponent<ScreenFade>();
            if (fade == null) fade = canvas.gameObject.AddComponent<ScreenFade>();
            var (title, subtitle) = TitleTexts(canvas);
            LayoutAlarm(title, subtitle);
            fade.Configure(null, title, subtitle, "day.title.2", "day.title.sub.2", false);
            EditorUtility.SetDirty(fade);
        }

        // 三行泄压警报与日期分开，窄视野下也能读完最长一行。
        internal static void LayoutAlarm(TMP_Text title, TMP_Text subtitle)
        {
            title.rectTransform.anchoredPosition = new Vector2(0, .027f);
            subtitle.rectTransform.sizeDelta = new Vector2(.30f, .064f);
            subtitle.rectTransform.anchoredPosition = new Vector2(0, -.021f);
            subtitle.enableAutoSizing = true;
            subtitle.fontSizeMin = .009f;
            subtitle.fontSizeMax = .011f;
        }

        // 标题文字：头前 0.18 m 的画布上，字号按 1 单位 = 1 米换算。
        public static (TMP_Text title, TMP_Text subtitle) TitleTexts(Transform canvas)
        {
            TMP_Text Make(string name, float y, float size, Color color)
            {
                var go = new GameObject(name, typeof(RectTransform));
                go.transform.SetParent(canvas, false);
                go.layer = canvas.gameObject.layer;
                var text = go.AddComponent<TextMeshProUGUI>();
                text.font = StationFont; text.fontSize = size; text.color = color;
                text.alignment = TextAlignmentOptions.Center; text.textWrappingMode = TextWrappingModes.NoWrap;
                text.rectTransform.sizeDelta = new Vector2(0.5f, 0.08f);
                text.rectTransform.anchoredPosition = new Vector2(0f, y);
                text.alpha = 0f; text.raycastTarget = false;
                return text;
            }
            return (Make("Day Title", 0.015f, 0.03f, new Color(0.92f, 0.96f, 1f)), Make("Day Subtitle", -0.02f, 0.011f, new Color(0.6f, 0.85f, 0.95f)));
        }
    }
}
