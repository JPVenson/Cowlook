using Cowlook.Client.Core;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using Microsoft.Extensions.DependencyInjection;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped(_ => new HttpClient { BaseAddress = new Uri(builder.HostEnvironment.BaseAddress) });
builder.Services.AddScoped<MailApi>();
builder.Services.AddScoped<IMailRepository>(services =>
    new MailApiRepository(services.GetRequiredService<MailApi>()));
builder.Services.AddScoped<MailStore>(services =>
{
    var navigation = services.GetRequiredService<NavigationManager>();
    return MailStore.Create(services.GetRequiredService<IMailRepository>(),
        () => navigation.NavigateTo(Cowlook.Contracts.Routes.Login, forceLoad: true, replace: true));
});
builder.Services.AddScoped<IMailService>(services => services.GetRequiredService<MailStore>());
await builder.Build().RunAsync();
