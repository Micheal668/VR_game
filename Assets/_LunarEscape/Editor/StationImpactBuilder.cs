using UnityEditor;
using UnityEngine;
using static LunarEscape.Editor.LunarToolBuilder;

namespace LunarEscape.Editor
{
    internal static class StationImpactBuilder
    {
        internal const string RootName = "Engineering window impact";

        public static void Install(Transform ground, StationExpansionMission story)
        {
            var old = ground.Find(RootName);
            if (old != null) Object.DestroyImmediate(old.gameObject);
            var window = GameObject.Find("Engineering Observation Window").GetComponent<Renderer>();
            var root = Frame(ground, RootName, Vector3.zero);
            var terrain = story.GetComponent<LunarTerrainLayout>().WalkableSurface;
            Physics.SyncTransforms();
            FractureBuilder.Unlit("EX_Char", new Color(.07f,.055f,.05f));
            FractureBuilder.Unlit("EX_Fracture", new Color(.75f,.91f,1f));
            window.sharedMaterial = InstallStationExpansion.GlassMaterial();
            var bounds = window.bounds;
            var center = bounds.center + Vector3.right*(bounds.extents.x+.004f);
            // 夹层仍然完整。裂纹紧贴内表面，窗体和阻挡碰撞保留。
            var breach = FractureBuilder.Overlay(root, "Laminated pane",
                FractureBuilder.Pane(new Vector2(bounds.extents.z-.013f, bounds.extents.y-.012f)),
                root.InverseTransformPoint(center),Quaternion.Euler(0,-90,0)).transform;
            var air = Particles(breach, "Pressure jet", 80, new(.64f,.9f), new(.009f,.025f),
                new(.82f,.95f,1,.46f), ParticleSystemSimulationSpace.Local);
            air.transform.SetPositionAndRotation(breach.TransformPoint(-.39f,.046f,-.59f),
                Quaternion.LookRotation(Vector3.left));
            Stream(air, 76, 1.65f, .013f, 1.8f);
            var streaks = air.GetComponent<ParticleSystemRenderer>();
            streaks.renderMode = ParticleSystemRenderMode.Stretch;
            streaks.lengthScale = 1.25f;
            streaks.velocityScale = .037f;
            var fade = air.colorOverLifetime;
            var alpha = new Gradient();
            alpha.SetKeys(new[] { new GradientColorKey(Color.white,0), new GradientColorKey(Color.white,1) },
                new[] { new GradientAlphaKey(0,0), new GradientAlphaKey(.5f,.35f),
                    new GradientAlphaKey(1,.52f), new GradientAlphaKey(0,1) });
            fade.color = alpha;

            var rock = Frame(root, "Meteorite", Vector3.zero);
            rock.position = ImpactArrayBuilder.Ground(terrain,new(-20.24f,0,1.8f));
            ImpactArrayBuilder.Install(root,terrain);
            var fragment = Frame(rock, "Scorched crust", Vector3.zero, Quaternion.Euler(7,35,-4));
            fragment.localScale = new Vector3(.72f,.67f,.66f);
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(BuildRealisticLunarSurface.Root + "/Meshes/Lunar Breccia 03 LOD0.asset");
            fragment.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            var skin = fragment.gameObject.AddComponent<MeshRenderer>();
            skin.sharedMaterial = Mat("Lunar Rock");
            // 根据每个顶点下方的真实地形落地，碎片也沿坡面分布。
            float clearance = float.PositiveInfinity;
            foreach (var vertex in mesh.vertices)
            {
                var point = fragment.TransformPoint(vertex);
                clearance = Mathf.Min(clearance,point.y - ImpactArrayBuilder.Ground(terrain,point).y);
            }
            fragment.position -= Vector3.up*(clearance+.044f);
            for (int i=0; i<14; ++i)
            {
                var axis = Quaternion.Euler(0,i*137,0)*Vector3.forward;
                var fleck = Frame(rock,"Fragment "+i,Vector3.zero,Quaternion.Euler(0,i*139,0));
                fleck.position = ImpactArrayBuilder.Ground(terrain,rock.position+axis*(.37f+i*.049f));
                fleck.localScale = new Vector3(.18f,.115f,.17f)*(1-i*.053f);
                fleck.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
                fleck.gameObject.AddComponent<MeshRenderer>().sharedMaterial = Mat(i%3==0?"EX_Char":"Lunar Rock");
            }
            var ember = Frame(rock, "Cooling glow", new(.28f,.42f,-.24f)).gameObject.AddComponent<Light>();
            ember.type = LightType.Point;
            ember.color = new Color(1,.33f,.065f);
            ember.range = 2.8f;
            ember.shadows = LightShadows.None;
            var plume = Particles(rock, "Meteorite smoke", 40, new(1.7f,2.45f), new(.105f,.2f),
                new(.77f,.76f,.74f,.33f), ParticleSystemSimulationSpace.World);
            plume.transform.SetLocalPositionAndRotation(new(0,skin.bounds.max.y - rock.position.y - .012f,0),
                Quaternion.LookRotation(new(-.17f,1,-.28f)));
            Stream(plume, 14, .53f, .053f, 12);
            var size = plume.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0,.44f,1,2.25f));
            var noise = plume.noise;
            noise.enabled = true; noise.strength = .10f; noise.frequency = .7f; noise.scrollSpeed = .25f;
            noise.quality = ParticleSystemNoiseQuality.Low;
            root.gameObject.AddComponent<MicrometeoriteImpact>().Configure(story.GetComponent<LifeSupportMission>(),
                air, plume, rock, ember);
        }

        private static void Stream(ParticleSystem particles, float rate, float speed, float radius, float angle)
        {
            var main = particles.main;
            main.loop = true; main.startSpeed = speed; main.duration = 2.5f;
            var emission = particles.emission;
            emission.rateOverTime = rate;
            var shape = particles.shape;
            shape.enabled = true; shape.shapeType = ParticleSystemShapeType.Cone;
            shape.radius = radius; shape.angle = angle;
        }

    }
}
