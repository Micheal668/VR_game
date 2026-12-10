using System.Collections.Generic;
using UnityEngine;


namespace LunarEscape
{
    [RequireComponent(typeof(MeshFilter),typeof(MeshRenderer))]
    public sealed class RouteChevronGuide : MonoBehaviour
    {
        // Former scenes serialize these components on the same object. Clear both renderers
        // before the first frame so even a saved trail cannot appear in the newer visor mode.
        public int ArrowCount => GetComponent<MeshFilter>().sharedMesh is Mesh m ? m.vertexCount / 8 : 0;
        public bool Visible => GetComponent<MeshRenderer>().enabled;
        public void Configure(Material material)
        {
            GetComponent<MeshRenderer>().sharedMaterial = material;
            Hide();
        }

        private void Awake() => Hide();
        public void Hide()
        {
            GetComponent<MeshRenderer>().enabled = false;
            GetComponent<MeshFilter>().sharedMesh = null;
            if (TryGetComponent<LineRenderer>(out var line)) line.enabled = false;
        }
    }

    // The two shifts use the same walkable gallery and the same exterior gate. Follow the
    // doorways and the perimeter of the habitat instead of pointing through room walls.
    internal static class StationWalkway
    {
        private enum Room { Gallery, Quarters, Lab, Engineering, Lobby, Chamber, Surface }
        private static readonly Vector3 Gate = Floor(9.3f, 1.7f);
        // 与基地六个舱室的占地对应；通往舱内的路线仍只经过东侧气闸。
        private static readonly Rect[] Footprints =
        {
            Rect.MinMaxRect(-4.18f, -4.18f, 4.18f, 4.18f),
            Rect.MinMaxRect(3.82f, .42f, 8.28f, 2.98f),
            Rect.MinMaxRect(-11.28f, .32f, -3.82f, 3.08f),
            Rect.MinMaxRect(-10.98f, 2.72f, -4.62f, 7.78f),
            Rect.MinMaxRect(-10.98f, -4.68f, -4.62f, .68f),
            Rect.MinMaxRect(-16.18f, -1.43f, -10.92f, 4.83f)
        };
        private static readonly List<Vector3> ExteriorNodes = new(26);
        private static readonly float[] Distances = new float[26];
        private static readonly int[] Previous = new int[26];
        private static readonly bool[] Visited = new bool[26];
        private static readonly List<int> ReverseRoute = new(26);
        private static Vector3 Floor(float x, float z) => new(x, .065f, z);
        private static Room Locate(Vector3 p, bool inside)
        {
            // Day two's unpressurized passage remains walkable up to the outer hatch.
            if (p.x >= 4f && p.x <= 8.1f && Mathf.Abs(p.z - 1.7f) <= 1f) return Room.Chamber;
            if (!inside) return Room.Surface;
            if (p.x >= -4f) return Room.Lobby;
            if (p.x < -11f) return Room.Engineering;
            if (p.z >= 2.9f) return Room.Quarters;
            return p.z <= .5f ? Room.Lab : Room.Gallery;
        }

        private static Vector3 Passage(Room room, Vector3 point) => room switch
        {
            Room.Quarters => Floor(-7.5f, 3.3f),
            Room.Lab => Floor(-7.5f, .1f),
            Room.Engineering => Floor(-11.5f, 1.7f),
            Room.Lobby => Floor(Mathf.Clamp(point.x, -3.8f, 2.55f), 1.7f),
            Room.Chamber => Floor(point.x, 1.7f),
            Room.Surface => Gate,
            _ => Floor(point.x, 1.7f)
        };

        private static void Add(List<Vector3> path, Vector3 point)
        {
            if ((path[^1] - point).sqrMagnitude > .16f) path.Add(point);
        }

        private static void SkipPassedCorners(List<Vector3> path, bool exterior = false)
        {
            // A route rebuilt just after turning must continue along the aisle.
            // Keeping its entry corner would turn the compass back toward the player.
            while (path.Count > 2)
            {
                var aisle = (path[2] - path[1]).normalized;
                var traveled = path[0] - path[1];
                float along = Vector3.Dot(traveled, aisle);
                if (along <= 0 || (traveled - along * aisle).sqrMagnitude > .36f) break;
                if (exterior && !ExteriorClear(path[0], path[2])) break;
                path.RemoveAt(1);
            }
        }

