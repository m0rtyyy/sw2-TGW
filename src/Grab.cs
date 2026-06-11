using Grab.Config;
using Grab.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SwiftlyS2.Shared;
using SwiftlyS2.Shared.Plugins;

namespace Grab;

[PluginMetadata(Id = "Grab", Version = "1.0.0", Name = "Grab", Author = "m0rtyyy!!", Description = "Levitation power: grab players and physics objects with your crosshair (gravity gun mode via /grab).")]
public class Grab(ISwiftlyCore core) : BasePlugin(core)
{
    public IServiceProvider? ServiceProvider;

    public override void ConfigureSharedInterface(IInterfaceManager interfaceManager)
    {
    }

    public override void UseSharedInterface(IInterfaceManager interfaceManager)
    {
    }

    public override void Load(bool hotReload)
    {
        Core.Configuration
            .InitializeJsonWithModel<GrabConfig>("config.jsonc", "Main")
            .Configure(builder =>
            {
                builder.AddJsonFile("config.jsonc", optional: false, reloadOnChange: true);
            });

        ServiceCollection services = new();
        services.AddSwiftly(Core)
                .AddSingleton<GrabService>()
                .AddOptionsWithValidateOnStart<GrabConfig>()
                .BindConfiguration("Main");

        ServiceProvider = services.BuildServiceProvider();

        _ = ServiceProvider.GetRequiredService<GrabService>();
    }

    public override void Unload()
    {
        ServiceProvider?.GetService<GrabService>()?.Unregister();
    }
}
