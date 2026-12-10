using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace LunarEscape.Editor
{
    public static class SharedCrewCapsuleBuilder
    {
        private const string Art = "Assets/_LunarEscape/Art/ArtemisFilm/";

        public static Transform BuildLaunchCabin(Transform orion)
        {
            // 原 Orion 网格包含服务舱；只保留甲板以下部分，避免两层乘员舱重叠。
            var oldHull = orion.GetComponent<MeshFilter>();
            if (oldHull != null) oldHull.sharedMesh = ClipStage(oldHull.sharedMesh,
                "Launch service module without duplicate crew shell", new Plane(Vector3.down, -.18f));
            var cabin = LunarToolBuilder.Frame(orion, "Orion crew compartment", Vector3.zero);
            var model = InstallEarthReturnScene.BuildCabin(cabin, false);
            PrefabUtility.UnpackPrefabInstance(model.gameObject, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            var pressure = model.Find("Bell pressure shell").GetComponent<MeshFilter>();
            SplitHatch(pressure.sharedMesh, out var wall, out var hatch);
            pressure.sharedMesh = wall;
            var pressureRenderer = pressure.GetComponent<MeshRenderer>();
            var frameMaterial = AssetDatabase.LoadAssetAtPath<Material>(ImportReturnCapsule.Root + "/Materials/Titanium.mat");
            var hatchMaterials = new[] { pressureRenderer.sharedMaterial, frameMaterial };
            pressureRenderer.sharedMaterials = hatchMaterials;
            var door = LunarToolBuilder.Frame(cabin, "Hatch door", Vector3.zero);
            door.gameObject.AddComponent<MeshFilter>().sharedMesh = hatch;
            door.gameObject.AddComponent<MeshRenderer>().sharedMaterials = hatchMaterials;
            // 门片直接从原双层曲面取出，关门后恢复原有返回舱轮廓。
            door.localPosition = CrewCapsuleLayout.OpenHatchOffset;
            return model;
        }

        public static void TrimLaunchCover(Transform tower, Transform cabin)
        {
            var filter = tower.GetComponent<MeshFilter>();
            // 展示模型的下裙罩比当前对接环宽一倍。只保留发动机上段，以真实截线接回舱顶。
            // 每次从原导入件重建，避免重复裁切已生成的网格。
            var original = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_LunarEscape/Art/Artemis/Block1.slsmesh");
            var source = original.transform.Find("EscapeTower").GetComponent<MeshFilter>().sharedMesh;
            float join = tower.InverseTransformPoint(cabin.TransformPoint(new Vector3(0, 7.9f, 0))).y;
            var boundary = new Plane(Vector3.up, -join);
            var rim = SectionRing(source, boundary);
            filter.sharedMesh = ClipStage(source, "Launch escape tower above shared capsule", boundary);
            const string adapterName = "Escape tower capsule adapter";
            var previous = tower.Find(adapterName);
            if (previous != null) UnityEngine.Object.DestroyImmediate(previous.gameObject);
            var adapter = LunarToolBuilder.Frame(tower, adapterName, Vector3.zero);
            adapter.gameObject.AddComponent<MeshFilter>().sharedMesh = BuildTowerAdapter(rim, tower, cabin);
            adapter.gameObject.AddComponent<MeshRenderer>().sharedMaterials = new[] {
                tower.GetComponent<MeshRenderer>().sharedMaterial,
                AssetDatabase.LoadAssetAtPath<Material>(ImportReturnCapsule.Root + "/Materials/Titanium.mat")
            };
        }

        private static List<Vector3> SectionRing(Mesh mesh, Plane boundary)
        {
            var points = new List<Vector3>();
            var unique = new HashSet<Vector2Int>();
            var vertices = mesh.vertices; var triangles = mesh.triangles;
            void Add(Vector3 point)
            {
                var key = new Vector2Int(Mathf.RoundToInt(point.x * 100000), Mathf.RoundToInt(point.z * 100000));
                if (unique.Add(key)) points.Add(point);
            }
            for (int i = 0; i < triangles.Length; i += 3)
                for (int edge = 0; edge < 3; edge++)
                {
                    var a = vertices[triangles[i + edge]];
                    var b = vertices[triangles[i + (edge + 1) % 3]];
                    float da = boundary.GetDistanceToPoint(a), db = boundary.GetDistanceToPoint(b);
                    if (Mathf.Abs(da) < .000001f) Add(a);
                    if (da * db < 0) Add(Vector3.Lerp(a, b, da / (da - db)));
                }
            if (points.Count < 16) throw new System.InvalidOperationException("逃逸塔截线不足，不能构造连续的连接套。");
            points.Sort((a, b) => Mathf.Atan2(a.z, a.x).CompareTo(Mathf.Atan2(b.z, b.x)));
            return points;
        }

        private static Mesh BuildTowerAdapter(List<Vector3> rim, Transform tower, Transform cabin)
        {
            var rings = new List<Vector3[]>();
            foreach (var profile in new (float height, float radius)[] { (4.02f, .83f), (4.09f, .87f), (4.19f, .87f), (4.26f, .79f) })
            {
                var center = tower.InverseTransformPoint(cabin.TransformPoint(new Vector3(0, profile.height, 0)));
                var ring = new Vector3[rim.Count];
                for (int i = 0; i < rim.Count; i++)
                    ring[i] = center + new Vector3(rim[i].x, 0, rim[i].z).normalized * profile.radius;
                rings.Add(ring);
            }
            // 上口复用原三角网格截线，不用近似圆代替，防止留下厘米级透光缝。
            foreach (float height in new[] { 7.74f, 7.84f })
            {
                var ring = new Vector3[rim.Count];
                float y = tower.InverseTransformPoint(cabin.TransformPoint(new Vector3(0, height, 0))).y;
                for (int i = 0; i < rim.Count; i++)
                    ring[i] = new Vector3(rim[i].x, y, rim[i].z)
                        + new Vector3(rim[i].x, 0, rim[i].z).normalized * .035f;
                rings.Add(ring);
            }
            rings.Add(rim.ToArray());
            var mesh = new MeshData();
            var white = new List<int>(); var metal = new List<int>();
            for (int band = 0; band < rings.Count - 1; band++)
            {
                int first = mesh.Indices.Count;
                for (int i = 0; i < rim.Count; i++)
                {
                    int next = (i + 1) % rim.Count;
                    var a = rings[band][i]; var b = rings[band][next];
                    var c = rings[band + 1][next]; var d = rings[band + 1][i];
                    Vector3 Normal(Vector3 lower, Vector3 upper)
                    {
                        var radial = new Vector3(lower.x, 0, lower.z);
                        float radius = radial.magnitude;
                        float nextRadius = new Vector2(upper.x, upper.z).magnitude;
                        return (radial.normalized + Vector3.up * ((radius-nextRadius)/(upper.y-lower.y))).normalized;
                    }
                    var n1 = Normal(a, d); var n2 = Normal(b, c);
                    mesh.Add(new List<Vertex> { new(a, n1), new(d, n1), new(c, n2), new(b, n2) });
                }
                (band == 3 ? white : metal).AddRange(mesh.Indices.GetRange(first, mesh.Indices.Count - first));
            }
            int cap = mesh.Indices.Count;
            var centerBottom = tower.InverseTransformPoint(cabin.TransformPoint(new Vector3(0, 4.02f, 0)));
            for (int i = 0; i < rim.Count; i++)
                mesh.Add(new List<Vertex> { new(centerBottom, Vector3.down), new(rings[0][i], Vector3.down),
                    new(rings[0][(i + 1) % rim.Count], Vector3.down) });
            metal.AddRange(mesh.Indices.GetRange(cap, mesh.Indices.Count - cap));
            return mesh.Save("Escape tower fitted capsule adapter", new List<int[]> { white.ToArray(), metal.ToArray() });
        }

        private static Mesh ClipStage(Mesh source, string name, Plane boundary)
        {
            var output = new MeshData();
            var slots = new List<int[]>();
            var vertices = source.vertices; var normals = source.normals;
            for (int sub = 0; sub < source.subMeshCount; sub++)
            {
                int first = output.Indices.Count;
                var indices = source.GetTriangles(sub);
                for (int i = 0; i < indices.Length; i += 3)
                    output.Add(Clip(Triangle(vertices, normals, indices, i), boundary, true));
                slots.Add(output.Indices.GetRange(first, output.Indices.Count - first).ToArray());
            }
            return output.Save(name, slots);
        }

        private static void SplitHatch(Mesh source, out Mesh wall, out Mesh door)
        {
            // 窗框之间的真实厚壳门洞；正向舱门避开右侧外景监视器。
            var planes = new[] {
                new Plane(Vector3.right, -.9f), new Plane(Vector3.up, -.05f),
                new Plane(Vector3.down, 2.15f), new Plane(Vector3.forward, -.20f),
                new Plane(Vector3.back, 1.25f)
            };
            var outside = new MeshData(); var inside = new MeshData();
            var vertices = source.vertices; var normals = source.normals; var indices = source.triangles;
            for (int i = 0; i < indices.Length; i += 3)
            {
                var remainder = Triangle(vertices, normals, indices, i);
                foreach (var plane in planes)
                {
                    outside.Add(Clip(remainder, plane, false));
                    remainder = Clip(remainder, plane, true);
                    if (remainder.Count == 0) break;
                }
                inside.Add(remainder);
            }
            int wallSurfaceCount = outside.Indices.Count, doorSurfaceCount = inside.Indices.Count;
            foreach (var plane in planes) SealHatchCut(inside, doorSurfaceCount, outside, plane);
            wall = outside.Save("Launch capsule pressure shell with access opening", SurfaceAndRim(outside, wallSurfaceCount));
            door = inside.Save("Launch capsule curved access hatch", SurfaceAndRim(inside, doorSurfaceCount));
        }

        private static List<int[]> SurfaceAndRim(MeshData mesh, int surfaceCount) => new() {
            mesh.Indices.GetRange(0, surfaceCount).ToArray(),
            mesh.Indices.GetRange(surfaceCount, mesh.Indices.Count - surfaceCount).ToArray()
        };

        // 剪切只留下内外两张壳面；按实际三角网格的截线补回二者之间的门框厚度。
        // 各截线的高度采样并不相同，使用两条截线端点的并集，避免露缝或拉直曲面。
        private static void SealHatchCut(MeshData door, int surfaceCount, MeshData wall, Plane plane)
        {
            const float tolerance = .0001f;
            var edges = door.CutEdges(plane, surfaceCount, tolerance);
            if (edges.Count == 0) return;
            bool horizontal = Mathf.Abs(plane.normal.y) > .5f;
            float Along(Vector3 p) => horizontal ? p.z : p.y;
            var samples = new List<float>();
            foreach (var edge in edges) { samples.Add(Along(edge.a)); samples.Add(Along(edge.b)); }
            samples.Sort();
            for (int i = samples.Count - 1; i > 0; i--)
                if (samples[i] - samples[i - 1] < tolerance) samples.RemoveAt(i);

            bool CrossSection(float value, out Vector3 inner, out Vector3 outer)
            {
                var innerPoint = Vector3.zero;
                var outerPoint = Vector3.zero;
                float min = float.PositiveInfinity, max = float.NegativeInfinity;
                void Include(Vector3 p)
                {
                    if (p.x < min) { min = p.x; innerPoint = p; }
                    if (p.x > max) { max = p.x; outerPoint = p; }
                }
                foreach (var edge in edges)
                {
                    float a = Along(edge.a), b = Along(edge.b);
                    if (value < Mathf.Min(a, b) - tolerance || value > Mathf.Max(a, b) + tolerance) continue;
                    if (Mathf.Abs(a - b) < tolerance) { Include(edge.a); Include(edge.b); }
                    else Include(Vector3.Lerp(edge.a, edge.b, (value - a) / (b - a)));
                }
                inner = innerPoint;
                outer = outerPoint;
                return max - min > tolerance;
            }

            for (int i = 1; i < samples.Count; i++)
            {
                if (!CrossSection(samples[i - 1], out var innerA, out var outerA)
                    || !CrossSection(samples[i], out var innerB, out var outerB)) continue;
                wall.AddQuad(innerA, outerA, outerB, innerB, plane.normal);
                door.AddQuad(innerA, outerA, outerB, innerB, -plane.normal);
            }
        }

        private readonly struct Vertex
        {
            public readonly Vector3 Position, Normal;
            public Vertex(Vector3 position, Vector3 normal) { Position = position; Normal = normal; }
            public static Vertex Lerp(Vertex a, Vertex b, float t)
                => new(Vector3.Lerp(a.Position, b.Position, t), Vector3.Lerp(a.Normal, b.Normal, t).normalized);
        }

        private static List<Vertex> Triangle(Vector3[] vertices, Vector3[] normals, int[] indices, int first)
            => new() { new(vertices[indices[first]], normals[indices[first]]),
                new(vertices[indices[first + 1]], normals[indices[first + 1]]),
                new(vertices[indices[first + 2]], normals[indices[first + 2]]) };

        private static List<Vertex> Clip(List<Vertex> source, Plane plane, bool positive)
        {
            var result = new List<Vertex>();
            if (source.Count == 0) return result;
            var previous = source[^1];
            float previousDistance = plane.GetDistanceToPoint(previous.Position) * (positive ? 1 : -1);
            foreach (var current in source)
            {
                float distance = plane.GetDistanceToPoint(current.Position) * (positive ? 1 : -1);
                if ((distance >= 0) != (previousDistance >= 0))
                    result.Add(Vertex.Lerp(previous, current, previousDistance / (previousDistance - distance)));
                if (distance >= 0) result.Add(current);
                previous = current; previousDistance = distance;
            }
            return result;
        }

        private sealed class MeshData
        {
            private readonly List<Vector3> vertices = new(), normals = new();
            public readonly List<int> Indices = new();
            public List<(Vector3 a, Vector3 b)> CutEdges(Plane plane, int count, float tolerance)
            {
                var edges = new List<(Vector3 a, Vector3 b)>();
                for (int i = 0; i < count; i += 3)
                    for (int side = 0; side < 3; side++)
                    {
                        var a = vertices[Indices[i + side]];
                        var b = vertices[Indices[i + (side + 1) % 3]];
                        if (Mathf.Abs(plane.GetDistanceToPoint(a)) < tolerance
                            && Mathf.Abs(plane.GetDistanceToPoint(b)) < tolerance
                            && (b - a).sqrMagnitude > tolerance * tolerance) edges.Add((a, b));
                    }
                return edges;
            }
            public void AddQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal)
            {
                var polygon = new List<Vertex> { new(a, normal), new(b, normal), new(c, normal), new(d, normal) };
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), normal) < 0) polygon.Reverse();
                Add(polygon);
            }
            public void Add(List<Vertex> polygon)
            {
                if (polygon.Count < 3) return;
                int offset = vertices.Count;
                foreach (var vertex in polygon) { vertices.Add(vertex.Position); normals.Add(vertex.Normal); }
                for (int i = 1; i + 1 < polygon.Count; i++) Indices.AddRange(new[] { offset, offset + i, offset + i + 1 });
            }
            public Mesh Save(string name, List<int[]> submeshes = null)
            {
                string path = Art + name + ".asset";
                var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                bool create = mesh == null;
                if (create) mesh = new Mesh { name = name };
                mesh.Clear(); mesh.indexFormat = IndexFormat.UInt32;
                mesh.SetVertices(vertices); mesh.SetNormals(normals);
                if (submeshes == null) mesh.SetTriangles(Indices, 0);
                else
                {
                    mesh.subMeshCount = submeshes.Count;
                    for (int i = 0; i < submeshes.Count; i++) mesh.SetTriangles(submeshes[i], i);
                }
                mesh.RecalculateBounds();
                if (create) AssetDatabase.CreateAsset(mesh, path); else EditorUtility.SetDirty(mesh);
                return mesh;
            }
        }
    }
}
