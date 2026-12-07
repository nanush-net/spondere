using Spondere.Abstractions.Infrastructure;
using Spondere.Abstractions.Tools;

namespace Spondere.Tools;

public class DotnetBuildTool : ITool
{
    public ToolDescriptor Descriptor { get; } = new (
        ToolName: "dotnet_build",
        DisplayName: "dotnet build",
        Description: "Build the .NET project or solution in the path provided. Output carries the build errors only",
        Parameters:
        [
            new ToolParameterDeclaration("path", "The directory of the project", typeof(string).FullName!, true, ResourceTypes.Path, "write")
        ],
        Category: "Build"
        );

    public async Task<ToolResult> ExecuteAsync(IToolContext toolContext, CancellationToken cancellationToken)
    {
        ToolParameterReader reader = new ToolParameterReader(toolContext.ParameterValues)
            .GetRequired("path", out string path);

        if (reader.HasFailures)
            return ToolResult.Fail(reader.FailureReasons);

        if (!Directory.Exists(path))
            return ToolResult.Fail($"The directory '{path}' does not exist.");

        BuildProcessOutcome outcome = await BuildProcessRunner.RunAsync(
            "dotnet",
            // -nr:false keeps MSBuild nodes from persisting after the build; UseSharedCompilation=false keeps the Roslyn compiler server from being spawned.
            ["build", "-v:q", "--nologo", "-clp:ErrorsOnly", "-nr:false", "-p:UseSharedCompilation=false"],
            path,
            cancellationToken);

        return BuildProcessRunner.ToToolResult(outcome, errorLinesOnly: false);
    }
}
