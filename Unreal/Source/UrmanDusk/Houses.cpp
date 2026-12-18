#include "DuskWorld.h"
#include "Components/InstancedStaticMeshComponent.h"
#include "Components/PointLightComponent.h"
#include "Components/StaticMeshComponent.h"
#include "Engine/StaticMesh.h"
#include "Materials/MaterialInstanceDynamic.h"

namespace DuskHomes
{
    constexpr int32 TVHouse = 7;
    constexpr int32 Windows = 4;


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
    auto* Lace = LoadObject<UMaterialInterface>(nullptr,TEXT("/Game/Dusk/M_Veil.M_Veil"));
    auto* Timber = LoadObject<UMaterialInterface>(nullptr,TEXT("/Game/Dusk/M_Timber.M_Timber"));
    auto Board = [this,Timber](FVector At,FVector Size,FColor Color,FRotator R=FRotator::ZeroRotator,bool Solid=true)
    {
        auto* Piece=Box(At,Size,Color,R,Solid);
        if (Timber)
            if (auto* Mat=Piece->CreateDynamicMaterialInstance(0,Timber))
                Mat->SetVectorParameterValue(TEXT("Tint"),FLinearColor::FromSRGBColor(Color));
        return Piece;
    };
    // One instance buffer per paint and rigid parent. Only rails and posts block movement.
    auto* Cube=LoadObject<UStaticMesh>(nullptr,TEXT("/Engine/BasicShapes/Cube.Cube"));
    TMap<FColor,UInstancedStaticMeshComponent*> Groups;
    auto Lumber=[&](USceneComponent* Parent,FVector At,FVector Size,FColor Color,FRotator R=FRotator::ZeroRotator)
    {
        auto*& Group=Groups.FindOrAdd(Color);
        if(!Group)
        {
            Group=NewObject<UInstancedStaticMeshComponent>(this);
            Group->SetupAttachment(Parent);
            Group->SetStaticMesh(Cube);
            Group->SetCollisionEnabled(ECollisionEnabled::NoCollision);
            Group->SetCanEverAffectNavigation(false);
            if(auto* Mat=Group->CreateDynamicMaterialInstance(0,Timber))
                Mat->SetVectorParameterValue(TEXT("Tint"),FLinearColor::FromSRGBColor(Color));
            Group->RegisterComponent();
        }
        Group->AddInstance(FTransform(R,At,Size*.01),true);
    };
    for (int32 Index=0; Index<8; ++Index)
    {
        const int32 Side = Index<4 ? -1 : 1;
        const float Rows[] = {-2000.f,-800.f,800.f,2000.f};
        const float RowY = Rows[Index%4];
        const float Yaw = Side<0 ? 0.f : 180.f;
        const float Depth[] = {652,625,636,614,620,662,608,642};
        const float OffsetY[]={-62,82,94,-117,74,-69,-93,86};
        const double LotY=RowY+OffsetY[Index];
        const FVector Centre(Side*Depth[Index]+LaneX(LotY)*.68,LotY,0);
        const float Skew=FMath::Clamp(float(-.013*(LaneX(LotY+340)-LaneX(LotY-340))),-4.f,4.f)
                         + (Index%2==0?2.8f:-3.2f);
        const float Width = Rng.FRandRange(793,923);
        const TCHAR* Roofs[]={TEXT("Low"),TEXT("Steep"),TEXT("House"),TEXT("Low"),
                             TEXT("Steep"),TEXT("House"),TEXT("Low"),TEXT("Steep")};
        auto* House = Model(Roofs[Index],Centre,Width,Yaw,false);
        if(House)
            if(auto* Siding=LoadObject<UMaterialInterface>(nullptr,TEXT("/Game/Dusk/M_Siding.M_Siding")))
                if(auto* Skin=House->CreateDynamicMaterialInstance(0,Siding))
                {
                    const FLinearColor Stains[]={{.64f,.82f,.7f},{1.25f,.83f,.52f},{.4f,.64f,.72f},{.54f,.52f,.42f},
                                                {1.24f,1.15f,.89f},{.83f,.52f,.38f},{.49f,.65f,.4f},{.68f,.9f,1.18f}};
                    Skin->SetVectorParameterValue(TEXT("Tint"),Stains[Index]);
                }
        const bool Hip=Index==2 || Index==4 || Index==6;
        const bool Cottage=Index==1 || Index==3;
        const int CountWindows=Hip?4:(Cottage?2:3);
        if((Hip || Cottage) && House)
        {
            // Keep the original bottom-centred pivot so the curse moves the entire building.
            House->SetVisibility(false);
            House->SetCastShadow(false);
        }
        Groups.Reset();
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
        const FColor Cream(234,221,183), Teal(36,103,103);
        const FColor Casing=Cottage?Teal:(Index==5?FColor(180,198,174):Cream);
        auto Mill=[&](FVector At,FVector Size,FColor C,FRotator Rot=FRotator::ZeroRotator)
        {
            Lumber(House,At,Size,C,Rot);
        };
        auto Bay=[&](int N){return Hip?(N-1.5)*1.71:(Cottage?(N-.5)*1.93-.88:(N-1)*1.74-.7875);};
        if(Hip || Cottage)
        {
            const FColor Wall=Hip?(Index==4?FColor(79,117,99):FColor(41,104,113)):FColor(194,137,69);
            const FColor Zinc(127,140,142), Plinth(96,91,83);
            const double W=Hip?3.72:3.26;
            auto Cut=[&](double X,double Y,double Z,double D,double B,double H,FColor C,FRotator R=FRotator::ZeroRotator)
            {
                Mill(Centre+Unit*(Out*X+Across*Y+Up*Z),FVector(D,B,H)*Unit,C,R);
            };
            Cut(0,0,.165,5.48,2*W,.33,Plinth);
            // Horizontal siding terminates at the jambs. Leave a door at the right of the two-bay house.
            for(int K=0;K<17;++K)
            {
                const double Z=.405+.15*K;
                const FColor Coat=K%4?Wall:FColor(Wall.R+5,Wall.G+4,Wall.B+3);
                double Left=-W;
                auto Course=[&](double End)
                {
                    if(End>Left) Cut(2.69,(Left+End)*.5,Z,.105,End-Left,.151,Coat,FRotator(-Side*5,0,0));
                };
                if(K>=4 && K<14)
                    for(int N=0;N<CountWindows;++N)
                    {
                        Course(Bay(N)-.48);
                        Left=Bay(N)+.48;
                    }
                if(Cottage && K<14){ Course(1.59); Left=2.57; }
                Course(W);
                for(int S:{-1,1}) Cut(0,S*(W-.05),Z,5.28,.1,.149,Coat);
                Cut(-2.69,0,Z,.105,2*W,.149,Coat);
            }
            // Side window facing the garden, with its own deep sill and closed shutters.
            for(int S:{-1,1})
            {
                Cut(-.55,S*(W+.04),1.59,1.22,.09,1.59,Casing);
                for(int J=0;J<10;++J)
                    Cut(-1.04+J*.109,S*(W+.107),1.6,.105,.06,1.42,Wall);
                for(int T:{-1,1})
                    Cut(-.55,S*(W+.149),1.6+T*.46,1.09,.042,.065,Plinth);
                Cut(-.55,S*(W+.12),.78,1.34,.26,.08,Casing);
            }
            for(int S:{-1,1}) Cut(2.75,S*(W-.05),1.6,.12,.13,2.58,Casing);
            Cut(0,0,2.91,5.79,2*W+.32,.14,Wall);
            if(Hip)
            {
                // Four slopes cut from standing seam sheets, with a continuous ridge.
                for(int S:{-1,1})
                {
                    for(int J=0;J<100;++J)
                    {
                        const double Y=(J+.5)*.08-4.;
                        const double L=FMath::Min(3.06,4.-FMath::Abs(Y));
                        Cut(S*(3.06-L*.5),Y,2.97+L*.25,L*1.118,.081,.068,Zinc,FRotator(S*Side*26.565,0,0));
                        if(J%5==0) Cut(S*(3.06-L*.5),Y,3.027+L*.25,L*1.118,.022,.055,Zinc,FRotator(S*Side*26.565,0,0));
                    }
                    for(int J=0;J<76;++J)
                    {
                        const double X=(J+.5)*6.12/76.-3.06;
                        const double L=3.06-FMath::Abs(X);
                        Cut(X,S*(4.-L*.5),2.97+L*.25,L*1.118,.083,.068,Zinc,FRotator(S*Side*26.565,90,0));
                    }
                    Cut(S*2.99,0,2.93,.105,8,.17,Cream);
                }
                Cut(0,0,4.52,.17,1.96,.1,Zinc);
                Cut(-1.6,1.2,4.01,.44,.49,1.69,Plinth);
                Cut(-1.6,1.2,4.87,.55,.62,.09,Plinth);
            }
            else
            {
                for(int S:{-1,1})
                {
                    Cut(0,S*1.78,4.08,4.22,6.14,.095,Plinth,FRotator(S*Side*32,90,0));
                    Cut(3.08,S*1.78,4.04,4.22,.1,.14,Cream,FRotator(S*Side*32,90,0));
                    for(int J=0;J<15;++J)
                        Cut(S*2.69,0,3.05+.14*J,.1,6.68-.45*J,.14,Wall);
                }
                // Small framed attic vent above the two lower casements.
                Cut(2.755,0,3.83,.08,.56,.73,Cream);
                Cut(2.806,0,3.83,.05,.45,.61,Plinth);
                for(int J=0;J<6;++J) Cut(2.847,0,3.58+J*.1,.065,.46,.045,Teal,FRotator(-Side*21,0,0));
                Cut(2.83,0,3.44,.19,.68,.06,Cream);
                Cut(2.66,2.08,1.37,.13,1.01,2.12,Teal);
                for(int J=0;J<2;++J) Cut(2.74,2.08,.94+.95*J,.05,.76,.76,Wall);
                Cut(2.78,1.72,1.28,.085,.05,.17,Plinth);
                Cut(2.78,2.08,2.44,.15,1.15,.1,Cream);
                for(int S:{-1,1}) Cut(2.78,2.08+S*.53,1.4,.15,.1,2.2,Cream);
                for(int J=0;J<3;++J) Cut(2.89+.26*J,2.08,.055*(3-J),.27,1.39,.11*(3-J),Plinth);
                Cut(3.16,2.08,2.59,1.21,1.66,.08,Zinc,FRotator(Side*12,0,0));
                for(int S:{-1,1}) Cut(3.64,2.08+S*.72,1.22,.09,.09,2.44,Teal);
            }
        }
        for (int32 N=0; N<Windows; ++N)
        {
            if(N>=CountWindows){ HouseParts.Add(nullptr); continue; }
            const FVector Pane=Centre+Unit*(Out*2.754+Across*Bay(N)+Up*1.655);
            if(Hip || Cottage)
            {
                Mill(Pane-Out*12,FVector(3,Unit*1.04,Unit*1.56),FColor(38,33,27));
                Mill(Pane+Out*3,FVector(4,4,Unit*1.5),Casing);
            }
            // Paired mouldings and a shallow pitched crown.
            for(int S:{-1,1})
            {
                Mill(Pane+Unit*(Out*.102+Across*(S*.54)),FVector(7,.114*Unit,1.59*Unit),Casing);
                Mill(Pane+Unit*(Out*.14+Across*(S*.59)),FVector(3,.026*Unit,1.65*Unit),Casing);
                if(!Hip)
                    Mill(Pane+Unit*(Out*.116+Across*(S*.31)+Up*.926),FVector(.646*Unit,8,5),Casing,FRotator(S*Side*11,90,0));
            }
            for(int K=-4;K<=4;++K)
                Mill(Pane+Unit*(Out*.11+Across*(K*.12)+Up*.806),FVector(7,6,6),Casing,FRotator(0,0,45));
            const FColor Tone = PaneColor(Index,N);
            const bool TV = Index==TVHouse && N==1;
            auto* Glass = Glow(Pane,FVector(.6,Unit*.957,Unit*1.439),Tone,1.15f);
            Child(Glass);
            HouseParts.Add(Glass);
            if (N==1)
            {
                if (TV) TVAt = Pane;
                auto* Warm = Lamp(Pane+Out*49,Tone,62.f,330.f);
                Warm->SetSpecularScale(0.f);
                Warm->SetSourceRadius(23.f);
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
            const FColor Trim=Casing;
            const FVector Reveal = Pane+Out*(.07*Unit);
            Child(Board(Reveal-Up*(.749*Unit),FVector(13,1.19*Unit,5),Trim,FRotator::ZeroRotator,false));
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
        // Folded shutters, with two narrow planks and battens per leaf.
        if(Index==5)
        {
            for(int N=0;N<3;++N)
            for(int S : {-1,1})
            {
                const FVector Base=Centre+Unit*(Out*2.83+Across*((N-1)*1.74-.7875+S*.715)+Up*1.655);
                for(int LeafSide : {-1,1})
                    Child(Board(Base+Across*(LeafSide*.071*Unit),FVector(3,Unit*.136,Unit*1.48),
                                FencePaint[Index],FRotator::ZeroRotator,false));
                for(int Strap : {-1,1})
                    Child(Board(Base+Out*2.8+Up*(Strap*.47*Unit),FVector(2,Unit*.28,6),
                                FColor(62,59,48),FRotator::ZeroRotator,false));
            }
        }
        // An open lean-to over the windows, supported at the ends of the wall.
        if(Index==0)
        {
            const FVector Eaves=Centre+Unit*(Out*3.2-Across*.7875+Up*2.69);
            Child(Board(Eaves,FVector(Unit*1.23,Unit*6.16,7),FColor(76,84,83),
                        FRotator(Side*14,0,0),false));
            Child(Board(Eaves+Out*(.49*Unit)-Up*(.21*Unit),FVector(13,Unit*6.1,13),
                        FencePaint[Index],FRotator::ZeroRotator,false));
            for(int S : {-1,1})
            {
                const FVector Pole=Eaves+Out*(.49*Unit)+Across*(S*2.81*Unit)-Up*(1.48*Unit);
                Child(Board(Pole,FVector(12,12,2.44*Unit),FencePaint[Index],FRotator::ZeroRotator,false));
                Box(Pole,FVector(12,12,2.44*Unit),FColor::Black)->SetVisibility(false);
            }
        }
        // Rotate the complete dressed house around its footprint, including the panes.
        if(House)
        {
            const FQuat Turn=FRotator(0,Skew,0).Quaternion();
            FTransform Rest=House->GetComponentTransform();
            Rest.SetLocation(Centre+Turn.RotateVector(Rest.GetLocation()-Centre));
            Rest.SetRotation(Turn*Rest.GetRotation());
            House->SetWorldTransform(Rest);
            HouseRest.Last()=Rest;
            if(Index==TVHouse) TVAt=Centre+Turn.RotateVector(TVAt-Centre);
        }
        Box(Centre+Up*170,FVector(Unit*5.45,Width*.82,340),FColor::Black,FRotator(0,Skew,0))->SetVisibility(false);
        // The narrow lane runs between two continuous fences. Gates fold back
        // inside the garden; their threshold and the walkway stay unobstructed.
        Groups.Reset();
        const float GateY = GateOffset(Index);
        const FColor Paint = FencePaint[Index % UE_ARRAY_COUNT(FencePaint)];
        const FColor Frame = FColor(74, 62, 46);
        const FColor Cap = FColor(94, 102, 98);
        auto FencePoint = [&](float X, float Y, float Z)
        {
            const double WorldY=RowY+Side*Y;
            return FVector(FenceX(WorldY,Side)+Side*X, WorldY, Z);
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
                const FVector StartPost=FencePoint(0,Y,0);
                const FVector Segment=FencePoint(0,Y+Span,0)-StartPost;
                const float Turn=Segment.Rotation().Yaw-90.f;
                const FRotator Align(0,Turn,0);
                for (float Rail : {27.f, 82.f})
                    Board(StartPost+Segment*.5+Align.RotateVector(FVector(2,0,Rail)),
                        FVector(6,Segment.Size(),8), Frame,Align);
                const int32 Count = FMath::Max(1,FMath::RoundToInt((Span-14)/(11.f+2.f*(Index%5))));
                const float Step = (Span-14)/Count;
                for (int32 K=0; K<Count; ++K)
                {
                    const float U=(K+.5f)/Count;
                    const float H=94+5*(Index%4)+11*FMath::Sin(U*PI)*(Index%3-1)+Rng.FRandRange(-1.6f,1.6f);
                    Lumber(RootComponent,StartPost+Segment*((7+Step*(K+.5f))/Span)+Align.RotateVector(FVector(-3,0,H*.5f+6)),
                        FVector(4,Step*(.63f+.08f*(Index%4)),H), Paint, FRotator(0,Turn,Rng.FRandRange(-1.1f,1.1f)));
                }
            }
        };
        const int Styles[]={0,1,2,1,3,0,2,0};
        const int Style=Styles[Index];
        const FColor Finishes[]={FColor(43,93,61),FColor(156,100,51),FColor(103,147,168),FColor(71,81,83)};
        const FColor Finish=Finishes[Style], Iron(45,43,39);
        auto FenceWood=[&](FVector At,FVector Size,FColor Color,FRotator Angle)
        {
            Lumber(RootComponent,At,Size,Color,Angle);
        };
        // Closed vehicle entrance alongside the swinging pedestrian leaf.
        const int Dir=GateY>0?-1:1;
        const double Near=GateY+Dir*76, Far=Near+Dir*288;
        FenceRun(-600,Dir<0?Far:GateY-76);
        FenceRun(Dir>0?Far:GateY+76,600);
        const FVector A=FencePoint(0,Near,0), B=FencePoint(0,Far,0);
        const FVector Run=B-A;
        const double Length=Run.Size();
        const FRotator Plane(0,Run.Rotation().Yaw-90,0);
        const FVector Face=Plane.RotateVector(FVector(-Dir,0,0));
        const float Height=Style==2?112.f:Style==3?164.f:183.f;
        auto Panel=[&](double U,double Z,double Depth,FVector Size,FColor C)
        {
            FenceWood(A+Run*U+Up*Z+Face*Depth,Size,C,Plane);
        };
        Box(A+Run*.5+Up*(Height*.5),FVector(6,Length,Height),Iron,Plane)->SetVisibility(false);
        for(int J=0;J<24;++J)
        {
            const double U=(J+.5)/24.;
            const double Top=Height+(Style==1?23*FMath::Square(FMath::Sin(U*PI)):Style==2?6*FMath::Sin(U*2*PI):0);
            Panel(U,(Top+6)*.5,0,FVector(5,Length/24.-.56,Top-6),Finish);
            if(Style==3) Panel(U,Top*.5+3,3,FVector(2,2,Top-6),Frame);
        }
        for(double U:{0.,1.})
        {
            Panel(U,Height*.5,0,FVector(16,16,Height+22),Frame);
            Panel(U,Height+12,0,FVector(19,19,4),Cap);
            const double Mid=.25+.5*U;
            for(double Z:{24.,Height-22.})
                Panel(Mid,Z,4,FVector(3,Length*.46,Style==1?5.:9.),Style==1?Iron:Frame);
            Panel(.475+.05*U,Height*.46,6,FVector(7,3,14),Iron);
            if(Style==2)
                FenceWood(A+Run*Mid+Up*55+Face*6,FVector(Length*.497,5,7),Finish,
                    FRotator(U>0?-24:24,Plane.Yaw+90,0));
        }
        if(Style==0) Panel(.5,Height+14,0,FVector(51,Length+30,6),Cap);
        const FVector Hinge=FencePoint(19,GateY+76,0);
        const FVector Catch=FencePoint(19,GateY-76,0);
        const FVector Beam=Hinge-Catch;
        const double Heading=Beam.Rotation().Yaw-90.;
        const FRotator FrameAngle(0,Heading,0);
        const bool Covered=Style==0;
        const float Post=Covered?218.f:Height+16.f;
        for (auto Base : {Hinge,Catch})
            Board(Base+Up*(Post*.5), FVector(14,14,Post), Frame,FrameAngle);
        if(Covered) Board((Hinge+Catch)*.5+Up*220, FVector(17,Beam.Size()+28,14), Paint,FrameAngle,false);
        if(Covered)
            for (int32 S : {-1,1})
                Board((Hinge+Catch)*.5+FrameAngle.RotateVector(FVector(S*19,0,234)),
                    FVector(45,Beam.Size()+39,5),Cap,FRotator(-S*23,Heading,0),false);

        auto* Pivot=NewObject<USceneComponent>(this);
        Pivot->SetupAttachment(RootComponent);
        Pivot->SetRelativeLocation(Hinge);
        Pivot->RegisterComponent();
        Groups.Reset();
        for(int K=0;K<10;++K)
            Lumber(Pivot,Hinge+FVector(12+K*13,0,Height*.5+2),FVector(12.4,4,Height-9),Finish);
        for(float Z : {25.f,Height-21.f})
            Lumber(Pivot,Hinge+FVector(70,4,Z),FVector(129,6,8),Style==1?Iron:Frame);
        if(Style!=3)
            Lumber(Pivot,Hinge+FVector(70,4,Height*.5),FVector(Style==2?144.:173.,5,7),Frame,FRotator(Style==2?26:44,0,0));
        Lumber(Pivot,Hinge+FVector(120,-5,Height*.54),FVector(4,8,15),Iron);
        const double Rest=Heading-24.-(Index%3)*7.;
        Pivot->SetRelativeRotation(FRotator(0,Rest,0));
        Gates.Add(FGate{Pivot,Rest,Rest,0.,0.f});
        // The tall vehicle doors would bury the lantern inside the gatepost.
        const FVector Foot=FencePoint(-19,GateY-76,134);
        Board(Foot-Up*3+FVector(Side*9.,0,0),FVector(38,23,6),Frame,FrameAngle,false);
        Board(Foot-Up*14+FVector(Side*8.,0,0),FVector(29,6,6),Frame,FRotator(-Side*45,0,0),false);
        const FVector Flame=Foot+Up*10.8;
        if(auto* Housing=Model(TEXT("Lantern"),Foot,16.5f,Side*19.f,false))
        {
            if(Timber)
                if(auto* Blackened=Housing->CreateDynamicMaterialInstance(0,Timber))
                    Blackened->SetVectorParameterValue(TEXT("Tint"),FLinearColor(.033f,.025f,.017f));
        }
        if(auto* Sphere=LoadObject<UStaticMesh>(nullptr,TEXT("/Engine/BasicShapes/Sphere.Sphere")))
        {
            auto* Globe=Glow(Flame,FVector(8.7,8.7,11.8),FColor(242,125,38),.73f);
            Globe->SetStaticMesh(Sphere);
            auto* Wick=Glow(Flame+FVector(-Side*4.,0,0),FVector(1.7,2.3,5.1),FColor(255,215,132),4.3f);
            Wick->SetStaticMesh(Sphere);
        }
        HouseLamps.Add(Lamp(Flame+FVector(-Side*31.,0,1),FColor(255,169,85),28.f,342.f));
    }
}

void ADuskWorld::TickHouses(float Dt,FVector Eye,float Fear)
{
    using namespace DuskHomes;
    if (GazeAt.IsNearlyZero()) GazeAt=Eye;
    GazeAt = FMath::VInterpTo(GazeAt,Eye,Dt,2.4f);
    const float Distortion = FMath::Clamp(Fear,0.f,1.f);
    // Uneven programme cuts, CRT field ripple and a short tracking dropout.
    const float Cuts[]={.46f,1.16f,.92f,.38f,.76f,1.21f,.54f,.84f};
    const int Shot=FMath::FloorToInt(Time*.92f+.21f*FMath::Sin(Time*2.4f))%8;
    const float Field=.95f+.064f*FMath::Sin(34.f*Time)+.035f*FMath::Sin(54.f*Time);
    const float Drop=FMath::Fmod(Time,9.71f)<.15f?.32f:1.f;
    TVSignal=FMath::FInterpTo(TVSignal,Cuts[Shot]*Field*Drop,Dt,13.f);
    const float Signal=TVSignal;
    const FLinearColor Cathode=FMath::Lerp(FLinearColor(.12f,.33f,1.f),FLinearColor(.55f,.81f,1.f),.5f+.43f*FMath::Sin(Time*1.74f));
    for (int32 I=0; I<HouseRest.Num(); ++I)
    {
        const int32 Offset = I*(Windows+1);
        auto* House = HouseParts[Offset];
        const float Wave = FMath::Sin(Time*.95f+I*2.35f);
        const float Lurch = FMath::Pow(FMath::Max(Wave,0.f),8.f);
        if (House && (Distortion>0 || !House->GetComponentTransform().Equals(HouseRest[I])))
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
        Warm->SetIntensity(Pulse*(I==TVHouse?68.f:44.f)*(1.f-.61f*Distortion));
        Warm->SetLightColor(FMath::Lerp(I==TVHouse?Cathode:FLinearColor::FromSRGBColor(PaneColor(I,1)),FLinearColor(.35f,.48f,.44f),Distortion));
        HouseLamps[2*I+1]->SetIntensity((I%3==0?9.f:28.f)*(1+.04f*Wave-Distortion*(.58f+.4f*Lurch)));

        for (int32 N=0; N<Windows; ++N)
        {
            auto* Pane = HouseParts[Offset+1+N];
            if(!Pane) continue;
            const bool TV = I==TVHouse && N==1;
            const float Phase = Time*.52f + 2.69f*I + N*1.72f;
            const FVector ToEye = GazeAt-Pane->GetComponentLocation();
            const float Look = float(ToEye.Y / FMath::Max(1.,ToEye.Size()));
            if (auto* Mat = Cast<UMaterialInstanceDynamic>(Pane->GetMaterial(0)))
            {
                const float Spill=I==TVHouse ? (TV?1.f:(N==2?.48f:.19f)):0.f;
                const FLinearColor Day = FMath::Lerp(FLinearColor::FromSRGBColor(PaneColor(I,N)),Cathode,Spill);
                Mat->SetScalarParameterValue(TEXT("TV"),Spill);
                Mat->SetVectorParameterValue(TEXT("Tint"),FMath::Lerp(Day,FLinearColor(.53f,.68f,.61f),Distortion));
                Mat->SetScalarParameterValue(TEXT("Power"),FMath::Lerp(.37f+.13f*((I*5+N)%4),Signal*.92f,Spill)*(.91f+.19f*Distortion));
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

// A light swinging gate with a damped return. Resolve contact against the
// capsule in the horizontal plane so it cannot pin the player in the opening.
void ADuskWorld::TickGates(float Dt,FVector Feet)
{
    for(auto& Gate:Gates)
    {
        Gate.Delay=FMath::Max(0.f,Gate.Delay-Dt);
        const FVector Relative=(Feet-Gate.Pivot->GetComponentLocation()).GetSafeNormal2D();
        const double Radius=FVector::Dist2D(Feet,Gate.Pivot->GetComponentLocation());
        if(Radius>182. && FMath::Abs(Gate.Speed)<.02 && FMath::Abs(Gate.Rest-Gate.Angle)<.02) continue;
        const double Old=Gate.Angle;
        for(double Span=FMath::Min(.1,double(Dt));Span>0.;)
        {
            const double Step=FMath::Min(Span,1./120.);
            Span-=Step;
            const FVector Axis=FRotator(0,Gate.Angle,0).Vector();
            const double Along=FMath::Clamp((Axis|Relative)*Radius,0.,136.);
            const double Gap=(Relative*Radius-Axis*Along).Size();
            double Torque=0.;
            if(Gap<43. && Along>14.)
            {
                const double Sign=(Axis^Relative).Z>0.?-1.:1.;
                Torque=Sign*(43.-Gap)*62.*(Along/136.);
                if(Gate.Delay<=0 && FMath::Abs(Torque)>130)
                {
                    Sound(TEXT("gate_squeak"),Gate.Pivot->GetComponentLocation()+FVector(0,0,94),.16f,.92f);
                    Gate.Delay=1.6f;
                }
            }
            Gate.Speed+=(Torque+12.*(Gate.Rest-Gate.Angle)-4.5*Gate.Speed)*Step;
            Gate.Angle+=Gate.Speed*Step;
            const double Limit=FMath::Clamp(Gate.Angle,Gate.Rest-24.,Gate.Rest+68.);
            if(Gate.Angle!=Limit) Gate.Speed*=-.17;
            Gate.Angle=Limit;
        }
        if(Old!=Gate.Angle) Gate.Pivot->SetRelativeRotation(FRotator(0,Gate.Angle,0));
    }
}
