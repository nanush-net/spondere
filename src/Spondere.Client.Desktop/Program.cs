using Microsoft.Extensions.Logging;
using Spondere.Client.Demo;

// Walking skeleton demo host.
using ILoggerFactory loggerFactory = LoggerFactory.Create(builder =>
    builder.AddSimpleConsole(options => options.SingleLine = true));

await DemoRunner.RunAsync(loggerFactory);
return 0;