        private static bool AroundHabitat(List<Vector3> path, Vector3 from, Vector3 to)
        {
            // 从任意外墙旁出发都沿可见拐角绕行，不能只按东西两侧分类后直连目标。
            ExteriorNodes.Clear();
            ExteriorNodes.Add(from); ExteriorNodes.Add(to);
            foreach (var room in Footprints)
            {
                AddCorner(room.xMin - .42f, room.yMin - .42f);
                AddCorner(room.xMin - .42f, room.yMax + .42f);
                AddCorner(room.xMax + .42f, room.yMin - .42f);
                AddCorner(room.xMax + .42f, room.yMax + .42f);
            }
            for (int i = 0; i < ExteriorNodes.Count; i++)
            { Distances[i] = float.PositiveInfinity; Previous[i] = -1; Visited[i] = false; }
            Distances[0] = 0;
            for (int step = 0; step < ExteriorNodes.Count; step++)
            {
                int current = -1;
                for (int i = 0; i < ExteriorNodes.Count; i++)
                    if (!Visited[i] && !float.IsPositiveInfinity(Distances[i]) && (current < 0 || Distances[i] < Distances[current])) current = i;
                if (current < 0 || current == 1) break;
                Visited[current] = true;
                for (int next = 0; next < ExteriorNodes.Count; next++)
                {
                    if (Visited[next] || !ExteriorClear(ExteriorNodes[current], ExteriorNodes[next])) continue;
                    float cost = Distances[current] + Vector3.Distance(ExteriorNodes[current], ExteriorNodes[next]);
                    if (cost >= Distances[next]) continue;
                    Distances[next] = cost; Previous[next] = current;
                }
            }
            // 没有安全路线时不绘制一条穿墙的替代线。
            if (Previous[1] < 0) return false;
            ReverseRoute.Clear();
            for (int node = 1; node > 0; node = Previous[node]) ReverseRoute.Add(node);
            for (int i = ReverseRoute.Count - 1; i >= 0; i--) Add(path, ExteriorNodes[ReverseRoute[i]]);
            return true;
        }

        private static void AddCorner(float x, float z)
        {
            foreach (var room in Footprints) if (room.Contains(new Vector2(x, z))) return;
            ExteriorNodes.Add(Floor(x, z));
        }

        private static bool ExteriorClear(Vector3 from, Vector3 to)
        {
            foreach (var room in Footprints)
            {
                float enter = 0, exit = 1;
                if (ClipAxis(from.x, to.x - from.x, room.xMin, room.xMax, ref enter, ref exit)
                    && ClipAxis(from.z, to.z - from.z, room.yMin, room.yMax, ref enter, ref exit)) return false;
            }
            return true;
        }

        private static bool ClipAxis(float start, float delta, float minimum, float maximum, ref float enter, ref float exit)
        {
            if (Mathf.Abs(delta) < .00001f) return start > minimum && start < maximum;
            float a = (minimum - start) / delta, b = (maximum - start) / delta;
            enter = Mathf.Max(enter, Mathf.Min(a, b));
            exit = Mathf.Min(exit, Mathf.Max(a, b));
            return enter < exit - .00001f;
        }

        public static void Build(List<Vector3> path, Vector3 start, bool startInside, Vector3 goal, bool goalInside)
        {
            path.Clear();
            start.y = goal.y = .065f;
            path.Add(start);
            Room from = Locate(start, startInside), to = Locate(goal, goalInside);
            if (from == to)
            {
                if (from == Room.Surface) AroundHabitat(path, start, goal);
                else Add(path, goal);
                SkipPassedCorners(path, from == Room.Surface);
                return;
            }
            var exit = Passage(from, start);
            var entry = Passage(to, goal);
            if (from == Room.Surface)
            {
                if (!AroundHabitat(path, start, Gate)) return;
            }
            else Add(path, exit);
            Add(path, Floor(exit.x, 1.7f));
            Add(path, Floor(entry.x, 1.7f));
            Add(path, entry);
            if (to == Room.Surface) AroundHabitat(path, Gate, goal);
            else Add(path, goal);
            SkipPassedCorners(path, from == Room.Surface);
        }
    }
}
