using System.Text.Json;
using System.Text.Json.Serialization;
using Cowlook.Contracts;
using Cowlook.Core.Configuration;
using Cowlook.Core.Credentials;
using Cowlook.Persistence;
using Cowlook.Providers.Mailcow;
using Cowlook.Server.Configuration;
using Cowlook.Server.Http;
using Cowlook.Server.Services;
using Cowlook.Server.Services.Development;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;

namespace Cowlook.Server;

/// <summary>The composition root: one method per layer.</summary>
internal static class ServerServiceCollectionExtensions
{
    public static IServiceCollection AddCowlookServices(this IServiceCollection services, CowlookOptions options)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(options);
        services.AddSingleton(options.Hosting);
        services.AddSingleton(options.Session);
        services.AddSingleton(options.Ui);
        services.AddSingleton(options.Security);
        services.Configure<ForwardedHeadersOptions>(headers =>
        {
            headers.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost;
            headers.ForwardLimit = 1;
            headers.AllowedHosts = [options.Hosting.PublicUrl.Host];
            headers.KnownProxies.Clear();
            headers.KnownIPNetworks.Clear();
            foreach (var network in options.Hosting.TrustedProxies)
            {
                headers.KnownIPNetworks.Add(network);
            }
        });
        services.AddScoped<ISessionService, SessionService>();
        services.AddScoped<IPrincipalService, PrincipalService>();
        services.AddScoped<IAccountService, AccountService>();
        services.AddScoped<IFolderService, FolderService>();
        services.AddScoped<ISettingsService, SettingsService>();
        services.AddScoped<IStateService, StateService>();
        services.AddScoped<IBootstrapService, BootstrapService>();
        services.AddSingleton<AppPasswordProtector>();
        services.AddScoped<IBackEndCredentialProvider, AppPasswordCredentialProvider>();
        services.AddScoped<IAccessService, AccessService>();
        services.AddSingleton(options.Retention);
        services.AddHostedService<SessionSweeper>();
        services.AddSingleton<SystemScopeRunner>();
        services.AddHostedService<SingleInstanceGuard>();
        return services;
    }

    /// <summary>Sign-in through mailcow and the exchange with the broker.</summary>
    public static IServiceCollection AddMailcowAccess(this IServiceCollection services, BackEndOptions backEnd, BrokerOptions broker)
    {
        services.AddSingleton(backEnd);
        services.AddBrokerClient(broker, SecretReader.Read(broker.TokenFile));
        services.AddScoped<IMailcowSignInService, MailcowSignInService>();
        services.AddSingleton<GrantSynchronizer>();
        services.AddHostedService(provider => provider.GetRequiredService<GrantSynchronizer>());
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

    public static IServiceCollection AddCowlookApi(this IServiceCollection services, bool isDevelopment, bool hasMailcow)
    {
        services.AddControllers(options =>
        {
            if (!isDevelopment)
            {
                options.Conventions.Add(new WithoutDevelopmentControllers());
            }

            if (!hasMailcow)
            {
                options.Conventions.Add(new WithoutMailcowSignIn());
            }
        }).AddJsonOptions(options =>
        {
            ConfigureJson(options.JsonSerializerOptions);

            // A misspelt member of a request is an error of the caller, not something to ignore.
            options.JsonSerializerOptions.UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow;
        });

        // The OpenAPI generator reads these options and not those of MVC.
        services.ConfigureHttpJsonOptions(options => ConfigureJson(options.SerializerOptions));
        services.Configure<ApiBehaviorOptions>(options => options.InvalidModelStateResponseFactory = ApiProblems.FromModelState);
        services.AddRateLimiter(RateLimits.Configure);
        services.AddOpenApi(ApiDescription.DocumentName, ApiDescription.Configure);
        return services;
    }

    private static void ConfigureJson(JsonSerializerOptions options)
    {
        options.TypeInfoResolverChain.Insert(0, CowlookJsonContext.Default);
        options.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
        options.NumberHandling = JsonNumberHandling.Strict;
    }
}
