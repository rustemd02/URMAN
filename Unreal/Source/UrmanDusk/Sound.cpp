#include "DuskWorld.h"
#include "Engine/World.h"
#include "GameFramework/PlayerController.h"
#include "Components/AudioComponent.h"
#include "Sound/SoundWave.h"
#include "Sound/SoundAttenuation.h"

namespace
{
enum ELayer : int32 { Trees, Bank, Undertow, Word, Throat, Scream, Reply, Hiss, LayerCount };

USoundWave* DuskWave(TMap<FString, TObjectPtr<USoundWave>>& Cache, const FString& Key)
{
    if (const auto* Found = Cache.Find(Key))
        return Found->Get();

    const FString Path = FString::Printf(TEXT("/Game/Dusk/Sounds/%s.%s"), *Key, *Key);
    USoundWave* Wave = LoadObject<USoundWave>(nullptr, *Path);
    Cache.Add(Key, Wave);
    return Wave;
}

UAudioComponent* DuskSource(ADuskWorld* Owner, USoundWave* Wave, FVector Position,
                            float Radius, float Falloff, bool bOneShot = false)
{
    if (!Wave) return nullptr;
    auto* Audio = NewObject<UAudioComponent>(Owner);
    Audio->bAutoActivate = false;
    Audio->bAutoDestroy = bOneShot;
    Audio->bStopWhenOwnerDestroyed = true;
    Audio->SetSound(Wave);
    FSoundAttenuationSettings Settings;
    Settings.bSpatialize = Falloff > 0;
    Settings.bAttenuate = Falloff > 0;
    Settings.AttenuationShape = EAttenuationShape::Sphere;
    Settings.AttenuationShapeExtents = FVector(Radius, 0, 0);
    Settings.FalloffDistance = Falloff;
    Audio->AdjustAttenuation(Settings);
    Audio->SetWorldLocation(Position);
    Audio->RegisterComponent();
    return Audio;
}

void DuskBed(UAudioComponent* Source, float Gain)
{
    if (!Source) return;
    Source->SetVolumeMultiplier(FMath::Max(.0001f, Gain));
    if (!Source->IsPlaying()) Source->Play();
}

float Ease(float Low, float High, float Value)
{
    return FMath::SmoothStep(Low, High, Value);
}
}

void ADuskWorld::Sound(FString Name, FVector At, float Volume, float Pitch)
{
    const bool bFoot = Name.StartsWith(TEXT("step_"));
    if (auto* A = DuskSource(this, DuskWave(SoundBank, Name), At, 220.f, bFoot ? 800.f : 3900.f, true))
    {
        A->SetVolumeMultiplier(FMath::Clamp(Volume, .0f, .8f));
        A->SetPitchMultiplier(FMath::Clamp(Pitch, .5f, 1.65f));
        A->Play();
    }
}

