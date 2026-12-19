using Godot;
using Section = Urman.Godot.PhotoBookHands.Section;

namespace Urman.Godot;

public partial class FirstPersonController
{
    private Node3D? _nivaGrip;
    private PhotoBookHands.PassengerSleeves? _nivaSleeves;
    private Vector3 _nivaSleeveAnchor;

    private void PoseNivaGrip(VehicleVisualFactory.Visual car)
    {
        if (!VehicleControlled || car.SteeringWheel is not { } wheel || !IsInstanceValid(wheel)
            || !wheel.IsInsideTree() || wheel.IsQueuedForDeletion() || car.Root.IsQueuedForDeletion())
        {
            ReleaseNivaGrip();
            return;
        }

        if (_nivaGrip is null || !IsInstanceValid(_nivaGrip) || _nivaGrip.IsQueuedForDeletion()
            || _nivaGrip.GetParent() != wheel)
        {
            ReleaseNivaGrip();
            // The palms live on the rotating rim. Fit both sleeves from the
            // seated jacket's yoke in cabin space, independent of camera tilt.
            var yoke = _bodySkeleton.GetBoneGlobalPose(_bodyUpperCoat) * new Vector3(0, .50f, .082f);
            var shoulders = _nivaCabinToRig.AffineInverse() * yoke;
            _nivaSleeveAnchor = shoulders + new Vector3(0, .22f, -.075f);
            _nivaSleeves = new PhotoBookHands.PassengerSleeves();
            _nivaGrip = new Node3D { Name = "AidarSteeringGrip", Visible = false };
            wheel.AddChild(_nivaGrip);
            TreeExiting += ReleaseNivaGrip;

            var canvas = VillageFabric.ForPlayer("454949", "canvas");
            var ribbing = VillageFabric.ForPlayer("38433e", "knit");
            using var gloves = new SurfaceTool();
            gloves.Begin(Mesh.PrimitiveType.Triangles);
            foreach (var side in new[] { -1, 1 })
            {
                var wrist = ShapeNivaGlove(gloves, side);
                var forearm = _nivaSleeves.Add(_nivaGrip, side, wrist, canvas);
                DressNivaForearm(forearm, canvas, ribbing);
            }
            var weave = ResourceLoader.Load<Texture2D>("res://assets/textures/painterly/urman_t01_v02_basecolor.png");
            PhotoBookHands.AddMesh(_nivaGrip, "AidarGloves", gloves, PhotoBookHands.GloveMaterial(weave));
            _nivaSleeves.Fit(wheel.Transform, _nivaSleeveAnchor);
            _nivaGrip.Show();
            return;
        }
        _nivaSleeves!.Fit(wheel.Transform, _nivaSleeveAnchor);
    }

    private void ReleaseNivaGrip()
    {
        if (_nivaGrip is not { } grip) return;
        TreeExiting -= ReleaseNivaGrip;
        _nivaGrip = null;
        _nivaSleeves = null;
        if (!IsInstanceValid(grip) || grip.IsQueuedForDeletion()) return;
        grip.Hide();
        grip.QueueFree();
    }

