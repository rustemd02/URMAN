#include "DuskWorld.h"
#include "Components/InstancedStaticMeshComponent.h"
#include "Engine/StaticMesh.h"
#include "Materials/MaterialInterface.h"

void ADuskWorld::PlantGardens()
{
    auto* Garden=LoadObject<UMaterialInterface>(nullptr,TEXT("/Game/Dusk/M_Garden.M_Garden"));
    if (!Garden) return;
    auto Batch=[this,Garden](const TCHAR* Path)
    {
        auto* Mesh=LoadObject<UStaticMesh>(nullptr,Path);
        auto* Bed=NewObject<UInstancedStaticMeshComponent>(this);
        Bed->SetupAttachment(RootComponent);
        Bed->SetMobility(EComponentMobility::Movable);
        Bed->SetStaticMesh(Mesh);
        Bed->SetMaterial(0,Garden);
        Bed->SetCollisionEnabled(ECollisionEnabled::NoCollision);
        Bed->SetCullDistances(2800,3700);
        Bed->RegisterComponent();
        return Bed;
    };
    auto* Grass=Batch(TEXT("/Game/Dusk/Grass.Grass"));
    auto* Flowers=Batch(TEXT("/Game/Dusk/Phlox.Phlox"));
    auto* Shrubs=Batch(TEXT("/Game/Dusk/Shrub.Shrub"));
    FRandomStream Stream(75491);
    auto Plant=[&](UInstancedStaticMeshComponent* Bed,double X,double Y,double Scale)
    {
        Bed->AddInstance(FTransform(FRotator(0,Stream.FRandRange(0,360),90),
            FVector(X,Y,-1),FVector(Scale,Scale*Stream.FRandRange(.82f,1.18f),Scale)));
    };
    for(int I=0;I<8;++I)
    {
        const double Side=I<4?-1.:1.;
        const double Rows[]={-2000,-800,800,2000};
        const double Gate=GateOffset(I);
        for(double D=-553;D<559;D+=Stream.FRandRange(27,44))
        {
            if(FMath::Abs(D-Gate)<128.) continue;
            const double Y=Rows[I%4]+Side*D;
            Plant(Grass,FenceX(Y,Side)-Side*Stream.FRandRange(9,29),Y,Stream.FRandRange(.38f,.85f));
            if(Stream.FRand()>.47f)
                Plant(Shrubs,FenceX(Y,Side)+Side*Stream.FRandRange(47,101),Y,Stream.FRandRange(.74f,1.54f));
            if(FMath::Sin(.018*D+I*3.)>.24)
                Plant(Flowers,FenceX(Y,Side)+Side*Stream.FRandRange(18,30),Y,Stream.FRandRange(.79f,1.19f));
        }
    }
    for(int Side : {-1,1})
        for(float X=215;X<3170;X+=Stream.FRandRange(31,60))
        {
            Plant(Grass,X,Side*Stream.FRandRange(91,127),Stream.FRandRange(.58f,1.28f));
            if(X>1070) Plant(Shrubs,X,Side*Stream.FRandRange(198,267),Stream.FRandRange(.93f,1.84f));
        }
}
