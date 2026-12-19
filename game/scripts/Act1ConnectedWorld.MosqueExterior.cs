using System.Collections.Generic;
using Godot;

namespace Urman.Godot;

/// <summary>Small painted timber mosque, with a roof minaret reached by a real
/// guarded staircase through the vestibule. Religious presentation remains subject to local review.
/// Finish follows the typology of rural Volga-Ural Tatar timber mosques (19th-20th c. and Soviet-era
/// survivors): weathered boarded hall, white casings with pointed heads, a carved eaves valance,
/// a contrasting iron roof, and a minaret with a railed balcony, tent roof and crescent finial.
/// It is a typology reference, not a copy of a specific real building.</summary>
public partial class Act1ConnectedWorld
{
    private IEnumerable<System.Action> MosqueExteriorJobs()
    {
        var core = GetNode<Node3D>("Act1CoreWorldGreybox");
        var complex = core.GetNode<Node3D>("VillageMosqueComplex");
        var room = _mosqueRoom ?? throw new InvalidOperationException("The mosque room is built before its exterior.");
        yield return () => BuildMosqueWeatherboards(room);
        yield return () => BuildMosqueCasings(room);
        yield return BuildMosqueAccessibleMinaret;
        yield return () => BuildMosqueAdhanControl(room.GetNode<Node3D>("MosqueMinaretGallery/AzanMicrophone"));
        yield return () =>
        {
            BuildMosqueRoofWithStairOpening();
            complex.SetMeta("exteriorStyle", "Restored painted weatherboards, paired sash, carved cornice, folded iron and lantern");
            complex.SetMeta("presentationOnly", false);
        };
    }

    private const string MosqueTimberColour = "518982";
    private const string MosqueHallPaint = "528c86";
    private static float[] MosqueBays(int side) => side < 0 ? [-5.15f,-2.6f,2.6f] : [-2.6f,0f,2.6f];

    /// <summary>Unit-box instance transform: size scales the box, yaw/roll rotate it.</summary>
    private static Transform3D MosqueBoxTransform(Vector3 at, Vector3 size, float yaw, float roll = 0f) =>
        new(Basis.FromEuler(new Vector3(0, yaw, roll)) * Basis.FromScale(size), at);

    /// <summary>One batched visual-only draw for many small decorative boxes (no collision, no per-piece nodes).</summary>
    private static void MosqueBatch(Node3D parent, string name, List<Transform3D> boxes, Material material)
    {
        if (boxes.Count == 0) return;
        var multi = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            Mesh = RuralPropGeometry.Box(Vector3.One), InstanceCount = boxes.Count };
        for (var i = 0; i < boxes.Count; i++) multi.SetInstanceTransform(i, boxes[i]);
        var node = new MultiMeshInstance3D { Name = name, Multimesh = multi, MaterialOverride = material };
        node.SetMeta("visualOnly", true);
        node.SetMeta("presentationRole", "batched decorative boards of the rural Tatar timber mosque typology; no collision");
        parent.AddChild(node);
    }
}
