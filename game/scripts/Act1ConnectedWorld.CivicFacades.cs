using Godot;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    // One UV frame per building. All piers, heads and sills share the bond even
    // when the wall has been cut into dozens of pieces around the openings.
    private static Material CivicCladding(Node3D owner, string tint, bool masonry)
    {
        var shader = new Shader { Code = """
            shader_type spatial;
            uniform mat4 to_building;
            uniform vec3 paint : source_color;
            uniform bool brick;
            uniform sampler2D grain : source_color, repeat_enable, filter_linear_mipmap_anisotropic;
            varying vec2 metres;
            void vertex() {
                mat4 local = to_building * MODEL_MATRIX;
                vec3 p = (local * vec4(VERTEX,1.)).xyz;
                vec3 n = mat3(local) * NORMAL;
                metres = vec2(abs(n.z)>abs(n.x) ? p.x : p.z,p.y);
            }
            void fragment() {
                vec2 p = metres;
                vec2 grid = vec2(p.x/.268, p.y/(brick ? .083 : .156));
                vec2 aa = max(fwidth(grid),vec2(.0001));
                grid.x += .5 * mod(floor(grid.y),2.);
                vec2 cell = floor(grid);
                vec2 edge = abs(fract(grid)-.5);
                vec2 seam = smoothstep(vec2(.478,.445)-aa*.5,vec2(.478,.445)+aa*.5,edge);
                float joint = brick ? max(seam.x,seam.y) : seam.y;
                float fade = 1.-smoothstep(.18,.85,aa.y);
                float variation = fract(sin(dot(vec2(brick ? cell.x : 0.,cell.y),vec2(57.1,19.7)))*4375.3);
                vec3 tex = texture(grain,p*vec2(.46,.79)).rgb;
                float wear = clamp(dot(tex,vec3(.45,.65,.25)),.15,.85);
                vec3 face = paint*(.72+wear)*mix(1.,.84+.32*variation,fade);
                ALBEDO = mix(face,brick ? vec3(.34,.29,.23) : paint*.34,joint*fade*.75);
                ROUGHNESS = .87;
            }
            """ };
        var finish = new ShaderMaterial { Shader = shader };
        finish.SetShaderParameter("paint", Color.FromHtml(tint));
        finish.SetShaderParameter("to_building", owner.GlobalTransform.AffineInverse());
        finish.SetShaderParameter("brick", masonry);
        finish.SetShaderParameter("grain", GD.Load<Texture2D>("res://assets/textures/realism_20260929/" +
            (masonry ? "public_red_brick_source_v1_basecolor.png" : "birch_plywood_varnished_v1_basecolor.png")));
        return finish;
    }

    // Batch the joinery by material, keeping colliders on the existing wall
    // owners. The porch supports are the only freestanding vertical members.
    private sealed class CivicJoinery(Node3D owner)
    {
        private readonly Dictionary<Material, List<Transform3D>> _groups = new();
        public void Part(Material surface, Vector3 size, Vector3 at, float tilt = 0)
        {
            if (!_groups.TryGetValue(surface, out var group)) _groups[surface] = group = new();
            group.Add(new Transform3D(new Basis(Vector3.Right, Mathf.DegToRad(tilt)) * Basis.FromScale(size), at));
        }

        public void Flush()
        {
            foreach (var (surface, parts) in _groups)
            {
                var batch = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                    Mesh = new BoxMesh { Size = Vector3.One }, InstanceCount = parts.Count };
                for (var i = 0; i < parts.Count; i++) batch.SetInstanceTransform(i, parts[i]);
                owner.AddChild(new MultiMeshInstance3D { Name = "FacadeJoinery" + owner.GetChildCount(),
                    Multimesh = batch, MaterialOverride = surface });
            }
        }
    }

    private static void FinishCivicSquare(Node3D school, Node3D club, Node3D office, Node3D post)
    {
        var ivory = Mat("e7dfc7", "wood_painted_trim");
        var spruce = Mat("214e44", "wood_painted_trim");
        var blue = Mat("284864", "wood_painted_blue");
        var wine = Mat("833432", "wood_painted_trim");
        var copper = Mat("b97c46", "metal");
        var zinc = Mat("545f61", "metal");
        var dark = Mat("30363a", "metal");
        var stone = Mat("716e64", "stone_foundation");
        var lamp = OfficeGlow("ffcc83", .72f);
        Finish(school, 20, 11, 3.4f, 16, "ae5741", spruce);
        Finish(club, 16, 12, 4.2f, 12, "246568", wine);
        Finish(office, 14, 9, 6.4f, 22, "86432f", dark);
        Finish(post, 9, 7, 3.1f, 28, "547c98", blue);

        void Finish(Node3D house, float width, float depth, float height, float pitch, string tint, Material accent)
        {
            var j = new CivicJoinery(house);
            var wall = CivicCladding(house, tint, house == school || house == office);
            var x = width / 2;
            var z = depth / 2;
            var slope = Mathf.DegToRad(pitch);
            var rise = Mathf.Tan(slope) * (z + .4f);
            var ridge = height + .3f + rise;
            foreach (var mesh in FindDescendants<MeshInstance3D>(house))
            {
                var name = mesh.Name.ToString();
                if (name is "GableLeft" or "GableRight" or "Walls") mesh.MaterialOverride = wall;
                if (name.StartsWith("Cornice")) mesh.MaterialOverride = accent;
                if (mesh.GetParent().Name.ToString() is not ("FrontWall" or "BackWall" or "EastWall" or "WestWall")) continue;
                if (name.EndsWith("Skin")) mesh.MaterialOverride = wall;
                if (name.StartsWith("FrameO")) mesh.MaterialOverride = house == school ? spruce : ivory;
                if (!name.StartsWith("Glass")) continue;
                var pane = mesh.Mesh.GetAabb().Size;
                var frame = (Node3D)mesh.GetParent();
                var local = frame.Transform * mesh.Position;
                var normal = frame.Basis.Z;
                var along = frame.Basis.X;
                // Recessed windows, with drip flashings and a separate outside head.
                var head = local + Vector3.Up * (pane.Y / 2 + .075f) + normal * .218f;
                j.Part(house == club ? copper : ivory, along.Abs() * (pane.X + .26f) +
                    Vector3.Up * .126f + normal.Abs() * .115f, head);
                j.Part(zinc, along.Abs() * (pane.X + .33f) + Vector3.Up * .025f + normal.Abs() * .17f,
                    head + Vector3.Up * .074f);
                if (pane.X > 1.6f)
                    foreach (var s in new[] {-1,1})
                        j.Part(ivory, new(.036f, pane.Y, .045f), local + along * (s * pane.X * .25f) + normal * .035f);
            }
            foreach (var s in new[] {-1,1})
            {
                // Dark eaves, separate verge boards and a folded metal ridge.
                j.Part(accent, new(width+.88f,.18f,.12f), new(0,height+.24f,s*(z+.4f)));
                j.Part(ivory, new(width+.91f,.036f,.13f), new(0,height+.15f,s*(z+.4f)));
                foreach (var end in new[] {-1,1})
                {
                    j.Part(accent, new(.105f,.22f,(z+.44f)/Mathf.Cos(slope)),
                        new(end*(x+.405f),height+.27f+rise/2,s*(z+.4f)/2),s*pitch);
                    j.Part(ivory,new(.18f,height,.12f),new(end*(x-.09f),height/2,s*(z+.04f)));
                    j.Part(zinc,new(.084f,height+.14f,.085f),new(end*(x-.25f),height/2,s*(z+.12f)));
                    j.Part(zinc,new(.092f,.1f,.35f),new(end*(x-.25f),height+.09f,s*(z+.25f)));
                    for (float y=.38f;y<height;y+=1.38f)
                        j.Part(dark,new(.126f,.045f,.17f),new(end*(x-.25f),y,s*(z+.09f)));
                }
                // Vented attic screen on each end wall.
                var mid = height + .3f + rise * .43f;
                j.Part(accent,new(.09f,.76f,1.14f),new(s*(x+.13f),mid,0));
                j.Part(dark,new(.075f,.62f,.98f),new(s*(x+.165f),mid,0));
                for (var k=-3;k<=3;k++)
                    j.Part(ivory,new(.09f,.034f,.95f),new(s*(x+.19f),mid+k*.084f,0));
            }
            j.Part(zinc,new(width+.96f,.12f,.18f),new(0,ridge+.05f,0));
            var porch = house.GetNode<MeshInstance3D>("Canopy");
            var canopyY = house == club ? 3f : 2.65f;
            var span = house == club ? 9.1f : house == school ? 3.95f : house == office ? 3.3f : 2.72f;
            var run = house == club ? 2.05f : 1.54f;
            porch.Mesh = new BoxMesh { Size = new(span,.13f,run) };
            porch.Position = new(0,canopyY,z+run/2);
            j.Part(accent,new(span+.09f,.16f,.12f),new(0,canopyY-.03f,z+run));
            j.Part(copper,new(span+.11f,.033f,.14f),new(0,canopyY-.1f,z+run));
            for (float p=-span/2+.1f;p<span/2;p+=.26f)
                j.Part(house == club ? copper : accent,new(.055f,.065f,run-.1f),new(p,canopyY-.094f,z+run/2-.05f));
            var postX = house == club ? 1.43f : house == school ? 1.34f : house == office ? 1.13f : .98f;
            foreach (var s in new[] {-1,1})
            {
                var support = house.GetNode<MeshInstance3D>($"CanopyPost{s}");
                var foot = house.ToGlobal(new Vector3(s*postX,0,z+1.18f));
                var ground = Experiments.AgentBAct1.AgentBAct1HeightField.CollisionGround(foot.X,foot.Z) - foot.Y;
                var steps = SquareStepCount(house, z, out var drop);
                var baseY = steps >= 3 ? -2*drop/steps : Mathf.Min(0,ground);
                var pos = new Vector3(s*postX,(canopyY+baseY)/2,z+1.18f);
                var sz = new Vector3(.135f,canopyY-baseY,.135f);
                support.Position = pos;
                support.Mesh = new BoxMesh { Size = sz };
                support.MaterialOverride = accent;
                house.GetNode<StaticBody3D>("SquareBuildingBody").AddChild(new CollisionShape3D
                    { Name = "PorchSupport"+s, Position = pos, Shape = new BoxShape3D { Size = sz } });
                j.Part(stone,new(.23f,.27f,.23f),new(pos.X,baseY+.135f,pos.Z));
                j.Part(ivory,new(.23f,.095f,.23f),new(pos.X,canopyY-.16f,pos.Z));
                j.Part(accent,new(.135f,.14f,run),new(pos.X,canopyY-.14f,z+run/2));
                j.Part(lamp,new(.28f,.035f,.46f),new(s*.64f,canopyY-.144f,z+.73f));
            }
            if (house == school)
            {
                // Ventilated monitor over the corridor axis, with a shallow metal cap.
                j.Part(spruce,new(3.2f,1.08f,1.7f),new(0,ridge+.18f,0));
                j.Part(zinc,new(3.55f,.13f,2),new(0,ridge+.78f,0));
                foreach (var s in new[]{-1,1})
                {
                    j.Part(dark,new(2.94f,.49f,.07f),new(0,ridge+.33f,s*.86f));
                    for (var i=-4;i<=4;i++) j.Part(ivory,new(.055f,.55f,.07f),new(i*.35f,ridge+.33f,s*.91f));
                    j.Part(spruce,new(2.7f,.8f,.095f),new(0,3.14f,s*(z+.052f)));
                    for(var k=0;k<4;k++)
                        j.Part(ivory,new(.24f,.2f,.12f),new(s*(x-.13f),.32f+k*.82f,z+.072f));
                }
            }
            else if (house == club)
            {
                // The raised stage loft starts behind the hall at z=-1.45.
                // Its lower edge sits inside the rear slope, above the ceiling.
                var loft = new MeshInstance3D
                {
                    Name = "StageLoft", Mesh = new BoxMesh { Size = new(9.58f,2.52f,4.51f) },
                    Position = new(0,5.68f,-3.695f), MaterialOverride = wall
                };
                house.AddChild(loft);
                j.Part(zinc,new(10.03f,.16f,4.98f),new(0,7.02f,-3.7f));
                Box(house,"LoftSnow",new(9.99f,.09f,4.94f),new(0,7.14f,-3.7f),
                    PainterlyMaterialLibrary.ForColor("e6ebef","snow_roof"));
                foreach(var side in new[]{-1,1})
                {
                    j.Part(wine,new(.14f,1.96f,.15f),new(side*4.76f,5.77f,-5.93f));
                    j.Part(dark,new(.08f,.52f,2.96f),new(side*4.8f,6.18f,-3.7f));
                    for (int l=0;l<6;l++)
                        j.Part(copper,new(.1f,.039f,2.95f),new(side*4.84f,5.98f+.08f*l,-3.7f));
                }
                for(int l=-5;l<=5;l++)
                    j.Part(wine,new(.094f,1.96f,.087f),new(l*.83f,5.76f,-5.98f));
                // A stepped parapet and projecting marquee over the lower foyer.
                j.Part(wine,new(9.24f,1.56f,.2f),new(0,3.89f,z+.015f));
                j.Part(copper,new(9.46f,.09f,.34f),new(0,4.69f,z+.02f));
                j.Part(wine,new(4.28f,.58f,.18f),new(0,4.92f,z+.025f));
                j.Part(copper,new(4.5f,.09f,.29f),new(0,5.23f,z+.03f));
                foreach (var s in new[]{-1,1})
                {
                    for(int k=0;k<13;k++)
                        j.Part(k%3==0 ? copper : ivory,new(.072f,1.09f,.1f),new(s*(1.9f+k*.2f),3.88f,z+.15f));
                    j.Part(wine,new(.12f,.12f,2.18f),new(s*4.29f,3.55f,z+.98f),26);
                    for (int k=0;k<12;k++)
                        j.Part(lamp,new(.075f,.055f,.075f),new(s*(.19f+.36f*k),2.85f,z+1.93f));
                }
            }
            else if (house == office)
            {
                foreach (var s in new[]{-1,1})
                {
                    j.Part(stone,new(.35f,height,.21f),new(s*1.28f,height/2,z+.02f));
                    j.Part(ivory,new(.46f,.21f,.31f),new(s*1.28f,height-.12f,z+.05f));
                    j.Part(blue,new(.07f,2f,.075f),new(s*.46f,4.9f,z+.035f));
                }
                for (int i=0;i<4;i++) j.Part(blue,new(1.7f,.042f,.08f),new(0,4.12f+.47f*i,z+.04f));
            }
            else
            {
                j.Part(blue,new(.53f,.61f,.22f),new(-1.43f,1.32f,z+.12f));
                j.Part(dark,new(.39f,.053f,.04f),new(-1.43f,1.5f,z+.245f));
                j.Part(zinc,new(.59f,.04f,.3f),new(-1.43f,1.64f,z+.15f),9);
                foreach(var s in new[]{-1,1})
                {
                    j.Part(blue,new(.13f,1.62f,1.28f),new(s*(x+.06f),1.68f,0));
                    for (var i=-3;i<=3;i++)
                        j.Part(ivory,new(.07f,1.51f,.11f),new(s*(x+.15f),1.68f,i*.17f));
                }
            }
            j.Flush();
        }
    }

    private static void FinishYardJoinery(Node3D core)
    {
        var shed = core.GetNode<Node3D>("BabaiStorageBarn");
        var lean = core.GetNode<Node3D>("BabaiMoonOuthouse");
        var boards = Mat("70523f","wood_fence");
        var pine = Mat("ad8055","wood_fence");
        var iron = Mat("3e423d","metal");
        var j = new CivicJoinery(shed);
        // Keep the passage between the open leaf and the right jamb clear.
        foreach (var s in new[]{-1,1})
        {
            for (int i=0;i<9;i++)
                j.Part(i%4==0 ? pine : boards,new(.038f,2.52f,.037f),new(s*(.98f+i*.182f),1.35f,2.257f));
            for (int i=0;i<23;i++)
                j.Part(boards,new(.038f,2.52f,.039f),new(s*2.557f,1.35f,-2.06f+i*.187f));
            for (int i=0;i<13;i++)
                j.Part(i%4==0 ? pine : boards,new(.19f,.8f-.06f*i,.075f),new(s*(.1f+i*.19f),3.05f-.03f*i,2.2f));
            j.Part(boards,new(2.5f,.12f,.09f),new(s*1.25f,2.65f,2.245f));
            j.Part(iron,new(.029f,.085f,.69f),new(-.929f,1.24f+s*.79f,2.63f));
            j.Part(iron,new(.13f,.24f,.084f),new(-.878f,1.24f+s*.79f,2.303f));
            j.Part(pine,new(.082f,.98f,.12f),new(s*.69f,1.49f,-2.242f));
        }
        j.Part(pine,new(1.59f,.085f,.21f),new(0,1.043f,-2.27f));
        j.Part(pine,new(1.59f,.085f,.14f),new(0,1.96f,-2.24f));
        j.Flush();
        var hut = new CivicJoinery(lean);
        foreach (var s in new[]{-1,1})
        {
            hut.Part(boards,new(.098f,2.15f,.09f),new(s*.661f,1.18f,.76f));
            hut.Part(iron,new(.52f,.063f,.026f),new(-.407f,1.14f+s*.76f,.81f));
            hut.Part(iron,new(.061f,.146f,.045f),new(-.63f,1.14f+s*.76f,.827f));
            for (int i=0;i<8;i++)
                hut.Part(boards,new(.025f,2.13f,.026f),new(s*.744f,1.16f,-.656f+i*.187f));
        }
        hut.Part(boards,new(1.64f,.114f,.081f),new(0,2.278f,.883f));
        hut.Flush();
    }

    private void FinishServiceDetails()
    {
        var zinc = Mat("788184", "metal");
        var iron = Mat("353c3b", "metal");
        var white = Mat("c9c7bc", "metal");
        // The shop's blank service wall carries the condensers, above head
        // height and clear of the return glazing and the public entrance.
        if (Market is { } shop)
        {
            var service = new CivicJoinery(shop);
            foreach (var centre in new[]{-2.95f,-1.7f})
            {
                service.Part(white,new(.94f,.6f,.37f),new(centre,2.67f,-4.88f));
                service.Part(iron,new(.65f,.48f,.032f),new(centre-.09f,2.67f,-5.074f));
                for (int i=0;i<11;i++)
                    service.Part(zinc,new(.66f,.014f,.04f),new(centre-.09f,2.46f+.042f*i,-5.1f),-16);
                foreach(var side in new[]{-1,1})
                {
                    service.Part(zinc,new(.048f,.07f,.47f),new(centre+side*.31f,2.34f,-4.875f));
                    service.Part(zinc,new(.05f,.52f,.049f),new(centre+side*.31f,2.56f,-4.668f));
                }
            }
            service.Part(white,new(2.5f,.069f,.079f),new(-2.28f,2.97f,-4.687f));
            service.Flush();
        }
        // Folded metal troughs, hangers and two outlets along the hall's
        // existing eave. Stay on the main roof, away from the entry stair.
        if (_mosqueRoom is { } hall)
        {
            var gutters = new CivicJoinery(hall);
            foreach (var s in new[]{-1,1})
            {
                var edge = s*(HallEaveDepth+.056f);
                gutters.Part(zinc,new(14.18f,.035f,.138f),new(-.7f,4.478f,edge));
                gutters.Part(zinc,new(14.18f,.114f,.024f),new(-.7f,4.523f,edge+s*.065f));
                for(int i=0;i<23;i++)
                    gutters.Part(iron,new(.042f,.048f,.212f),new(-7.52f+.62f*i,4.446f,edge-.025f*s));
                gutters.Part(zinc,new(.152f,.165f,.16f),new(5.49f,4.41f,edge));
                gutters.Part(zinc,new(.084f,.09f,.64f),new(5.49f,4.21f,s*5.53f),-s*31);
                gutters.Part(zinc,new(.086f,3.8f,.086f),new(5.49f,2.16f,s*5.266f));
                foreach (float y in new[]{.55f,2.26f,3.94f})
                    gutters.Part(iron,new(.114f,.046f,.2f),new(5.49f,y,s*5.223f));
            }
            gutters.Flush();
        }
        if (_bathhouse is { } bath)
        {
            // Small timber storm cover over the wash-room pane, above the
            // existing head flashing. Nothing crosses the working sash.
            var awning = new CivicJoinery(bath);
            var wood = Mat("845c3e","wood");
            awning.Part(wood,new(1.13f,.073f,.41f),new(.65f,2.205f,-2.788f),-17);
            awning.Part(zinc,new(1.17f,.026f,.44f),new(.65f,2.258f,-2.794f),-17);
            foreach(int s in new[]{-1,1})
            {
                awning.Part(wood,new(.071f,.36f,.076f),new(.65f+s*.49f,2.058f,-2.65f));
                awning.Part(wood,new(.064f,.061f,.324f),new(.65f+s*.49f,2.04f,-2.772f),34);
            }
            awning.Flush();
        }
        foreach(var panel in FindDescendants<MeshInstance3D>(this)
                    .Where(m=>m.Name=="OutbuildingShed_Door_Panel_LOD0" && m.IsVisibleInTree()).ToArray())
        {
            var owner = panel.GetParent<Node3D>();
            var bounds = panel.Transform * panel.GetAabb();
            var hinges = new CivicJoinery(owner);
            foreach (var s in new[]{-1,1})
            {
                var at = bounds.GetCenter() + Vector3.Up*(s*bounds.Size.Y*.34f);
                at.Z = bounds.End.Z + .024f;
                hinges.Part(iron,new(bounds.Size.X*.62f,.063f,.032f),at-Vector3.Right*(bounds.Size.X*.18f));
                hinges.Part(zinc,new(.052f,.15f,.052f),at-Vector3.Right*(bounds.Size.X*.49f));
            }
            hinges.Flush();
        }
    }
}
