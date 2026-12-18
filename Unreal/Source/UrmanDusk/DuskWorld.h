#pragma once
#include "CoreMinimal.h"
#include "GameFramework/Character.h"
#include "GameFramework/GameModeBase.h"
#include "GameFramework/HUD.h"
#include "DuskWorld.generated.h"

class UPointLightComponent;
class USoundWave;
class UAudioComponent;

UCLASS()
class ADuskWorld : public AActor
{
    GENERATED_BODY()
public:
    ADuskWorld();
    virtual void BeginPlay() override;
    virtual void Tick(float Dt) override;
    bool bPrompt=false;
    UStaticMeshComponent* Box(FVector Center,FVector Size,FColor Color,FRotator Rot=FRotator::ZeroRotator,bool Solid=true);
    UStaticMeshComponent* Glow(FVector At,FVector Size,FColor Color,float Intensity);
    UStaticMeshComponent* Model(FString Name,FVector BottomCenter,float Width,float Yaw,bool Solid=true);
    UPointLightComponent* Lamp(FVector At,FColor Tint,float Power,float Radius);
    void Sound(FString Name,FVector At,float Volume,float Pitch);
    void TickSound(float Dt,FVector Eye,FVector Aim,float Fear);
    static float GateOffset(int32 Lot) { return Lot==1 || Lot==6 || Lot==3 ? -397.f : 409.f; }
    void BuildHouses();
    void PlantGardens();
    void TickHouses(float Dt,FVector Eye,float Fear);
    void BuildPond();
    void TickPond(float Dt,FVector Eye,FVector Aim);
    void Forest();
    FVector TVAt,PrevEye,CombAt,GazeAt=FVector::ZeroVector;
    float Time=0, Dread=0, PondTime=0,VoiceDelay=3,StepDelay=0,TrailDelay=0;
    float FootPhase=0,LastFear=0,VoiceAge=10,VoiceFear=0;
    int32 PondPhase=0, VoiceIndex=0,FootIndex=0;
    bool bHeld=false,bWasHeld=false;
    TArray<UStaticMeshComponent*> CombParts,PondShadow,PondSpray,PondRipples,HouseParts;
    TArray<UPointLightComponent*> HouseLamps;
    TArray<FTransform> HouseRest;
    UPointLightComponent* PondHalo=nullptr;
    UPROPERTY() TObjectPtr<UAudioComponent> Television;
    UPROPERTY() TMap<FString,TObjectPtr<USoundWave>> SoundBank;
    UPROPERTY() TArray<TObjectPtr<UAudioComponent>> Beds;
};

UCLASS()
class ADuskWalker : public ACharacter
{
    GENERATED_BODY()
public:
    ADuskWalker();
    virtual void Tick(float Dt) override;
};

UCLASS()
class ADuskHUD : public AHUD
{
    GENERATED_BODY()
public:
    virtual void DrawHUD() override;
};

UCLASS()
class ADuskMode : public AGameModeBase
{
    GENERATED_BODY()
public:
    ADuskMode();
    virtual void InitGame(const FString& Map,const FString& Options,FString& Error) override;
};
