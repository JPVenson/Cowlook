using System.Xml.Linq;
using System.Reflection;
using Cowlook.Persistence;
using Cowlook.Persistence.Configurations;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Cowlook.Tests;

public sealed class ArchitectureTests
{
    [Fact]
    public void Blazor_pages_keep_behavior_in_matching_code_behind_files()
    {
        var root = RepositoryRoot();
        var roots = new[]
        {
            Path.Combine(root, "src", "Cowlook.Client"),
            Path.Combine(root, "src", "Cowlook.Server", "Components")
        };
        foreach (var razor in roots.SelectMany(path => Directory.EnumerateFiles(path, "*.razor", SearchOption.AllDirectories))
            .Where(path => !string.Equals(Path.GetFileName(path), "_Imports.razor", StringComparison.Ordinal)))
        {
            var markup = File.ReadAllText(razor);
            Assert.DoesNotContain("@code", markup, StringComparison.Ordinal);
            Assert.True(File.Exists(Path.ChangeExtension(razor, ".razor.cs")),
                $"{Path.GetRelativePath(root, razor)} must have a matching code-behind file.");
        }
    }

    [Fact]
    public void The_solution_has_explicit_server_layers_and_repository_boundary()
    {
        var root = RepositoryRoot();
        Assert.True(Directory.Exists(Path.Combine(root, "src", "Cowlook.Server", "Controllers")));
        Assert.True(Directory.Exists(Path.Combine(root, "src", "Cowlook.Server", "Services")));
        var repositories = Path.Combine(root, "src", "Cowlook.Persistence", "Repositories");
        Assert.True(Directory.Exists(repositories));
        Assert.NotEmpty(Directory.EnumerateFiles(repositories, "*.cs", SearchOption.AllDirectories));
    }

    [Fact]
    public void Persistence_context_is_an_ef_core_context()
    {
        Assert.True(typeof(DbContext).IsAssignableFrom(typeof(CowlookDbContext)));
    }

    [Fact]
    public void Persistence_entities_use_explicit_type_configurations()
    {
        var configurationTypes = typeof(CowlookDbContext).Assembly.GetTypes()
            .Where(type => type.Namespace == "Cowlook.Persistence.Configurations")
            .Where(type => !type.IsAbstract)
            .Where(type => type.GetInterfaces().Any(contract => contract.IsGenericType
                && contract.GetGenericTypeDefinition() == typeof(IEntityTypeConfiguration<>)))
            .ToArray();

        Assert.Equal(5, configurationTypes.Length);
        Assert.Contains(typeof(PrincipalEntityConfiguration), configurationTypes);
        Assert.Contains(typeof(AccountEntityConfiguration), configurationTypes);
        Assert.Contains(typeof(FolderEntityConfiguration), configurationTypes);
        Assert.Contains(typeof(UserSettingsEntityConfiguration), configurationTypes);
        Assert.Contains(typeof(SessionEntityConfiguration), configurationTypes);

        var options = new DbContextOptionsBuilder<CowlookDbContext>()
            .UseInMemoryDatabase("architecture-config")
            .Options;
        using var context = new CowlookDbContext(options);
        Assert.NotNull(context.Model.FindEntityType(typeof(PrincipalEntity))?.FindProperty(nameof(PrincipalEntity.Name)));
        Assert.Equal(320, context.Model.FindEntityType(typeof(PrincipalEntity))
            ?.FindProperty(nameof(PrincipalEntity.Name))?.GetMaxLength());
        Assert.Equal(64, context.Model.FindEntityType(typeof(SessionEntity))
            ?.FindProperty(nameof(SessionEntity.SecretHash))?.GetMaxLength());
    }

