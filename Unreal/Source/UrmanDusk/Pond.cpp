#include "DuskWorld.h"
#include "Components/PointLightComponent.h"
#include "Components/StaticMeshComponent.h"
#include "Engine/StaticMesh.h"

namespace DuskPond
{
    const FVector Entry(4348, 306, -35);
    constexpr int32 Segments = 24;
    constexpr int32 Rings = 3;
    constexpr int32 DropCount = 34;
    constexpr float Impact = 0.54f;

    // The basic shapes have a diameter of one metre.
    void Pose(UStaticMeshComponent* Part, FVector Center, FVector Size, FRotator Rotation)
    {
        Part->SetWorldTransform(FTransform(Rotation, Center, Size * .01));
        if (!Part->IsVisible()) Part->SetVisibility(true);
    }
}

void ADuskWorld::BuildPond()
{
    using namespace DuskPond;
    FRandomStream Stream(71263);
    UStaticMesh* Sphere = LoadObject<UStaticMesh>(nullptr, TEXT("/Engine/BasicShapes/Sphere.Sphere"));
    UStaticMesh* Cylinder = LoadObject<UStaticMesh>(nullptr, TEXT("/Engine/BasicShapes/Cylinder.Cylinder"));
    const FColor Iron(65, 60, 53);
    const FColor Cut(145, 118, 86);
    // One uninterrupted collision deck. Thin plank gaps, nail heads and
    // uneven board ends never catch the walking capsule.
    Box({3800,0,-6}, {1200,228,11}, FColor(55,43,35));
    for (int32 Side : {-1,1})
        Box({3800, Side*87., -21}, {1195,16,20}, FColor(78,56,41), FRotator::ZeroRotator, false);
    for (int32 I=0; I<60; ++I)
    {
        const double X = 3210 + 20*I;
        const int32 V = Stream.RandRange(-12,10);
        Box({X,Stream.FRandRange(-1,1),-2.2}, {19.45,Stream.FRandRange(232,237),4.8},
            FColor(122+V,96+V,73+V), FRotator::ZeroRotator, false);
        for (int32 Side : {-1,1})
            Box({X,Side*87.,.24}, {1.12,1.12,.24}, Iron, FRotator::ZeroRotator, false);
    }
    for (int32 I=0; I<=6; ++I)
    {
        const double X = 3210 + I*196.;
        Box({X,0,-38}, {20,249,16}, FColor(67,50,37), FRotator::ZeroRotator, false);
        for (int32 Side : {-1,1})
        {
            const double Y = Side*118.;
            const double Top = Stream.FRandRange(29,52);
            // Square timber piles, end grain and dark iron straps.
            Box({X,Y,(Top-226)*.5}, {15,15,Top+226}, FColor(92,72,54));
            Box({X,Y,Top}, {15.2,15.2,.6}, Cut, FRotator::ZeroRotator, false);
            Box({X,Y,Top-7}, {15.8,15.8,4}, Iron, FRotator::ZeroRotator, false);
            Box({X,Y,-33}, {15.6,15.6,15}, FColor(51,47,37), FRotator::ZeroRotator, false);
        }
    }

    // Leave the central view down the jetty and the silhouette's landing clear.
    for (int32 Side : {-1,1})
    {
        for (int32 Patch=0; Patch<5; ++Patch)
        {
            const FVector Base(Stream.FRandRange(3260,3530), Side*(320.+Patch*148.), -44);
            for (int32 Stem=0; Stem<13; ++Stem)
            {
                const FVector Root = Base + FVector(Stream.FRandRange(-60,60),Stream.FRandRange(-92,92),0);
                const FVector Line(Stream.FRandRange(-22,22),Stream.FRandRange(-15,15),Stream.FRandRange(59,139));
                const FRotator Axis = FRotationMatrix::MakeFromZ(Line).Rotator();
                Box(Root+Line*.5,{1.45,1.25,Line.Size()},FColor(91,99,51),Axis,false);
                if (Stem%3 == 0)
                {
                    auto* Head = Box(Root+Line,{3.4,3.4,19},FColor(85,51,33),Axis,false);
                    if (Cylinder) Head->SetStaticMesh(Cylinder);
                }
                const FVector Leaf(Line.X*1.8,Line.Y*2.,Line.Z*.63);
                Box(Root+Leaf*.5,{.64,3.8,Leaf.Size()},FColor(71,86,52),
                    FRotationMatrix::MakeFromZ(Leaf).Rotator(),false);
            }
        }
    }

    CombAt = FVector(4120,42,.86);
    const FRotator Turn(0,15,0);
    const FColor Gold(227,164,76);
    auto CombPart = [&](FVector P, FVector Size, FColor Tint)
    {
        CombParts.Add(Box(CombAt + Turn.RotateVector(P),Size,Tint,Turn,false));
    };
    CombPart({-2.75,0,0},{1.91,24,.82},Gold);
    CombPart({-2.75,0,.43},{.79,23.5,.1},FColor(135,81,35));
    for (int32 I=-24; I<=24; ++I)
    {
        const double Y = I*.47;
        const double Length = 5.85-.009*Y*Y;
        CombPart({-2.+Length*.5,Y,-.07},{Length,.26,.41},Gold);
    }
    for (int32 I=-5; I<=5; ++I)
    {
        auto* Inlay = Glow(CombAt+Turn.RotateVector(FVector(-2.75,2.*I,.54)),
            FVector(.46,.46,.12),FColor(255,214,124),1.75f);
        Inlay->SetWorldRotation(FRotator(0,60,0));
        CombParts.Add(Inlay);
    }
    Lamp(CombAt+FVector(30,-36,125),FColor(255,209,139),115.f,230.f);

    // Allocate before the first glimpse. No object creation on impact.
    auto Dynamic = [&](FColor Tint, bool Rounded)
    {
        auto* Part = Box(Entry,{1,1,1},Tint,FRotator::ZeroRotator,false);
        Part->SetMobility(EComponentMobility::Movable);
        if (Rounded && Sphere) Part->SetStaticMesh(Sphere);
        Part->SetCastShadow(false);
        Part->SetVisibility(false);
        return Part;
    };
    for (int32 I=0; I<3; ++I)
        PondShadow.Add(Dynamic(FColor(7,13,16),true));
    for (int32 I=0; I<DropCount; ++I)
        PondSpray.Add(Dynamic(FColor(178,208,218),true));
    for (int32 I=0; I<Rings*Segments; ++I)
        PondRipples.Add(Dynamic(FColor(117,151,165),false));
    PondHalo = Lamp(Entry+FVector(171,16,112),FColor(143,194,212),235.f,475.f);
    PondHalo->SetMobility(EComponentMobility::Movable);
}

