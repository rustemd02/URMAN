using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Godot;
using Urman.Experiments.AgentBAct1;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    internal const string BathhouseObservationInteraction = "urman.chapter1:interaction/bathhouse-condensation-observation";
    private const string BathStoveKey = "bathhouse/stove";
    private const string BathSteamKey = "bathhouse/steam";
    private const string BathFireboxSootTexturePath = "res://assets/textures/painterly/urman_d03_v01_rgba.png";
    private const string BathFireboxSootShaderSource = """
        shader_type spatial;
        render_mode blend_mix, depth_draw_opaque, cull_back;

        uniform sampler2D soot_texture : source_color, filter_linear_mipmap, repeat_disable;
        uniform vec2 soot_quad_center_local;
        // Bathhouse-local x-min, x-max, y-min, y-max of the current metal front.
        uniform vec4 body_front_rect_local;
        // Bathhouse-local x-min, x-max, y-min, y-max occupied by the raised door frame.
        uniform vec4 door_frame_rect_local;
        varying vec2 bathhouse_local_xy;

        void vertex() {
            bathhouse_local_xy = VERTEX.xy + soot_quad_center_local;
        }

        void fragment() {
            if (bathhouse_local_xy.x < body_front_rect_local.x
                || bathhouse_local_xy.x > body_front_rect_local.y
                || bathhouse_local_xy.y < body_front_rect_local.z
                || bathhouse_local_xy.y > body_front_rect_local.w) discard;
            if (bathhouse_local_xy.x >= door_frame_rect_local.x
                && bathhouse_local_xy.x <= door_frame_rect_local.y
                && bathhouse_local_xy.y >= door_frame_rect_local.z
                && bathhouse_local_xy.y <= door_frame_rect_local.w) discard;

            vec4 soot = texture(soot_texture, UV);
            ALBEDO = soot.rgb;
            ALPHA = soot.a * 0.60;
            ROUGHNESS = 0.99;
            SPECULAR = 0.0;
            METALLIC = 0.0;
        }
        """;
    private Node3D? _bathhouse;
    private Node3D? _bathCondensation;
    private MeshInstance3D? _bathEmbers;
    private MeshInstance3D? _bathWater;
    private Node3D? _bathPurchasedMatches;
    private OmniLight3D? _bathFireLight;
    private CpuParticles3D? _bathSteam;
    private CpuParticles3D? _bathSmoke;
    private InteractionTarget? _bathStoveTarget;
    private InteractionTarget? _bathWaterTarget;
    private InteractionTarget? _bathVentTarget;
    private BathSpirit? _bathSpirit;
    private BathhouseSteamAtmosphere? _bathSteamAtmosphere;
    private AudioStreamWav? _bathSteamSound;
    private bool _bathIgnitionPending;
    internal bool BathIgnitionInProgress => _bathIgnitionPending;

    /// <summary>Only the small dwelling in the existing banya parcel is replaced.</summary>
    private void BuildBathhouse()
    {
        var core = GetNode<Node3D>("Act1CoreWorldGreybox");
        var parcel = core.GetNode<Node3D>("Act1AuthoredExteriorKitPresentation/BabaiYardAuthoredParcels/BabaiYardWestDepthBanyaYardParcel");
        var dwelling = FindDescendants<Node3D>(parcel).Single(node => node.Name == "VillageParcel_VariantC_BanyaYard_Dwelling");
        HidePresentationNode(dwelling);
        dwelling.SetMeta("suppressionReason", "accessible banya in the existing yard barn footprint; parcel, shed and fence retained");
        var oldBarn = core.GetNode<Node3D>("BabaiEbiYard/BabaiYardBarnVolume");
        _bathhouse = new Node3D { Name = "BabaiBathhouse", Rotation = oldBarn.GlobalRotation };
        core.AddChild(_bathhouse);
        _bathhouse.GlobalPosition = oldBarn.GlobalPosition;
        var low = float.PositiveInfinity;
        var high = float.NegativeInfinity;
        for (var x = -2; x <= 2; x++) for (var z = -3; z <= 3; z++)
        {
            var point = _bathhouse.ToGlobal(new(x, 0, z * .84f));
            var y = AgentBAct1HeightField.CollisionGround(point.X, point.Z);
            low = Math.Min(low, y); high = Math.Max(high, y);
        }
        _bathhouse.GlobalPosition = _bathhouse.GlobalPosition with { Y = high + .18f };
        _bathhouse.SetMeta("sourceKey", "act1/babai/bathhouse");
        _bathhouse.SetMeta("replacedPresentation", dwelling.GetPath().ToString());
        _bathhouse.SetMeta("preservedFootprintOwner", oldBarn.GetPath().ToString());
        _bathhouse.SetMeta("runtimeStateOwner", "RuntimeBridge/world.props");
        _bathhouse.SetMeta("groundContactPolicy", "floor above full sampled terrain footprint; foundation embedded to lowest sampled ground");
        RegisterAddressInheritedBuilding(_bathhouse, "act1/babai/bathhouse", "ADR-BABAI", "bathhouse");

        var footingDepth = high - low + .24f;
        BuildBanyaShell(_bathhouse, footingDepth);
        var entrance = FacilityManualDoor(_bathhouse, "BathEntrance", "bathhouse/entrance", new(2.015f, 0, 2.13f), 1.10f, 2.10f, 180, -98);
        entrance.GeometryVersion = 2;
        entrance.LegacyAngleProjection = angle => Mathf.Pi - angle;
        entrance.Hinge.SetMeta("geometryRepair", "Facilities03: full sweep hit BabaiFirewoodShelter/Post; opening +0.18m Z, opposite hinge, same width and outward travel; old props angle maps pi-angle");
        // Facilities05: a hinge inside the partition made the first full-shape
        // sweep touch its right jamb. Mount on the wet face: the entire leaf
        // remains at Z <= .2725, 7.5 mm clear of the wall beginning at .28.
        // Width, closed/open angles and saved angle interpretation stay intact.
        var wetDoor = FacilityManualDoor(_bathhouse, "BathWetRoomDoor", "bathhouse/wet-door", new(0, 0, .24f), 1.10f, 2.0f, 90, 95);
        wetDoor.Hinge.SetMeta("geometryRepair", "Facilities05: BathPartitionRight first-sample contact; hinge Z .35 -> .24 on wet face; unchanged 90/185-degree saved angles, full leaf and 2mm sweep margin");
        entrance.Hinge.SetMeta("addressAccessPoint", true);
        BuildBanyaChanging(_bathhouse);
        BuildBanyaWashing(_bathhouse);
        DressMunchaDoors(entrance.Hinge, wetDoor.Hinge);

        var bucket = FacilityVessel(_bathhouse, "BathWaterBucket", new(-.82f, .30f, 1.91f), .23f, .42f, "969e98", true);
        _bathWater = bucket.GetNode<MeshInstance3D>("Water");
        FacilityRod(bucket, "BucketHandleLeft", new(-.23f, .11f, 0), new(-.15f, .35f, 0), .009f, "696f65");
        FacilityRod(bucket, "BucketHandleTop", new(-.15f, .35f, 0), new(.15f, .35f, 0), .009f, "696f65");
        FacilityRod(bucket, "BucketHandleRight", new(.15f, .35f, 0), new(.23f, .11f, 0), .009f, "696f65");
        FacilitySolid(_bathhouse, "BathWaterBucketRest", new(.57f, .085f, .52f), new(-.82f, .045f, 1.91f), "45372a", "wood");
        BuildBathReservoir(_bathhouse, bucket);
        BuildBathStove();
        BuildBathCondensation();
    }

    // Only the parcel moves rigidly. Sample the stairs and barrel from the
    // finished yard, then anchor sound and interaction rays in world space.
    private void SeatBathhouseInYard()
    {
        if (_bathhouse is null) return;
        FitMunchaApproach(_bathhouse);
        BathEntrySteps();
        BuildBanyaGutter(_bathhouse);
        BuildBathAtmosphere();
        // The old-banya atmosphere owner: steam, local haze, lamp flicker and
        // the three-voice sound bed. It exposes Initialize(Node3D world) and
        // Tick(delta, playerPosition, audible) so the presentation wiring can
        // be moved without touching the bath state owners.
        _bathSteamAtmosphere = new BathhouseSteamAtmosphere { Name = "BathhouseSteamAtmosphere" };
        _bathhouse.AddChild(_bathSteamAtmosphere);
        _bathSteamAtmosphere.Initialize(_bathhouse);

        _bathStoveTarget = BathLocalTarget("BathStoveUse", "stove", "Растопить печь сухим поленом", new(-1.37f, .57f, -.51f), new(.58f, .38f, .12f), FireBathStove);
        _bathWaterTarget = BathLocalTarget("BathSteamUse", "water", "Поддать воды на камни", new(-1.34f, 1.06f, -1.03f), new(.74f, .18f, .68f), PourBathWater);
        _bathVentTarget = BathLocalTarget("BathVentUse", "vent", "Открыть небольшую отдушину", new(-1.30f, 2.045f, -2.365f), new(.34f, .26f, .06f), ToggleBathVent);
        BathLocalTarget("BathBucketFillUse", "bucket", "Долить воды из бачка", new(-.82f, .49f, 1.91f), new(.50f, .27f, .49f), RefillBathWater);
        _bathLadleTarget = BathLocalTarget("BathWaterScoopUse", "scoop", "Зачерпнуть воды", new(1.56f, 1.22f, -1.83f), new(.54f, .34f, .55f), ScoopBathWater);
        FacilityTarget("BathCondensationRead", BathhouseObservationInteraction, "Рассмотреть запотевшее стекло", _bathhouse,
            new(.65f, 1.725f, -2.465f), new(.53f, .42f, .04f));
        FitMunchaActions(_bathhouse);
        BuildBathWoodRun();
        ApplyBathhouseState();
        EnsureFacilityTick();
    }

    private void BathEntrySteps()
    {
        if (_bathhouse is null) return;
        // Carry15 identified the old loose log at (-32.173938, 4.706752)
        // beneath the former straight run. Keep its terrain support and pickup
        // envelope intact: turn only the new lower flight along the clear yard
        // side. The building, door and state IDs do not move.
        const float centerX = 2.54f;
        const float landingNearZ = 1.18f;
        const float landingEndZ = 2.30f;
        var approach = _bathhouse.ToGlobal(new(centerX, 0, 3.90f));
        var rise = Math.Max(.12f, _bathhouse.GlobalPosition.Y - AgentBAct1HeightField.CollisionGround(approach.X, approach.Z));
        var count = Math.Max(1, Mathf.CeilToInt(rise / .17f));
        using var treads = new RoofWork();
        using var nailHeads = new RoofWork();
        void Tread(string name, Vector3 size, Vector3 at, float top)
        {
            var bottom = float.PositiveInfinity;
            foreach (var dx in new[] { -size.X * .5f, 0, size.X * .5f })
            foreach (var dz in new[] { -size.Z * .5f, 0, size.Z * .5f })
            {
                var world = _bathhouse.ToGlobal(at + new Vector3(dx, 0, dz));
                bottom = Math.Min(bottom, AgentBAct1HeightField.CollisionGround(world.X, world.Z) - _bathhouse.GlobalPosition.Y - .05f);
            }
            var height = Math.Max(.08f, top - bottom);
            var core = FacilitySolid(_bathhouse, name, new(size.X, height, size.Z), new(at.X, top - height * .5f, at.Z), "504135", "wood_furniture");
            // Keep each tread's one smooth collider. Recess the dark backing
            // under the arrised nosing and two nailed boards of the step.
            core.Scale = new(.979f, 1-.037f/height, .96f);
            core.Position -= Vector3.Up*.0185f;
            int boards = Mathf.Max(2,Mathf.RoundToInt(size.Z/.154f));
            float pitch=size.Z/boards;
            for (int i=0;i<boards;i++)
            {
                var c = new Vector3(at.X,top-.019f,at.Z-size.Z*.5f+(i+.5f)*pitch);
                var edge=Vector3.Right*(size.X*.5f-.002f);
                treads.Run(c-edge,c+edge,Vector3.Back*(pitch*.5f-.002f),Vector3.Up*.02f,
                    (-1,-1),(1,-1),(1,.68f),(.92f,1),(-.92f,1),(-1,.68f));
                foreach(float sign in new[]{-1f,1f})
                    nailHeads.Turn(c+Vector3.Right*((size.X*.5f-.083f)*sign),8,(.019f,.007f),(.0215f,.006f),(.022f,0));
            }
        }
        Tread("BathEntryLanding", new(1.12f, 0, landingEndZ - landingNearZ), new(centerX, 0, (landingNearZ + landingEndZ) * .5f), 0);
        // Facilities04: the fully opened leaf crosses the original narrow
        // landing. Give its free tip a supported outside route. Keep the old
        // landing's near edge by the loose log, and stop the new side below
        // the firewood shelter's eave instead of burying that existing object.
        // Carry20 identified the original buried axe, not a movable fixture:
        // its full local box ends at Z1.4927 and the surrounding snow mound at
        // most Z1.548. Trim only the surplus near edge of this new extension.
        // The previously walked centres, far edge and lower treads stay put.
        const float bypassNearZ = 1.57f;
        Tread("BathEntryLandingBypass", new(1.00f, 0, landingEndZ - bypassNearZ),
            new(3.60f, 0, (bypassNearZ + landingEndZ) * .5f), 0);
        for (var step = 1; step < count; step++)
            Tread("BathEntryTread" + step, new(2.12f, 0, .35f), new(3.04f, 0, landingEndZ + (step - .5f) * .32f), -rise * step / count);
        treads.Install(_bathhouse,"PorchPlanking","94765a","wood_furniture");
        nailHeads.Install(_bathhouse,"PorchNails","514942","metal").VisibilityRangeEnd=9;
        var first = _bathhouse.ToGlobal(new(centerX, 0, landingEndZ + (count - 1) * .32f + .55f));
        first.Y = AgentBAct1HeightField.CollisionGround(first.X, first.Z) + .04f;
        _bathhouse.SetMeta("entryApproach", first);
        _bathhouse.SetMeta("entryTurn", _bathhouse.ToGlobal(new(centerX, 0, 1.57f)));
        _bathhouse.SetMeta("entryClearDoor", _bathhouse.ToGlobal(new(centerX, 0, 2.95f)));
        _bathhouse.SetMeta("entryDoorBypass", new Vector3[]
        {
            _bathhouse.ToGlobal(new(3.70f, 0, 2.95f)),
            _bathhouse.ToGlobal(new(3.70f, 0, 1.84f)),
            _bathhouse.ToGlobal(new(3.14f, 0, 1.84f))
        });
        _bathhouse.SetMeta("entryThreshold", _bathhouse.ToGlobal(new(2.02f, 0, 1.40f)));
        _bathhouse.SetMeta("entryRepair", "Carry15: lower flight avoids the old loose log. Facilities04: same landing and route around the fully open leaf. Carry20: trim only new extension near edge Z1.43 -> 1.57, retaining X3.10..4.10/farZ2.30 and all walked centres; original axe and surrounding snow stay outside its complete solid. Old shelter, logs, wider lower treads and door geometry/version unchanged; native traversal required.");
    }

    private void BuildBathStove()
    {
        var bath = _bathhouse!;
        FacilitySolid(bath, "BathStoveHearth", new(1.22f, .025f, 1.32f), new(-1.33f, .013f, -1.09f), "827866", "stone");
        FacilitySolid(bath, "BathStoveRearHeatShield", new(.032f, 1.55f, 1.22f), new(-1.875f, .81f, -1.09f), "34312c", "metal");
        foreach (var x in new[] { -1.61f, -1.05f }) foreach (var z in new[] { -1.31f, -.85f })
            FacilitySolid(bath, $"BathStoveLeg{x}_{z}", new(.065f, .19f, .065f), new(x, .12f, z), "403f36", "metal");
        FacilitySolid(bath, "BathStoveFirebox", new(.71f, .63f, .66f), new(-1.33f, .525f, -1.09f), "494c44", "metal");
        FacilitySolid(bath, "BathStoneTray", new(.82f, .16f, .73f), new(-1.33f, .90f, -1.09f), "5e6057", "metal");
        BuildMunchaIronwork(bath);
        AddBathFireboxSoot(bath);
        FacilityRod(bath, "BathFireboxHandle", new(-1.05f, .47f, -.69f), new(-1.05f, .65f, -.69f), .024f, "4b4d41");
        AddVisualBox(bath, "BathAshPan", new(.42f, .11f, .075f), new(-1.33f, .29f, -.72f), "55594d", "metal");
        FacilityRod(bath, "BathChimney", new(-1.58f, .99f, -1.31f), new(-1.58f, 3.88f, -1.31f), .095f, "2e2c28");
        DiscoveryCylinder(bath, "BathChimneyWeatherCap", .16f, .12f, .05f, new(-1.58f, 3.93f, -1.31f), "666c65");
        FacilitySolid(bath, "BathStoveWoodGuard", new(.065f, .075f, 1.16f), new(-.71f, .73f, -1.09f), "6a4930", "wood_furniture");
        foreach (float z in new[] { -1.58f, -.61f })
            FacilitySolid(bath, "GuardUpright", new(.06f,.705f,.06f), new(-.71f,.3525f,z), "795036", "wood_furniture");
        for (var i = 0; i < 5; i++)
        {
            var a = new Vector3(-1.79f + (i % 3) * .17f, .12f + (i / 3) * .17f, .74f);
            BathFirewoodRod(bath, "BathDryFirewood" + i, a, a + new Vector3(0, 0, .55f), .075f, "987344");
        }
        FacilitySolid(bath, "BathWoodRackBottom", new(.64f, .065f, .67f), new(-1.54f, .037f, 1.03f), "3d3024", "wood");
        FacilitySolid(bath, "BathMatchShelf", new(.42f, .025f, .18f), new(-1.86f, 1.37f, .89f), "45372a", "wood");
        AddVisualBox(bath, "BathFamilyMatchbox", new(.075f, .016f, .052f), new(-1.80f, 1.3905f, .91f), "ccbd94", "paper");
        AddVisualBox(bath, "BathMatchboxStriker", new(.076f, .010f, .004f), new(-1.80f, 1.3905f, .938f), "66513a", "paper");
        FacilityLabel(bath, "BathMatchboxPrint", "СПИЧКИ", new(-1.80f, 1.393f, .941f), 0, .00026f);
        _bathPurchasedMatches = new Node3D { Name = "BathPurchasedMatchbox", Visible = false };
        bath.AddChild(_bathPurchasedMatches);
        _bathPurchasedMatches.SetMeta("presentationSource", "shop/used/matches");
        AddVisualBox(_bathPurchasedMatches, "Box", new(.075f, .016f, .052f), new(-1.80f, 1.3905f, .838f), "c7ae83", "paper");
        AddVisualBox(_bathPurchasedMatches, "Striker", new(.076f, .010f, .004f), new(-1.80f, 1.3905f, .866f), "66513a", "paper");
        FacilityLabel(_bathPurchasedMatches, "Print", "СПИЧКИ", new(-1.80f, 1.393f, .869f), 0, .00026f);
        _bathFireLight = new OmniLight3D { Name = "BathFireLight", Position = new(-1.33f, .64f, -.63f), LightColor = new Color("eea354"),
            LightEnergy = .18f, OmniRange = 1.45f, ShadowEnabled = false, Visible = false };
        bath.AddChild(_bathFireLight);
        _facilityLights.Add(_bathFireLight);
        _bathSteam = BathMist("BathSteam", new(-1.32f, 1.08f, -1.04f), 28, 2.6f, .21f, new Color(.81f, .82f, .75f, .18f));
        _bathSmoke = BathMist("BathChimneySmoke", new(-1.58f, 3.95f, -1.31f), 12, 4f, .32f, new Color(.44f, .45f, .43f, .22f));
    }

    private static void UseBathBasinEnamel(MeshInstance3D bowl)
    {
        const string texturePath = "res://assets/textures/realism_20260929/painted_steel_enamel_v1_basecolor.png";
        if (!ResourceLoader.Exists(texturePath)
            || ResourceLoader.Load<Texture2D>(texturePath) is not { } enamelTexture) return;

        // M03 reuses the registered ivory enamel only on this wash basin.
        // Keep the shared cache and other vessels untouched; chips need an
        // authored edge mask rather than the generic whole-surface wear.
        var enamel = (ShaderMaterial)PainterlyMaterialLibrary.ForColor("b1b8b0", "enamel").Duplicate();
        enamel.SetShaderParameter("albedo_texture", enamelTexture);
        enamel.SetShaderParameter("has_albedo_texture", true);
        enamel.SetShaderParameter("texture_scale", new Vector2(2f, 2f));
        enamel.SetShaderParameter("local_floor_texture", true);
        enamel.SetShaderParameter("has_wear_mask", false);
        enamel.SetShaderParameter("wear_bottom_gain", 0f);
        bowl.MaterialOverride = enamel;
        bowl.SetMeta("painterlyMaterial", "enamel/M03/registered-raster-reuse");
    }

    private static void UseLocalBathTimber(MeshInstance3D mesh)
    {
        // The bathhouse inherits its parcel yaw. Keep these four W10
        // receivers in original local coordinates: grain rises along Y on
        // vertical faces and follows Z on the floor. The .75m repeat and
        // existing response/tint stay on the duplicated material.
        if (mesh.MaterialOverride is not ShaderMaterial source) return;
        var timber = (ShaderMaterial)source.Duplicate();
        timber.SetShaderParameter("local_floor_texture", true);
        timber.SetShaderParameter("upright_texture", true);
        mesh.MaterialOverride = timber;
        mesh.SetMeta("painterlyMaterial", "wood_bath_light/W10/local");
    }

    private static void AddBathFireboxSoot(Node3D bath)
    {
        if (!ResourceLoader.Exists(BathFireboxSootTexturePath)
            || ResourceLoader.Load<Texture2D>(BathFireboxSootTexturePath) is not { } sootTexture) return;

        var material = new ShaderMaterial { Shader = new Shader { Code = BathFireboxSootShaderSource } };
        material.SetShaderParameter("soot_texture", sootTexture);
        material.SetShaderParameter("soot_quad_center_local", new Vector2(-1.49f, .65f));
        // BathStoveFirebox: centre (-1.33,.525), size (.71,.63), so x[-1.685,-.975], y[.21,.84].
        material.SetShaderParameter("body_front_rect_local", new Vector4(-1.685f, -.975f, .21f, .84f));
        // BathFireboxDoorFrame: centre (-1.33,.57), size (.50,.34), so x[-1.58,-1.08], y[.40,.74].
        material.SetShaderParameter("door_frame_rect_local", new Vector4(-1.58f, -1.08f, .40f, .74f));

        bath.AddChild(new MeshInstance3D
        {
            Name = "BathFireboxSoot",
            Mesh = new QuadMesh { Size = new Vector2(.36f, .28f) },
            Position = new Vector3(-1.49f, .65f, -.7595f),
            MaterialOverride = material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
    }

    private static MeshInstance3D BathFirewoodRod(Node3D parent, string name, Vector3 a, Vector3 b, float radius, string color)
    {
        var delta = b - a;
        var cylinder = new CylinderMesh
        {
            TopRadius = radius, BottomRadius = radius, Height = delta.Length(), RadialSegments = 20, Rings = 1
        };
        using var source = cylinder.SurfaceGetArrays(0);
        var vertices = source[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        var normals = source[(int)Mesh.ArrayType.Normal].AsVector3Array();
        var sourceUvs = source[(int)Mesh.ArrayType.TexUV].AsVector2Array();
        var indices = source[(int)Mesh.ArrayType.Index].AsInt32Array();
        if (indices.Length == 0) indices = Enumerable.Range(0, vertices.Length).ToArray();

        var side = new BathFirewoodSurface();
        var endGrain = new BathFirewoodSurface();
        var circumference = Mathf.Tau * radius;
        for (var triangle = 0; triangle < indices.Length; triangle += 3)
        {
            var i0 = indices[triangle];
            var i1 = indices[triangle + 1];
            var i2 = indices[triangle + 2];
            var faceNormal = (vertices[i1] - vertices[i0]).Cross(vertices[i2] - vertices[i0]).Normalized();
            var n0 = normals.Length == vertices.Length ? normals[i0] : faceNormal;
            var n1 = normals.Length == vertices.Length ? normals[i1] : faceNormal;
            var n2 = normals.Length == vertices.Length ? normals[i2] : faceNormal;
            var isEnd = Math.Abs((n0 + n1 + n2).Normalized().Y) > .9f;
            var surface = isEnd ? endGrain : side;
            foreach (var index in new[] { i0, i1, i2 })
            {
                var point = vertices[index];
                var normal = normals.Length == vertices.Length ? normals[index] : faceNormal;
                var uv = isEnd
                    ? new Vector2(.5f + point.X / (2f * radius), .5f + point.Z / (2f * radius))
                    : new Vector2((sourceUvs.Length == vertices.Length ? sourceUvs[index].X :
                        (Mathf.Atan2(point.Z, point.X) + Mathf.Pi) / Mathf.Tau) * circumference, point.Y);
                surface.Add(point, normal, uv);
            }
        }

        var mesh = new ArrayMesh();
        side.Commit(mesh, "SplitWoodSides", PainterlyMaterialLibrary.ForColor(color, "wood_split_uv", sheltered: true));
        endGrain.Commit(mesh, "CutWoodEnds", PainterlyMaterialLibrary.ForColor(color, "wood_cut", sheltered: true));
        var instance = new MeshInstance3D { Name = name, Position = (a + b) * .5f, Mesh = mesh };
        parent.AddChild(instance);
        instance.Quaternion = new Quaternion(Vector3.Up, delta.Normalized());
        return instance;
    }

    private sealed class BathFirewoodSurface
    {
        private readonly List<Vector3> _vertices = new();
        private readonly List<Vector3> _normals = new();
        private readonly List<Vector2> _uvs = new();

        internal void Add(Vector3 vertex, Vector3 normal, Vector2 uv)
        {
            _vertices.Add(vertex);
            _normals.Add(normal);
            _uvs.Add(uv);
        }

        internal void Commit(ArrayMesh mesh, string name, Material material)
        {
            var arrays = new global::Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = _vertices.ToArray();
            arrays[(int)Mesh.ArrayType.Normal] = _normals.ToArray();
            arrays[(int)Mesh.ArrayType.TexUV] = _uvs.ToArray();
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            var surface = mesh.GetSurfaceCount() - 1;
            mesh.SurfaceSetName(surface, name);
            mesh.SurfaceSetMaterial(surface, material);
        }
    }

    private void BuildBathCondensation()
    {
        var bath = _bathhouse!;
        _bathCondensation = new Node3D { Name = "BathCondensation", Visible = false };
        bath.AddChild(_bathCondensation);
        var glassFilm = AddVisualBox(_bathCondensation, "WindowMoisture", new(.50f, .38f, .003f), new(.65f, 1.725f, -2.477f), "c5d1cb", "glass");
        glassFilm.MaterialOverride = new StandardMaterial3D { Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoColor = new Color(.71f, .77f, .74f, .26f), Roughness = .32f, CullMode = BaseMaterial3D.CullModeEnum.Disabled };
        BuildMunchaDew(_bathCondensation);
        foreach (var x in new[] { -1.495f, -1.105f })
            AddVisualBox(bath, "BathVentFrameSide" + x, new(.04f, .35f, .035f), new(x, 2.045f, -2.383f), "594e3d", "wood");
        foreach (var y in new[] { 1.89f, 2.20f })
            AddVisualBox(bath, "BathVentFrameRail" + y, new(.43f, .04f, .035f), new(-1.30f, y, -2.383f), "594e3d", "wood");
        var slider = AddVisualBox(bath, "BathVentSlider", new(.34f, .26f, .025f), new(-1.30f, 2.045f, -2.355f), "9c825d", "wood");
        FacilityRod(slider, "BathVentFingerGrip", new(-.10f, -.025f, .025f), new(.10f, -.025f, .025f), .013f, "71654f");
        AddVisualBox(bath, "BathVentWeatherHood", new(.44f, .055f, .30f), new(-1.30f, 2.235f, -2.61f), "656e64", "metal");
    }

    private CpuParticles3D BathMist(string name, Vector3 at, int amount, float lifetime, float size, Color color)
    {
        var radial = new GradientTexture2D { Width = 32, Height = 32, Fill = GradientTexture2D.FillEnum.Radial,
            FillFrom = new Vector2(.5f, .5f), FillTo = new Vector2(.5f, 1), Gradient = new Gradient
            { Colors = [Colors.White, new Color(1, 1, 1, 0)], Offsets = [0, 1] } };
        var material = new StandardMaterial3D { AlbedoColor = color, AlbedoTexture = radial, VertexColorUseAsAlbedo = true,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha, BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled, Roughness = 1 };
        var scale = new Curve(); scale.AddPoint(new(0, .25f)); scale.AddPoint(new(1, 1.6f));
        var particles = new CpuParticles3D { Name = name, Position = at, Emitting = false, Amount = amount, Lifetime = lifetime,
            Mesh = new QuadMesh { Size = new(size, size), Material = material }, LocalCoords = true,
            Direction = Vector3.Up, Spread = 12, Gravity = new(0, .015f, 0), InitialVelocityMin = .22f, InitialVelocityMax = .32f,
            ScaleAmountMin = .8f, ScaleAmountMax = 1.1f, ScaleAmountCurve = scale,
            ColorRamp = new Gradient { Offsets = [0, .15f, .72f, 1], Colors = [new Color(1, 1, 1, 0), Colors.White, Colors.White, new Color(1, 1, 1, 0)] },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        _bathhouse!.AddChild(particles);
        return particles;
    }

    private InteractionTarget BathLocalTarget(string name, string key, string prompt, Vector3 at, Vector3 size, Func<Task> action)
    {
        var target = FacilityTarget(name, "urman.chapter1:local/bathhouse/" + key, prompt, _bathhouse!, at, size);
        // Keep the ray present across the save event. BathPlayerInside and
        // CommitFacilityProps own the transient re-entry guard.
        target.PresentationRepeatAvailable = () => FacilityExteriorActive;
        target.PresentationRepeat = () => _ = action();
        return target;
    }

    private bool BathPlayerInside()
    {
        if (_facilityBusy || _bathIgnitionPending || _runtimeBridge is null || GetTree().GetFirstNodeInGroup("player_controller") is not FirstPersonController player) return false;
        return FacilityInteriorAt(player.GlobalPosition) == "bathhouse";
    }

    internal bool CanIgniteBathStove() => BathStoveIgnitionAvailable(out _);

    internal bool CanUseBathhouseMatches() => CanIgniteBathStove()
        && _runtimeBridge?.HasPocketShopItem("matches") == true;

    private bool BathStoveIgnitionAvailable(out string reason)
    {
        reason = "Нужно подойти к топке в бане.";
        if (_facilityBusy || _bathhouse is null || _bathStoveTarget is null
            || _runtimeBridge?.SessionIdentity is null || !FacilityExteriorActive
            || _runtimeBridge.CapturePlayTimeBlocks() != RuntimeBridge.PlayTimeBlock.None
            || GetTree().GetFirstNodeInGroup("player_controller") is not FirstPersonController player
            || player.ModalOpen || player.VehicleControlled || player.IsClimbingLadder
            || FacilityInteriorAt(player.GlobalPosition) != "bathhouse" || _bathhouse.ToLocal(player.GlobalPosition).Z >= .30f)
            return false;
        if (GetTree().GetFirstNodeInGroup("carry_coordinator") is not CarryCoordinator { HeldItem: null, ActionInProgress: false })
        { reason = "Сначала поставьте предмет и освободите руки."; return false; }
        var camera = GetViewport().GetCamera3D();
        // The legacy village-main-road node owns live ray targets but is
        // intentionally hidden by ApplyActiveZone. The real stove is rendered
        // under the connected bathhouse, so visibility must follow that owner.
        if (camera is null || !_bathhouse.GetNode<MeshInstance3D>("BathStoveFirebox").IsVisibleInTree()
            || !_bathStoveTarget.IsAvailable()
            || camera.GlobalPosition.DistanceTo(_bathStoveTarget.GlobalPosition) > 2.7f) return false;
        var stoveExclude = new global::Godot.Collections.Array<Rid> { player.GetRid() };
        using var stoveExcludeOwner = (global::Godot.Collections.Array)stoveExclude;
        using var ray = PhysicsRayQueryParameters3D.Create(camera.GlobalPosition, _bathStoveTarget.GlobalPosition, 3,
            stoveExclude);
        ray.HitFromInside = true;
        using var stoveHit = GetWorld3D().DirectSpaceState.IntersectRay(ray);
        if (stoveHit.Count != 0) return false;
        // This is a live action precondition, independent of the cached visual
        // projection. The kernel repeats the resource checks when it commits.
        var props = _runtimeBridge.SelectWorldProps();
        if (FacilityNumber(props, BathStoveKey, "burnUntil") > _runtimeBridge.PlayTimeSeconds)
        { reason = "Полено ещё горит; добавлять дрова пока не нужно."; return false; }
        if (FacilityNumber(props, BathStoveKey, "logsRemaining", 5) < 1)
        {
            reason = FacilityNumber(props, BathStoveKey, "heatUntil") > _runtimeBridge.PlayTimeSeconds
                ? "Дров больше нет. Камни ещё горячие."
                : "Печь остыла. На полке не осталось сухих поленьев.";
            if (_bathRackTarget is not null && !YardMechanism.Flag(props, BathReserveKey, "stored"))
                reason = YardMechanism.Flag(props, BathReserveKey, "taken")
                    ? "Сначала сложи принесённые поленья на полку в предбаннике."
                    : "Полка пуста. Проверь запас у поленницы во дворе бабая.";
            return false;
        }
        reason = string.Empty;
        return true;
    }

    private void RecordBathIgnitionResult(string result)
    {
        if (_bathStoveTarget is { } target && IsInstanceValid(target)) target.SetMeta("lastIgnitionResult", result);
    }

    private async Task FireBathStove()
    {
        if (_bathStoveTarget is { } target && IsInstanceValid(target))
            target.SetMeta("lastIgnitionActionNumber", target.GetMeta("lastIgnitionActionNumber", 0).AsInt32() + 1);
        RecordBathIgnitionResult("received");
        if (_bathIgnitionPending || _runtimeBridge is not { } bridge
            || bridge.SessionIdentity is not { } session)
        { RecordBathIgnitionResult("pending-or-session-unavailable"); return; }
        var player = GetTree().GetFirstNodeInGroup("player_controller") as FirstPersonController;
        if (!BathStoveIgnitionAvailable(out var reason))
        {
            RecordBathIgnitionResult("physical-or-resource-refusal: " + reason);
            player?.NotifyTraversal(reason);
            return;
        }
        _bathIgnitionPending = true;
        try
        {
            bool? purchased = false;
            if (bridge.HasPocketShopItem("matches")) purchased = await BathIgnitionChoiceUi.ChooseFor(this, bridge);
            if (purchased is not { } usePurchased || !IsInsideTree() || !ReferenceEquals(session, bridge.SessionIdentity))
            { RecordBathIgnitionResult("cancelled-or-session-changed"); return; }
            // The modal is already closed; the runtime checks the fresh physical
            // predicate and commits fuel, heat and optional custody in one plan.
            if (!await bridge.FireBathStoveAsync(usePurchased)
                || !IsInsideTree() || !ReferenceEquals(session, bridge.SessionIdentity))
            { RecordBathIgnitionResult("runtime-refused-or-session-changed"); return; }
            RefreshFacilityState();
            RecordBathIgnitionResult(usePurchased ? "committed-purchased-matches" : "committed-family-matches");
            UiFoley.PlayWorld(this, _bathhouse!.ToGlobal(new(-1.33f, .57f, -.72f)), "wood_tap");
            // Reuse the bank stove_kindling.wav under the ordinary ignition
            // tap: the crackle starts where the wood actually caught.
            _bathSteamAtmosphere?.PlayStoveKindling();
            var next = _bathHasWater ? "Можно поддать воды на камни." : BathWaterHint;
            player?.NotifyTraversal(usePurchased
                ? $"Полено занялось. Купленный коробок на полке. {next}"
                : $"Полено занялось от спичек с полки. {next}");
        }
        catch (Exception error)
        {
            RecordBathIgnitionResult("exception: " + error.Message);
            GD.PushError("Bath ignition failed: " + error.Message);
            if (IsInsideTree() && ReferenceEquals(session, bridge.SessionIdentity)) player?.NotifyTraversal("Не удалось растопить печь. Можно попробовать ещё раз.");
        }
        finally { _bathIgnitionPending = false; }
    }

    private async Task PourBathWater()
    {
        if (!BathPlayerInside()) return;
        var now = _runtimeBridge!.PlayTimeSeconds;
        var water = FacilityNumber(_facilityProps, "bathhouse/water", "ladles", 8);
        var player = (FirstPersonController)GetTree().GetFirstNodeInGroup("player_controller");
        if (FacilityNumber(_facilityProps, BathStoveKey, "heatUntil") <= now) { player.NotifyTraversal("Камни холодные. Сначала нужно растопить печь."); return; }
        if (water < 1) { player.NotifyTraversal(BathWaterHint); return; }
        if (FacilityNumber(_facilityProps, BathSteamKey, "until") > now) { player.NotifyTraversal("Пар ещё держится. Одного ковша достаточно."); return; }
        if (await CommitFacilityProps(new JsonArray {
            new JsonObject { ["propId"] = "bathhouse/water", ["ladles"] = water - 1 },
            BathChange("ladle", false),
            new JsonObject { ["propId"] = BathSteamKey, ["until"] = now + (YardMechanism.Flag(_facilityProps, "bathhouse/vent", "open") ? 5 : 14), ["condensed"] = true } },
            "Вода зашипела на камнях. Стекло покрылось мелкими каплями; рядом отозвалась деревянная обшивка.",
            _bathhouse!.ToGlobal(new(-1.33f, 1.03f, -1.09f)), "hollow_board"))
        {
            PlayBathSteam();
            _bathSpirit?.Disturb("steam");
        }
    }

    private async Task ScoopBathWater()
    {
        if (!BathPlayerInside()) return;
        var full = BathFlag("ladle");
        if (!full && FacilityNumber(_facilityProps,"bathhouse/water","ladles",8) < 1)
        {
            BathHint(BathWaterHint);
            return;
        }
        // Reserve a scoop visually. A unit leaves the shared supply only
        // on actual use, in the same commit as the resulting steam or wash.
        if (await SetBathFlag("ladle", !full, full ? "Вода снова в кадке." : "Полный ковш. На камни или на полок?", new(1.56f,1.22f,-1.83f)))
            _bathSteamAtmosphere?.PlayWaterScoop();
    }

    private async Task RefillBathWater()
    {
        if (!BathPlayerInside()) return;
        var water = FacilityNumber(_facilityProps, "bathhouse/water", "ladles", 8);
        if (water >= 8) { BathHint("Кадка уже полна."); return; }
        var tank = FacilityNumber(_facilityProps, "bathhouse/water", "tankLadles", 40);
        var fill = Math.Min(8 - water, tank);
        if (fill <= 0) { BathHint(water >= 1 ? "Бачок пуст. В кадке ещё есть вода." : BathWaterHint); return; }
        if (await CommitFacilityProps(new JsonArray { new JsonObject { ["propId"] = "bathhouse/water", ["ladles"] = water + fill, ["tankLadles"] = tank - fill } },
            water + fill >= 8 ? "Кадка снова полна." : "Последняя вода из бачка перелита в кадку.", _bathhouse!.ToGlobal(new(-.82f, .49f, 1.91f)), "metal_rattle"))
        {
            _bathSteamAtmosphere?.PlayWaterScoop();
            _fillTime = .6f + .11f * (float)fill;
        }
    }

    private async Task ToggleBathVent()
    {
        if (!BathPlayerInside()) return;
        var open = YardMechanism.Flag(_facilityProps, "bathhouse/vent", "open");
        await CommitFacilityProps(new JsonArray {
            new JsonObject { ["propId"] = "bathhouse/vent", ["open"] = !open },
            new JsonObject { ["propId"] = BathSteamKey, ["until"] = 0, ["condensed"] = open && YardMechanism.Flag(_facilityProps, BathSteamKey, "condensed") } },
            open ? "Отдушина закрыта." : "Отдушина открыта. Пар рассеивается, капли на стекле высыхают.",
            _bathhouse!.ToGlobal(new(-1.30f, 2.045f, -2.36f)), "wood_tap");
    }

    // A single optional pair of dry logs under the yard shelter. The loose
    // carry-log and the spinner above the pile keep their own interactions.
    private const string BathReserveKey = "bathhouse/yard-reserve";
    private InteractionTarget? _bathPileTarget, _bathRackTarget;
    private Node3D? _bathBundle;
    private bool _carryingBathReserve;
    private float _bathLift;
    private object? _bathReserveSession;
    private bool _bathResumeHint, _bathRackHint;
    private float _bathHintDelay;

    private void GuideBathDelivery(FirstPersonController player, float delta)
    {
        if ((!_bathResumeHint && !_bathRackHint) || delta <= 0f || _bathhouse is null
            || !FacilityExteriorActive || player.ModalOpen || player.VehicleControlled
            || player.InIntro || player.SessionTransitionActive || player.IsClimbingLadder
            || player.HasPhotoBookGrip || _facilityBusy || _bathIgnitionPending
            || _carryCoordinator is not { HeldItem: null, ActionInProgress: false }) return;

        // Let the pickup or load notice finish first. Only count playable time.
        _bathHintDelay -= delta;
        if (_bathHintDelay > 0f) return;
        var local = _bathhouse.ToLocal(player.GlobalPosition);
        if (!_bathResumeHint && (local.Z <= .30f || local.LengthSquared() > 16f)) return;
        var indoors = FacilityInteriorAt(player.GlobalPosition) == "bathhouse";
        if (!_bathResumeHint && !indoors) return;
        if (_runtimeBridge?.CapturePlayTimeBlocks() != RuntimeBridge.PlayTimeBlock.None) return;

        _bathResumeHint = false;
        if (indoors && local.Z > .30f)
        {
            _bathRackHint = false;
            player.NotifyTraversal("Полка для дров внизу, напротив входа.");
        }
        else
        {
            player.NotifyTraversal(indoors ? "Отнеси поленья в предбанник." : "Два полена с собой. Отнеси их в баню.");
            _bathHintDelay = 2.5f;
        }
    }

    private void ShowBathReserve(FirstPersonController? player, float delta)
    {
        if (!_carryingBathReserve || !FacilityExteriorActive || player is null
            || player.VehicleControlled || player.ModalOpen || player.SessionTransitionActive
            || player.IsClimbingLadder || player.HasPhotoBookGrip || _carryCoordinator?.HeldItem is not null
            || GetViewport().GetCamera3D() is not { } camera || !player.IsAncestorOf(camera))
        {
            if (_bathBundle is { Visible: true }) _bathBundle.Visible = false;
            return;
        }

        var forward = -camera.GlobalBasis.Z;
        forward.Y = 0;
        forward = forward.Normalized();
        if (!player.TryGetCarryGrip(forward, out var grip))
        {
            if (_bathBundle is not null) _bathBundle.Visible = false;
            return;
        }
        if (_bathBundle is null)
        {
            // Share the actual split-wood and end-grain surfaces of the rack.
            // No new body, carry item, interaction ray or saved transform.
            _bathBundle = new Node3D { Name = "BathReserveInArms", Visible = false };
            AddChild(_bathBundle);
            const float radius = .075f;
            const float spacing = 2f * radius - .001f;
            for (var i = 0; i < 2; i++)
            {
                var source = _bathhouse!.GetNode<MeshInstance3D>("BathDryFirewood" + i);
                _bathBundle.AddChild(new MeshInstance3D {
                    Name = "SplitLog" + i, Mesh = source.Mesh,
                    Position = new Vector3(i == 0 ? -.018f : .012f, (i - .5f) * spacing, 0),
                    Basis = new Basis(Vector3.Down, Vector3.Right, Vector3.Back).Rotated(Vector3.Right, i * 1.7f),
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
                });
            }
            PhotoBookHands.AddFirewoodGrip(_bathBundle, radius, -spacing * .5f);
        }
        // Keep the centre of the screen free when looking down at the shelf.
        // Pitch follows the coat, not the camera looking up or down.
        var right = forward.Cross(Vector3.Up);
        _bathLift = player.ReducedMotion ? 1f : Mathf.MoveToward(_bathLift, 1f, delta / .36f);
        var reach = 1f - Mathf.SmoothStep(0f, 1f, _bathLift);
        var at = grip.CoatFront + forward * (.095f + .06f * reach)
            - right * .034f - Vector3.Up * (.17f + .19f * reach);
        var frame = new Basis(right, Vector3.Up, -forward);
        _bathBundle.GlobalTransform = new Transform3D(frame.Rotated(forward, .055f + .08f * reach), at);
        if (!_bathBundle.Visible) _bathBundle.Visible = true;
    }

    private void BuildBathWoodRun()
    {
        if (_yardSpinner is not { } spinner || spinner.GetParent() is not Node3D pile) return;
        // The spinner's own interaction extends .425 m below its origin.
        // Leave a gap between the two aim volumes even on a low stack.
        var top = spinner.Position.Y;
        _bathPileTarget = FacilityTarget("BathReservePickup", "urman.chapter1:local/bathhouse/reserve",
            "Взять два сухих полена для бани", pile, new(0, top - .62f, 0), new(1.05f, .30f, 1.05f));
        _bathPileTarget.PresentationRepeatAvailable = () => FacilityExteriorActive;
        _bathPileTarget.PresentationRepeat = () => _ = MoveBathReserve(false);
        _bathRackTarget = BathLocalTarget("BathReserveRack", "rack", "Проверить запас дров",
            new(-1.62f, .23f, 1.015f), new(.54f, .39f, .58f), () => MoveBathReserve(true));
    }

    private static bool BathPileCleared(System.Text.Json.JsonElement props) =>
        props.ValueKind == System.Text.Json.JsonValueKind.Object
        && props.TryGetProperty("tool/shovel/woodpile", out var pile)
        && pile.ValueKind == System.Text.Json.JsonValueKind.Object
        && pile.TryGetProperty("visible", out var snow) && snow.ValueKind == System.Text.Json.JsonValueKind.False;

    private async Task MoveBathReserve(bool atRack)
    {
        var target = atRack ? _bathRackTarget : _bathPileTarget;
        if (target is null || !target.IsAvailable() || _facilityBusy || _bathIgnitionPending
            || !FacilityExteriorActive || _runtimeBridge?.SessionIdentity is null
            || GetTree().GetFirstNodeInGroup("player_controller") is not FirstPersonController player
            || player.ModalOpen || player.VehicleControlled || player.IsClimbingLadder
            || player.GlobalPosition.DistanceSquaredTo(target.GlobalPosition) > 9f
            || (atRack ? !BathPlayerInside() : FacilityInteriorAt(player.GlobalPosition) != "")) return;
        var props = _runtimeBridge.SelectWorldProps();
        var logs = FacilityNumber(props, BathStoveKey, "logsRemaining", 5);
        if (logs is < 0 or > 3 || logs != Math.Floor(logs) || YardMechanism.Flag(props, BathReserveKey, "stored")) return;
        var taken = YardMechanism.Flag(props, BathReserveKey, "taken");
        if (atRack && !taken)
        {
            BathHint(BathPileCleared(props) ? "Под навесом у поленницы остались два сухих полена."
                : "У поленницы во дворе намело снег. Расчисти его лопатой, чтобы добраться до сухих дров.");
            return;
        }
        if (taken != atRack || (!atRack && !BathPileCleared(props))) return;
        if (_carryCoordinator is not { HeldItem: null, ActionInProgress: false })
        { BathHint("Сначала освободи руки."); return; }
        var changes = new JsonArray(new JsonObject {
            ["propId"] = BathReserveKey, ["taken"] = !atRack, ["stored"] = atRack });
        if (atRack) changes.Add(new JsonObject { ["propId"] = BathStoveKey, ["logsRemaining"] = logs + 2 });
        await CommitFacilityProps(changes, atRack ? "На полке ещё два сухих полена."
            : "Отнеси оба полена в предбанник.", target.GlobalPosition, "wood_tap");
    }

    private void ApplyBathhouseState()
    {
        if (_bathhouse is null || _bathLadleTarget is null) return;
        if (_bathCondensation is not null) _bathCondensation.Visible = YardMechanism.Flag(_facilityProps, BathSteamKey, "condensed");
        ProjectMunchaDetails();
        _bathHasWater = FacilityNumber(_facilityProps, "bathhouse/water", "ladles", 8) >= 1;
        if (_bathWater is not null) _bathWater.Visible = _bathHasWater;
        if (_bathPurchasedMatches is not null) _bathPurchasedMatches.Visible = YardMechanism.Flag(_facilityProps, "shop/used/matches", "used");
        var logs = (int)Math.Clamp(FacilityNumber(_facilityProps, BathStoveKey, "logsRemaining", 5), 0, 5);
        _bathHasFuel = logs > 0;
        if (_bathPileTarget is not null && _bathRackTarget is not null)
        {
            var available = logs <= 3 && !YardMechanism.Flag(_facilityProps, BathReserveKey, "stored");
            var taken = YardMechanism.Flag(_facilityProps, BathReserveKey, "taken");
            // Resume an existing delivery in its settled pose after loading.
            var resumed = !ReferenceEquals(_bathReserveSession, _facilitySession);
            if (resumed || !_carryingBathReserve)
            {
                _bathLift = resumed ? 1f : 0f;
                _bathResumeHint = resumed && taken && available;
                _bathRackHint = taken && available;
                _bathHintDelay = 2.5f;
            }
            _bathReserveSession = _facilitySession;
            _carryingBathReserve = taken && available;
            if (!_carryingBathReserve && _bathBundle is not null) _bathBundle.Visible = false;
            _bathPileTarget.SetPresentationEnabled(available && !taken && BathPileCleared(_facilityProps));
            _bathRackTarget.SetPresentationEnabled(available);
            _bathRackTarget.Prompt = taken ? "Сложить два полена на полку" : "Проверить запас дров";
        }
        for (var i = 0; i < 5; i++) _bathhouse.GetNode<Node3D>("BathDryFirewood" + i).Visible = i < logs;
        var vent = _bathhouse.GetNodeOrNull<Node3D>("BathVentSlider");
        if (vent is not null) vent.Position = new(YardMechanism.Flag(_facilityProps, "bathhouse/vent", "open") ? -.93f : -1.30f, 2.045f, -2.355f);
    }

    private bool _bathHasWater = true, _bathHasFuel = true;

    private void TickBathhouse(bool paused)
    {
        if (_bathhouse is null || _facilityBridge is null) return;
        var now = _facilityBridge.PlayTimeSeconds;
        var burn = FacilityNumber(_facilityProps, BathStoveKey, "burnUntil") > now;
        var hot = FacilityNumber(_facilityProps, BathStoveKey, "heatUntil") > now;
        var steam = FacilityNumber(_facilityProps, BathSteamKey, "until") > now;
        if (_bathEmbers is not null) _bathEmbers.Visible = hot;
        if (_bathFireLight is not null)
        {
            _bathFireLight.Visible = burn && FacilityExteriorActive;
            // W4/P4: .17f is this light's steady authored energy (it is built at
            // .18f but never rendered before this line runs; the only other
            // writer is the constructor). Re-pushing that same float every tick
            // cannot change the frame, so only a real difference is written.
            if (_bathFireLight.LightEnergy != .17f) _bathFireLight.LightEnergy = .17f;
        }
        if (_bathSteam is not null) { _bathSteam.Emitting = steam && FacilityExteriorActive && !paused; _bathSteam.Visible = FacilityExteriorActive; _bathSteam.SpeedScale = paused ? 0 : 1; }
        if (_bathSmoke is not null) { _bathSmoke.Emitting = burn && FacilityExteriorActive && !paused; _bathSmoke.Visible = FacilityExteriorActive; _bathSmoke.SpeedScale = paused ? 0 : 1; }
        TickBathAtmosphere(burn, paused ? 0 : GetPhysicsProcessDeltaTime());
        var bathPlayer = GetTree().GetFirstNodeInGroup("player_controller") as FirstPersonController;
        if (_carryingBathReserve || _bathBundle is { Visible: true })
        {
            ShowBathReserve(bathPlayer, paused ? 0f : (float)GetPhysicsProcessDeltaTime());
            if (_carryingBathReserve && !paused && bathPlayer is not null)
                GuideBathDelivery(bathPlayer, (float)GetPhysicsProcessDeltaTime());
        }
        if (_bathSteamAtmosphere is not null)
        {
            _bathSteamAtmosphere.Steamy = steam;
            _bathSteamAtmosphere.FireBurning = burn;
            _bathSteamAtmosphere.Tick(GetPhysicsProcessDeltaTime(),
                bathPlayer?.GlobalPosition ?? _bathhouse.GlobalPosition,
                FacilityExteriorActive && !paused && bathPlayer is not null);
        }
        if (_bathStoveTarget is not null) _bathStoveTarget.Prompt = burn ? "Проверить топку"
            : !_bathHasFuel ? "Дров нет — проверить жар" : "Растопить печь сухим поленом";
        if (_bathWaterTarget is not null) _bathWaterTarget.Prompt = !hot ? "Камни холодные — проверить печь"
            : !_bathHasWater ? "Проверить запас воды" : steam ? "Пар ещё держится"
            : BathFlag("ladle") ? "Поддать воды на камни" : "Зачерпнуть и поддать пару";
        if (_bathVentTarget is not null) _bathVentTarget.Prompt = YardMechanism.Flag(_facilityProps, "bathhouse/vent", "open") ? "Закрыть отдушину" : "Открыть небольшую отдушину";
        // Мунча иясе: presentation-only manifestation. The public
        // Initialize/Tick contract stays open for the owner to re-wire; the
        // spirit's own real-time step guard makes a second caller harmless.
        if (_bathSpirit is not null && bathPlayer is not null)
        {
            _bathSpirit.Tick(paused ? 0 : GetPhysicsProcessDeltaTime(),
                bathPlayer.GlobalPosition, FacilityExteriorActive && !paused);
        }
    }

    private void PlayBathSteam()
    {
        if (DisplayServer.GetName() == "headless" || _bathhouse is null) return;
        _bathSteamSound ??= CreateBathSteamSound();
        AudioSettingsService.EnsureBuses();
        var player = new WorldFoleyPlayer { Name = "BathWaterOnStones", Stream = _bathSteamSound, Bus = AudioSettingsService.SfxBus,
            VolumeDb = -18, UnitSize = 1.2f, MaxDistance = 7 };
        player.SetMeta("audioProvenance", "original deterministic noise synthesis in Act1ConnectedWorld.Bathhouse.cs; no source recording or voice");
        player.AddToGroup("world_foley");
        AddChild(player); player.GlobalPosition = _bathhouse.ToGlobal(new(-1.33f, 1.03f, -1.09f));
        player.Finished += () => player.QueueFree();
        player.RequestPlay(GetTree().GetFirstNodeInGroup("pause_menu") is PauseMenuUi { IsOpen: true });
    }

    private static AudioStreamWav CreateBathSteamSound()
    {
        const int rate = 22050;
        var frames = rate * 2;
        var bytes = new byte[frames * 2];
        var random = new Random(4129);
        double low = 0;
        for (var i = 0; i < frames; i++)
        {
            var t = (double)i / rate;
            var noise = random.NextDouble() * 2 - 1;
            low += .13 * (noise - low);
            var envelope = Math.Min(1, t / .035) * Math.Exp(-t * 1.7) * Math.Min(1, (2 - t) / .15);
            var value = (short)(Math.Clamp((noise - low * .65) * envelope * .40, -1, 1) * short.MaxValue);
            bytes[i * 2] = (byte)(value & 255); bytes[i * 2 + 1] = (byte)((value >> 8) & 255);
        }
        return new AudioStreamWav { Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = rate, Stereo = false, Data = bytes };
    }
}
