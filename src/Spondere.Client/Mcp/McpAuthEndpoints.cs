using System.Text;
using Microsoft.AspNetCore.Http;

namespace Spondere.Client.Mcp;

/// <summary>The MCP OAuth endpoints the browser calls to authorize an MCP server.</summary>
internal static class McpAuthEndpoints
{
    /// <summary>Maps the MCP OAuth endpoints.</summary>
    /// <param name="app">The application to map onto.</param>
    internal static void MapMcpAuthEndpoints(this WebApplication app)
    {
        app.MapGet("/auth/mcp/login", async (string serverId, McpOAuthService authService, HttpContext httpContext, CancellationToken ct) =>
        {
            await authService.TriggerAuthAsync(serverId, httpContext, ct).ConfigureAwait(false);
        }).RequireAuthorization();

        app.MapGet("/auth/mcp/status", async (string serverId, McpOAuthService authService, CancellationToken ct) =>
        {
            McpAuthStatusResponse status = await authService.GetAuthStatusAsync(serverId, ct).ConfigureAwait(false);
            return Results.Ok(status);
        }).RequireAuthorization();

        app.MapPost("/auth/mcp/logout", async (string serverId, McpOAuthService authService, CancellationToken ct) =>
        {
            await authService.LogoutAsync(serverId, ct).ConfigureAwait(false);
            return Results.Ok();
        }).RequireAuthorization();

        // Landing page for the OAuth redirect. Written directly so the tab can signal the
        // opener through localStorage and close itself without loading the SPA.
        app.MapGet("/auth/mcp/complete", () =>
            Results.Content(CompletePage, "text/html", Encoding.UTF8));
    }

    private const string CompletePage = """
        <!DOCTYPE html>
        <html><head><meta charset="utf-8"></head><body>
        <p>Authorization complete. You can close this tab.</p>
        <script>
          const params = new URLSearchParams(window.location.search);
          const serverId = params.get('serverId');
          localStorage.setItem('mcpAuthComplete', JSON.stringify({ serverId, ts: Date.now() }));
          window.close();
        </script>
        </body></html>
        """;
}
