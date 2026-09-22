using Microsoft.Extensions.Logging;
using Spondere.Client.Demo;

// LLM vertical slice demo host.
using ILoggerFactory loggerFactory = LoggerFactory.Create(builder =>
    builder.AddSimpleConsole(options => options.SingleLine = true));

await ChatProjectionDemoRunner.RunAsync(loggerFactory);
return 0;