    [Fact]
    public void Db_context_exposes_sets_and_configuration_only()
    {
        var allowed = new HashSet<string>(StringComparer.Ordinal)
        {
            "OnConfiguring", "OnModelCreating"
        };
        var methods = typeof(CowlookDbContext).GetMethods(
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
            .Where(method => !method.IsSpecialName)
            .Select(method => method.Name)
            .ToArray();

        Assert.All(methods, method => Assert.Contains(method, allowed));
    }

    [Fact]
    public void Client_core_exposes_service_and_repository_abstractions()
    {
        var clientAssembly = typeof(Cowlook.Client.Core.MailStore).Assembly;
        var repository = clientAssembly.GetType("Cowlook.Client.Core.IMailRepository");
        var service = clientAssembly.GetType("Cowlook.Client.Core.IMailService");
        var repositoryImplementation = clientAssembly.GetType("Cowlook.Client.Core.MailApiRepository");

        Assert.NotNull(repository);
        Assert.NotNull(service);
        Assert.NotNull(repositoryImplementation);
        Assert.True(repository!.IsInterface);
        Assert.True(service!.IsInterface);
        Assert.True(repository.IsAssignableFrom(repositoryImplementation));
    }

    [Fact]
    public void Layer_project_references_do_not_point_inward_or_sideways()
    {
        var root = RepositoryRoot();
        AssertProjectReferencesOnly(root, "Cowlook.Core", "Cowlook.Contracts");
        AssertProjectReferencesOnly(root, "Cowlook.Persistence", "Cowlook.Contracts", "Cowlook.Core");
        AssertProjectReferencesOnly(root, "Cowlook.Client.Core", "Cowlook.Contracts");
    }

    [Fact]
    public void Controllers_delegate_to_services_instead_of_storage_or_minimal_results()
    {
        var root = RepositoryRoot();
        var controllers = Path.Combine(root, "src", "Cowlook.Server", "Controllers");
        foreach (var file in Directory.EnumerateFiles(controllers, "*.cs", SearchOption.AllDirectories))
        {
            var source = File.ReadAllText(file);
            Assert.DoesNotContain("CowlookDbContext", source, StringComparison.Ordinal);
            Assert.DoesNotContain("Results.", source, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Application_services_do_not_construct_with_an_ef_context()
    {
        var services = typeof(Cowlook.Server.Services.ICowlookApplicationService).Assembly
            .GetTypes()
            .Where(type => type.IsClass && !type.IsAbstract
                && type.Namespace?.StartsWith("Cowlook.Server.Services", StringComparison.Ordinal) == true)
            .ToArray();

        Assert.NotEmpty(services);
        foreach (var service in services)
        {
            foreach (var constructor in service.GetConstructors())
            {
                Assert.DoesNotContain(constructor.GetParameters(), parameter =>
                    parameter.ParameterType == typeof(CowlookDbContext)
                    || parameter.ParameterType.IsSubclassOf(typeof(CowlookDbContext)));
            }
        }
    }

    private static void AssertProjectReferencesOnly(string root, string project, params string[] allowed)
    {
        var path = Path.Combine(root, "src", project, $"{project}.csproj");
        var document = XDocument.Load(path);
        var references = document.Descendants("ProjectReference")
            .Select(element => NormalizeProjectName((string?)element.Attribute("Include")))
            .Where(name => name.StartsWith("Cowlook.", StringComparison.Ordinal))
            .ToArray();
        Assert.NotEmpty(references);
        Assert.All(references, reference => Assert.Contains(reference, allowed));
    }

    private static string NormalizeProjectName(string? include)
    {
        var path = (include ?? string.Empty).Replace('\\', '/');
        return Path.GetFileNameWithoutExtension(path);
    }

    private static string RepositoryRoot()
    {
        foreach (var start in new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory() })
        {
            var directory = new DirectoryInfo(start);
            while (directory is not null)
            {
                if (File.Exists(Path.Combine(directory.FullName, "Cowlook.slnx")))
                {
                    return directory.FullName;
                }

                directory = directory.Parent;
            }
        }

        throw new DirectoryNotFoundException("Could not locate the Cowlook repository root.");
    }
}
