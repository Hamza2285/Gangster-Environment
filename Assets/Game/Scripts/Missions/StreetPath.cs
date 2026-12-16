using System.Collections.Generic;
using UnityEngine;

// A way on foot through whatever stands in the street right now (parked and stopped cars, lamp posts, walls, people): A* over
// a small grid that is checked with physics as it is searched, then straightened. For short walks (about 30 m).
public static class StreetPath
{
    const float Cell = 0.4f, Radius = 0.32f, Step = 0.45f;
    const int MaxNodes = 2500;

    class Node { public Vector2Int at; public Vector3 position; public float cost, score; public Node from; public bool done; }

    static readonly Collider[] hits = new Collider[1];

    // Everything solid but the player's layer (the walker and the player himself).
    static int Mask => ~(1 << 2 | 1 << LayerMask.NameToLayer("Player"));

    /// <summary>The ground under a point, no more than a kerb above or below it.</summary>
    public static bool Ground(Vector3 near, out Vector3 ground)
    {
        ground = near;
        if (!Physics.Raycast(near + Vector3.up * 1.2f, Vector3.down, out RaycastHit hit, 2.4f, Mask, QueryTriggerInteraction.Ignore)) return false;
        ground = hit.point;
        return Mathf.Abs(hit.point.y - near.y) <= Step;
    }

    /// <summary>Someone can stand here.</summary>
    public static bool Clear(Vector3 ground, float radius = Radius) =>
        Physics.OverlapCapsuleNonAlloc(ground + Vector3.up * (radius + 0.2f), ground + Vector3.up * 1.5f, radius, hits, Mask, QueryTriggerInteraction.Ignore) == 0;

    /// <summary>Fills the way from one point to the other. False: no way there, and the path leads to the nearest point it found.</summary>
    public static bool Find(Vector3 from, Vector3 to, List<Vector3> path)
    {
        path.Clear();
        var nodes = new Dictionary<Vector2Int, Node>();
        var open = new List<Node>();
        var start = new Node { position = from, score = Flat(to - from) };
        nodes[start.at] = start;
        open.Add(start);
        Node nearest = start, end = null;
        while (open.Count > 0 && nodes.Count < MaxNodes)
        {
            Node node = Pop(open);
            if (node.done) continue;
            node.done = true;
            float left = Flat(to - node.position);
            if (left < Flat(to - nearest.position)) nearest = node;
            if (left <= Cell * 0.75f) { end = node; break; }
            for (int x = -1; x <= 1; x++)
                for (int z = -1; z <= 1; z++)
                {
                    if (x == 0 && z == 0) continue;
                    var at = new Vector2Int(node.at.x + x, node.at.y + z);
                    if (!nodes.TryGetValue(at, out Node next))
                    {
                        Vector3 p = new Vector3(from.x + at.x * Cell, node.position.y, from.z + at.y * Cell);
                        next = new Node { at = at, cost = float.MaxValue };
                        bool ok = Ground(p, out p) && Clear(p);
                        next.position = p;
                        next.done = !ok;
                        nodes[at] = next;
                    }
                    if (next.done || Mathf.Abs(next.position.y - node.position.y) > Step) continue;
                    float cost = node.cost + (x != 0 && z != 0 ? 1.414f : 1f) * Cell;
                    if (cost >= next.cost) continue;
                    next.cost = cost;
                    next.score = cost + Flat(to - next.position);
                    next.from = node;
                    Push(open, next);
                }
        }
        for (Node n = end ?? nearest; n != null; n = n.from) path.Add(n.position);
        path.Reverse();
        Straighten(path);
        return end != null;
    }

    // Corners only: every point that can be walked to directly from an earlier one makes those in between unnecessary.
    static void Straighten(List<Vector3> path)
    {
        for (int i = 0; i < path.Count - 2; i++)
        {
            int far = i + 1;
            for (int j = path.Count - 1; j > i + 1; j--)
                if (Walkable(path[i], path[j])) { far = j; break; }
            path.RemoveRange(i + 1, far - i - 1);
        }
    }

    static bool Walkable(Vector3 a, Vector3 b)
    {
        int steps = Mathf.CeilToInt(Flat(b - a) / 0.3f);
        Vector3 p = a;
        for (int i = 1; i <= steps; i++)
        {
            Vector3 q = Vector3.Lerp(a, b, i / (float)steps);
            q.y = p.y;
            if (!Ground(q, out q) || !Clear(q)) return false;
            p = q;
        }
        return true;
    }

    static float Flat(Vector3 v) => new Vector2(v.x, v.z).magnitude;

    // A binary heap on the score.
    static void Push(List<Node> heap, Node node)
    {
        heap.Add(node);
        for (int i = heap.Count - 1; i > 0;)
        {
            int up = (i - 1) / 2;
            if (heap[up].score <= heap[i].score) break;
            (heap[up], heap[i]) = (heap[i], heap[up]);
            i = up;
        }
    }

    static Node Pop(List<Node> heap)
    {
        Node top = heap[0];
        heap[0] = heap[heap.Count - 1];
        heap.RemoveAt(heap.Count - 1);
        for (int i = 0; ;)
        {
            int child = i * 2 + 1;
            if (child >= heap.Count) break;
            if (child + 1 < heap.Count && heap[child + 1].score < heap[child].score) child++;
            if (heap[i].score <= heap[child].score) break;
            (heap[child], heap[i]) = (heap[i], heap[child]);
            i = child;
        }
        return top;
    }
}
