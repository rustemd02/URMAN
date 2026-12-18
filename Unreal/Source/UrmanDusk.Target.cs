using UnrealBuildTool;
public class UrmanDuskTarget : TargetRules
{
    public UrmanDuskTarget(TargetInfo Target) : base(Target)
    {
        Type = TargetType.Game;
        DefaultBuildSettings = BuildSettingsVersion.Latest;
        ExtraModuleNames.Add("UrmanDusk");
    }
}
