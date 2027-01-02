using System.Reflection;
using System.Text.RegularExpressions;
using Cowlook.Client.Core.Services;
using Cowlook.Contracts;
using Cowlook.Core.Repositories;
using Cowlook.Persistence;
using Cowlook.Server.Controllers;
using Cowlook.Server.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.RateLimiting;
using Xunit;

namespace Cowlook.Tests;

/// <summary>The rules of architecture/14-layered-architecture.md. The compiler checks the project references (D-63).</summary>
public sealed partial class ArchitectureTests
{
    private static readonly Assembly Server = typeof(ApiControllerBase).Assembly;
    private static readonly Type[] Controllers =
        [.. Server.GetTypes().Where(type => type.IsAssignableTo(typeof(ControllerBase)) && !type.IsAbstract)];

    private static readonly string[] ComponentProjects = ["Cowlook.Client", "Cowlook.Server"];

    [Fact]
    public void Only_the_repository_interfaces_lead_into_the_store()
    {
        // Context, entities and repositories are internal, so no other layer can use them even by mistake.
        var visible = typeof(IDatabaseStartup).Assembly.GetExportedTypes()
            .Where(type => type.Namespace != "Cowlook.Persistence.Migrations");
        Assert.Equal([nameof(IDatabaseStartup), nameof(ISingleInstanceLock), nameof(PersistenceServiceCollectionExtensions)],
            visible.Select(type => type.Name).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void The_context_declares_tables_and_no_operations()
    {
        var methods = typeof(CowlookDbContext)
            .GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
            .Where(method => !method.IsSpecialName && !method.Name.Contains('<', StringComparison.Ordinal));
        Assert.Equal("OnModelCreating", Assert.Single(methods).Name);
    }

    [Fact]
    public void Only_the_known_lookups_work_without_a_scope()
    {
        var sources = Directory.EnumerateFiles(Path.Combine(RepositoryRoot(), "src", "Cowlook.Persistence"), "*.cs", SearchOption.AllDirectories)
            .Where(path => Path.GetFileName(path) != "UnscopedQuery.cs").Select(File.ReadAllText).ToArray();
        Assert.All(sources, source => Assert.DoesNotContain("IgnoreQueryFilters", source, StringComparison.Ordinal));
        Assert.Equal(["DMARC reports about days long ago", "accounts nobody uses any more", "accounts of a back end at start-up", "accounts of another back end",
            "drafts nobody has written in", "drafts whose copy is out of date", "every token from before a restore", "folders that are gone for long",
            "how many grants the server holds", "how many messages wait", "how many people there are", "how many sessions are open", "messages of unknown fate that have arrived", "operations that ended long ago",
            "pictures no signature shows",
            "sessions past a time limit", "sessions that ended long ago", "the operator asks who is here", "what comes back from a snooze", "what is cleared away once a day", "what is due to be sent", "what was on its way before a restore",
            "where the server looks for DMARC reports", "whether anybody is known", "which grants the server holds", "which messages on the disk are still to be sent", "who has published a key", "who is signing in", "who is told about news", "whose calendar is published there", "whose cookie is this",
            "whose directories are on the disk", "whose messages are on the disk", "whose messages have not left", "whose uploads are on the disk"],
            sources.SelectMany(source => UnscopedReason().Matches(source)).Select(match => match.Groups[1].Value).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Core_knows_neither_the_web_nor_the_database()
    {
        Assert.All(typeof(IUnitOfWork).Assembly.GetReferencedAssemblies(), reference => Assert.True(
            reference.Name is "Cowlook.Contracts" or "NodaTime" || reference.Name!.StartsWith("System", StringComparison.Ordinal), reference.Name));
    }

    [Fact]
    public void Controllers_depend_on_services_and_never_on_repositories()
    {
        Assert.NotEmpty(Controllers);
        Assert.All(Controllers.SelectMany(ConstructorParameters), parameter => Assert.True(
            parameter.Namespace!.StartsWith("Cowlook.Server.Services", StringComparison.Ordinal)
            || parameter == typeof(Core.Configuration.SecurityOptions) || parameter == typeof(Core.Configuration.BackEndOptions), parameter.FullName));
    }

    [Fact]
    public void Only_services_depend_on_repositories()
    {
        var users = Server.GetTypes().Where(type => type.IsClass
            && ConstructorParameters(type).Any(parameter => parameter.Namespace == typeof(IUnitOfWork).Namespace
                && parameter.IsInterface));
        Assert.All(users, type => Assert.StartsWith("Cowlook.Server.Services", type.Namespace, StringComparison.Ordinal));
    }

    [Fact]
    public void Every_controller_is_part_of_the_api_or_brings_its_own_protection()
    {
        foreach (var controller in Controllers.Where(type => !type.IsAssignableTo(typeof(ApiControllerBase))))
        {
            if (controller == typeof(ContentController))
            {
                // The browser opens these addresses by itself, so they need the session and only read.
                Assert.NotNull(controller.GetCustomAttribute<ContentEndpointAttribute>());
                Assert.All(controller.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly),
                    action => Assert.NotNull(action.GetCustomAttribute<HttpGetAttribute>()));
                continue;
            }

            if (controller == typeof(MailcowSignInController) || controller == typeof(AccountLinkController))
            {
                // The browser navigates there. The single-use state protects the answer (D-69), and both ways are limited.
                Assert.NotNull(controller.GetCustomAttribute<EnableRateLimitingAttribute>());
                continue;
            }

            if (controller == typeof(ReportsController))
            {
                // Browsers send reports by themselves, without a session. They are limited in number and size.
                Assert.NotNull(controller.GetCustomAttribute<EnableRateLimitingAttribute>());
                Assert.All(controller.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly),
                    action => Assert.NotNull(action.GetCustomAttribute<RequestSizeLimitAttribute>()));
                continue;
            }

            if (controller == typeof(KeyDirectoryController))
            {
                // Public keys are for everybody. Their owners decide whether they lie there.
                Assert.NotNull(controller.GetCustomAttribute<EnableRateLimitingAttribute>());
                Assert.All(controller.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly), action => Assert.IsType<HttpGetAttribute>(action.GetCustomAttribute<HttpMethodAttribute>()));
                continue;
            }

            if (controller == typeof(PublishedCalendarsController))
            {
                // Whoever has the secret of a published calendar may read it, and nothing else can be done there.
                Assert.NotNull(controller.GetCustomAttribute<EnableRateLimitingAttribute>());
                Assert.IsType<HttpGetAttribute>(Assert.Single(controller.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)).GetCustomAttribute<HttpMethodAttribute>());
                continue;
            }

            Assert.Equal(typeof(DevelopmentSignInController), controller);
            var action = Assert.Single(controller.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly));
            Assert.NotNull(action.GetCustomAttribute<ServiceFilterAttribute<SignInFormFilter>>());
        }