void ADuskWorld::TickSound(float Dt, FVector Eye, FVector Aim, float Fear)
{
    if (GetNetMode() == NM_DedicatedServer || Dt <= 0.f) return;
    Fear = FMath::Clamp(Fear, 0.f, 1.f);
    if (Beds.IsEmpty())
    {
        // Avoid synchronous asset loads at the first contact with each surface.
        for(const TCHAR* Ground:{TEXT("grass"),TEXT("mud"),TEXT("wet_road"),TEXT("wood")})
            for(int Variant=0;Variant<3;++Variant)
                DuskWave(SoundBank,FString::Printf(TEXT("step_%s_%02d"),Ground,Variant));
        for(const TCHAR* Effect:{TEXT("gate_squeak"),TEXT("branch_crack"),TEXT("brush_rustle"),TEXT("dog_distant"),
            TEXT("knuckles"),TEXT("owl_tawny"),TEXT("ripple"),TEXT("shutter"),TEXT("Splash"),TEXT("LakeLaugh"),TEXT("Metal")})
            DuskWave(SoundBank,Effect);
        PrevEye = Eye;
        auto AddLayer = [&](const TCHAR* Key, FVector Pos, float Radius, float Reach)
        {
            Beds.Add(DuskSource(this, DuskWave(SoundBank, Key), Pos, Radius, Reach));
        };
        AddLayer(TEXT("kara_urman_edge_ambience"), Eye, 0, 0);
        AddLayer(TEXT("water_edge_ambience"), FVector(3900, -180, Eye.Z - 165), 600, 2400);
        AddLayer(TEXT("village_dread_layer"), Eye, 0, 0);
        AddLayer(TEXT("dusk_return"), Eye, 390, 1600);
        AddLayer(TEXT("dusk_return"), Eye, 390, 1600);
        AddLayer(TEXT("fox_scream"), Eye, 390, 1600);
        AddLayer(TEXT("KireBir"),Eye,100,1500);
        AddLayer(TEXT("tv_static"),TVAt,120,810);
        Television = DuskSource(this,DuskWave(SoundBank,TEXT("KitchenTV")),TVAt,115,890);
        if (Television) Television->SetLowPassFilterEnabled(true);
    }

    const float Water = Ease(1600.f, 3500.f, Eye.X);
    DuskBed(Beds[Trees], (.135f - .063f * Water) * (1.f - .48f * Fear));
    DuskBed(Beds[Bank], .27f + .06f * Water);
    DuskBed(Beds[Undertow], .19f * Fear * Fear);
    if (Television)
    {
        const float Far = Ease(200, 1250, FVector::Dist(Eye, TVAt));
        Television->SetLowPassFilterFrequency(2750.f-1710.f*Far-490.f*Fear);
        Television->SetPitchMultiplier(1.f-Fear*(.16f+.042f*FMath::Sin(3.2f*Time)));
        DuskBed(Television,.17f*(1.f-.54f*Fear)*(.79f+.21f*TVSignal));
        const float Drop=FMath::Fmod(Time,9.71f)<.15f?1.f:0.f;
        DuskBed(Beds[Hiss],.006f+.052f*Drop+.049f*Fear*Fear);
    }

    AmbientDelay-=Dt;
    if(AmbientDelay<=0.f)
    {
        ++AmbientIndex;
        AmbientDelay=FMath::FRandRange(5.2f,11.3f)*(1.f-.35f*Fear);
        const double Side=AmbientIndex%2==0?1.:-1.;
        const double Y=FMath::Clamp(Eye.Y+FMath::FRandRange(-610.f,610.f),-2480.,2480.);
        const FVector Hedge(ADuskWorld::LaneX(Y)+Side*215,Y,81);
        if(Eye.X>2470.)
            Sound(TEXT("ripple"),FVector(4120,Side*238,-31),.13f,.87f);
        else if(Fear>.42f && AmbientIndex%2)
            Sound(TEXT("knuckles"),Hedge+FVector(Side*167,0,85),.18f,.76f);
        else if(AmbientIndex%4==1)
            Sound(TEXT("owl_tawny"),FVector(Side*1330,Y,655),.12f,.96f);
        else if(AmbientIndex%4==2)
            Sound(TEXT("shutter"),Hedge+FVector(Side*162,0,91),.084f,.89f);
        else
            Sound(TEXT("brush_rustle"),Hedge,.095f,.93f);
    }
    const FVector Delta = Eye - PrevEye;
    PrevEye = Eye;
    const FVector FootOrigin=GetWorld()->GetFirstPlayerController()->GetPawn()->GetActorLocation();
    const float Moved = FVector::Dist2D(FootOrigin,PrevFeet);
    PrevFeet=FootOrigin;
    const float Run = Ease(175, 465, Moved / Dt);
    const FVector Forward = Aim.GetSafeNormal2D();
    const FVector Right = FVector::CrossProduct(FVector::UpVector, Forward);
    auto Surface = [](const FVector& P) -> FString
    {
        if (P.X >= 3200 && P.X <= 4410 && FMath::Abs(P.Y) < 112) return TEXT("wood");
        const bool bStreet = FMath::Abs(P.X-ADuskWorld::LaneX(P.Y)) < 95 && FMath::Abs(P.Y) < 2600;
        const bool bPath = P.X > 0 && P.X < 3200 && FMath::Abs(P.Y) < 100;
        if (!bStreet && !bPath) return TEXT("grass");
        return FMath::PerlinNoise2D(FVector2D(P.X, P.Y) * .007) > .27f ? TEXT("wet_road") : TEXT("mud");
    };
    auto Step = [&](FVector Where, float Gain, float Pitch, int32 Choice)
    {
        Sound(FString::Printf(TEXT("step_%s_%02d"), *Surface(Where), Choice), Where, Gain, Pitch);
    };
    if (Moved > 130.f) FootPhase = 0.f;
    else FootPhase += Moved / FMath::Lerp(80.f, 134.f, Run);
    if (FootPhase >= 1.f)
    {
        FootPhase -= 1.f;
        ++FootIndex;
        const FVector Foot = Eye - FVector(0, 0, 151) + Right * ((FootIndex % 2) ? 15. : -15.);
        Step(Foot, (.29f + .118f * Run) * FMath::FRandRange(.92f, 1.02f),
             FMath::FRandRange(.935f, 1.035f) + .061f * Run, FootIndex % 3);
    }
    if (FMath::FloorToInt(Time / 39.f) != FMath::FloorToInt((Time - Dt) / 39.f) && Time > 1 && Fear < .35f)
        Sound(TEXT("dog_distant"), FVector(-1420, 1140, Eye.Z - 90), .112f, .91f);
    if (Time >= 8.f && Time - Dt < 8.f)
        Sound(TEXT("gate_squeak"), FVector(220, -1190, Eye.Z - 50), .078f, .91f);

    if (bHeld != bWasHeld)
    {
        bWasHeld = bHeld;
        ReplyDelay=-1.f;
        VoiceDelay = 2.45f;
        TrailDelay = 1.55f;
        VoiceIndex = 0;
        VoiceAge = 10.f;
        LastFear = 0.f;
        for (int32 I = Word; I <= Reply; ++I)
            if (Beds[I] && Beds[I]->IsPlaying()) Beds[I]->FadeOut(.12f, 0.f);
    }
    if (!bHeld) return;

    // A reply from the other side stays fixed when the listener turns.
    if(ReplyDelay>=0.f)
    {
        ReplyDelay-=Dt;
        if(ReplyDelay<0.f && Beds[Reply])
        {
            auto* Answer=Beds[Reply].Get();
            Answer->SetWorldLocation(ReplyAt);
            Answer->SetVolumeMultiplier(.21f+.15f*VoiceFear);
            Answer->SetPitchMultiplier(.92f+.092f*VoiceFear);
            Answer->Play();
        }
    }
    TrailDelay -= Dt;
    if (TrailDelay <= 0 && Moved > Dt * 12.f && Moved < 130)
    {
        const FVector Rear = Eye - Delta.GetSafeNormal2D() * (325. - 209. * Fear)
            + Right * FMath::FRandRange(-53.f, 53.f) - FVector(0, 0, 145);
        Step(Rear, .145f + .139f * Fear, FMath::FRandRange(.71f, .84f), FMath::RandRange(0, 2));
        TrailDelay = FMath::FRandRange(.51f, .63f) - .225f * Fear;
    }
    if (LastFear < .63f && Fear >= .63f && VoiceAge > 1.45f)
    {
        VoiceDelay = .54f;
        Sound(TEXT("branch_crack"), Eye - Forward * 380. - Right * 164., .22f, .78f);
    }
    LastFear = Fear;
    VoiceDelay -= Dt;
    if (VoiceDelay <= 0 && VoiceAge > 1.48f)
    {
        ++VoiceIndex;
        VoiceAge = 0.f;
        VoiceFear = Fear;
        const bool bNear = Fear < .25f || VoiceIndex % 5 == 4;
        const double Side = VoiceIndex % 2 ? -.33 : .33;
        const FVector Origin = Eye - Forward * (bNear ? 43. : 195. - 102. * Fear) + Right * (Side * 100.);
        const bool TatarFirst=VoiceIndex%2==1;
        const TCHAR* First=TatarFirst?TEXT("KireBir"):TEXT("dusk_return");
        const TCHAR* Second=TatarFirst?TEXT("dusk_return"):TEXT("KireBir");
        for(int Layer : {int(Word),int(Throat),int(Reply)})
            if(Beds[Layer]) Beds[Layer]->SetSound(DuskWave(SoundBank,Layer==Reply?Second:First));
        ReplyDelay=TatarFirst?1.31f:1.75f;
        ReplyAt=Eye-Forward*75.-Right*(Side*380.);
        if (Beds[Word]) Beds[Word]->SetWorldLocation(Origin);
        if (Beds[Throat]) Beds[Throat]->SetWorldLocation(Origin - FVector(0, 0, 18));
        if (Beds[Scream]) Beds[Scream]->SetWorldLocation(Origin + FVector(0, 0, 23));
        VoiceDelay = FMath::FRandRange(7.5f, 12.f) * (1.f - .53f * Fear);
        if (Fear > .55f && VoiceIndex % 3 == 2) VoiceDelay = FMath::FRandRange(3.7f,4.2f);
    }
    const float Old = VoiceAge;
    VoiceAge += Dt;
    if (Old >= 1.7f) return;
    const bool bWhisper = VoiceFear < .25f || VoiceIndex % 5 == 4;
    const float Growth = bWhisper ? 0.f : Ease(.25f, .94f, VoiceFear);
    const float Lift = Ease(.18f, .51f, VoiceAge);
    const float Fall = Ease(.53f, .84f, VoiceAge);
    const float End = VoiceIndex % 2 ? 1.27f : 1.65f;
    const float Tail = 1.f - Ease(End - .14f, End, VoiceAge);
    auto Speak = [&](int32 I, float StartAt, float Gain, float Pitch)
    {
        auto* A = Beds[I].Get();
        if (!A || VoiceAge < StartAt) return;
        if (VoiceAge >= End)
        {
            if (A->IsPlaying()) A->FadeOut(.025f, 0.f);
            return;
        }
        A->SetVolumeMultiplier(Gain * Tail);
        A->SetPitchMultiplier(Pitch);
        if (Old <= StartAt && VoiceAge > StartAt) A->Play();
    };
    const float Bend = Growth * (.174f * Lift - .29f * Fall + .019f * FMath::Sin(39.f * VoiceAge));
    Speak(Word, 0, .185f + Growth * (.137f + .052f * Lift), .91f + .084f * Growth + Bend);
    Speak(Throat, .042f, .055f + .085f * Growth, .756f - .082f * Fall);
    if (Growth > .035f)
        Speak(Scream, .395f, Growth * Ease(.395f, .604f, VoiceAge) * .144f, .79f + .14f * Lift - .31f * Fall);
}
