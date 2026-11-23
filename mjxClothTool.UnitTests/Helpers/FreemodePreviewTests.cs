using System.Windows.Media.Media3D;
using CodeWalker.GameFiles;
using mjxClothTool.Helpers;
using SharpDX;
using static mjxClothTool.Enums;

namespace mjxClothTool.UnitTests.Helpers;

public sealed class FreemodePreviewTests
{
    [Fact]
    public void PreviewReplacesTheBaseComponentAndFitsTheCharacterTogether()
    {
        var head = CreateModel(1.5);
        var baseTop = CreateModel(0.6);
        var selectedTop = CreateModel(0.7);
        var character = new FreemodePreview(new Dictionary<ComponentNumbers, Model3DGroup>
        {
            [ComponentNumbers.head] = head,
            [ComponentNumbers.jbib] = baseTop
        }, new Skeleton());

        var scene = character.CreateWearing(selectedTop, false, (int)ComponentNumbers.jbib);

        Assert.Equal(new Model3D[] { head, selectedTop }, scene.Children);
        Assert.Equal(0, scene.Bounds.Z + scene.Bounds.SizeZ / 2, 8);
        Assert.True(scene.IsFrozen);
        Assert.Contains(baseTop, character.Body.Children);
    }

    [Fact]
    public void PreviewPlacesLocalPropAtTheCharactersBone()
    {
        var prop = CreateModel(0);
        var rig = new Skeleton
        {
            BonesMap = new Dictionary<ushort, Bone>
            {
                [31086] = new Bone { AbsTransform = Matrix.Translation(0, 0, 1.5f) }
            }
        };
        var character = new FreemodePreview(new Dictionary<ComponentNumbers, Model3DGroup>
        {
            [ComponentNumbers.head] = CreateModel(1.4)
        }, rig);

        var scene = character.CreateWearing(prop, true, (int)PropNumbers.p_head);

        var placed = Assert.IsType<Model3DGroup>(scene.Children[1]);
        Assert.Same(prop, Assert.Single(placed.Children));
        Assert.Equal(1.5, placed.Bounds.Z, 8);
    }

    private static Model3DGroup CreateModel(double z)
    {
        var mesh = new MeshGeometry3D
        {
            Positions = new Point3DCollection { new(0, 0, z), new(0.25, 0, z), new(0, 0, z + 0.25) }
        };
        var model = new Model3DGroup { Children = { new GeometryModel3D { Geometry = mesh } } };
        model.Freeze();
        return model;
    }
}
