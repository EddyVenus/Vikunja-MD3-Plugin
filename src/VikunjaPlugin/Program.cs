using MacroDeck.Plugin.Hosting;
using MacroDeck.Plugin.Serilog;
using Microsoft.Extensions.DependencyInjection;
using VikunjaPlugin;
using VikunjaPlugin.Api;
using VikunjaPlugin.Widgets;

// Identity, description and icon are not set here: they come from manifest.json at the content root.
// Strings is generated from Localization/*.resx, so UseLocalization is what makes every LocalizedString
// below resolve in the user's language rather than falling back to its key.
var builder = MacroDeckPlugin.CreatePlugin(args)
	.UseMacroDeckLogging()
	.UseLocalization(Strings.LocalizationCatalog)
	.RegisterIntegration<PluginIntegration>();

builder.Services.AddVikunjaApi();
builder.Services.AddSingleton<TaskStores>();
builder.Services.AddHostedService(services => services.GetRequiredService<TaskStores>());

var plugin = builder.Build();

await plugin.RunAsync();
