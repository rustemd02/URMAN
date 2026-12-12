using System;
using System.Collections.Generic;
using Godot;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    internal MilashMarket? Market { get; private set; }

    private IEnumerable<Action> BuildMilashMarketJobs()
    {
        var core = GetNode<Node3D>("Act1CoreWorldGreybox");
        // Old reverse-arrival art crosses the public lot diagonally. These
        // decorative rails never belonged to an addressable garden or quest.
        foreach (var old in core.FindChildren("ArrivalReverse*", "", true, false))
            if (old.Name.ToString() is "ArrivalReverseShedEast" ||
                old.Name.ToString().StartsWith("ArrivalReverseFenceEast", StringComparison.Ordinal))
                HidePresentationNode(old);
        var market = new MilashMarket
        {
            Name = "WestReturnMidFacade",
            Position = new(10.325f, 0, 38.525f),
            RotationDegrees = new(0, -90, 0)
        };
        core.AddChild(market);
        Market = market;
        market.SetMeta("publicBuilding", "shop");

        // The household relocation and the mosque have finished changing the field.
        // Use the published collision triangles in the market's zero-height frame.
        var contact = core.GetNode<CollisionShape3D>("AgentBExteriorWorld/AgentB_TerrainCollision/AgentB_TerrainFaces");
        var toLot = market.GlobalTransform.AffineInverse() * contact.GlobalTransform;
        var faces = ((ConcavePolygonShape3D)contact.Shape).GetFaces();
        for (int i = 0; i < faces.Length; i++) faces[i] = toLot * faces[i];
        const float frontage = 4.65f, width = 2.35f, run = 2.45f;
        const float toe = frontage + run, outside = toe + .55f;
        var site = MosqueTerrainBounds(faces, new(-4.35f, 0, -4.65f), new(4.35f, 0, frontage));
        var edge = MosqueTerrainBounds(faces, new(-width * .5f, 0, toe - .04f), new(width * .5f, 0, toe + .04f));
        float level = Mathf.Max(site.Maximum, edge.Maximum) + .075f;
        float ground = MosqueTerrainHeight(faces, 0, outside);
        market.Position += Vector3.Up * level;
        foreach (var job in market.BuildJobs()) yield return job;
        market.VillageBench(MosqueTerrainHeight(faces,-1.96f,5.08f)-level);
        market.VillagePlanter(MosqueTerrainHeight(faces,2.28f,5.38f)-level);
        market.Outside = market.ToGlobal(new(0, ground - level + .035f, outside));
        market.SetMeta("entryApproach", market.Outside);
        BuildMilashRamp(market, frontage, width, run, level - edge.Minimum + .012f);

        SquareWeatherShelter(market, new(0, 1.625f, 0), new(4.28f, 1.625f, 4.57f));
        SquareWeatherShelter(market, new(0, 1.22f, 5.25f), new(2.84f, 1.22f, .63f));
        yield return () => SuppressSquareFoliage(market, 4.35f, 4.65f, toe);
        ClipSnowInside(market, new(0, 1.55f, 0), new(4.35f, 1.70f, 4.65f));
        ClipSnowInside(market, new(0, 0, frontage + run * .5f), new(width * .5f, .75f, run * .5f));
        RegisterAddressedBuilding(new(market, "act1/holding/WestReturnMidFacade", "BLD-H020",
            "PAR-H020", "ADR-H020", "tukay", "14", "URM-Q01-P0119", market.Outside,
            market.ToGlobal(new(3.45f, 1.69f, 4.676f)), market.GlobalBasis.Z.Normalized(), "shop",
            SignSurfaceName: "FrontAddressPier"));

        RegisterPublicUse("shop", market.Counter, market);
        RegisterPublicUse("shop", market.Payment, market);
        BuildMilashShopkeeper(market);
        var terminal = market.BuildAccountDisplay();
        var account = FacilityTarget("shop_account_book_Use", "urman.chapter1:interaction/shop-account-book",
            "Посмотреть счёт Мансура", terminal, new(0,0,.045f), new(.292f,.204f,.06f));
        account.DocumentId = "urman.chapter1:document/shop-account-book";
        RegisterPublicUse("shop", account, terminal);
    }

    private static void BuildMilashRamp(Node3D market, float start, float width, float run, float drop)
    {
        // The top face meets y=0 exactly at the sill. The bottom edge extends
        // just below the lowest part of the verge, avoiding a lip across the path.
        const float thickness = .16f;
        var angle = Mathf.Atan2(drop, run);
        var length = Mathf.Sqrt(run * run + drop * drop);
        var basis = new Basis(Vector3.Right, angle);
        var centre = new Vector3(0, -drop * .5f, start + run * .5f) - basis.Y * (thickness * .5f);
        var ramp = new StaticBody3D { Name = "MarketRamp", CollisionLayer = 2, CollisionMask = 0,
            Transform = new Transform3D(basis, centre) };
        ramp.SetMeta("footstepSurface", "interior_floor");
        market.AddChild(ramp);
        SBox(ramp, ramp, "EntrySlab", new(width, thickness, length), Vector3.Zero,
            RuralPropMaterials.Surface("concrete", "b3ab98"));
        var stripe = RuralPropMaterials.Surface("rubber", "46473c");
        foreach (var side in new[] { -1, 1 })
            SBox(ramp, null, "Inset" + side, new(.052f, .003f, length - .08f),
                new(side * (width * .5f - .09f), thickness * .5f, 0), stripe, shadow: false);
    }

    private void BuildMilashShopkeeper(Node3D market)
    {
        var anchor = new Vector3(3.28f, 0, 3.98f);
        var seller = GeneratedCharacterKitDressing.Attach(market, "razilya", "Naila", anchor, sheltered: true);
        seller.Name = "Npc_razilya";
        seller.RotationDegrees = new(0, 180, 0);
        GeneratedCharacterKitDressing.GroundSolesOnAnchor(seller);
        var actor = new StaticBody3D { Name = "RazilyaContact", Position = anchor + Vector3.Up * .82f,
            CollisionLayer = 2, CollisionMask = 0 };
        actor.AddChild(new CollisionShape3D { Shape = new CapsuleShape3D { Radius = .24f, Height = 1.64f } });
        market.AddChild(actor);
        _facilityBodies.Add(actor);
        var greeting = FacilityTarget("VillageShopGreeting", "urman.chapter1:interaction/village-shop-greeting",
            "Поговорить с Разилей", market, anchor + new Vector3(0, 1.32f, -.16f), new(.62f, .62f, .39f));
        greeting.DialogueId = "urman.chapter1:dialogue/village_shop";
        RegisterPublicUse("shop", greeting, actor);
    }
}
