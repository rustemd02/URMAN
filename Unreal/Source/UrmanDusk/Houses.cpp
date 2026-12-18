#include "DuskWorld.h"
#include "Components/PointLightComponent.h"
#include "Components/StaticMeshComponent.h"
#include "Engine/StaticMesh.h"
#include "Materials/MaterialInstanceDynamic.h"

namespace DuskHomes
{
    constexpr int32 TVHouse = 7;
    constexpr int32 Windows = 3;
    constexpr int32 PiecesPerPerson = 4;
    constexpr float FenceX = 132.f;
    const FColor FencePaint[] = {
        FColor(103,125,109), FColor(121,85,63), FColor(59,97,96), FColor(91,102,115),
        FColor(125,110,81), FColor(86,106,82), FColor(142,112,81), FColor(64,104,101)
    };
    const FColor WindowPaint[] = {
        FColor(255,178,99), FColor(255,205,136), FColor(255,159,83), FColor(252,215,164)
    };
    FColor PaneColor(int32 HouseIndex, int32 PaneIndex)
    {
        if (HouseIndex==TVHouse && PaneIndex==1) return FColor(119,176,255);
        return WindowPaint[(HouseIndex + (PaneIndex==2 ? 1 : 0))%UE_ARRAY_COUNT(WindowPaint)];
    }
}

