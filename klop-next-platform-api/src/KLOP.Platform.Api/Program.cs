using KLOP.Platform.Api.Bootstrap;
using KLOP.Platform.Application;
using Microsoft.Extensions.DependencyInjection;

var builder = WebApplication.CreateBuilder(args);
await builder.AddPlatformServicesAsync();

var app = builder.Build();
app.UsePlatformRequestPipeline(builder.Environment);
var controllerEndpoints = app.MapControllers();
controllerEndpoints.AddPlatformControllerMetadata();
app.Run();

public partial class Program { }
