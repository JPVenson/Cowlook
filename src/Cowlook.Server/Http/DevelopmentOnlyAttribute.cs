namespace Cowlook.Server.Http;

/// <summary>Marks a controller that does not exist outside the development environment.</summary>
[AttributeUsage(AttributeTargets.Class)]
internal sealed class DevelopmentOnlyAttribute : Attribute;
