using CodeWalker.GameFiles;
using mjxClothTool.Helpers;
using SharpDX;

namespace mjxClothTool.UnitTests.Helpers;

public class PropTangentTests
{
    private static DrawableGeometry Mesh(string vertices, string indices)
        => Mesh(vertices, indices, out _);

    private static DrawableGeometry Mesh(string vertices, string indices, out YddFile loaded)
    {
        var ydd = XmlYdd.GetYdd($"""
            <DrawableDictionary><Item><Name>test</Name><DrawableModelsHigh><Item><Geometries><Item>
            <VertexBuffer><Layout type="GTAV1"><Position/><Normal/><TexCoord0/></Layout><Data>
            {vertices}
            </Data></VertexBuffer><IndexBuffer><Data>{indices}</Data></IndexBuffer>
            </Item></Geometries></Item></DrawableModelsHigh></Item></DrawableDictionary>
            """);
        loaded = new YddFile();
        loaded.Load(ydd.Save());
        var geometry = loaded.Drawables[0].AllModels[0].Geometries[0];
        geometry.Shader = new ShaderFX { FileName = new MetaHash(999874878u) };
        return geometry;
    }

    private static void Rewrite(DrawableGeometry geometry)
    {
        var min = new Vector3(float.MaxValue);
        var max = new Vector3(float.MinValue);
        RigidPropConverter.RewriteVertices(geometry, Matrix.Identity, ref min, ref max);
    }

    [Fact]
    public void TangentsFollowUvDirectionsWithSollumzVConvention()
    {
        // Blender UVs (0,0), (0,-1), (1,0): U points along positive Y.
        var geometry = Mesh("0 0 0  0 0 1  0 1\n1 0 0  0 0 1  0 2\n0 1 0  0 0 1  1 1", "0 1 2");
        Rewrite(geometry);
        foreach (var index in geometry.IndexBuffer.Indices)
        {
            var tangent = geometry.VertexData.GetVector4(index, (int)VertexSemantics.Tangent);
            Assert.True(Vector3.Distance(new Vector3(tangent.X, tangent.Y, tangent.Z), Vector3.UnitY) < 0.00001f);
            Assert.Equal(1f, tangent.W);
        }
    }

    [Fact]
    public void MirroredCornersSplitSharedVertexAndPreserveTriangleAttributes()
    {
        var geometry = Mesh("""
            0 0 0   0 0 1  0 1
            1 0 0   0 0 1  1 1
            0 1 0   0 0 1  0 0
            -1 0 0  0 0 1  1 1
            0 -1 0  0 0 1  0 2
            """, "0 1 2 0 3 4");
        var positions = geometry.IndexBuffer.Indices.Select(i => geometry.VertexData.GetVector3(i, 0)).ToArray();
        var uvs = geometry.IndexBuffer.Indices.Select(i => geometry.VertexData.GetVector2(i, (int)VertexSemantics.TexCoord0)).ToArray();
        Rewrite(geometry);
        Assert.Equal(6, geometry.VertexData.VertexCount);
        Assert.NotEqual(geometry.IndexBuffer.Indices[0], geometry.IndexBuffer.Indices[3]);
        for (int corner = 0; corner < 6; corner++)
        {
            var i = geometry.IndexBuffer.Indices[corner];
            Assert.Equal(positions[corner], geometry.VertexData.GetVector3(i, 0));
            Assert.Equal(uvs[corner], geometry.VertexData.GetVector2(i, (int)VertexSemantics.TexCoord0));
            Assert.Equal(new Color(255, 128, 0, 255), geometry.VertexData.GetColour(i, (int)VertexSemantics.Colour0));
            var tangent = geometry.VertexData.GetVector4(i, (int)VertexSemantics.Tangent);
            Assert.Equal(corner < 3 ? 1f : -1f, tangent.W);
        }
    }

