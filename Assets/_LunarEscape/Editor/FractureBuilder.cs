using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using static LunarEscape.Editor.LunarToolBuilder;

namespace LunarEscape.Editor
{
    // 玻璃和舱门都用静态裂纹网格，主裂缝、分叉、环裂分别收细，不拆分承压碰撞体。
    internal static class FractureBuilder
    {
        private const string Art = ImportStationExpansion.Root;
        private sealed class Pattern
        {
            private readonly System.Random random;
            private readonly Vector2 half;
            private readonly List<Vector3> points = new();
            private readonly List<int>[] indices = { new(), new() };
            private readonly float thickness;

            public Pattern(Vector2 bounds, int seed, float width)
            { half = bounds; random = new(seed); thickness = width; }

            private float Range(float a, float b) => Mathf.Lerp(a, b, (float)random.NextDouble());
            private Vector2 Clip(Vector2 p) => new(Mathf.Clamp(p.x, -half.x, half.x), Mathf.Clamp(p.y, -half.y, half.y));
            private void Strip(int channel, Vector2 a, Vector2 b, Vector2 n, float depth)
            {
                int i = points.Count;
                void Add(Vector2 p) { p = Clip(p); points.Add(new(p.x, p.y, depth)); }
                Add(a - n); Add(a + n); Add(b + .82f*n); Add(b - .82f*n);
                indices[channel].AddRange(new[] { i, i+1, i+2, i, i+2, i+3 });
            }

            private void Line(Vector2 a, Vector2 b, float width)
            {
                var n = Vector2.Perpendicular((b-a).normalized) * width * thickness;
                Strip(0, a, b, n, 0);
                Strip(1, a+.5f*n, b+.5f*n, .56f*n, -.0009f);
            }

            public void Star(Vector2 center, float radius, int spokes, int steps, float width)
            {
                var paths = new Vector2[spokes, steps+1];
                for (int j = 0; j < spokes; ++j)
                {
                    float angle = (j + Range(-.35f,.35f)) * Mathf.PI * 2 / spokes;
                    var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                    var cross = Vector2.Perpendicular(direction);
                    var p = center;
                    paths[j,0] = p;
                    float step = radius / steps * Range(.78f,1.08f);
                    for (int i = 1; i <= steps; ++i)
                    {
                        float w = width * Mathf.Lerp(1,.28f,i/(float)steps);
                        var q = p + (direction * Range(.74f,1.28f) + cross * Range(-.32f,.32f)) * step;
                        paths[j,i] = q;
                        if (Clip(p) == p)
                        {
                            Line(p, q, w);
                            if (Range(0,1) < .44f)
                            {
                                var branch = direction*.45f + cross * (Range(0,1) > .5f ? .8f : -.8f);
                                var tip = q;
                                for (int k = 0; k < 3; k++)
                                {
                                    var end = tip + (branch + direction*Range(-.3f,.33f)) * step * Range(.37f,.94f);
                                    Line(tip, end, w*(.68f-k*.16f)); tip = end;
                                }
                            }
                        }
                        p = q;
                    }
                }
                for (int j = 0; j < spokes; j++)
                for (int i = 1; i < steps; i++)
                {
                    var p = paths[j,i]; var q = paths[(j+1)%spokes,i];
                    if (Clip(p) != p || Clip(q) != q || Range(0,1) > .85f-i*.73f/steps) continue;
                    var pivot = Vector2.Lerp(p, q, Range(.27f,.73f)) + Vector2.Perpendicular(q-p)*Range(-.24f,.20f);
                    Line(p,pivot,width*.46f); Line(pivot,q,width*.38f);
                }
            }

            public Mesh Save(string name)
            {
                var mesh = new Mesh { name = name };
                mesh.SetVertices(points);
                mesh.subMeshCount = 2;
                for (int i = 0; i < 2; ++i) mesh.SetTriangles(indices[i],i);
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                return ImportStationGeometry.SaveMesh(mesh, Art+"/Meshes/"+name+".asset");
            }
        }

        public static Material Unlit(string name, Color color)
        {
            string path = Art + "/Materials/" + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
                AssetDatabase.CreateAsset(material,path);
            }
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Cull",0);
            EditorUtility.SetDirty(material);
            return material;
        }

        public static GameObject Overlay(Transform parent, string name, Mesh mesh, Vector3 pos, Quaternion rotation)
        {
            var t = Frame(parent, name, pos, rotation);
            t.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = t.gameObject.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.sharedMaterials = new[] { Mat("EX_Char"), Mat("EX_Fracture") };
            return t.gameObject;
        }

        public static Mesh Pane(Vector2 half)
        {
            var pattern = new Pattern(half, 251, .0062f);
            pattern.Star(new(-.39f, .046f), 2.45f, 27, 21, 1);
            pattern.Star(new(1.04f,-.21f), 1.52f, 16, 13, .80f);
            pattern.Star(new(-1.37f,.54f), .89f, 12, 9, .58f);
            pattern.Star(new(.24f,.64f), .67f, 9, 8, .53f);
            return pattern.Save("Laminated glass fractures");
        }

        public static Mesh HammerMark(int index)
        {
            var pattern = new Pattern(new(.38f,.38f), 846+index, .0088f);
            pattern.Star(Vector2.zero, .134f+index*.077f, 7+index*2, 6+index, 1.1f);
            return pattern.Save("Door breach "+(index+1));
        }
    }
}
