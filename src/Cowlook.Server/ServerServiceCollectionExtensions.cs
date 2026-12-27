using System.Text.Json.Serialization;
using Cowlook.Contracts;
using Cowlook.Persistence;
using Cowlook.Server.Configuration;
using Cowlook.Server.Http;
using Cowlook.Server.Services;
using Cowlook.Server.Services.Development;
using Microsoft.AspNetCore.Mvc;

namespace Cowlook.Server;

/// <summary>The composition root: one method per layer.</summary>
internal static class ServerServiceCollectionExtensions
{
    public static IServiceCollection AddCowlookServices(this IServiceCollection services, CowlookOptions options)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(options.Hosting);
        services.AddSingleton(options.Session);
        services.AddScoped<ISessionService, SessionService>();
        services.AddScoped<IPrincipalService, PrincipalService>();
        services.AddScoped<IAccountService, AccountService>();
        services.AddScoped<IFolderService, FolderService>();
        services.AddScoped<ISettingsService, SettingsService>();
        services.AddScoped<IBootstrapService, BootstrapService>();
        services.AddSingleton<SystemScopeRunner>();
        services.AddHostedService<SingleInstanceGuard>();
        return services;
    }

    /// <summary>The fictional mailbox and its sign-in. They do not exist outside the development environment.</summary>
    public static IServiceCollection AddDevelopmentPreview(this IServiceCollection services)
    {
        services.AddDevelopmentMailbox();
        services.AddScoped<IDevelopmentMailboxService, DevelopmentMailboxService>();
        services.AddScoped<IDevelopmentSignInService, DevelopmentSignInService>();
        services.AddScoped<SignInFormFilter>();
        services.AddHostedService<DevelopmentMailboxStartup>();
        return services;
    }

    public static IServiceCollection AddCowlookApi(this IServiceCollection services, bool isDevelopment)
    {
        services.AddScoped<ApiRequestFilter>();
        services.AddControllers(options =>
        {
            if (!isDevelopment)
            {
                options.Conventions.Add(new WithoutDevelopmentControllers());
            }
        }).AddJsonOptions(options =>
        {
            options.JsonSerializerOptions.TypeInfoResolverChain.Insert(0, CowlookJsonContext.Default);
            options.JsonSerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
        });
        services.Configure<ApiBehaviorOptions>(options => options.InvalidModelStateResponseFactory = ApiProblems.FromModelState);
        return services;
    }
}