        Assert.NotNull(typeof(ApiControllerBase).GetCustomAttribute<ApiEndpointAttribute>());
    }

    [Fact]
    public void Components_keep_their_code_behind_and_use_services_only()
    {
        var root = RepositoryRoot();
        var components = ComponentProjects.SelectMany(project => Directory.EnumerateFiles(Path.Combine(root, "src", project), "*.razor", SearchOption.AllDirectories))
            .Where(path => Path.GetFileName(path) != "_Imports.razor").ToArray();
        Assert.NotEmpty(components);
        Assert.All(components, path =>
        {
            Assert.DoesNotContain("@code", File.ReadAllText(path), StringComparison.Ordinal);
            Assert.True(File.Exists(path + ".cs"), $"{path} has no code-behind file.");
            Assert.DoesNotContain("Cowlook.Client.Core.Repositories", File.ReadAllText(path + ".cs"), StringComparison.Ordinal);
        });
    }

    /// <summary>
    /// A section is made anew when it gets another delegate, and what a person was typing is gone. In markup with variables that happens
    /// with every rendering, so a section is always all there is in its component.
    /// </summary>
    [Fact]
    public void Sections_are_components_of_their_own()
    {
        var root = RepositoryRoot();
        var sections = ComponentProjects.SelectMany(project => Directory.EnumerateFiles(Path.Combine(root, "src", project), "*.razor", SearchOption.AllDirectories))
            .Select(path => (Path: path, Markup: File.ReadAllText(path).Trim())).Where(file => file.Markup.Contains("<SectionContent", StringComparison.Ordinal)).ToArray();
        Assert.NotEmpty(sections);
        Assert.All(sections, file => Assert.True(file.Markup.StartsWith("<SectionContent", StringComparison.Ordinal) && file.Markup.EndsWith("</SectionContent>", StringComparison.Ordinal), file.Path));
    }

    [Fact]
    public void Browser_assemblies_have_no_transitive_server_dependencies()
    {
        var browser = typeof(Cowlook.Client.Routes).Assembly;
        foreach (var assembly in new[] { browser, typeof(IMailService).Assembly, typeof(CowlookJsonContext).Assembly })
        {
            foreach (var name in assembly.GetReferencedAssemblies().Select(reference => reference.Name!))
            {
                if (name.StartsWith("Cowlook.", StringComparison.Ordinal))
                {
                    Assert.True(name == "Cowlook.Contracts" || (assembly == browser && name == "Cowlook.Client.Core"), name);
                }

                if (assembly != browser)
                {
                    Assert.DoesNotContain("Microsoft.AspNetCore.Components", name);
                    Assert.DoesNotContain("Microsoft.JSInterop", name);
                }
            }
        }
    }

    [Fact]
    public void Style_sheets_close_every_block()
    {
        // A browser says nothing about it, and everything after the mistake silently belongs to a rule for phones.
        var sheets = Directory.EnumerateFiles(Path.Combine(RepositoryRoot(), "src"), "*.css", SearchOption.AllDirectories)
            .Where(path => !path.Contains("/bin/", StringComparison.Ordinal) && !path.Contains("/obj/", StringComparison.Ordinal)).ToArray();
        Assert.NotEmpty(sheets);
        Assert.All(sheets, path => Assert.Equal((path, 0), (path, File.ReadAllText(path).Sum(sign => sign == '{' ? 1 : sign == '}' ? -1 : 0))));
    }

    [GeneratedRegex("""\.Unscoped\("([^"]+)"\)""")]
    private static partial Regex UnscopedReason();

    private static IEnumerable<Type> ConstructorParameters(Type type) =>
        type.GetConstructors().SelectMany(constructor => constructor.GetParameters()).Select(parameter => parameter.ParameterType);

    internal static string RepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Cowlook.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new DirectoryNotFoundException("Could not locate the repository root.");
    }
}
