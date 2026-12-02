using CodeWalker.GameFiles;
using MikkTSpaceSharp;
using SharpDX;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using static MikkTSpaceSharp.MikkTSpace;

namespace mjxClothTool.Helpers;

/// <summary>MikkTSpace with Sollumz's Blender UV convention and per-corner tangent signs.</summary>
internal static class PropTangentCalculator
{
    internal static (VertexData Vertices, ushort[] Indices) Calculate(VertexData source, ushort[] indices, bool hasUv)
    {
        if (source.VertexCount > ushort.MaxValue)
            throw new InvalidDataException("The prop exceeds the GTA V geometry vertex limit. Split the mesh first.");
        if (indices == null || indices.Length == 0 || indices.Length % 3 != 0 || indices.Any(i => i >= source.VertexCount))
            throw new InvalidDataException("Cannot calculate prop tangents: invalid triangle indices.");

        var corners = new Vector4[indices.Length];
        if (hasUv)
        {
            var positions = new Vector3[source.VertexCount];
            var normals = new Vector3[source.VertexCount];
            var uvs = new Vector2[source.VertexCount];
            // MikkTSpace only consumes indexed corners. Unused vertices may legally
            // contain zero normals; preserve them without rejecting the visible mesh.
            foreach (var i in indices.Distinct())
            {
                positions[i] = source.GetVector3(i, (int)VertexSemantics.Position);
                normals[i] = source.GetVector3(i, (int)VertexSemantics.Normal);
                var uv = source.GetVector2(i, (int)VertexSemantics.TexCoord0);
                // Sollumz flips V when importing/exporting GTA UVs, but Blender calculates
                // tangents before the export flip. Keep stored UVs unchanged.
                uvs[i] = new Vector2(uv.X, 1 - uv.Y);
                if (!Finite(positions[i]) || !Finite(normals[i]) || normals[i].LengthSquared() == 0 ||
                    !float.IsFinite(uv.X) || !float.IsFinite(uv.Y))
                    throw new InvalidDataException("Cannot calculate prop tangents: non-finite attributes or missing normals.");
            }
            int Index(int face, int vertex) => indices[face * 3 + vertex];
            var context = new SMikkTSpaceContext
            {
                m_getNumFaces = () => indices.Length / 3,
                m_getNumVerticesOfFace = _ => 3,
                m_getPosition = (f, v) => { var p = positions[Index(f, v)]; return new SVec3(p.X, p.Y, p.Z); },
                m_getNormal = (f, v) => { var n = normals[Index(f, v)]; return new SVec3(n.X, n.Y, n.Z); },
                m_getTexCoord = (f, v) => { var uv = uvs[Index(f, v)]; return new SVec2(uv.X, uv.Y); },
                m_setTSpaceBasic = (t, sign, f, v) => corners[f * 3 + v] = new Vector4(t.x, t.y, t.z, sign)
            };
            if (!genTangSpaceDefault(context))
                throw new InvalidDataException("MikkTSpace could not calculate prop tangents.");
        }

        // MikkTSpace returns a tangent for each face corner. Overwriting shared indexed
        // vertices would lose mirrored UV seams. Like Sollumz, weld equivalent results
        // at six decimal places, retaining the unrounded value in the actual buffer.
        var variants = new Dictionary<(ushort Vertex, double X, double Y, double Z, float W), ushort>();
        var origins = Enumerable.Range(0, source.VertexCount).ToList();
        var tangents = new List<Vector4>(new Vector4[source.VertexCount]);
        var assigned = new bool[source.VertexCount];
        var outputIndices = new ushort[indices.Length];
        for (int corner = 0; corner < indices.Length; corner++)
        {
            var original = indices[corner];
            var t = corners[corner];
            if (!Finite(new Vector3(t.X, t.Y, t.Z)) || !float.IsFinite(t.W))
                throw new InvalidDataException("MikkTSpace produced a non-finite prop tangent.");
            var key = (original, Math.Round(t.X, 6), Math.Round(t.Y, 6), Math.Round(t.Z, 6), t.W);
            if (!variants.TryGetValue(key, out var index))
            {
                index = original;
                if (assigned[original])
                {
                    if (origins.Count >= ushort.MaxValue)
                        throw new InvalidDataException("Tangent seams exceed the GTA V geometry vertex limit. Split the mesh first.");
                    index = (ushort)origins.Count;
                    origins.Add(original);
                    tangents.Add(t);
                }
                else
                {
                    assigned[original] = true;
                    tangents[index] = t;
                }
                variants.Add(key, index);
            }
            outputIndices[corner] = index;
        }
        var result = new VertexData
        {
            Info = source.Info, VertexType = source.VertexType, VertexStride = source.VertexStride,
            VertexCount = origins.Count, VertexBytes = new byte[checked(origins.Count * source.VertexStride)]
        };
        for (int i = 0; i < origins.Count; i++)
        {
            Buffer.BlockCopy(source.VertexBytes, origins[i] * source.VertexStride, result.VertexBytes, i * source.VertexStride, source.VertexStride);
            result.SetVector4(i, (int)VertexSemantics.Tangent, tangents[i]);
        }
        return (result, outputIndices);
    }

    private static bool Finite(Vector3 value) => float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);
}
