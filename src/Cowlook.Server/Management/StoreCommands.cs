using System.Data.Common;
using Cowlook.Core.Repositories;
using Cowlook.Persistence;
using Cowlook.Server.Configuration;
using Cowlook.Server.Services.Operations;

namespace Cowlook.Server.Management;

/// <summary>Runs <c>migrate</c> and <c>restore-finalize</c>. The lock of the database keeps them away from a running server.</summary>
internal static class StoreCommands
{
    public static async Task<int> RunAsync(IServiceCollection services, StoreCommand command, TextWriter output)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<RestoreFinalizer>();
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var startup = scope.ServiceProvider.GetRequiredService<IDatabaseStartup>();
        try
        {
            if (command != StoreCommand.ShowSchema && !await startup.PrepareAsync(CancellationToken.None))
            {
                return ExitCodes.Unavailable;
            }

            if (command == StoreCommand.FinalizeRestore)
            {
                var held = await scope.ServiceProvider.GetRequiredService<RestoreFinalizer>().RunAsync(CancellationToken.None);
                output.WriteLine($"The restored data can be used. {held} messages wait until their authors decide whether they were sent.");
                return ExitCodes.Success;
            }

            var (applied, newest) = await startup.GetSchemaAsync(CancellationToken.None);
            output.WriteLine($"Database: {applied ?? "empty"}");
            output.WriteLine($"This build: {newest}");
            return ExitCodes.Success;
        }
        catch (DbException exception)
        {
            Console.Error.WriteLine($"The database could not be used: {exception.Message}");
            return ExitCodes.Unavailable;
        }
    }
}
