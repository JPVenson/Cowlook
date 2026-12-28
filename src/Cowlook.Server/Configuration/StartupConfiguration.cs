using System.Diagnostics.CodeAnalysis;
using Cowlook.Core.Configuration;
using Microsoft.Extensions.Configuration.EnvironmentVariables;

namespace Cowlook.Server.Configuration;

/// <summary>Loads, checks and reports the configuration before anything else exists.</summary>
internal static class StartupConfiguration
{
    /// <returns>The options, or null with the exit code if the process ends here.</returns>
    public static (CowlookOptions? Options, ConfigurationProcess Process, int ExitCode) Load(WebApplicationBuilder builder, string[] args)
    {
        if (StartupArguments.Parse(args) is not { } arguments)
        {
            Console.Error.WriteLine(StartupArguments.Usage);
            return (null, default, ExitCodes.Usage);
        }

        var isValid = TryLoad(builder.Configuration, builder.Environment, arguments, Console.Out, out var options);
        return (isValid && !arguments.IsCheckOnly ? options : null, arguments.Process, isValid ? ExitCodes.Success : ExitCodes.InvalidConfiguration);
    }

    public static bool TryLoad(ConfigurationManager configuration, IHostEnvironment environment, StartupArguments arguments,
        TextWriter output, [NotNullWhen(true)] out CowlookOptions? options)
    {
        var findings = new List<ConfigurationFinding>();
        if (!TryAddInstallationFile(configuration, arguments, findings))
        {
            // Without the file every other finding would only say that something is missing.
            options = null;
            ConfigurationReport.WriteHeader(output, configuration, environment.EnvironmentName, arguments.Process);
            ConfigurationReport.WriteFindings(output, findings);
            ConfigurationReport.WriteResult(output, findings.Count, warnings: 0, isAccepted: false);
            return false;
        }

        var reader = new ConfigurationReader(configuration, findings);
        options = new CowlookOptionsBinder(configuration, reader, arguments.RootDirectory, environment.IsDevelopment()).Bind();
        new FileChecks(findings, reader, arguments.Process, environment.IsDevelopment(), TimeProvider.System).Check(options);

        var errors = findings.Count(finding => finding.IsError);
        var isAccepted = errors == 0 && !(arguments.IsStrict && findings.Count != 0);
        ConfigurationReport.WriteHeader(output, configuration, environment.EnvironmentName, arguments.Process);
        ConfigurationReport.WriteFindings(output, findings);
        if (arguments.PrintsSettings)
        {
            ConfigurationReport.WriteSettings(output, reader.Settings);
        }

        if (isAccepted)
        {
            ConfigurationReport.WriteSummary(output, options, reader.Settings);
        }

        if (arguments.IsCheckOnly || !isAccepted)
        {
            ConfigurationReport.WriteResult(output, errors, findings.Count - errors, isAccepted);
        }

        return isAccepted;
    }

    /// <returns>False if there should be a file and it cannot be used.</returns>
    private static bool TryAddInstallationFile(
        ConfigurationManager configuration, StartupArguments arguments, List<ConfigurationFinding> findings)
    {
        // An empty name declares that there is no file. Without a name the usual place is tried.
        var usual = $"{arguments.RootDirectory}/config/cowlook.json";
        var path = arguments.ConfigurationFile ?? (File.Exists(usual) ? usual : "");
        if (path.Length == 0)
        {
            return true;
        }

        if (InstallationFile.Read(path, findings) is not { } file)
        {
            return false;
        }

        foreach (var section in file.Sections
            .Where(section => !section.Equals(ConfigurationReader.Root, StringComparison.OrdinalIgnoreCase)
                && !section.Equals("Logging", StringComparison.OrdinalIgnoreCase)))
        {
            findings.Add(new(IsError: false, "CFG140", section, "is not part of cowlook's configuration and has no effect",
                $"{file.Name}:{file.FindLine(section)}"));
        }

        file.KeepOnly(ConfigurationReader.Root, "Logging:LogLevel");

        // Environment variables are stronger than the file, and the file is stronger than what ships in the image.
        var sources = ((IConfigurationBuilder)configuration).Sources;
        var variables = sources.LastOrDefault(source => source is EnvironmentVariablesConfigurationSource { Prefix: null or "" });
        sources.Insert(variables is null ? sources.Count : sources.IndexOf(variables), file);
        return true;
    }
}
