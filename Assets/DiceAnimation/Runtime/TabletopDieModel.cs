using System.Collections.Generic;
using UnityEngine;

internal static class TabletopDieModel
{
    public const float Size = 1.12f;

    private static readonly Vector3[] FaceNormals =
    {
        Vector3.up, Vector3.forward, Vector3.right, Vector3.left, Vector3.back, Vector3.down
    };

    private static readonly Vector2[][] PipLayout =
    {
        new[] { Vector2.zero },
        new[] { new Vector2(-1, 1), new Vector2(1, -1) },
        new[] { new Vector2(-1, 1), Vector2.zero, new Vector2(1, -1) },
        new[] { new Vector2(-1, 1), new Vector2(1, 1), new Vector2(-1, -1), new Vector2(1, -1) },
        new[] { new Vector2(-1, 1), new Vector2(1, 1), Vector2.zero, new Vector2(-1, -1), new Vector2(1, -1) },
        new[] { new Vector2(-1, 1), new Vector2(1, 1), new Vector2(-1, 0), new Vector2(1, 0),
            new Vector2(-1, -1), new Vector2(1, -1) }
    };

    public static Quaternion FaceUp(int face)
    {
        return Quaternion.FromToRotation(FaceNormals[face - 1], Vector3.up);
    }

    public static int ReadUpwardFace(Quaternion rotation, out float alignment)
    {
        int face = 0;
        alignment = -1f;
        for (int index = 0; index < FaceNormals.Length; index++)
        {
            float dot = (rotation * FaceNormals[index]).y;
            if (dot > alignment)
            {
                alignment = dot;
                face = index + 1;
            }
        }

        return face;
    }

    public static Mesh Create()
    {
        const float half = Size * 0.5f;
        const float bevel = 0.085f;
        const float core = half - bevel;
        const float pipSpacing = 0.235f;
        float[] grid = { -half, -half + bevel / 3, -half + bevel * 2 / 3, -core, core,
            half - bevel * 2 / 3, half - bevel / 3, half };
        var ivory = new Color32(255, 244, 218, 255);
        var navy = new Color32(53, 64, 88, 255);
        var red = new Color32(184, 61, 72, 255);
        var vertices = new List<Vector3>();
        var normals = new List<Vector3>();
        var colors = new List<Color32>();
        var triangles = new List<int>();

        for (int faceIndex = 0; faceIndex < FaceNormals.Length; faceIndex++)
        {
            Vector3 normal = FaceNormals[faceIndex];
            Vector3 right = Vector3.Cross(Mathf.Abs(normal.y) > 0.5f ? Vector3.forward : Vector3.up, normal);
            Vector3 up = Vector3.Cross(normal, right);
            int faceStart = vertices.Count;
            foreach (float height in grid)
            {
                foreach (float width in grid)
                {
                    Vector3 cube = normal * half + right * width + up * height;
                    Vector3 inner = new Vector3(Mathf.Clamp(cube.x, -core, core),
                        Mathf.Clamp(cube.y, -core, core), Mathf.Clamp(cube.z, -core, core));
                    Vector3 roundedNormal = (cube - inner).normalized;
                    vertices.Add(inner + roundedNormal * bevel);
                    normals.Add(roundedNormal);
                    colors.Add(ivory);
                }
            }

            for (int row = 0; row < grid.Length - 1; row++)
            {
                for (int column = 0; column < grid.Length - 1; column++)
                {
                    int lowerLeft = faceStart + row * grid.Length + column;
                    int upperLeft = lowerLeft + grid.Length;
                    triangles.AddRange(new[] { lowerLeft, lowerLeft + 1, upperLeft + 1,
                        lowerLeft, upperLeft + 1, upperLeft });
                }
            }

            foreach (Vector2 point in PipLayout[faceIndex])
            {
                Vector3 center = normal * (half + 0.002f) + (right * point.x + up * point.y) * pipSpacing;
                Color32 color = faceIndex == 0 ? red : navy;
                var rim = new Color32((byte)(color.r * 0.73f), (byte)(color.g * 0.73f), (byte)(color.b * 0.73f), 255);
                AddPip(center, normal, right, up, faceIndex == 0 ? 0.120f : 0.091f, color, rim,
                    vertices, normals, colors, triangles);
            }
        }

        var mesh = new Mesh { name = "Ivory Tabletop Die" };
        mesh.SetVertices(vertices);
        mesh.SetNormals(normals);
        mesh.SetColors(colors);
        mesh.SetTriangles(triangles, 0);
        return mesh;
    }

    private static void AddPip(Vector3 center, Vector3 normal, Vector3 right, Vector3 up, float radius,
        Color32 color, Color32 rim, List<Vector3> vertices, List<Vector3> normals, List<Color32> colors,
        List<int> triangles)
    {
        const int sides = 16;
        int first = vertices.Count;
        vertices.Add(center);
        normals.Add(normal);
        colors.Add(color);
        for (int side = 0; side < sides; side++)
        {
            float angle = (side + 0.5f) * Mathf.PI * 2f / sides;
            Vector3 radial = right * Mathf.Cos(angle) + up * Mathf.Sin(angle);
            vertices.Add(center + radial * (radius * 0.76f));
            vertices.Add(center + radial * radius);
            normals.Add(normal);
            normals.Add(normal);
            colors.Add(color);
            colors.Add(rim);
        }

        for (int side = 0; side < sides; side++)
        {
            int inner = first + 1 + side * 2;
            int nextInner = first + 1 + (side + 1) % sides * 2;
            triangles.AddRange(new[] { first, inner, nextInner, inner, inner + 1, nextInner + 1,
                inner, nextInner + 1, nextInner });
        }
    }
}
