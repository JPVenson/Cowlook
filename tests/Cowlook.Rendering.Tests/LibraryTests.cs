using System.Reflection;
using AngleSharp.Css.Parser;
using AngleSharp.Html.Parser;
using Cowlook.Core.Rendering;
using Ganss.Xss;
using MimeKit;
using Xunit;

namespace Cowlook.Rendering.Tests;

public sealed class LibraryTests
{
    [Fact]
    public void A_parsing_library_changes_only_together_with_the_pipeline_version()
    {
        // A different version may render differently. Raise RenderingLimits.PipelineVersion, then correct this line.
        Assert.Equal((1, "1.11.3", "1.6.1", "11.0.103", "5.2.0.0"), (RenderingLimits.PipelineVersion, VersionOf(typeof(HtmlParser)),
            VersionOf(typeof(CssParser)), VersionOf(typeof(HtmlSanitizer)), VersionOf(typeof(MimeMessage))));
    }

    [Fact]
    public void The_sanitiser_has_the_fix_for_the_advisory_of_december_2026() =>
        Assert.True(Version.Parse(VersionOf(typeof(HtmlSanitizer))) >= new Version(11, 0, 103));

    [Fact]
    public void Only_the_registration_is_public() =>
        Assert.Equal([typeof(RenderingServiceCollectionExtensions)], typeof(RenderingServiceCollectionExtensions).Assembly.GetExportedTypes());

    [Fact]
    public void The_contracts_show_no_type_of_a_library_but_that_for_time()
    {
        var types = typeof(IMessageRenderer).Assembly.GetExportedTypes().Where(type => type.Namespace == typeof(IMessageRenderer).Namespace).ToArray();
        Assert.True(types.Length > 20);
        Assert.All(typeof(IMessageRenderer).Assembly.GetReferencedAssemblies(), reference => Assert.True(
            reference.Name is "Cowlook.Contracts" or "NodaTime" || reference.Name!.StartsWith("System", StringComparison.Ordinal), reference.Name));
    }

    private static string VersionOf(Type type) =>
        type.Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+')[0];
}
