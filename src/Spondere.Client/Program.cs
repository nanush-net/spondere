// Spondere client process - ASP.NET Core host. Serves the web UI assets and
// hosts the SignalR hub that bridges the browser to the client-side engine,
// gate, tools, and projections. The hub and asset pipeline land in step 3
// (D-UI-044, D-UI-045); this is the host entry point.
WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

WebApplication app = builder.Build();

app.Run();