    [Fact]
    public void MissingUvProducesZeroTangentsLikeSollumz()
    {
        var geometry = Mesh("0 0 0  0 0 1  0 0\n1 0 0  0 0 1  1 0\n0 1 0  0 0 1  0 1", "0 1 2");
        // Supply an actual layout without UVs, rather than treating a constant UV map as absent.
        var noUv = new VertexDeclaration { Flags = 9, Types = VertexDeclarationTypes.GTAV1 };
        noUv.UpdateCountAndStride();
        var data = new VertexData { Info = noUv, VertexCount = 3, VertexStride = noUv.Stride, VertexBytes = new byte[3 * noUv.Stride] };
        for (int i = 0; i < 3; i++)
        {
            data.SetVector3(i, 0, geometry.VertexData.GetVector3(i, 0));
            data.SetVector3(i, 3, Vector3.UnitZ);
        }
        geometry.VertexData = geometry.VertexBuffer.Data1 = geometry.VertexBuffer.Data2 = data;
        Rewrite(geometry);
        Assert.All(geometry.IndexBuffer.Indices, i => Assert.Equal(Vector4.Zero, geometry.VertexData.GetVector4(i, (int)VertexSemantics.Tangent)));
    }

    [Fact]
    public void DegenerateUvMapStillProducesFiniteTangents()
    {
        var geometry = Mesh("0 0 0  0 0 1  0 0\n1 0 0  0 0 1  0 0\n0 1 0  0 0 1  0 0", "0 1 2");
        Rewrite(geometry);
        foreach (var i in geometry.IndexBuffer.Indices)
        {
            var tangent = geometry.VertexData.GetVector4(i, (int)VertexSemantics.Tangent);
            Assert.True(float.IsFinite(tangent.X) && float.IsFinite(tangent.Y) && float.IsFinite(tangent.Z));
            Assert.True(Math.Abs(tangent.W) == 1);
        }
    }

    [Theory]
    [InlineData("0 1")]
    [InlineData("0 1 8")]
    public void InvalidTrianglesAreRejectedBeforeExport(string indices)
    {
        var geometry = Mesh("0 0 0  0 0 1  0 0\n1 0 0  0 0 1  1 0\n0 1 0  0 0 1  0 1", "0 1 2");
        geometry.IndexBuffer.Indices = indices.Split(' ').Select(ushort.Parse).ToArray();
        Assert.Throws<InvalidDataException>(() => Rewrite(geometry));
    }

    [Fact]
    public void TangentSeamSplitsSurviveYddSerialization()
    {
        var geometry = Mesh("0 0 0  0 0 1  0 1\n1 0 0  0 0 1  1 1\n0 1 0  0 0 1  0 0\n-1 0 0  0 0 1  1 1\n0 -1 0  0 0 1  0 2", "0 1 2 0 3 4", out var file);
        Rewrite(geometry);
        file.Drawables[0].AllModels[0].RebuildBounds();
        var saved = new YddFile();
        saved.Load(file.Save());
        var reloaded = saved.Drawables[0].AllModels[0].Geometries[0];
        Assert.Equal(6, reloaded.VertexData.VertexCount);
        Assert.Equal(geometry.IndexBuffer.Indices, reloaded.IndexBuffer.Indices);
        Assert.Equal(geometry.VertexData.VertexBytes, reloaded.VertexData.VertexBytes);
        Assert.Equal((uint)6, reloaded.VertexBuffer.VertexCount);
    }

    [Fact]
    public void UnusedVertexWithZeroNormalDoesNotPreventTangentCalculation()
    {
        var geometry = Mesh("0 0 0  0 0 1  0 1\n1 0 0  0 0 1  1 1\n0 1 0  0 0 1  0 0\n2 2 0  0 0 0  0 0", "0 1 2");
        Rewrite(geometry);
        Assert.Equal(4, geometry.VertexData.VertexCount);
        Assert.Equal(Vector3.Zero, geometry.VertexData.GetVector3(3, (int)VertexSemantics.Normal));
        Assert.All(geometry.IndexBuffer.Indices, i => Assert.Equal(new Vector4(1, 0, 0, 1), geometry.VertexData.GetVector4(i, (int)VertexSemantics.Tangent)));
    }

    [Fact]
    public void OversizedGeometryIsRejectedInsteadOfOverflowingVertexCount()
    {
        var source = new VertexData { VertexCount = ushort.MaxValue + 1 };
        Assert.Throws<InvalidDataException>(() => PropTangentCalculator.Calculate(source, [0, 1, 2], false));
    }
}
