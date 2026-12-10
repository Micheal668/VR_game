using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Attachment;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace LunarEscape.Editor
{
    // 篮球表面的接缝属于球壳本身，避免朝向相机的线段像橡皮筋一样浮在球外。
    public static class BasketballVisualBuilder
    {
        public const float Radius = .12f;
        private const string Root = "Assets/_LunarEscape/Art/CrewQuarters/Basketball";
        private const int Width = 1024, Height = 512;
        private static Mesh shell;
        private static Material leather;
        private static PhysicsMaterial rubber;

        public static void Apply(XRGrabInteractable ball)
        {
            EnsureAssets();
            foreach (Transform child in ball.transform.Cast<Transform>().ToArray())
                if (child.name == "Orange Shell" || child.name == "Ball Seam" || child.name == "Pebbled Leather Shell")
                    Object.DestroyImmediate(child.gameObject);
            var skin = new GameObject("Pebbled Leather Shell", typeof(MeshFilter), typeof(MeshRenderer));
            skin.transform.SetParent(ball.transform, false);
            skin.GetComponent<MeshFilter>().sharedMesh = shell;
            skin.GetComponent<MeshRenderer>().sharedMaterial = leather;
            var collider = ball.GetComponent<SphereCollider>();
            collider.radius = Radius;
            collider.contactOffset = .001f;
            collider.sharedMaterial = rubber;
            var body = ball.GetComponent<Rigidbody>();
            body.mass = .62f;
            body.linearDamping = .008f;
            body.angularDamping = .10f;
            body.maxAngularVelocity = 50;
            body.solverIterations = 10;
            body.solverVelocityIterations = 4;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            ball.throwOnDetach = true;
            ball.throwVelocityScale = 1.8f;
            ball.throwAngularVelocityScale = 1;
            ball.throwSmoothingDuration = .12f;
            ball.farAttachMode = InteractableFarAttachMode.Near;
            ball.movementType = XRBaseInteractable.MovementType.VelocityTracking;
            if (ball.GetComponent<BasketballMotion>() == null) ball.gameObject.AddComponent<BasketballMotion>();
            var shelf = ball.transform.parent.Find("Ball Shelf");
            if (shelf != null)
                ball.transform.localPosition = shelf.localPosition + Vector3.up * (shelf.localScale.y * .5f + Radius + .002f);
            ball.transform.localRotation = Quaternion.Euler(18, 24, 10);
            EditorUtility.SetDirty(ball);
            EditorUtility.SetDirty(body);
            EditorUtility.SetDirty(collider);
        }

        private static void EnsureAssets()
        {
            if (shell != null && leather != null && rubber != null) return;
            Directory.CreateDirectory(Root);
            AssetDatabase.Refresh();
            shell = Save(BuildShell(), Root + "/Basketball Shell.asset");
            BuildTextures(out var color, out var normal);
            leather = AssetDatabase.LoadAssetAtPath<Material>(Root + "/Basketball Leather.mat");
            if (leather == null)
            {
                leather = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Basketball Leather" };
                AssetDatabase.CreateAsset(leather, Root + "/Basketball Leather.mat");
            }
            leather.SetColor("_BaseColor", Color.white);
            leather.SetTexture("_BaseMap", color);
            leather.SetTexture("_BumpMap", normal);
            leather.SetFloat("_BumpScale", .75f);
            leather.SetFloat("_Metallic", 0);
            leather.SetFloat("_Smoothness", .22f);
            leather.EnableKeyword("_NORMALMAP");
            EditorUtility.SetDirty(leather);
            const string materialPath = "Assets/_LunarEscape/Materials/Crew Basketball.physicMaterial";
            rubber = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(materialPath);
            if (rubber == null)
            {
                rubber = new PhysicsMaterial("Crew Basketball");
                AssetDatabase.CreateAsset(rubber, materialPath);
            }
            rubber.bounciness = .74f;
            rubber.dynamicFriction = .55f;
            rubber.staticFriction = .72f;
            rubber.bounceCombine = PhysicsMaterialCombine.Maximum;
            rubber.frictionCombine = PhysicsMaterialCombine.Average;
            EditorUtility.SetDirty(rubber);
        }

        private static Mesh BuildShell()
        {
            const int columns = 128, rows = 64;
            var vertices = new Vector3[(columns + 1) * (rows + 1)];
            var normals = new Vector3[vertices.Length];
            var tangents = new Vector4[vertices.Length];
            var uv = new Vector2[vertices.Length];
            var triangles = new System.Collections.Generic.List<int>(columns * rows * 6);
            for (int y = 0; y <= rows; y++)
                for (int x = 0; x <= columns; x++)
                {
                    int index = y * (columns + 1) + x;
                    float u = (float)x / columns, v = (float)y / rows;
                    var direction = Direction(u, v);
                    vertices[index] = direction * (Radius - Groove(direction) * .0008f);
                    normals[index] = direction;
                    tangents[index] = new Vector4(-Mathf.Sin(u * Mathf.PI * 2), 0, Mathf.Cos(u * Mathf.PI * 2), 1);
                    uv[index] = new Vector2(u, v);
                    if (x == columns || y == rows) continue;
                    int next = index + columns + 1;
                    if (y > 0) { triangles.Add(index); triangles.Add(index + 1); triangles.Add(next); }
                    if (y < rows - 1) { triangles.Add(index + 1); triangles.Add(next + 1); triangles.Add(next); }
                }
            var mesh = new Mesh { name = "Basketball recessed eight-panel shell", vertices = vertices, normals = normals,
                tangents = tangents, uv = uv, triangles = triangles.ToArray() };
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Vector3 Direction(float u, float v)
        {
            float longitude = u * Mathf.PI * 2, latitude = v * Mathf.PI;
            return new Vector3(Mathf.Sin(latitude) * Mathf.Cos(longitude), Mathf.Cos(latitude), Mathf.Sin(latitude) * Mathf.Sin(longitude));
        }

        private static float Groove(Vector3 n)
        {
            float distance = Mathf.Min(Mathf.Abs(n.x), Mathf.Min(Mathf.Abs(n.y), Mathf.Abs(n.z)));
            return 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.008f, .023f, distance));
        }

        private static void BuildTextures(out Texture2D color, out Texture2D normal)
        {
            var albedo = new Color32[Width * Height];
            var heights = new float[albedo.Length];
            for (int y = 0; y < Height; y++)
                for (int x = 0; x < Width; x++)
                {
                    var n = Direction((float)x / Width, (float)y / (Height - 1));
                    float seam = Groove(n), grain = Pebble(n * 148f);
                    float variation = Mathf.PerlinNoise(n.x * 17 + n.y * 7 + 30, n.z * 17 + n.y * 11 + 30);
                    var orange = new Color(.67f, .275f, .073f) * (.94f + variation * .11f + grain * .05f);
                    float channel = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.20f, .87f, seam));
                    albedo[y * Width + x] = Color.Lerp(orange, new Color(.047f, .035f, .023f), channel);
                    heights[y * Width + x] = -.0008f * seam + .000085f * grain * (1 - seam);
                }
            var normalPixels = new Color32[albedo.Length];
            for (int y = 0; y < Height; y++)
                for (int x = 0; x < Width; x++)
                {
                    float du = Radius * Mathf.PI * 2 * Mathf.Max(.06f, Mathf.Sin((float)y / (Height - 1) * Mathf.PI)) / Width;
                    float dv = Radius * Mathf.PI / (Height - 1);
                    float horizontal = (heights[y * Width + (x + 1) % Width] - heights[y * Width + (x + Width - 1) % Width]) / (2 * du);
                    float vertical = (heights[Mathf.Min(Height - 1, y + 1) * Width + x] - heights[Mathf.Max(0, y - 1) * Width + x]) / (2 * dv);
                    var n = new Vector3(-horizontal, -vertical, 1).normalized;
                    normalPixels[y * Width + x] = new Color(n.x * .5f + .5f, n.y * .5f + .5f, n.z * .5f + .5f);
                }
            color = WriteTexture("Basketball Leather", albedo, false);
            normal = WriteTexture("Basketball Leather Normal", normalPixels, true);
        }

        // 在三维球面上采样皮纹，UV 接缝两侧得到同一颗细小凸粒。
        private static float Pebble(Vector3 p)
        {
            int bx = Mathf.FloorToInt(p.x), by = Mathf.FloorToInt(p.y), bz = Mathf.FloorToInt(p.z);
            float nearest = 4;
            for (int z = -1; z <= 1; z++)
                for (int y = -1; y <= 1; y++)
                    for (int x = -1; x <= 1; x++)
                    {
                        uint hash = unchecked((uint)((bx + x) * 73856093 ^ (by + y) * 19349663 ^ (bz + z) * 83492791));
                        hash ^= hash >> 13; hash *= 1274126177; hash ^= hash >> 16;
                        var point = new Vector3(bx + x + .25f + (hash & 255) / 510f,
                            by + y + .25f + ((hash >> 8) & 255) / 510f, bz + z + .25f + ((hash >> 16) & 255) / 510f);
                        nearest = Mathf.Min(nearest, (p - point).sqrMagnitude);
                    }
            return 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.05f, .46f, nearest));
        }

        private static Texture2D WriteTexture(string name, Color32[] pixels, bool isNormal)
        {
            string path = Root + "/" + name + ".png";
            var source = new Texture2D(Width, Height, TextureFormat.RGBA32, false, isNormal);
            source.SetPixels32(pixels); source.Apply();
            var bytes = source.EncodeToPNG();
            Object.DestroyImmediate(source);
            if (!File.Exists(path) || !File.ReadAllBytes(path).SequenceEqual(bytes)) File.WriteAllBytes(path, bytes);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = isNormal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            importer.sRGBTexture = !isNormal;
            importer.wrapModeU = TextureWrapMode.Repeat;
            importer.wrapModeV = TextureWrapMode.Clamp;
            importer.mipmapEnabled = true;
            importer.filterMode = FilterMode.Trilinear;
            importer.anisoLevel = 4;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.maxTextureSize = Width;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static Mesh Save(Mesh mesh, string path)
        {
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing == null) { AssetDatabase.CreateAsset(mesh, path); return mesh; }
            EditorUtility.CopySerialized(mesh, existing);
            Object.DestroyImmediate(mesh);
            EditorUtility.SetDirty(existing);
            return existing;
        }
    }
}
