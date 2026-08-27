using System.Reflection;

namespace PCDiagnostics.Contracts;

/// <summary>The version string shown in the setup wizards and the dashboard footer. Reads the
/// entry assembly's informational version, which Directory.Build.props stamps with the shared
/// Version plus a build timestamp — so every exe reports both what it is and when it was built.</summary>
public static class AppVersion
{
    public static string Display { get; } = "v" +
        (Assembly.GetEntryAssembly()?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
         ?? "unknown");
}
