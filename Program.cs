var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddHostedService<SmtpProxyWorker>();
builder.Services.AddWindowsService(options => options.ServiceName = "SmtpProxy");

var host = builder.Build();
await host.RunAsync();
