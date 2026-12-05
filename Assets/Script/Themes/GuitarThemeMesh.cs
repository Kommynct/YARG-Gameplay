using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;

namespace YARG.Themes
{
    internal sealed class GuitarThemeMesh
    {
        internal readonly Mesh Mesh;
        internal readonly string[] Slots;

        private GuitarThemeMesh(Mesh mesh, string[] slots)
        {
            Mesh = mesh;
            Slots = slots;
        }

        internal void EnsureVertexColors()
        {
            if (Mesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Color)) return;

            var colors = new Color32[Mesh.vertexCount];
            Array.Fill(colors, new Color32(255, 255, 255, 255));
            Mesh.SetColors(colors);
        }

        public static GuitarThemeMesh ReadObj(string path)
        {
            const int maxVertices = 8192;
            const int maxTriangles = 12000;
            var positions = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var vertices = new List<Vector3>();
            var vertexNormals = new List<Vector3>();
            var vertexUvs = new List<Vector2>();
            var vertexIndices = new Dictionary<(int, int, int), int>();
            var triangles = new Dictionary<string, List<int>>();
            string slot = "color";
            int triangleCount = 0;
            bool missingNormals = false;

            foreach (string line in File.ReadLines(path))
            {
                if (line.Length > 4096)
                {
                    throw new InvalidDataException("OBJ line exceeds the length limit.");
                }

                var fields = line.Split('#')[0].Split((char[]) null, StringSplitOptions.RemoveEmptyEntries);
                if (fields.Length == 0)
                {
                    continue;
                }

                switch (fields[0])
                {
                    case "v" when fields.Length >= 4:
                        positions.Add(new Vector3(Number(fields[1]), Number(fields[2]), -Number(fields[3])));
                        break;
                    case "vn" when fields.Length >= 4:
                        normals.Add(new Vector3(Number(fields[1]), Number(fields[2]), -Number(fields[3])).normalized);
                        break;
                    case "vt" when fields.Length >= 3:
                        uvs.Add(new Vector2(Number(fields[1]), Number(fields[2])));
                        break;
                    case "usemtl" when fields.Length == 2:
                        slot = fields[1] switch
                        {
                            "outline" or "highlight" or "metal" or "inner" or "shadow" or "glow" or "fret" or "power" or "hot" or "tapStrip" or "openAccent" or "openGlow" => fields[1],
                            _ => "color"
                        };
                        break;
                    case "f" when fields.Length is >= 4 and <= 33:
                        if (!triangles.TryGetValue(slot, out var faces))
                        {
                            faces = new List<int>();
                            triangles.Add(slot, faces);
                        }
                        var first = Vertex(fields[1]);
                        var previous = Vertex(fields[2]);
                        for (int i = 3; i < fields.Length; i++)
                        {
                            var next = Vertex(fields[i]);
                            // OBJ faces are counterclockwise. Unity front faces are clockwise.
                            faces.Add(first);
                            faces.Add(next);
                            faces.Add(previous);
                            previous = next;
                        }
                        triangleCount += fields.Length - 3;
                        break;
                    case "v" or "vn" or "vt" or "f":
                        throw new InvalidDataException("Invalid OBJ vertex or face.");
                }

                if (positions.Count > maxVertices || normals.Count > maxVertices || uvs.Count > maxVertices ||
                    vertices.Count > 3 * maxVertices || triangleCount > maxTriangles)
                {
                    throw new InvalidDataException("OBJ exceeds the geometry limit.");
                }
            }

            if (triangleCount == 0)
            {
                throw new InvalidDataException("OBJ contains no faces.");
            }

            var mesh = new Mesh { name = Path.GetFileNameWithoutExtension(path), subMeshCount = triangles.Count };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, vertexUvs);
            int index = 0;
            foreach (var faces in triangles.Values)
            {
                mesh.SetTriangles(faces, index++, false);
            }
            if (missingNormals)
            {
                mesh.RecalculateNormals();
            }
            else
            {
                mesh.SetNormals(vertexNormals);
            }

            mesh.RecalculateBounds();
            mesh.UploadMeshData(false);
            return new GuitarThemeMesh(mesh, triangles.Keys.ToArray());

            int Vertex(string field)
            {
                var references = field.Split('/');
                if (references.Length > 3)
                {
                    throw new InvalidDataException("Invalid OBJ vertex reference.");
                }
                int position = Index(references[0], positions.Count);
                int uv = references.Length > 1 && references[1].Length != 0 ? Index(references[1], uvs.Count) : -1;
                int normal = references.Length > 2 && references[2].Length != 0 ? Index(references[2], normals.Count) : -1;
                var key = (position, uv, normal);
                if (!vertexIndices.TryGetValue(key, out int vertex))
                {
                    vertex = vertices.Count;
                    vertexIndices.Add(key, vertex);
                    vertices.Add(positions[position]);
                    vertexUvs.Add(uv < 0 ? Vector2.zero : uvs[uv]);
                    vertexNormals.Add(normal < 0 ? Vector3.zero : normals[normal]);
                    missingNormals |= normal < 0;
                }
                return vertex;
            }
        }

        private static float Number(string value)
        {
            if (!float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out float number) ||
                float.IsNaN(number) || Math.Abs(number) > 1000)
            {
                throw new InvalidDataException("OBJ coordinate is invalid.");
            }
            return number;
        }

        private static int Index(string value, int count)
        {
            if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int index) ||
                index == 0 || index > count || index < -count)
            {
                throw new InvalidDataException("OBJ index is out of range.");
            }
            return index > 0 ? index - 1 : count + index;
        }
    }
}