void ADuskWorld::TickPond(float Dt, FVector Eye, FVector Aim)
{
    using namespace DuskPond;
    if (PondPhase >= 3 || !PondHalo) return;
    if (PondPhase < 2)
    {
        const FVector ToTarget = (Entry+FVector(0,0,68)-Eye).GetSafeNormal();
        const bool Watching = FVector::DotProduct(Aim.GetSafeNormal(),ToTarget) > .91;
        if (PondPhase == 0)
        {
            if (Eye.X<1350 || FMath::Abs(Eye.Y)>700 || !Watching)
            {
                PondTime = 0;
                return;
            }
            PondTime += FMath::Min(Dt,.06f);
            if (PondTime<.46f) return;
            PondPhase = 1;
            PondTime = 0;
        }
        if (!Watching)
        {
            for (auto* Part : PondShadow) Part->SetVisibility(false);
            return;
        }
        PondTime += FMath::Min(Dt,.05f);
        const double U = PondTime/.68;
        const double Reveal = FMath::SmoothStep(0.,.20,U);
        // A single, increasingly steep downward movement. The long axis
        // folds toward the water; no upward jump and no resting character.
        const FVector At = Entry+FVector(-25*(1-U),-81*(1-U),127-44*U-189*U*U);
        const FRotator Fold(0,0,16.+49.*U);
        Pose(PondShadow[0],At,FVector(69,75,148)*Reveal,Fold);
        Pose(PondShadow[1],At+Fold.RotateVector(FVector(4,-18,24)*Reveal),
            FVector(55,63,92)*Reveal,Fold);
        Pose(PondShadow[2],At+Fold.RotateVector(FVector(-6,16,-24)*Reveal),
            FVector(51,60,101)*Reveal,Fold);
        if (PondTime<Impact) return;
        PondPhase = 2;
        PondTime = 0;
        Sound(TEXT("Splash"),Entry,.96f,1.08f);
    }

    PondTime += Dt;
    const double T = PondTime;
    for (auto* Part : PondShadow)
    {
        if (T>.13) Part->SetVisibility(false);
        else Part->AddWorldOffset(FVector(0,0,-570.*Dt));
    }
    PondHalo->SetIntensity(235.f*(1.f-FMath::SmoothStep(0.f,1.08f,PondTime)));
    // A small fan of droplets. Velocities and gravity are in cm/s and cm/s².
    for (int32 I=0; I<DropCount; ++I)
    {
        auto* Drop = PondSpray[I];
        const double Age = T-.012*(I%9);
        const double A = I*2.399963;
        const double Z = 175.+(I*103)%160;
        const FVector V = FVector(FMath::Cos(A),FMath::Sin(A),0)*(51.+(I*71)%112);
        const double Height = Age*(Z-490.*Age);
        if (Height<=0)
        {
            if (Drop->IsVisible()) Drop->SetVisibility(false);
            continue;
        }
        const FVector Velocity = V+FVector(0,0,Z-980.*Age);
        const double Width = 2.2+I%4;
        Pose(Drop,Entry+V*(Age+.13)+FVector(0,0,Height),
            FVector(Width,Width,Width+Velocity.Size()*.024),FRotationMatrix::MakeFromZ(Velocity).Rotator());
    }
    for (int32 Ring=0; Ring<Rings; ++Ring)
    {
        const double Age = T-Ring*.26;
        const double Radius = 17.+Age*146.;
        const double Weight = FMath::SmoothStep(0.,.08,Age)*(1.-FMath::SmoothStep(.33,2.1,Age));
        for (int32 J=0; J<Segments; ++J)
        {
            auto* Line = PondRipples[Ring*Segments+J];
            if (Weight<.03)
            {
                if (Line->IsVisible()) Line->SetVisibility(false);
                continue;
            }
            const double A = 2.*PI*J/Segments;
            const double R = Radius+1.6*FMath::Sin(A*3.+T*5.);
            const double Breakup = .81+.19*FMath::Sin(A*7.+T*3.1);
            Pose(Line, Entry+FVector(R*FMath::Cos(A),R*FMath::Sin(A),1.55),
                FVector(3.1*Weight,2.*PI*Radius/Segments*Breakup,1.3*Weight),
                FRotator(0,360.*J/Segments,0));
        }
    }
    if (T>=2.62)
    {
        const FVector Back = Aim.GetSafeNormal2D();
        Sound(TEXT("LakeLaugh"),Eye-Back*260.-FVector::CrossProduct(FVector::UpVector,Back)*135.,.51f,.88f);
        PondPhase = 3;
    }
}