    private static Vector3 ShapeNivaGlove(SurfaceTool glove, int side)
    {
        // generate_niva.build_steering: laced rim in XY, +Z toward the driver.
        // 10 degrees above each spoke leaves both wrists on their own side
        // through the wheel's full 66 degrees of visible travel.
        const float radius = .190f, leather = .0155f;
        var angle = Mathf.DegToRad(10f);
        Vector3 Point(float outwards, float arc, float back)
        {
            var a = angle + arc / radius;
            return new(side * Mathf.Cos(a) * (radius + outwards),
                Mathf.Sin(a) * (radius + outwards), back);
        }
        Vector3 Along(float arc)
        {
            var a = angle + arc / radius;
            return new(-side * Mathf.Sin(a), Mathf.Cos(a), 0);
        }

        var wrist = Point(.020f, -.043f, .068f);
        PhotoBookHands.Sweep(glove, [
            new(Point(.016f, -.056f, .082f), .024f, .019f),
            new(wrist, .028f, .021f),
            new(Point(.021f, -.026f, .052f), .033f, .022f),
            new(Point(.022f, -.014f, .042f), .037f, .021f),
            new(Point(.024f, -.006f, .030f), .040f, .019f),
            new(Point(.028f,  .000f, .017f), .042f, .016f),
            new(Point(.029f,  .000f, .006f), .041f, .014f),
            new(Point(.028f, -.001f,-.004f), .038f, .012f),
            new(Point(.027f, -.001f,-.011f), .031f, .008f)
        ], Along(0), 18);

        // Each finger has its own tangent on the curved rim. The pads follow
        // the far half of the section, with the longer fingers turning back in.
        void Finger(float arc, float width, float curl)
        {
            Section Bend(float phase, float breadth, float thickness)
            {
                var turn = phase * curl;
                var centre = leather + width * thickness - .0006f;
                return new(Point(centre * Mathf.Cos(turn), arc, -centre * Mathf.Sin(turn)),
                    width * breadth, width * thickness);
            }
            PhotoBookHands.Sweep(glove, [
                new(Point(.027f, arc, .022f), width, width),
                new(Point(.034f, arc, .012f), width * 1.10f, width * 1.13f),
                new(Point(.031f, arc, .002f), width * 1.06f, width * 1.07f),
                Bend(.13f, 1f, 1f), Bend(.25f, .98f, .96f),
                Bend(.39f, .94f, .96f), Bend(.51f, .97f, 1.02f),
                Bend(.64f, .92f, .94f), Bend(.76f, .89f, .91f),
                Bend(.86f, .84f, .86f), Bend(.94f, .77f, .80f),
                Bend(1f, .52f, .63f), Bend(1.035f, .18f, .54f)
            ], Along(arc), 12);
        }
        Finger(.028f, .0096f, 3.04f);
        Finger(.009f, .0100f, 3.39f);
        Finger(-.010f, .0095f, 3.19f);
        Finger(-.028f, .0085f, 2.74f);

        // The opposing thumb crosses the near face and settles on the inner
        // edge above the index fingertip, clear of the horizontal horn pad.
        PhotoBookHands.Sweep(glove, [
            new(Point(.015f, .001f, .052f), .018f, .016f),
            new(Point(.007f, .009f, .046f), .018f, .016f),
            new(Point(-.002f, .019f, .036f), .016f, .014f),
            new(Point(-.011f, .028f, .028f), .0145f, .013f),
            new(Point(-.019f, .033f, .021f), .013f, .012f),
            new(Point(-.024f, .037f, .014f), .012f, .0115f),
            new(Point(-.026f, .040f, .007f), .011f, .011f),
            new(Point(-.025f, .042f, .001f), .0095f, .0095f),
            new(Point(-.024f, .042f,-.003f), .007f, .007f),
            new(Point(-.024f, .042f,-.005f), .002f, .002f)
        ], Along(.027f), 14);
        return wrist;
    }

    private static void DressNivaForearm(Node3D forearm, Material canvas, Material ribbing)
    {
        // Both caps overlap their neighbours at the joint centre even when
        // the elbow folds back or the wrist bends at full lock.
        const float elbow = PhotoBookHands.PassengerSleeves.ForearmLength;
        static Section Ring(float z, float width, float depth) => new(Vector3.Back * z, width, depth);
        using var cuff = new SurfaceTool();
        cuff.Begin(Mesh.PrimitiveType.Triangles);
        PhotoBookHands.Sweep(cuff, [
            Ring(-.016f, .022f, .019f), Ring(-.007f, .029f, .025f),
            Ring(.001f, .032f, .027f), Ring(.006f, .032f, .027f),
            Ring(.009f, .031f, .026f), Ring(.022f, .035f, .030f),
            Ring(.031f, .036f, .031f), Ring(.043f, .032f, .027f)
        ], Vector3.Right, 16);
        PhotoBookHands.AddMesh(forearm, "KnitCuff", cuff, ribbing);
        using var sleeve = new SurfaceTool();
        sleeve.Begin(Mesh.PrimitiveType.Triangles);
        PhotoBookHands.Sweep(sleeve, [
            Ring(.024f, .033f, .028f), Ring(.029f, .038f, .033f),
            Ring(.036f, .042f, .037f), Ring(.044f, .042f, .036f),
            Ring(.054f, .040f, .035f), Ring(.074f, .046f, .039f),
            Ring(.090f, .044f, .038f), Ring(.137f, .048f, .042f),
            Ring(.202f, .053f, .047f), Ring(.232f, .052f, .045f),
            Ring(elbow, .056f, .050f), Ring(elbow + .017f, .051f, .046f),
            Ring(elbow + .035f, .038f, .034f), Ring(elbow + .048f, .020f, .018f),
            Ring(elbow + .052f, .007f, .006f)
        ], Vector3.Right, 16);
        PhotoBookHands.AddMesh(forearm, "JacketSleeve", sleeve, canvas);
    }
}