void ADuskWorld::BuildHouses()
{
    using namespace DuskHomes;
    FRandomStream Rng(23243);
    UStaticMesh* Sphere = LoadObject<UStaticMesh>(nullptr,TEXT("/Engine/BasicShapes/Sphere.Sphere"));
    for (int32 Index=0; Index<8; ++Index)
    {
        const int32 Side = Index<4 ? -1 : 1;
        const float Rows[] = {-2000.f,-800.f,800.f,2000.f};
        const float RowY = Rows[Index%4];
        const float Yaw = Side<0 ? 0.f : 180.f;
        const FVector Centre(Side*650,RowY,0);
        const float Width = Rng.FRandRange(835,888);
        auto* House = Model(TEXT("House"),Centre,Width,Yaw);
        HouseParts.Add(House);
        HouseRest.Add(House ? House->GetComponentTransform() : FTransform::Identity);
        auto Child = [House](USceneComponent* Part)
        {
            if (House && Part)
                Part->AttachToComponent(House,FAttachmentTransformRules::KeepWorldTransform);
        };

        // VariantA LOD0, sans snow. Recess centres in metres before import:
        // glTF (+Z,+X,+Y) -> Unreal (+X,+Y,+Z), then bottom-centred.
        const float Unit = Width / 8.565f;
        const FVector Out(-Side,0,0);
        const FVector Across(0,-Side,0);
        const FVector Up = FVector::UpVector;
        for (int32 N=0; N<Windows; ++N)
        {
            const FVector Pane = Centre + Unit*(Out*2.744 + Across*((N-1)*1.74-.7875) + Up*1.655);
            const FColor Tone = PaneColor(Index,N);
            const bool TV = Index==TVHouse && N==1;
            auto* Glass = Glow(Pane,FVector(.6,Unit*.957,Unit*1.439),Tone,1.15f);
            Child(Glass);
            HouseParts.Add(Glass);
            if (N==1)
            {
                if (TV) TVAt = Pane;
                auto* Warm = Lamp(Pane+Out*49,Tone,205.f,330.f);
                Child(Warm);
                HouseLamps.Add(Warm);
            }
            // Let the imported central mullion project through the sheer fabric.
            const float RailHeight = .16f + .065f*(Index%4);
            if (Index%4 != 2)
                Child(Box(Pane+Up*(RailHeight*Unit)+Out*5,FVector(4,Unit*.96,3.8),
                    FencePaint[Index],FRotator::ZeroRotator,false));
            if (Index%4 == 1)
                Child(Box(Pane-Up*(.24*Unit)+Out*5,FVector(4,Unit*.96,3.4),
                    FencePaint[Index],FRotator::ZeroRotator,false));

            // Backlit tulle in shallow alternating folds. Drawn to different
            // widths so each room has a distinct pool of unobstructed light.
            for (int32 S : {-1,1})
            {
                const float ClothWidth = Unit*Rng.FRandRange(.115f,.245f);
                for (int32 Fold=0; Fold<5; ++Fold)
                {
                    const FVector P = Pane + Out*(3.3+Fold%2*.9)
                        + Across*(S*(.476*Unit-ClothWidth*(Fold+.5)/5));
                    Child(Glow(P,FVector(.75,ClothWidth*.204,Unit*1.394),Tone,
                        (Fold%2 ? .46f : .22f)*Rng.FRandRange(.78f,1.1f)));
                }
            }

            // Flattened cast shadows between the luminous backing and the
            // curtains. No collision and no light leaking from eye markers.
            auto Shadow = [&](float Along, float Height, float Breadth, float Tall)
            {
                auto* Part = Box(Pane+Out*1.53+Across*Along+Up*Height,FVector(1.7,Breadth,Tall),
                    FColor(22,16,15),FRotator::ZeroRotator,false);
                if (Sphere) Part->SetStaticMesh(Sphere);
                Part->SetCastShadow(false);
                Part->SetVisibility(false);
                Child(Part);
                Figures.Add(Part);
                FigureRest.Add(Part->GetRelativeTransform());
            };
            Shadow(0,-34,47,76);
            Shadow(0,-4,12,23);
            Shadow(0,14,18.3f,25.4f);
            Shadow(7,12,6,6);
        }
        // The narrow lane runs between two continuous fences. Gates fold back
        // inside the garden; their threshold and the walkway stay unobstructed.
        const float GateY = 409.f;
        const FColor Paint = FencePaint[Index % UE_ARRAY_COUNT(FencePaint)];
        const FColor Frame = FColor(74, 62, 46);
        const FColor Cap = FColor(94, 102, 98);
        auto FencePoint = [&](float X, float Y, float Z)
        {
            return FVector(Side * (FenceX + X), RowY + Side * Y, Z);
        };
        auto FenceRun = [&](float Start, float End)
        {
            const int32 Bays = FMath::CeilToInt((End-Start)/235.f);
            const float Span = (End-Start)/Bays;
            for (int32 J=0; J<=Bays; ++J)
            {
                const float Y = Start+J*Span;
                Box(FencePoint(0,Y,62), FVector(14,14,124), Frame);
                Box(FencePoint(0,Y,125), FVector(17,17,4), Cap, FRotator::ZeroRotator, false);
                if (J==Bays) break;
                for (float Rail : {27.f, 82.f})
                    Box(FencePoint(2,Y+Span*.5f,Rail), FVector(6,Span,8), Frame);
                const int32 Count = FMath::Max(1,FMath::RoundToInt((Span-14)/15.f));
                const float Step = (Span-14)/Count;
                for (int32 K=0; K<Count; ++K)
                {
                    const float U=(K+.5f)/Count;
                    const float H=101+6*FMath::Sin(U*PI)*(Index%3-1)+Rng.FRandRange(-1,1);
                    Box(FencePoint(-3,Y+7+Step*(K+.5f),H*.5f+6),
                        FVector(4,Step*.78f,H), Paint, FRotator::ZeroRotator, false);
                }
            }
        };
        FenceRun(-600, GateY-76);
        FenceRun(GateY+76, 600);
        for (int32 K=0; K<10; ++K)
            Box(FencePoint(10+K*13,GateY+76,82), FVector(12.6,4,150), Paint, FRotator::ZeroRotator, false);
        for (float Z : {33.f,132.f})
            Box(FencePoint(68,GateY+79,Z), FVector(135,5,9), Frame, FRotator::ZeroRotator, false);
        for (float Y : {GateY-76,GateY+76})
            Box(FencePoint(19,Y,109), FVector(14,14,218), Frame);
        Box(FencePoint(19,GateY,220), FVector(17,184,14), Paint, FRotator::ZeroRotator, false);
        for (int32 S : {-1,1})
            Box(FencePoint(19+S*19,GateY,234), FVector(45,193,5), Cap, FRotator(-S*Side*23,0,0), false);
        const FVector Flame=FencePoint(-1,GateY-76,144);
        for (int32 S : {-1,1})
        {
            Box(Flame+FVector(0,0,S*13), FVector(18,18,4), Frame, FRotator::ZeroRotator, false);
            for (int32 T : {-1,1})
                Box(Flame+FVector(S*6,T*6,0), FVector(1.2,1.2,24), Frame, FRotator::ZeroRotator, false);
        }
        Glow(Flame,FVector(11,11,22),FColor(255,176,77),5.f);
        HouseLamps.Add(Lamp(Flame+FVector(-Side*16.,0,1),FColor(255,169,85),135.f,300.f));
    }
}

