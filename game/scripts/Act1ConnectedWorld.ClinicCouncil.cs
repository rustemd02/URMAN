using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    // After address registration. Keep the original numbered parcels, signs,
    // thresholds, moving leaves and contact meshes. All dimensions below are
    // in the source kit's local axes (+Z street, +X service side).
    private void DressClinicAndCouncil()
    {
        var kit = GetNode<Node3D>("Act1CoreWorldGreybox/FapExterior/FapClinicAuthoredKitPresentation");
        DressClinicShell(kit.GetNode<Node3D>("FapAuthoredFacade"));
        DressClinicPorch(kit.GetNode<Node3D>("FapAuthoredEntryPorch"));
        var council = _publicBuildings.Single(b => b.Id == "council");
        DressCouncilShell(council.Building);
    }

    // One surface per finish. Metric UVs keep wood grain, paint and sheet
    // metal the same size on a drip edge and a full length fascia.
    private sealed class CivicTrim(Node3D owner)
    {
        private readonly Dictionary<Material, List<Transform3D>> _groups = new();

        public void Add(Material finish, Vector3 size, Vector3 centre, float yaw = 0, float roll = 0, float pitch = 0)
        {
            if (!_groups.TryGetValue(finish, out var parts)) _groups[finish] = parts = [];
            parts.Add(new(Basis.FromEuler(new(pitch, yaw, roll)) * Basis.FromScale(size), centre));
        }

        public void Publish(string prefix)
        {
            var index = 0;
            foreach (var (finish, parts) in _groups)
            {
                using var surface = new SurfaceTool();
                surface.Begin(Mesh.PrimitiveType.Triangles);
                foreach (var part in parts) TimberHomeStyle.AppendMetricBox(surface, part);
                surface.Index();
                var trim = new MeshInstance3D
                {
                    Name = prefix + index++, Mesh = surface.Commit(), MaterialOverride = finish
                };
                trim.SetMeta("visualOnly", true);
                owner.AddChild(trim);
            }
        }
    }

    private static void DressClinicShell(Node3D facade)
    {
        var white = PainterlyMaterialLibrary.ForColor("f1f0df", "wood_painted_trim");
        var enamel = PainterlyMaterialLibrary.ForColor("28687a", "metal");
        var seam = PainterlyMaterialLibrary.ForColor("194552", "metal");
        var zinc = PainterlyMaterialLibrary.ForColor("70868a", "roof_metal");
        var wall = CivicSurfaceLibrary.PublicFacade("clinic", "d9e7e2");
        var trim = new CivicTrim(facade);
        var kit = FindDescendants<MeshInstance3D>(facade)
            .Where(m => m.Name.ToString().StartsWith("FapFacade_", StringComparison.Ordinal)).ToArray();
        foreach (var mesh in kit)
        {
            var name = mesh.Name.ToString();
            Material? paint = name switch
            {
                "FapFacade_Body_LOD0" => wall,
                "FapFacade_Gable_LOD0" or "FapFacade_DoorPanel_LOD0" or "FapFacade_ServiceDoor_LOD0" => enamel,
                "FapFacade_DoorPanelInset_LOD0" or "FapFacade_GableVent_LOD0" => seam,
                _ when name.Contains("Trim") || name.Contains("Muntin") || name.Contains("DoorFrame")
                    || name.Contains("SideBand") || name.Contains("CornerPost") || name.Contains("RoofEdge") => white,
                _ when name.Contains("Course") || name.Contains("FrontPlinth") => zinc,
                _ => null
            };
            // Both the clear and the frosted glass belong to ClinicSurfacePresentation.
            if (paint is not null) mesh.MaterialOverride = paint;
        }

        // Two courses of blue-green facing panels. The two gaps correspond to
        // the door casings, not the narrower door leaves. No facing under the
        // public plate or across the service opening.
        void Skirt(float yaw, float left, float right)
        {
            var side = Basis.FromEuler(new(0, yaw, 0));
            var count = Mathf.CeilToInt((right - left) / .56f);
            var pitch = (right - left) / count;
            for (var i = 0; i < count; i++)
            for (var row = 0; row < 2; row++)
                trim.Add(enamel, new(pitch - .008f, .241f, .024f),
                    side * new Vector3(left + (i + .5f) * pitch, .527f + row * .25f, 6f), yaw);
            trim.Add(zinc, new(right - left, .041f, .068f), side * new Vector3((left + right) * .5f, .918f, 6.02f), yaw);
        }
        Skirt(0, -5.81f, -.89f);
        Skirt(0, .89f, 5.81f);
        Skirt(Mathf.Pi, -5.81f, 5.81f);
        Skirt(-Mathf.Pi / 2, -5.81f, 5.81f);
        Skirt(Mathf.Pi / 2, -5.81f, 4.26f);
        Skirt(Mathf.Pi / 2, 5.44f, 5.81f);

        // Projecting sills and pressed sheet eyebrow shades return into
        // existing window jambs. Bed them in the trim, not in the glass.
        foreach (var top in kit.Where(m => m.Name.ToString().EndsWith("_TrimTop_LOD0", StringComparison.Ordinal)))
        {
            var lower = kit.Single(m => m.Name.ToString() == top.Name.ToString().Replace("TrimTop", "TrimBottom"));
            var head = PublicBuildingShell.Bounds(facade, top);
            var sill = PublicBuildingShell.Bounds(facade, lower);
            var side = head.Size.Z > head.Size.X;
            var width = (side ? head.Size.Z : head.Size.X) + .16f;
            var yaw = side ? Math.Sign(head.GetCenter().X) * Mathf.Pi * .5f : 0f;
            var frame = Basis.FromEuler(new(0, yaw, 0));
            trim.Add(white, new(width, .062f, .226f), sill.GetCenter() + frame * new Vector3(0, -.078f, .06f), yaw);
            trim.Add(enamel, new(width + .046f, .027f, .335f), head.GetCenter() + frame * new Vector3(0, .091f, .126f), yaw, pitch: .12f);
            trim.Add(seam, new(width + .046f, .05f, .02f), head.GetCenter() + frame * new Vector3(0, .032f, .286f), yaw);
            foreach (var edge in new[] { -.5f, .5f })
                trim.Add(enamel, new(.036f, .122f, .25f),
                    head.GetCenter() + frame * new Vector3((width - .218f) * edge, -.012f, .141f), yaw);
        }

        // The boarded gable peaks 15 cm left of centre. Cut battens separately on
        // each slope and leave a clear seat for the existing attic grille.
        foreach (var end in new[] { -1f, 1f })
        for (var i = -16; i <= 17; i++)
        {
            if (end > 0 && Math.Abs(i) < 2) continue;
            var x = i * .333f;
            var h = 1.76f - Math.Abs(x) * 1.97f / (i < 0 ? 5.84f : 6.14f);
            if (h > .04f) trim.Add(seam, new(.034f, h, .023f), new(x - .15f, 3.875f + h * .5f, end * 5.999f));
        }
        for (var i = -2; i <= 2; i++)
            trim.Add(white, new(.59f, .029f, .068f), new(-.2f, 4.70f + i * .062f, 6.113f), pitch: .27f);

        // Side service entrance has a small independent cantilever. Its
        // fascia clears the 2.57 m head and stays over the existing apron.
        trim.Add(zinc, new(.84f, .068f, 1.68f), new(6.39f, 2.91f, -4.85f), roll: -.135f);
        trim.Add(enamel, new(.048f, .126f, 1.7f), new(6.8f, 2.817f, -4.85f));
        foreach (var z in new[] { -5.51f, -4.19f })
        {
            trim.Add(seam, new(.05f, .43f, .061f), new(6.012f, 2.719f, z));
            trim.Add(seam, new(.756f, .048f, .048f), new(6.37f, 2.87f, z), roll: -.135f);
            trim.Add(seam, new(.645f, .034f, .034f), new(6.31f, 2.687f, z), roll: .49f);
        }

        // Rear plant wall. The two vent grilles sit high on the sealed side
        // of the treatment rooms, with a folded weather hood over each bank.
        foreach (var x in new[] { -3.58f, 3.58f })
        {
            trim.Add(seam, new(1.32f, .61f, .059f), new(x, 2.856f, -6.017f));
            for (var i = -3; i <= 3; i++)
                trim.Add(zinc, new(1.27f, .047f, .085f), new(x, 2.856f + i * .079f, -6.081f), pitch: -.34f);
            trim.Add(enamel, new(1.46f, .054f, .26f), new(x, 3.188f, -6.108f), pitch: -.13f);
            foreach (var sign in new[] { -1, 1 })
                trim.Add(white, new(.04f, .62f, .14f), new(x + sign * .645f, 2.856f, -6.054f));
        }
        // The GLB roof is a separate skin with a ridge at x=-.20. Vent
        // flashings follow the actual right slope, not the gable triangle.
        const float slope = 1.96f / 6.51f;
        var flue = RuralPropGeometry.Lathe("ClinicExtract",
            [new(.148f, -.072f), new(.148f, .07f), new(.113f, .15f),
             new(.113f, .65f), new(.124f, .66f), new(.124f, .688f),
             new(.095f, .69f), new(.095f, .803f), new(.21f, .803f),
             new(.21f, .828f), new(.026f, .922f), new(0, .922f)], 20);
        foreach (var z in new[] { -3.72f, -2.80f })
        {
            var mount = new Vector3(1.365f, 5.78f - 1.565f * slope, z);
            trim.Add(seam, new(.54f, .024f, .6f), mount, roll: -Mathf.Atan(slope));
            RuralPropGeometry.Part(facade, "TreatmentRoomExtract", flue, mount, zinc);
        }
        foreach (var side in new[] { -1f, 1f })
        {
            trim.Add(zinc, new(.155f, .078f, 12.425f), new(side * 6.334f, 3.66f, 0));
            trim.Add(seam, new(.024f, .066f, 12.425f), new(side * 6.41f, 3.715f, 0));
            for (var i = -6; i <= 6; i++)
                trim.Add(zinc, new(.31f, .035f, .045f), new(side * 6.16f, 3.618f, i * .92f));
            // Return the downspout against the front pier, inside the width
            // of the stone foundation and away from the service door.
            float x = side * 6.085f;
            var elbow = new Vector3(x, 3.28f, 5.904f);
            RuralPropGeometry.Tube(facade, "ClinicOutlet", new(side * 6.33f, 3.652f, elbow.Z), elbow, .046f, zinc, 10);
            RuralPropGeometry.Tube(facade, "ClinicLeader", elbow + Vector3.Up * .016f, new(x, .478f, elbow.Z), .046f, zinc, 10);
            foreach (var y in new[] { .77f, 1.84f, 3.01f })
                trim.Add(seam, new(.128f, .037f, .122f), new(x - side * .005f, y, elbow.Z));
        }
        trim.Publish("ClinicSheetwork");
    }

    private static void DressClinicPorch(Node3D porch)
    {
        var trim = new CivicTrim(porch);
        var enamel = PainterlyMaterialLibrary.ForColor("205466", "metal");
        var white = PainterlyMaterialLibrary.ForColor("eeeede", "wood_painted_trim");
        var sheet = PainterlyMaterialLibrary.ForColor("37798c", "roof_metal");
        var steel = RuralPropMaterials.Surface("steel", "778f92");
        foreach (var part in FindDescendants<MeshInstance3D>(porch))
        {
            var name = part.Name.ToString();
            if (!name.StartsWith("FapEntryPorch_", StringComparison.Ordinal)) continue;
            if (name.Contains("RainCanopy")) part.MaterialOverride = sheet;
            else if (name.Contains("PostCap") || name.Contains("Brace")) part.MaterialOverride = white;
            else if (name.Contains("Post") || name.Contains("Rail") || name.Contains("Fascia")) part.MaterialOverride = enamel;
        }

        var angle = Mathf.Atan(.27f / 1.79f);
        for (var i = -5; i <= 5; i++)
            trim.Add(sheet, new(.023f, .041f, 1.81f), new(.38f * i, 3.466f, 1.125f), pitch: angle);
        trim.Add(white, new(4.05f, .038f, .045f), new(0, 3.136f, 2.13f));

        // Preserve the original climb and collision envelope. Carry the
        // stainless grip up to the post, well outside both jambs.
        foreach (var sign in new[] { -1f, 1f })
        {
            var x = sign * 1.33f;
            var high = new Vector3(x, 1.372f, 1.017f);
            var low = new Vector3(x, 1.136f, 1.55f);
            RuralPropGeometry.Tube(porch, "EnamelHandrail", high, low, .035f, steel, 12);
            RuralPropGeometry.Tube(porch, "HandrailReturn", low, low + Vector3.Back * .185f, .035f, steel, 12);
            trim.Add(white, new(.242f, .112f, .242f), new(sign * 1.42f, .576f, .94f));
            trim.Add(white, new(.242f, .046f, .242f), new(sign * 1.42f, 2.695f, .94f));
        }
        var lamp = RuralPropMaterials.Surface("ceramic", "fff0cf");
        trim.Add(enamel, new(1.225f, .061f, .208f), new(-.12f, 3.298f, 1.033f));
        trim.Add(lamp, new(1.154f, .052f, .164f), new(-.12f, 3.246f, 1.033f));
        trim.Publish("ClinicPorchEnamel");
    }

    private static void DressCouncilShell(Node3D building)
    {
        var teal = PainterlyMaterialLibrary.ForColor("2b555d", "wood_painted_trim");
        var cream = PainterlyMaterialLibrary.ForColor("efe3c6", "wood_painted_trim");
        var pine = PainterlyMaterialLibrary.ForColor("956343", "wood_facade");
        var wall = CivicSurfaceLibrary.PublicFacade("admin", "8ca699");
        var roof = PainterlyMaterialLibrary.ForColor("485b64", "roof_metal");
        var metal = RuralPropMaterials.Surface("steel", "475459");
        var trim = new CivicTrim(building);
        var members = FindDescendants<MeshInstance3D>(building)
            .Where(m => m.Name.ToString().EndsWith("_LOD0", StringComparison.Ordinal)).ToArray();
        Aabb Bound(string suffix) => PublicBuildingShell.Bounds(building, members.Single(m =>
            m.Name.ToString().EndsWith(suffix + "_LOD0", StringComparison.Ordinal)));
        var street = Bound("_Street_Wall");
        var rear = Bound("_Rear_Wall");
        var entry = Bound("_SeniEntry_Wall");
        var outer = Bound("_SeniOuter_Wall");
        foreach (var mesh in members)
        {
            var name = mesh.Name.ToString();
            if (name.EndsWith("_Wall_LOD0", StringComparison.Ordinal))
                mesh.MaterialOverride = name.Contains("_Seni") ? teal : wall;
            else if (name.Contains("BoardedGable") || name.Contains("RoofInfill"))
                mesh.MaterialOverride = pine;
            else if (name.Contains("_Corner_") || name.Contains("_Verge") ||
                     name.Contains("_Window") && !name.EndsWith("_Glass_LOD0", StringComparison.Ordinal))
                mesh.MaterialOverride = cream;
            else if (name.EndsWith("_Roof_LOD0", StringComparison.Ordinal) || name.EndsWith("_SeniRoof_LOD0", StringComparison.Ordinal))
            {
                for (var surface = 0; surface < mesh.Mesh.GetSurfaceCount(); surface++)
                    if (mesh.Mesh.SurfaceGetMaterial(surface)?.ResourceName == "URMAN_Roof_WetSlate")
                        mesh.SetSurfaceOverrideMaterial(surface, roof);
            }
        }

        // The wing is a later repair. Its parapet and casings are painted
        // separately from the older central block. Cladding stops below the
        // lowest sill; no strips across doors, glazing or the address plates.
        void Apron(float yaw, float left, float right, float plane, bool wing)
        {
            var axes = Basis.FromEuler(new(0, yaw, 0));
            var width = right - left;
            var count = Mathf.RoundToInt(width / .148f);
            var step = width / count;
            for (var i = 0; i < count; i++)
            {
                var x = left + (i + .5f) * step;
                trim.Add(wing ? pine : teal, new(step - .005f, .43f, .031f),
                    axes * new Vector3(x, .584f, plane + .013f), yaw);
            }
            trim.Add(cream, new(width, .037f, .06f),
                axes * new Vector3((left + right) * .5f, .805f, plane + .026f), yaw);
        }
        Apron(0, street.Position.X + .11f, street.End.X - .11f, street.End.Z, false);
        Apron(-Mathf.Pi / 2, rear.Position.Z + .11f, street.End.Z - .11f, -street.Position.X, false);
        Apron(Mathf.Pi / 2, -street.End.Z + .11f, -entry.End.Z - .08f, street.End.X, false);
        Apron(Mathf.Pi, -rear.End.X + .11f, -rear.Position.X - .11f, -rear.Position.Z, false);
        Apron(Mathf.Pi / 2, -entry.End.Z + .055f, -rear.Position.Z - .055f, outer.End.X, true);
        Apron(Mathf.Pi, -outer.End.X + .055f, -rear.End.X, -rear.Position.Z, true);

        // A separate exterior canopy may already be provided by the
        // settlement's council fit-out. Never build over its brackets.
        if (building.GetNodeOrNull<Node3D>("CouncilStreetFront") is null)
        {
            foreach (var direction in new[] { -1f, 1f })
            {
                var face = direction > 0 ? street.End.Z : rear.Position.Z;
                var gable = members.FirstOrDefault(m => m.Name.ToString().EndsWith(
                    direction > 0 ? "_Front_BoardedGable_LOD0" : "_Back_BoardedGable_LOD0", StringComparison.Ordinal));
                if (gable is null) continue;
                var bounds = PublicBuildingShell.Bounds(building, gable);
                var w = bounds.Size.X;
                var h = bounds.Size.Y;
                if (w < 2f || h < 1.25f) continue;
                for (var i = -15; i <= 15; i++)
                {
                    var x = i * w / 32f;
                    var height = h * (1f - 2 * Mathf.Abs(x) / w) - .06f;
                    if (height <= 0f) continue;
                    trim.Add(pine, new(.028f, height, .019f),
                        new(x, bounds.Position.Y + height * .5f, face + direction * .007f));
                }
                // Place the hood above the existing gable address.
                var vent = new Vector3(0, bounds.End.Y - .59f, face);
                trim.Add(teal, new(.71f, .376f, .055f), vent + Vector3.Back * (direction * .026f));
                for (var i = -2; i <= 2; i++)
                    trim.Add(cream, new(.62f, .036f, .075f),
                        vent + new Vector3(0, .063f * i, direction * .079f), pitch: direction * .32f);
                trim.Add(roof, new(.79f, .024f, .17f), vent + new Vector3(0, .203f, direction * .081f),
                    pitch: direction * .15f);
            }
            var seni = members.FirstOrDefault(m => m.Name.ToString().EndsWith("_SeniRoof_LOD0", StringComparison.Ordinal));
            if (seni is not null)
                CouncilEntryAwning(building, trim, entry, PublicBuildingShell.Bounds(building, seni), roof, cream, metal);
        }
        trim.Publish("RegistryJoinery");
    }

    private static void CouncilEntryAwning(Node3D building, CivicTrim trim, Aabb entry, Aabb slope,
        Material iron, Material casing, Material steel)
    {
        // Follow the measured single pitch of the annex and extend it out
        // along +Z. Both outriggers are fixed to solid piers, outside the
        // outward opening leaf's arc (1.08 m clear width, 95 degrees).
        var left = entry.Position.X;
        var right = entry.End.X + .115f;
        var end = entry.End.Z + 1.47f;
        var run = end - slope.End.Z;
        if (run <= .1f || slope.Size.X < .1f || entry.Size.X < 1.49f) return;
        var fall = (slope.Size.Y - .08f) / slope.Size.X;
        var roll = -Mathf.Atan(fall);
        float Top(float x) => slope.End.Y - (x - slope.Position.X) * fall;
        var centre = (left + right) * .5f;
        var width = (right - left) / Mathf.Cos(roll);
        trim.Add(iron, new(width, .049f, run), new(centre, Top(centre) - .024f, end - run * .5f), roll: roll);
        trim.Add(casing, new(width, .098f, .054f), new(centre, Top(centre) - .068f, end - .02f), roll: roll);
        for (var i = 0; i < 5; i++)
            trim.Add(iron, new(width, .021f, .015f), new(centre, Top(centre) + .008f, slope.End.Z + run * (i + .5f) / 5f), roll: roll);
        foreach (var x in new[] { left + .039f, entry.End.X - .039f })
        {
            var y = Top(x) - .079f;
            var mount = new Vector3(x, y, entry.End.Z + .019f);
            var edge = new Vector3(x, y, end - .046f);
            trim.Add(steel, new(.065f, .668f, .043f), mount - Vector3.Up * .30f);
            trim.Add(steel, new(.059f, .068f, edge.Z - mount.Z), (mount + edge) * .5f);
            RuralPropGeometry.Tube(building, "RegistryBracket", mount - Vector3.Up * .585f,
                edge - Vector3.Back * .175f, .018f, steel, 10);
        }
        var lamp = new Vector3(centre, Top(centre) - .068f, end - .29f);
        trim.Add(steel, new(.182f, .058f, .174f), lamp, roll: roll);
        RuralPropGeometry.Part(building, "RegistryPorchLamp", RuralPropGeometry.Lathe("RegistryMilkGlass",
            [new(0, -.125f), new(.056f, -.11f), new(.075f, -.078f), new(.075f, -.012f), new(0, -.012f)], 16),
            lamp, RuralPropMaterials.Surface("ceramic", "ffefd1"));
    }
}
