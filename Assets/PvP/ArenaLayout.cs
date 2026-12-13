using System.Collections.Generic;
using UnityEngine;

namespace ProjectHB.PvP
{
    internal sealed class ArenaLayout
    {
        public const float HalfWidth = 19.5f;
        public const float HalfDepth = 13f;
        public const float FlankDepth = 8.9f;
        private const float FighterRadius = .48f;

        private readonly Rect[] cover =
        {
            new Rect(-8.4f, -6.65f, 3.4f, 2.4f),
            new Rect(5f, -6.65f, 3.4f, 2.4f),
            new Rect(-8.4f, 4.25f, 3.4f, 2.4f),
            new Rect(5f, 4.25f, 3.4f, 2.4f)
        };

        private readonly Vector3[] corners;
        private readonly float[,] edges;
        private readonly float[] costs;
        private readonly int[] previous;
        private readonly bool[] visited;

        public ArenaLayout()
        {
            corners = new Vector3[cover.Length * 4];
            for (int i = 0; i < cover.Length; i++)
            {
                Rect box = Padded(cover[i], FighterRadius + .12f);
                corners[4 * i] = new Vector3(box.xMin, 0f, box.yMin);
                corners[4 * i + 1] = new Vector3(box.xMax, 0f, box.yMin);
                corners[4 * i + 2] = new Vector3(box.xMax, 0f, box.yMax);
                corners[4 * i + 3] = new Vector3(box.xMin, 0f, box.yMax);
            }

            edges = new float[corners.Length, corners.Length];
            for (int a = 0; a < corners.Length; a++)
                for (int b = 0; b < a; b++)
                {
                    float distance = CanTravel(corners[a], corners[b])
                        ? Vector3.Distance(corners[a], corners[b])
                        : float.PositiveInfinity;
                    edges[a, b] = edges[b, a] = distance;
                }
            costs = new float[corners.Length];
            previous = new int[corners.Length];
            visited = new bool[corners.Length];
        }

        public IReadOnlyList<Rect> Cover => cover;

        public static Vector3 Spawn(Team team, int position)
        {
            float x = position == 0 ? 15.75f : position < 3 ? 17.1f : 14.4f;
            float z = position switch
            {
                1 => -2.8f,
                2 => 2.8f,
                3 => -FlankDepth,
                4 => FlankDepth,
                _ => 0f
            };
            return new Vector3(team == Team.Blue ? -x : x, 0f, z);
        }

        public Vector3 Constrain(Vector3 point)
        {
            var result = new Vector3(Mathf.Clamp(point.x, -HalfWidth + .55f, HalfWidth - .55f), 0f,
                Mathf.Clamp(point.z, -HalfDepth + .55f, HalfDepth - .55f));
            foreach (Rect baseBox in cover)
            {
                Rect box = Padded(baseBox, FighterRadius + .045f);
                if (!box.Contains(new Vector2(result.x, result.z)))
                    continue;
                float horizontal = Mathf.Min(result.x - box.xMin, box.xMax - result.x);
                float vertical = Mathf.Min(result.z - box.yMin, box.yMax - result.z);
                if (horizontal < vertical)
                    result.x = result.x < box.center.x ? box.xMin : box.xMax;
                else
                    result.z = result.z < box.center.y ? box.yMin : box.yMax;
            }
            return result;
        }

        public bool CanTravel(Vector3 from, Vector3 to, float padding = FighterRadius)
        {
            foreach (Rect baseBox in cover)
            {
                Rect box = Padded(baseBox, padding);
                float start = 0f;
                float end = 1f;
                if (ClipAxis(from.x, to.x - from.x, box.xMin, box.xMax, ref start, ref end) &&
                    ClipAxis(from.z, to.z - from.z, box.yMin, box.yMax, ref start, ref end))
                    return false;
            }
            return true;
        }

        public Vector3 DashEnd(Vector3 from, Vector3 target, float reach)
        {
            Vector3 end = Vector3.MoveTowards(from, Constrain(target), reach);
            if (CanTravel(from, end))
                return end;
            float clear = 0f;
            float hit = 1f;
            for (int i = 0; i < 9; i++)
            {
                float middle = (clear + hit) * .5f;
                if (CanTravel(from, Vector3.Lerp(from, end, middle)))
                    clear = middle;
                else
                    hit = middle;
            }
            return Vector3.Lerp(from, end, Mathf.Max(0f, clear - .008f));
        }

        public void FindPath(Vector3 from, Vector3 destination, List<Vector3> path)
        {
            path.Clear();
            Vector3 goal = Constrain(destination);
            if (CanTravel(from, goal))
            {
                path.Add(goal);
                return;
            }

            for (int i = 0; i < corners.Length; i++)
            {
                costs[i] = CanTravel(from, corners[i]) ? Vector3.Distance(from, corners[i]) : float.PositiveInfinity;
                previous[i] = -1;
                visited[i] = false;
            }

            int end = -1;
            float best = float.PositiveInfinity;
            for (int step = 0; step < corners.Length; step++)
            {
                int nearest = -1;
                float cheapest = best;
                for (int i = 0; i < corners.Length; i++)
                    if (!visited[i] && costs[i] < cheapest)
                    {
                        nearest = i;
                        cheapest = costs[i];
                    }
                if (nearest < 0)
                    break;

                visited[nearest] = true;
                float toGoal = cheapest + Vector3.Distance(corners[nearest], goal);
                if (toGoal < best && CanTravel(corners[nearest], goal))
                {
                    best = toGoal;
                    end = nearest;
                }
                for (int i = 0; i < corners.Length; i++)
                {
                    float cost = cheapest + edges[nearest, i];
                    if (!visited[i] && cost < costs[i])
                    {
                        costs[i] = cost;
                        previous[i] = nearest;
                    }
                }
            }

            if (end < 0)
                return;
            path.Add(goal);
            for (int i = end; i >= 0; i = previous[i])
                path.Add(corners[i]);
            path.Reverse();
        }

        private static Rect Padded(Rect box, float padding)
        {
            return Rect.MinMaxRect(box.xMin - padding, box.yMin - padding, box.xMax + padding, box.yMax + padding);
        }

        private static bool ClipAxis(float from, float delta, float lower, float upper, ref float start, ref float end)
        {
            if (Mathf.Abs(delta) < .00001f)
                return from >= lower && from <= upper;
            float a = (lower - from) / delta;
            float b = (upper - from) / delta;
            start = Mathf.Max(start, Mathf.Min(a, b));
            end = Mathf.Min(end, Mathf.Max(a, b));
            return start <= end;
        }
    }
}
