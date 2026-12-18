using UnrealBuildTool;
public class UrmanDuskEditorTarget : TargetRules
{
    public UrmanDuskEditorTarget(TargetInfo Target) : base(Target)
    {
        Type = TargetType.Editor;
        DefaultBuildSettings = BuildSettingsVersion.Latest;
        ExtraModuleNames.Add("UrmanDusk");
    }
}
