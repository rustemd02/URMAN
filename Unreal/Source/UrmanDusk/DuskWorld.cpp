#include "DuskWorld.h"
#include "Components/InstancedStaticMeshComponent.h"
#include "Camera/CameraComponent.h"
#include "Engine/GameViewportClient.h"
#include "UnrealClient.h"
#include "Components/StaticMeshComponent.h"
#include "Components/PointLightComponent.h"
#include "Components/DirectionalLightComponent.h"
#include "Components/ExponentialHeightFogComponent.h"
#include "Engine/Canvas.h"
#include "UnrealClient.h"
#include "Misc/CommandLine.h"
#include "Engine/StaticMesh.h"
#include "Engine/World.h"
#include "EngineUtils.h"
#include "GameFramework/CharacterMovementComponent.h"
#include "GameFramework/PlayerStart.h"
#include "GameFramework/PlayerController.h"
#include "Kismet/GameplayStatics.h"
#include "Materials/MaterialInstanceDynamic.h"
#include "Modules/ModuleManager.h"

IMPLEMENT_PRIMARY_GAME_MODULE(FDefaultGameModuleImpl, UrmanDusk, "UrmanDusk");

ADuskMode::ADuskMode()
{
    DefaultPawnClass=ADuskWalker::StaticClass();
    HUDClass=ADuskHUD::StaticClass();
}
void ADuskMode::InitGame(const FString& Map,const FString& Options,FString& Error)
{
    Super::InitGame(Map,Options,Error);
    GetWorld()->SpawnActor<APlayerStart>(FVector(ADuskWorld::LaneX(2490),2490,105),FRotator(0,-78,0));
    GetWorld()->SpawnActor<ADuskWorld>();
}
ADuskWalker::ADuskWalker()
{
    PrimaryActorTick.bCanEverTick=true;
    auto* Camera=CreateDefaultSubobject<UCameraComponent>(TEXT("Eyes"));
    Eyes=Camera;
    Camera->SetupAttachment(GetRootComponent());
    Camera->SetRelativeLocation(FVector(0,0,75));
    Camera->bUsePawnControlRotation=true;
    Camera->FieldOfView=84;
    auto& Post=Camera->PostProcessSettings;
    Post.bOverride_MotionBlurAmount=true;
    Post.MotionBlurAmount=.08f;
    Post.bOverride_AutoExposureMethod=true;
    Post.AutoExposureMethod=AEM_Manual;
    Post.bOverride_AutoExposureApplyPhysicalCameraExposure=true;
    Post.AutoExposureApplyPhysicalCameraExposure=false;
    auto* Move=GetCharacterMovement();
    Move->MaxWalkSpeed=165;
    Move->MaxStepHeight=27;
    Move->MaxAcceleration=680;
    Move->BrakingDecelerationWalking=720;
    Move->bUseSeparateBrakingFriction=true;
    Move->BrakingFrictionFactor=1.f;
    Move->BrakingFriction=2.3f;
}
void ADuskWalker::Tick(float Dt)
{
    Super::Tick(Dt);
    auto* P=Cast<APlayerController>(Controller);
    auto* Move=GetCharacterMovement();
    auto* Client=GetWorld()->GetGameViewport();
    const bool Focused=P && Client && Client->Viewport && Client->Viewport->HasFocus();
    if(!Focused || !WasFocused)
    {
        if(P && (Focused || WasFocused)) P->FlushPressedKeys();
        ConsumeMovementInputVector();
        if(Move->IsMovingOnGround()) Move->StopMovementImmediately();
        LastPosition=GetActorLocation();
        WasFocused=Focused;
        return;
    }
    float X,Y;
    P->GetInputMouseDelta(X,Y);
    auto R=P->GetControlRotation();
    const int GainStep=int(P->WasInputKeyJustPressed(EKeys::Equals))-int(P->WasInputKeyJustPressed(EKeys::Hyphen));
    if(GainStep) LookGain=FMath::Clamp(LookGain+.06f*GainStep,.08f,1.22f);
    R.Yaw+=X*LookGain;
    R.Pitch=FMath::Clamp(FRotator::NormalizeAxis(R.Pitch+Y*LookGain),-84.,84.);
#if !UE_BUILD_SHIPPING
    if(FParse::Param(FCommandLine::Get(),TEXT("DuskStill")) && !FParse::Param(FCommandLine::Get(),TEXT("YardViews"))) R=FRotator(-3,-55,0);
#endif
    P->SetControlRotation(R);
    const FVector Pos=GetActorLocation();
    const FVector F=FRotator(0,R.Yaw,0).Vector();
    const FVector Right=FVector::CrossProduct(FVector::UpVector,F);
    const int Ahead=int(P->IsInputKeyDown(EKeys::W))-int(P->IsInputKeyDown(EKeys::S));
    const int Strafe=int(P->IsInputKeyDown(EKeys::D))-int(P->IsInputKeyDown(EKeys::A));
    const bool Run=P->IsInputKeyDown(EKeys::LeftShift) && Ahead>0;
    const bool Deck=Pos.X>=3200;
    const bool Lawn=!Deck && FMath::Abs(Pos.X-ADuskWorld::LaneX(Pos.Y))>95 &&
                    (Pos.X<0 || FMath::Abs(Pos.Y)>100);
    Move->GroundFriction=Deck?6.5f:(Lawn?7.2f:4.5f);
    Move->BrakingDecelerationWalking=Deck?820.f:(Lawn?925.f:635.f);
    Move->MaxAcceleration=Run?910.f:680.f;
    const float Target=(Run?379.f:(Ahead<0?122.f:(Ahead==0?142.f:168.f)))*(Lawn?.83f:1.f);
    Move->MaxWalkSpeed=FMath::FInterpTo(Move->MaxWalkSpeed,Target,Dt,5.5f);
    if(Ahead || Strafe)
        AddMovementInput((F*Ahead+Right*Strafe).GetSafeNormal());
    else
    {
        ConsumeMovementInputVector();
        if(Move->IsMovingOnGround()) Move->StopMovementImmediately();
    }

    // Advance only by travelled ground distance. A blocked capsule stands still.
    const double Distance=FVector::Dist2D(Pos,LastPosition);
    const bool Ground=Move->IsMovingOnGround() && Distance<100.;
    const double Speed=Ground ? Move->Velocity.Size2D():0.;
    const double Sprint=FMath::Clamp((Speed-175.)/290.,0.,1.);
    if(Ground) Stride=FMath::Fmod(Stride+PI*Distance/(80.+54.*Sprint),2.*PI);
    Sway=FMath::FInterpTo(Sway,FMath::Clamp(Speed/165.,0.,1.),double(Dt),10.);
    Lean=FMath::FInterpTo(Lean,FVector::DotProduct(Right,Move->Velocity)*.003,double(Dt),6.);
    // Dampen the vertical impulse when stepping onto a board or off a sill.
    if(Ground) Heave+=FMath::Clamp(LastPosition.Z-Pos.Z,-12.,12.);
    Heave=FMath::FInterpTo(Heave,0.,double(Dt),13.);
    Eyes->SetRelativeLocation(FVector(0,1.18*Sway*FMath::Sin(Stride)+Lean,
        75.+Heave-(.85+.9*Sprint)*Sway*FMath::Cos(2.*Stride)));
    LastPosition=Pos;
}
ADuskWorld::ADuskWorld()
{
    PrimaryActorTick.bCanEverTick=true;
    SetRootComponent(CreateDefaultSubobject<USceneComponent>(TEXT("Village")));
}
static void Paint(UStaticMeshComponent* Part,const TCHAR* Asset,FColor Color,float Power)
{
    if(auto* Mat=LoadObject<UMaterialInterface>(nullptr,Asset))
    {
        auto* MID=Part->CreateDynamicMaterialInstance(0,Mat);
        if(!MID) return;
        MID->SetVectorParameterValue(TEXT("Tint"),FLinearColor::FromSRGBColor(Color));
        if(Power>0) MID->SetScalarParameterValue(TEXT("Power"),Power);
    }
}
UStaticMeshComponent* ADuskWorld::Box(FVector At,FVector Size,FColor Color,FRotator Rot,bool Solid)
{
    auto* Part=NewObject<UStaticMeshComponent>(this);
    Part->SetupAttachment(RootComponent);
    Part->SetMobility(EComponentMobility::Movable);
    Part->SetStaticMesh(LoadObject<UStaticMesh>(nullptr,TEXT("/Engine/BasicShapes/Cube.Cube")));
    Part->SetRelativeTransform(FTransform(Rot,At,Size*.01));
    Part->SetCollisionProfileName(Solid?TEXT("BlockAll"):TEXT("NoCollision"));
    Paint(Part,TEXT("/Game/Dusk/M_Surface.M_Surface"),Color,0);
    Part->RegisterComponent();
    return Part;
}
UStaticMeshComponent* ADuskWorld::Glow(FVector At,FVector Size,FColor Color,float Intensity)
{
    auto* Part=Box(At,Size,Color,FRotator::ZeroRotator,false);
    Paint(Part,TEXT("/Game/Dusk/M_Glow.M_Glow"),Color,Intensity);
    Part->SetCastShadow(false);
    return Part;
}
UStaticMeshComponent* ADuskWorld::Model(FString Name,FVector Bottom,float Width,float Yaw,bool Solid)
{
    auto* Mesh=LoadObject<UStaticMesh>(nullptr,*FString::Printf(TEXT("/Game/Dusk/%s.%s"),*Name,*Name));
    if(!Mesh) return nullptr;
    auto* Part=Box(Bottom,FVector(100),FColor::White,FRotator::ZeroRotator,false);
    Part->SetStaticMesh(Mesh);
    Part->EmptyOverrideMaterials();
    if (Name==TEXT("Pine"))
        if(auto* Needles=LoadObject<UMaterialInterface>(nullptr,TEXT("/Game/Dusk/M_Summer.M_Summer")))
            Part->SetMaterial(0,Needles);
    auto Bounds=Mesh->GetBoundingBox();
    FVector Pivot=Bounds.GetCenter();
    // Interchange imports these Y-up OBJ files as (X, -Y, Z).
    // Roll into (depth, frontage, height) before positioning the foundation.
    Pivot.Y=Bounds.Max.Y;
    const double Scale=Width/FMath::Max(.001,Bounds.GetSize().Z);
    FRotator R(0,Yaw,90);
    Part->SetWorldTransform(FTransform(R,Bottom-R.RotateVector(Pivot*Scale),FVector(Scale)));
    if(Solid) Box(Bottom+FVector(0,0,170),FVector(530,Width*.72,340),FColor::Black)->SetVisibility(false);
    return Part;
}
UPointLightComponent* ADuskWorld::Lamp(FVector At,FColor Tint,float Power,float Radius)
{
    auto* Light=NewObject<UPointLightComponent>(this);
    Light->SetupAttachment(RootComponent);
    Light->SetRelativeLocation(At);
    Light->SetIntensityUnits(ELightUnits::Lumens);
    Light->SetIntensity(Power);
    Light->SetLightColor(FLinearColor::FromSRGBColor(Tint));
    Light->SetAttenuationRadius(Radius*1.35f);
    Light->SetSourceRadius(9);
    Light->SetCastShadows(Radius>310);
    Light->RegisterComponent();
    return Light;
}
void ADuskWorld::Forest()
{
    FRandomStream R(950);
    auto* Pines=NewObject<UInstancedStaticMeshComponent>(this);
    Pines->SetupAttachment(RootComponent);
    auto* PineMesh=LoadObject<UStaticMesh>(nullptr,TEXT("/Game/Dusk/Pine.Pine"));
    if(!PineMesh) return;
    Pines->SetStaticMesh(PineMesh);
    Pines->SetMaterial(0,LoadObject<UMaterialInterface>(nullptr,TEXT("/Game/Dusk/M_Summer.M_Summer")));
    Pines->SetCollisionEnabled(ECollisionEnabled::NoCollision);
    Pines->SetCanEverAffectNavigation(false);
    Pines->RegisterComponent();
    const auto Bounds=PineMesh->GetBoundingBox();
    FVector Foot=Bounds.GetCenter();
    Foot.Y=Bounds.Max.Y;
    auto Edge=[&](FVector A,FVector B,FVector Outside)
    {
        FVector Axis=(B-A).GetSafeNormal();
        double Length=(B-A).Size();
        Box((A+B)*.5+FVector(0,0,200),FVector(Length+16,36,480),FColor::Black,Axis.Rotation())->SetVisibility(false);
        for(int Row=0;Row<3;Row++)
        for(double D=0;D<Length;D+=R.FRandRange(143,240))
        {
            FVector P=A+Axis*D+Outside*(Row*240+R.FRandRange(50,150));
            const double Scale=R.FRandRange(370,650)/FMath::Max(.001,Bounds.GetSize().Z);
            const FRotator Turn(0,R.FRandRange(0,360),90);
            Pines->AddInstance(FTransform(Turn,P-FVector(0,0,35)-Turn.RotateVector(Foot*Scale),FVector(Scale)));
        }
    };
    Edge({-1100,-2750,0},{-1100,2750,0},{-1,0,0});
    for(int S:{-1,1})
    {
        Edge(FVector(-1100,S*2750,0),FVector(1100,S*2750,0),FVector(0,S,0));
        Edge(FVector(1100,S*2750,0),FVector(1100,S*275,0),FVector(1,0,0));
        Edge(FVector(1100,S*275,0),FVector(3200,S*275,0),FVector(0,S,0));
    }
    Edge({7400,-4100,0},{7400,4100,0},{1,0,0});
}
void ADuskWorld::BeginPlay()
{
    Super::BeginPlay();
    auto* Lane=Box({-400,0,-55},{7200,9000,110},FColor(65,68,42));
    if(auto* Earth=LoadObject<UMaterialInterface>(nullptr,TEXT("/Game/Dusk/M_Bend.M_Bend")))
        Lane->SetMaterial(0,Earth);
    if(auto* SkyMat=LoadObject<UMaterialInterface>(nullptr,TEXT("/Game/Dusk/M_Sky.M_Sky")))
    {
        auto* Sky=Box(FVector::ZeroVector,FVector(65000),FColor::White,FRotator::ZeroRotator,false);
        Sky->SetStaticMesh(LoadObject<UStaticMesh>(nullptr,TEXT("/Engine/BasicShapes/Sphere.Sphere")));
        Sky->SetCastShadow(false);
        Sky->SetMaterial(0,SkyMat);
    }
    auto* Water=Box({5300,0,-40},{4200,9000,10},FColor(26,42,55),FRotator::ZeroRotator,false);
    Paint(Water,TEXT("/Game/Dusk/M_Water.M_Water"),FColor(30,48,59),0);
    Box({9100,0,-180},{3400,9600,360},FColor(38,51,40));
    // Keep the banks and the deck walkable, including the return trip.
    for(int S:{-1,1})
    {
        Box(FVector(3820,127*S,105),{1280,24,280},FColor::Black)->SetVisibility(false);
        Box(FVector(3210,216*S,105),{24,202,280},FColor::Black)->SetVisibility(false);
    }
    Box({4400,0,105},{20,240,280},FColor::Black)->SetVisibility(false);
    auto* Moon=NewObject<UDirectionalLightComponent>(this);
    Moon->SetupAttachment(RootComponent);
    Moon->SetRelativeRotation(FRotator(-19,132,0));
    Moon->SetLightColor(FLinearColor(.42f,.57f,1));
    Moon->SetIntensity(1.45f);
    Moon->RegisterComponent();
    // Cool diffuse bounce from the open strip of sky between the eaves.
    for (float Azimuth : {22.f,202.f})
    {
        auto* Bounce=NewObject<UDirectionalLightComponent>(this);
        Bounce->SetupAttachment(RootComponent);
        Bounce->SetMobility(EComponentMobility::Movable);
        Bounce->SetRelativeRotation(FRotator(-38,Azimuth,0));
        Bounce->SetCastShadows(false);
        Bounce->SetLightColor(FLinearColor(.54f,.69f,1.f));
        Bounce->SetIntensity(.83f);
        Bounce->SetSpecularScale(0.f);
        Bounce->SetVolumetricScatteringIntensity(0.f);
        Bounce->RegisterComponent();
    }
    auto* Fog=NewObject<UExponentialHeightFogComponent>(this);
    Fog->SetupAttachment(RootComponent);
    Fog->SetFogDensity(.19f);
    Fog->SetFogHeightFalloff(.37f);
    Fog->SetVolumetricFog(true);
    Fog->RegisterComponent();
    Forest();
    BuildHouses();
    PlantGardens();
    BuildPond();
}
void ADuskWorld::Tick(float Dt)
{
    Super::Tick(Dt);
    auto* PC=GetWorld()->GetFirstPlayerController();
    if(!PC || !PC->GetPawn()) return;
#if !UE_BUILD_SHIPPING
    if(FParse::Param(FCommandLine::Get(),TEXT("YardViews")))
    {
        const double Y=Time<4.7?2220.:Time<7.?1280.:2500.;
        PC->GetPawn()->SetActorLocation(FVector(LaneX(Y),Y,90));
        PC->SetControlRotation(FRotator(5,Time<4.7?-145:Time<7.?-46:-81,0));
    }
#endif
    FVector Eye; FRotator R;
    PC->GetPlayerViewPoint(Eye,R);
    if(Time==0) SpawnFeet=PC->GetPawn()->GetActorLocation();
    Time+=Dt;
#if !UE_BUILD_SHIPPING
    if(((Time>=4.f && Time-Dt<4.f)||(Time>=5.65f && Time-Dt<5.65f)||(Time>=8.5f && Time-Dt<8.5f && FParse::Param(FCommandLine::Get(),TEXT("YardViews")))) && FParse::Param(FCommandLine::Get(),TEXT("DuskStill")))
        FScreenshotRequest::RequestScreenshot(false);
#endif
    const double Dist=FVector::Dist2D(Eye,CombAt);
    bPrompt=!bHeld && Dist<180.;
    if(Dist<180. && PC->WasInputKeyJustPressed(EKeys::E))
    {
        bHeld=!bHeld;
        bPrompt=false;
        for(auto* Part:CombParts) Part->SetVisibility(!bHeld);
        Sound(TEXT("Metal"),CombAt,.26f,bHeld?1.06f:.84f);
    }
    Dread=FMath::FInterpTo(Dread,bHeld?float(FMath::SmoothStep(200.,4600.,Dist)):0.f,Dt,1.35f);
    TickGates(Dt,PC->GetPawn()->GetActorLocation());
    // Limit expensive shadow cubemaps to nearby lights with hysteresis.
    for(auto* Light:HouseLamps)
    {
        const double Radius=Light->CastShadows?1020.:860.;
        Light->SetCastShadows(FVector::DistSquared(Eye,Light->GetComponentLocation())<Radius*Radius);
    }
#if !UE_BUILD_SHIPPING
    if(FParse::Param(FCommandLine::Get(),TEXT("DuskPerf")))
    {
        ++Frames;
        Elapsed+=Dt;
        if(Elapsed>=5.f)
        {
            UE_LOG(LogTemp,Display,TEXT("DuskPerf %.1f fps, speed %.1f cm/s, displacement %.1f cm"),Frames/Elapsed,PC->GetPawn()->GetVelocity().Size2D(),FVector::Dist2D(SpawnFeet,PC->GetPawn()->GetActorLocation()));
            Frames=0;
            Elapsed=0;
        }
    }
#endif
    TickPond(Dt,Eye,R.Vector());
    TickHouses(Dt,Eye,Dread);
    TickSound(Dt,Eye,R.Vector(),Dread);
}
void ADuskHUD::DrawHUD()
{
    Super::DrawHUD();
    for(TActorIterator<ADuskWorld> It(GetWorld());It;++It)
        if(It->bPrompt && Canvas)
            DrawText(TEXT("E   Взять гребень"),FLinearColor::White,Canvas->SizeX*.5f-72,Canvas->SizeY*.87f,nullptr,1.4f);
}
