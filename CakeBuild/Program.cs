using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Cake.Common;
using Cake.Common.IO;
using Cake.Common.Tools.DotNet;
using Cake.Common.Tools.DotNet.Clean;
using Cake.Common.Tools.DotNet.Publish;
using Cake.Core;
using Cake.Frosting;
using Cake.Json;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;

namespace CakeBuild;

public static class Program
{
    public static int Main(string[] args)
    {
        return new CakeHost()
            .UseContext<BuildContext>()
            .Run(args);
    }
}

public sealed record ModPackageTarget(string ProjectName, string RelativeDir, string ModId, string Version);

public class BuildContext : FrostingContext
{
    private static readonly (string ProjectName, string RelativeDir)[] AllModDefinitions =
    {
        ("Naturalia", "src/Naturalia"),
        ("Mechanica", "src/Mechanica"),
        ("CargoFix", "src/CargoFix"),
        ("Astronautica", "src/Astronautica")
    };

    public string BuildConfiguration { get; }
    public string TargetModFilter { get; }
    public bool SkipJsonValidation { get; }
    public IReadOnlyList<ModPackageTarget> SelectedMods { get; }

    public BuildContext(ICakeContext context)
        : base(context)
    {
        BuildConfiguration = context.Argument("configuration", "Release");
        TargetModFilter = context.Argument("mod", "all");
        SkipJsonValidation = context.Argument("skipJsonValidation", false);

        var loaded = new List<ModPackageTarget>();
        foreach ((string projectName, string relativeDir) in AllModDefinitions)
        {
            var modInfo = context.DeserializeJsonFromFile<ModInfo>($"../{relativeDir}/modinfo.json");
            loaded.Add(new ModPackageTarget(projectName, relativeDir, modInfo.ModID, modInfo.Version));
        }

        if (string.Equals(TargetModFilter, "all", StringComparison.OrdinalIgnoreCase))
        {
            SelectedMods = loaded;
        }
        else
        {
            ModPackageTarget match = loaded.FirstOrDefault(m =>
                string.Equals(m.ModId, TargetModFilter, StringComparison.OrdinalIgnoreCase)
                || string.Equals(m.ProjectName, TargetModFilter, StringComparison.OrdinalIgnoreCase));

            if (match == null)
            {
                throw new Exception($"Unknown --mod='{TargetModFilter}'. Expected 'all', 'naturalia', 'mechanica', 'cargofix', or 'astronautica'.");
            }

            SelectedMods = new[] { match };
        }
    }
}

[TaskName("ValidateJson")]
public sealed class ValidateJsonTask : FrostingTask<BuildContext>
{
    public override void Run(BuildContext context)
    {
        if (context.SkipJsonValidation)
        {
            return;
        }

        foreach (ModPackageTarget mod in context.SelectedMods)
        {
            var jsonFiles = context.GetFiles($"../{mod.RelativeDir}/assets/**/*.json");
            foreach (var file in jsonFiles)
            {
                try
                {
                    var json = File.ReadAllText(file.FullPath);
                    JToken.Parse(json);
                }
                catch (JsonException ex)
                {
                    throw new Exception($"Validation failed for JSON file: {file.FullPath}{Environment.NewLine}{ex.Message}", ex);
                }
            }
        }
    }
}

[TaskName("Build")]
[IsDependentOn(typeof(ValidateJsonTask))]
public sealed class BuildTask : FrostingTask<BuildContext>
{
    public override void Run(BuildContext context)
    {
        foreach (ModPackageTarget mod in context.SelectedMods)
        {
            string csproj = $"../{mod.RelativeDir}/{mod.ProjectName}.csproj";
            context.DotNetClean(csproj,
                new DotNetCleanSettings
                {
                    Configuration = context.BuildConfiguration
                });

            context.DotNetPublish(csproj,
                new DotNetPublishSettings
                {
                    Configuration = context.BuildConfiguration
                });
        }
    }
}

[TaskName("Package")]
[IsDependentOn(typeof(BuildTask))]
public sealed class PackageTask : FrostingTask<BuildContext>
{
    public override void Run(BuildContext context)
    {
        context.EnsureDirectoryExists("../Releases");
        if (string.Equals(context.TargetModFilter, "all", StringComparison.OrdinalIgnoreCase))
        {
            context.CleanDirectory("../Releases");
        }

        foreach (ModPackageTarget mod in context.SelectedMods)
        {
            string stageDir = $"../Releases/{mod.ModId}";
            string zipPath = $"../Releases/{mod.ModId}_{mod.Version}.zip";

            context.EnsureDirectoryExists(stageDir);
            context.CleanDirectory(stageDir);
            if (context.FileExists(zipPath))
            {
                context.DeleteFile(zipPath);
            }

            context.CopyFiles($"../{mod.RelativeDir}/bin/{context.BuildConfiguration}/Mods/{mod.ModId}/publish/*", stageDir);
            if (context.DirectoryExists($"../{mod.RelativeDir}/assets"))
            {
                context.CopyDirectory($"../{mod.RelativeDir}/assets", $"{stageDir}/assets");
            }
            context.CopyFile($"../{mod.RelativeDir}/modinfo.json", $"{stageDir}/modinfo.json");
            if (context.FileExists($"../{mod.RelativeDir}/modicon.png"))
            {
                context.CopyFile($"../{mod.RelativeDir}/modicon.png", $"{stageDir}/modicon.png");
            }

            context.Zip(stageDir, zipPath);
        }
    }
}

[TaskName("Default")]
[IsDependentOn(typeof(PackageTask))]
public class DefaultTask : FrostingTask
{
}
