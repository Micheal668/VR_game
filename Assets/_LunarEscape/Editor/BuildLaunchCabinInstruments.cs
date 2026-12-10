using System;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace LunarEscape.Editor
{
    public static class BuildLaunchCabinInstruments
    {
        private const string DashboardName = "Launch Flight Dashboard";
        private const string MonitorName = "Launch Exterior Monitor";

        public static LaunchCabinInstruments Build(LaunchCinematic timeline, LocalizationService localization)
        {
            if (timeline == null || timeline.Rocket == null || timeline.Rocket.Orion == null)
                throw new ArgumentException("Launch instruments require the configured Orion capsule.", nameof(timeline));
            if (localization == null) throw new ArgumentNullException(nameof(localization));
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/_LunarEscape/Fonts/Station Multilingual SDF.asset");
            if (font == null) throw new InvalidOperationException("Station multilingual font is missing.");
            var cabin = timeline.Rocket.Orion;
            // 重建仪表前恢复上次记录的安装位置，避免把收纳偏移重复写入初始坐标。
            timeline.Rocket.SetHatchClosure(1);
            foreach (string name in new[] { DashboardName, MonitorName })
            {
                var old = cabin.Find(name);
                if (old != null) Object.DestroyImmediate(old.gameObject);
            }
            var ui = new LocalizedPanelBuilder(font, localization);
            var dashboard = Panel(ui, cabin, DashboardName, CrewCapsuleLayout.DashboardPosition,
                CrewCapsuleLayout.DashboardRotation, new Vector2(1480, 800), .00115f);
            ui.Label(dashboard, "Flight data title", "landing.panel.navigation", new Vector2(0, 350),
                new Vector2(1380, 50), 28, new Color(.4f, .9f, 1));
            var phase = ui.Label(dashboard, "Launch phase", "prologue.Boarding", new Vector2(0, 245),
                new Vector2(1360, 135), 36, Color.white);
            var countdown = ui.Label(dashboard, "Launch countdown", "prologue.Countdown", new Vector2(0, 105),
                new Vector2(1340, 110), 42, new Color(1, .84f, .4f));
            var altitude = ui.Label(dashboard, "Launch altitude", "landing.panel.navigation", new Vector2(-340, -65),
                new Vector2(650, 125), 40, new Color(.65f, .95f, 1)).GetComponent<TMP_Text>();
            // 这类短仪表标签没有通用目录键，由运行时随 LanguageChanged 更新三语。
            Object.DestroyImmediate(altitude.GetComponent<LocalizedText>());
            var engine = ui.Label(dashboard, "Launch engine", "landing.panel.thrust", new Vector2(340, -65),
                new Vector2(650, 125), 40, new Color(.65f, .95f, 1));
            ui.Rectangle(dashboard, "Engine level background", new Vector2(340, -160), new Vector2(580, 18), new Color(.12f, .22f, .26f));
            var engineBar = Filled(ui.Rectangle(dashboard, "Engine level", new Vector2(340, -160),
                new Vector2(580, 18), new Color(.35f, .95f, .65f)));
            var missionClock = ui.Label(dashboard, "Launch mission clock", "landing.panel.navigation", new Vector2(0, -250),
                new Vector2(1320, 56), 28, new Color(.65f, .95f, 1)).GetComponent<TMP_Text>();
            Object.DestroyImmediate(missionClock.GetComponent<LocalizedText>());
            missionClock.gameObject.SetActive(false);
            ui.Rectangle(dashboard, "Flight progress background", new Vector2(0, -330), new Vector2(1350, 7), new Color(.12f, .22f, .26f));
            var progress = Filled(ui.Rectangle(dashboard, "Flight progress", new Vector2(0, -330),
                new Vector2(1350, 7), new Color(.3f, .82f, 1)));

            var monitor = Panel(ui, cabin, MonitorName, CrewCapsuleLayout.MonitorPosition,
                CrewCapsuleLayout.MonitorRotation, new Vector2(760, 560), .0009f);
            ui.Label(monitor, "External view title", "return.monitor", new Vector2(0, 242),
                new Vector2(720, 55), 27, new Color(.45f, .9f, 1));
            var image = new GameObject("Live launch exterior image", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            image.transform.SetParent(monitor, false); image.raycastTarget = false;
            image.rectTransform.sizeDelta = new Vector2(728, 410); image.rectTransform.anchoredPosition = new Vector2(0, 2);
            var monitorPhase = ui.Label(monitor, "External view phase", "prologue.Boarding", new Vector2(0, -242),
                new Vector2(720, 65), 23, Color.white);
            foreach (var panel in new[] { dashboard, monitor })
                foreach (var child in panel.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = 5;

            var instruments = cabin.GetComponent<LaunchCabinInstruments>();
            if (instruments == null) instruments = cabin.gameObject.AddComponent<LaunchCabinInstruments>();
            instruments.Configure(timeline, localization, dashboard.gameObject, monitor.gameObject,
                phase, countdown, engine, altitude, engineBar, progress, image, monitorPhase, missionClock);
            timeline.Rocket.ConfigureBoardingMonitor(new[] { timeline.Rocket.CabinModel.Find("Exterior monitor housing"),
                timeline.Rocket.CabinModel.Find("Exterior monitor arm"), monitor });
            timeline.Evaluate(timeline.Elapsed);
            EditorUtility.SetDirty(instruments);
            return instruments;
        }

        private static Transform Panel(LocalizedPanelBuilder ui, Transform cabin, string name, Vector3 position,
            Quaternion rotation, Vector2 size, float scale)
        {
            var panel = ui.Panel(name, cabin.TransformPoint(position), size, scale, cabin.rotation * rotation);
            panel.SetParent(cabin, false); panel.SetLocalPositionAndRotation(position, rotation);
            panel.localScale = Vector3.one * scale;
            return panel;
        }

        private static Image Filled(Image image)
        {
            image.sprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
            image.type = Image.Type.Filled; image.fillMethod = Image.FillMethod.Horizontal;
            image.fillOrigin = 0; image.fillAmount = 0;
            return image;
        }
    }
}
