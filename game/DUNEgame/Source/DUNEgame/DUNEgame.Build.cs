// Copyright Epic Games, Inc. All Rights Reserved.

using UnrealBuildTool;

public class DUNEgame : ModuleRules
{
	public DUNEgame(ReadOnlyTargetRules Target) : base(Target)
	{
		PCHUsage = PCHUsageMode.UseExplicitOrSharedPCHs;

		PublicDependencyModuleNames.AddRange(new string[] {
			"Core",
			"CoreUObject",
			"Engine",
			"InputCore",
			"EnhancedInput",
			"AIModule",
			"StateTreeModule",
			"GameplayStateTreeModule",
			"UMG",
			"Slate"
		});

		PrivateDependencyModuleNames.AddRange(new string[] { });

		PublicIncludePaths.AddRange(new string[] {
			"DUNEgame",
			"DUNEgame/Variant_Platforming",
			"DUNEgame/Variant_Platforming/Animation",
			"DUNEgame/Variant_Combat",
			"DUNEgame/Variant_Combat/AI",
			"DUNEgame/Variant_Combat/Animation",
			"DUNEgame/Variant_Combat/Gameplay",
			"DUNEgame/Variant_Combat/Interfaces",
			"DUNEgame/Variant_Combat/UI",
			"DUNEgame/Variant_SideScrolling",
			"DUNEgame/Variant_SideScrolling/AI",
			"DUNEgame/Variant_SideScrolling/Gameplay",
			"DUNEgame/Variant_SideScrolling/Interfaces",
			"DUNEgame/Variant_SideScrolling/UI"
		});

		// Uncomment if you are using Slate UI
		// PrivateDependencyModuleNames.AddRange(new string[] { "Slate", "SlateCore" });

		// Uncomment if you are using online features
		// PrivateDependencyModuleNames.Add("OnlineSubsystem");

		// To include OnlineSubsystemSteam, add it to the plugins section in your uproject file with the Enabled attribute set to true
	}
}
