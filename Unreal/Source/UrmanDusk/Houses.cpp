#include "DuskWorld.h"
#include "Components/PointLightComponent.h"
#include "Components/StaticMeshComponent.h"
#include "Engine/StaticMesh.h"
#include "Materials/MaterialInstanceDynamic.h"

namespace DuskHomes
{
    constexpr int32 TVHouse = 7;
    constexpr int32 Windows = 3;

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
    auto* Lace = LoadObject<UMaterialInterface>(nullptr,TEXT("/Game/Dusk/M_Lace.M_Lace"));
    auto* Timber = LoadObject<UMaterialInterface>(nullptr,TEXT("/Game/Dusk/M_Timber.M_Timber"));
    auto Board = [this,Timber](FVector At,FVector Size,FColor Color,FRotator R=FRotator::ZeroRotator,bool Solid=true)
    {
        auto* Piece=Box(At,Size,Color,R,Solid);
        if (Timber)
            if (auto* Mat=Piece->CreateDynamicMaterialInstance(0,Timber))
                Mat->SetVectorParameterValue(TEXT("Tint"),FLinearColor::FromSRGBColor(Color));
        return Piece;
    };
    for (int32 Index=0; Index<8; ++Index)
    {
        const int32 Side = Index<4 ? -1 : 1;
        const float Rows[] = {-2000.f,-800.f,800.f,2000.f};
        const float RowY = Rows[Index%4];
        const float Yaw = Side<0 ? 0.f : 180.f;
        const float Depth[] = {652,625,636,614,620,662,608,642};
        const float OffsetY[]={-62,82,94,-117,74,-69,-93,86};
        const FVector Centre(Side*Depth[Index],RowY+OffsetY[Index],0);
        const float Width = Rng.FRandRange(793,923);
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
                auto* Warm = Lamp(Pane+Out*49,Tone,62.f,330.f);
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

            // Painted sill, head casing and drip cap follow the log wall.
            const FColor Trim = FencePaint[Index];
            const FVector Reveal = Pane+Out*(.07*Unit);
            Child(Board(Reveal-Up*(.749*Unit),FVector(13,1.19*Unit,5),Trim,FRotator::ZeroRotator,false));
            if (Index%3!=0)
            {
                Child(Board(Reveal+Up*(.782*Unit),FVector(6,1.21*Unit,10),Trim,FRotator::ZeroRotator,false));
                Child(Board(Reveal+Up*(.851*Unit),FVector(16,1.29*Unit,3),FColor(69,72,65),
                    FRotator(Side*9,0,0),false));
            }
            if (Index%2==0)
                for(int Edge : {-1,1})
                    Child(Board(Reveal+Across*(Edge*.537*Unit),FVector(5,.087*Unit,1.48*Unit),
                        Trim,FRotator::ZeroRotator,false));
            if (Lace)
                if (auto* Mat=Glass->CreateDynamicMaterialInstance(0,Lace))
                {
                    Mat->SetScalarParameterValue(TEXT("Span"),Unit*.957f);
                    Mat->SetScalarParameterValue(TEXT("Seed"),Index*7.31f+N*2.39f);
                }
        }
        // The narrow lane runs between two continuous fences. Gates fold back
        // inside the garden; their threshold and the walkway stay unobstructed.
        const float GateY = GateOffset(Index);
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
                Board(FencePoint(0,Y,62), FVector(14,14,124), Frame);
                Board(FencePoint(0,Y,125), FVector(17,17,4), Cap, FRotator::ZeroRotator, false);
                if (J==Bays) break;
                for (float Rail : {27.f, 82.f})
                    Board(FencePoint(2,Y+Span*.5f,Rail), FVector(6,Span,8), Frame);
                const int32 Count = FMath::Max(1,FMath::RoundToInt((Span-14)/(11.f+2.f*(Index%5))));
                const float Step = (Span-14)/Count;
                for (int32 K=0; K<Count; ++K)
                {
                    const float U=(K+.5f)/Count;
                    const float H=94+5*(Index%4)+11*FMath::Sin(U*PI)*(Index%3-1)+Rng.FRandRange(-1.6f,1.6f);
                    Board(FencePoint(-3,Y+7+Step*(K+.5f),H*.5f+6),
                        FVector(4,Step*(.63f+.08f*(Index%4)),H), Paint, FRotator(0,0,Rng.FRandRange(-1.1f,1.1f)), false);
                }
            }
        };
        FenceRun(-600, GateY-76);
        FenceRun(GateY+76, 600);
        for (int32 K=0; K<10; ++K)
            Board(FencePoint(10+K*13,GateY+76,82), FVector(12.6,4,150), Paint, FRotator::ZeroRotator, false);
        for (float Z : {33.f,132.f})
            Board(FencePoint(68,GateY+79,Z), FVector(135,5,9), Frame, FRotator::ZeroRotator, false);
        for (float Y : {GateY-76,GateY+76})
            Board(FencePoint(19,Y,109), FVector(14,14,218), Frame);
        Board(FencePoint(19,GateY,220), FVector(17,184,14), Paint, FRotator::ZeroRotator, false);
        for (int32 S : {-1,1})
            Board(FencePoint(19+S*19,GateY,234), FVector(45,193,5), Cap, FRotator(-S*Side*23,0,0), false);
        const FVector Flame=FencePoint(-1,GateY-76,144);
        for (int32 S : {-1,1})
        {
            Box(Flame+FVector(0,0,S*13), FVector(18,18,4), Frame, FRotator::ZeroRotator, false);
            for (int32 T : {-1,1})
                Box(Flame+FVector(S*6,T*6,0), FVector(1.2,1.2,24), Frame, FRotator::ZeroRotator, false);
        }
        Glow(Flame,FVector(3,3,9),FColor(255,155,64),.91f);
        HouseLamps.Add(Lamp(Flame+FVector(-Side*31.,0,1),FColor(255,169,85),28.f,342.f));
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
            const auto Bounds=House->GetStaticMesh()->GetBoundingBox();
            FVector Foot=Bounds.GetCenter();
            Foot.Y=Bounds.Max.Y;
            const FVector Pivot=Pose.TransformPosition(Foot);
            Pose.SetScale3D(Pose.GetScale3D()*FVector(1,1+Distortion*(.13+.075*Wave),1+Distortion*.04*Wave));
            Pose.SetRotation(Pose.GetRotation()*FRotator(-Distortion*(4+2*Wave),0,Distortion*(3*Wave+3*Lurch)).Quaternion());
            Pose.AddToTranslation(Pivot-Pose.TransformPosition(Foot));
            House->SetWorldTransform(Pose);
        }
        const float Pulse = I==TVHouse ? Signal : 1.f;
        auto* Warm = HouseLamps[2*I];
        Warm->SetIntensity(Pulse*(62.f-36.f*Distortion));
        Warm->SetLightColor(FMath::Lerp(FLinearColor::FromSRGBColor(PaneColor(I,1)),FLinearColor(.35f,.48f,.44f),Distortion));
        HouseLamps[2*I+1]->SetIntensity((I%3==0?9.f:28.f)*(1+.04f*Wave-Distortion*(.58f+.4f*Lurch)));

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
                Mat->SetScalarParameterValue(TEXT("Power"),(TV ? Signal : .37f+.13f*((I*5+N)%4))*(.91f+.19f*Distortion));
            }
            if (auto* Material=Cast<UMaterialInstanceDynamic>(Pane->GetMaterial(0)))
            {
                const float Presence = (TV || (N==1 && I%3==0)) ? 1.f :
                    FMath::SmoothStep(.09f+.045f*N,.31f+.045f*N,Distortion);
                Material->SetScalarParameterValue(TEXT("Presence"),Presence);
                Material->SetScalarParameterValue(TEXT("Fear"),Distortion);
                Material->SetScalarParameterValue(TEXT("Shift"),FMath::Lerp(
                    ((I+N)%2 ? .14f : -.14f)+.069f*FMath::Sin(Phase),.103f*Look,Distortion));
            }
        }
    }
}
