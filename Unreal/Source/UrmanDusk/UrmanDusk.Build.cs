using UnrealBuildTool;
public class UrmanDusk : ModuleRules
{
    public UrmanDusk(ReadOnlyTargetRules Target) : base(Target)
    {
        PCHUsage = PCHUsageMode.UseExplicitOrSharedPCHs;
        PublicDependencyModuleNames.AddRange(new[] {"Core","CoreUObject","Engine","InputCore"});
    }
}