void ADuskWorld::TickHouses(float Dt,FVector Eye,float Fear)
{
    using namespace DuskHomes;
    if (GazeAt.IsNearlyZero()) GazeAt=Eye;
    GazeAt = FMath::VInterpTo(GazeAt,Eye,Dt,2.4f);
    const float Distortion = FMath::Clamp(Fear,0.f,1.f);
    const float Signal = .82f + .12f*FMath::Sin(7.5f*Time) + .06f*FMath::Sin(17.67f*Time);
    for (int32 I=0; I<HouseRest.Num(); ++I)
    {
        const int32 Offset = I*(Windows+1);
        auto* House = HouseParts[Offset];
        const float Wave = FMath::Sin(Time*.95f+I*2.35f);
        const float Lurch = FMath::Pow(FMath::Max(Wave,0.f),8.f);
        if (House)
        {
            FTransform Pose = HouseRest[I];
            const FVector Pivot = Pose.GetLocation() + FVector(0,0,House->GetStaticMesh() ?
                House->GetStaticMesh()->GetBoundingBox().Min.Z*Pose.GetScale3D().Z : 0.);
            const FVector Foot = Pose.InverseTransformPosition(Pivot);
            Pose.SetScale3D(Pose.GetScale3D()*FVector(1,1+Distortion*.04*Wave,1+Distortion*(.13+.075*Wave)));
            Pose.SetRotation(Pose.GetRotation()*FRotator(-Distortion*(4+2*Wave),0,Distortion*(3*Wave+3*Lurch)).Quaternion());
            Pose.AddToTranslation(Pivot-Pose.TransformPosition(Foot));
            House->SetWorldTransform(Pose);
        }
        const float Pulse = I==TVHouse ? Signal : 1.f;
        auto* Warm = HouseLamps[2*I];
        Warm->SetIntensity(Pulse*(205.f-125.f*Distortion));
        Warm->SetLightColor(FMath::Lerp(FLinearColor::FromSRGBColor(PaneColor(I,1)),FLinearColor(.35f,.48f,.44f),Distortion));
        HouseLamps[2*I+1]->SetIntensity(135.f*(1+.04f*Wave-Distortion*(.58f+.4f*Lurch)));

        for (int32 N=0; N<Windows; ++N)
        {
            auto* Pane = HouseParts[Offset+1+N];
            const bool TV = I==TVHouse && N==1;
            const float Phase = Time*.52f + 2.69f*I + N*1.72f;
            const FVector ToEye = GazeAt-Pane->GetComponentLocation();
            const float Look = float(ToEye.Y / FMath::Max(1.,ToEye.Size()));
            if (auto* Mat = Cast<UMaterialInstanceDynamic>(Pane->GetMaterial(0)))
            {
                const FLinearColor Day = FLinearColor::FromSRGBColor(PaneColor(I,N));
                Mat->SetVectorParameterValue(TEXT("Tint"),FMath::Lerp(Day,FLinearColor(.53f,.68f,.61f),Distortion));
                Mat->SetScalarParameterValue(TEXT("Power"),(TV ? Signal : 1.f)*(1.15f+.26f*Distortion));
            }
            const float Lean = FMath::Sin(Phase);
            const float Base = ((I+N)%2 ? 1.f : -1.f)*13.f;
            const float Shift = Base + FMath::Lerp(6.f*Lean,8.f*Look,Distortion);
            const bool Present = TV || (N==1 && I%3==0) || Distortion>.11f+.045f*N;
            for (int32 J=0; J<PiecesPerPerson; ++J)
            {
                const int32 K = (I*Windows+N)*PiecesPerPerson+J;
                auto* Shadow = Figures[K];
                if (Shadow->IsVisible()!=Present) Shadow->SetVisibility(Present);
                if (!Present) continue;
                FTransform Local = FigureRest[K];
                const float Height = J==0 ? 0.f : J==1 ? .45f : 1.f;
                const float Bend = Height*(2*Lean+Distortion*(6*Look+7*Lurch));
                FVector Translation(0,Shift+Bend,Height*(Distortion*(9+6*Lean)+Lean));
                if (J==3) Translation.Y+=Distortion*(8*Look-7);
                if (House)
                    Translation = House->GetComponentTransform().InverseTransformVector(Translation);
                Local.AddToTranslation(Translation);
                Local.SetScale3D(Local.GetScale3D()*FVector(1,1+.11*Distortion,1+.37*Height*Distortion));
                Local.SetRotation(FRotator(0,0,Height*Distortion*15*Wave).Quaternion()*Local.GetRotation());
                Shadow->SetRelativeTransform(Local);
            }
        }
    }
}
