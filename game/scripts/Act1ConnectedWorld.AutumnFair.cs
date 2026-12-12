using System.Linq;
using Godot;
using Urman.Experiments.AgentBAct1;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    private static Texture2D FairTexture(string path)
    {
        if (ResourceLoader.Exists(path)) return GD.Load<Texture2D>(path);
        using var image = Image.LoadFromFile(path);
        image.GenerateMipmaps();
        return ImageTexture.CreateFromImage(image);
    }

    private void BuildAutumnFair(Node3D square)
    {
        // Four short rows. Leave the centre, porch axes and the Niva loop free.
        // Row order matches the illustrated atlas (the last two cells are spare).
        (string Name, float X, float Z, float Yaw, string Dye)[] stalls =
        [
            ("Dairy", -7.7f,44.4f,-90,"388581"),
            ("Apiary", -7.7f,41.55f,-90,"cc812c"),
            ("Harvest", -11.2f,34,0,"466637"),
            ("Bakery", -7.7f,51.6f,-90,"932d32"),
            ("Orchard", -8.3f,34,0,"b34231"),
            ("Shop", -7.7f,54.45f,-90,"287679"),
            ("Herbs", -21,34,0,"65733e"),
            ("Knitwear", -25.6f,40,90,"953d58"),
            ("Joinery", -25.6f,42.9f,90,"925633"),
            ("School", -11.2f,62.14f,180,"356580"),
            ("Club", -25.6f,53.1f,90,"912634"),
            ("Post", -25.6f,56,90,"305477"),
            ("Clinic", -8.3f,62.14f,180,"327e73"),
            ("Tea", -21,62.14f,180,"aa462f")
        ];
        var signs = FairTexture("res://assets/textures/autumn_fair.png");
        var fair = new Node3D { Name = "AutumnFair" };
        square.AddChild(fair);
        for (int id = 0; id < stalls.Length; id++)
        {
            var (name, x, z, yaw, dye) = stalls[id];
            var stall = new StaticBody3D { Name = name, CollisionLayer = 2, CollisionMask = 0,
                Position = new(x, AgentBAct1HeightField.CollisionGround(x,z) + .022f, z),
                RotationDegrees = new(0,yaw,0) };
            FairFrame(stall, id, new Color(dye));
            if (id is >= 6 and <= 12) FairCraft(stall, id);
            else FairFood(stall, id);
            // The centre house and its roof leave the display together.
            Node3D? souvenir = null;
            if (id == 9)
            {
                souvenir = new Node3D { Name = "SchoolSouvenir" };
                stall.AddChild(souvenir);
                foreach (var piece in stall.GetChildren().OfType<MeshInstance3D>().ToArray())
                    if (Mathf.Abs(piece.Position.X) < .11f && piece.Position.Z is > .1f and < .34f
                        && piece.Position.Y is > .90f and < 1.4f)
                        piece.Reparent(souvenir, false);
            }
            BatchFairParts(stall);
            stall.AddChild(new MeshInstance3D
            {
                Name = "PaintedSign", Position = new(0,.48f,.735f),
                Mesh = new QuadMesh { Size = new(.61f,.61f) },
                MaterialOverride = new StandardMaterial3D
                {
                    AlbedoTexture = signs, Roughness = .82f,
                    Uv1Scale = new(.246f,.246f,1),
                    Uv1Offset = new(.002f + id % 4 * .25f, .002f + id / 4 * .25f, 0)
                }
            });
            void Contact(Vector3 at, Vector3 size) => stall.AddChild(new CollisionShape3D
                { Position = at, Shape = new BoxShape3D { Size = size } });
            Contact(new(0,.41f,.34f), new(2.2f,.98f,.76f));
            foreach (float side in new[] { -1f, 1f })
            foreach (float end in new[] { -1f, 1f })
                Contact(new(side * 1.1f,1.1f,end * .641f),new(.08f,2.38f,.08f));
            fair.AddChild(stall);
            AddFairOffer(stall, id, souvenir);
        }
    }

    // A local exchange for this visit. No campaign inventory or story flags.
    private void AddFairOffer(Node3D stall, int id, Node3D? souvenir)
    {
        var (prompt, response) = id switch
        {
            0 => ("Попробовать сыр", "Солоноватый. А масло совсем сладкое, как у бабая."),
            1 => ("Попробовать мёд из сот", "Пахнет липой. Воск ещё долго жуётся."),
            2 => ("Взять пакетик семян", "На пакетике карандашом нарисована полосатая тыква."),
            3 => ("Попробовать хлеб", "Корочка хрустит, а мякиш ещё тёплый."),
            4 => ("Попробовать яблоко", "Вот это кислое! Такое в пирог хорошо пойдёт."),
            5 => ("Рассмотреть кружки", "В одной из таких бабай всю жизнь держит карандаши."),
            6 => ("Понюхать сбор", "Сначала мята. А если растереть листок, пахнет смородиной."),
            7 => ("Потрогать шарф", "Колючий. Зато в два оборота можно намотать."),
            8 => ("Рассмотреть чашу", "На донышке ещё видны круглые следы резца."),
            9 => ("Купить школьную поделку за мелочь", "Опустил мелочь в коробку. Домик завернули в тетрадный лист."),
            10 => ("Посмотреть пластинки", "У конверта протёрся край. Видно, часто ставили."),
            11 => ("Взять открытку", "На обороте оставили место для адреса и пары строк."),
            12 => ("Взять памятку ФАПа", "На сгибе есть строчки для записи на приём."),
            _ => ("Выпить чаю", "Горячий. Придётся из блюдца.")
        };
        bool paper = id is 2 or 11 or 12;
        Node3D? takeaway = souvenir;
        if (paper)
        {
            var rack = new Node3D { Name = "Leaflets", Position = new(-.72f,.59f,.775f) };
            stall.AddChild(rack);
            var card = RuralPropMaterials.Surface("plastic", "fff2ca");
            var ink = RuralPropMaterials.Surface("wood", id == 11 ? "37619a" : "437257");
            RuralPropGeometry.Block(rack,"Pocket",new(.255f,.103f,.055f),new(0,-.061f,0),ink);
            var sheet = new Node3D { Name = "Takeaway" };
            rack.AddChild(sheet);
            RuralPropGeometry.Block(sheet,"Paper",new(.208f,.211f,.008f),new(0,.026f,0),card,.001f);
            for (int line = 0; line < 3; line++)
                RuralPropGeometry.Block(sheet,"Print",new(.141f-line*.021f,.009f,.002f),
                    new(0,.096f-line*.026f,.005f),ink,.0005f);
            takeaway = sheet;
        }
        var target = FacilityTarget("Fair" + stall.Name, "urman.chapter1:local/square/fair/" + stall.Name,
            prompt, stall, new(0,.93f,.58f), new(2.07f,.86f,.51f));
        target.SetMeta("runtimeStateOwner", "presentation");
        target.PresentationRepeatAvailable = () => FacilityExteriorActive && (takeaway?.Visible ?? true);
        target.PresentationRepeat = () =>
        {
            if (takeaway != null)
            {
                takeaway.Visible = false;
                target.SetPresentationEnabled(false);
            }
            if (GetTree().GetFirstNodeInGroup("player_controller") is FirstPersonController player)
                player.NotifyTraversal(response);
        };
    }

    private static void BatchFairParts(Node3D stall)
    {
        // Merge only within a stall for frustum culling. Keep custom shaders
        // and multi-surface pieces in their own local coordinate systems.
        // Mixing indexed rails with unindexed box faces causes the renderer
        // to draw only the rails. Preserve the source index mode per batch.
        static bool Indexed(Mesh mesh)
        {
            using var arrays = mesh.SurfaceGetArrays(0);
            return arrays[(int)Mesh.ArrayType.Index].VariantType != Variant.Type.Nil;
        }
        var parts = stall.GetChildren().OfType<MeshInstance3D>().ToArray();
        foreach (var group in parts.Where(p => p.Mesh.GetSurfaceCount() == 1
                     && p.GetChildCount() == 0 && p.MaterialOverride is StandardMaterial3D)
                     .GroupBy(p => (p.MaterialOverride, Indexed(p.Mesh))))
        {
            if (group.Count() < 2) continue;
            using var batch = new SurfaceTool();
            batch.Begin(Mesh.PrimitiveType.Triangles);
            foreach (var part in group)
            {
                batch.AppendFrom(part.Mesh, 0, part.Transform);
                stall.RemoveChild(part);
                part.Free();
            }
            stall.AddChild(new MeshInstance3D { Mesh = batch.Commit(), MaterialOverride = group.Key.MaterialOverride });
        }
    }
}
