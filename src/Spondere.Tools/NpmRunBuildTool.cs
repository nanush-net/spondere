using Spondere.Abstractions.Infrastructure;
using Spondere.Abstractions.Tools;

namespace Spondere.Tools;

public class NpmRunBuildTool : ITool
{
    public ToolDescriptor Descriptor { get; } = new (
        ToolName: "npm_run_build",
        DisplayName: "npm run build",
        Description: "Run 'npm run build' in a directory. On failure, returns only the lines that look like errors. on success, a one-line confirmation",
        Parameters:
        [
            new ToolParameterDeclaration("path", "The directory to build in", typeof(string).FullName!, true, ResourceTypes.Path, "write")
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
            BuildProcessRunner.NpmExecutable,
            ["run", "build", "--silent"],
            path,
            cancellationToken);

        return BuildProcessRunner.ToToolResult(outcome, errorLinesOnly: true);
    }
}
