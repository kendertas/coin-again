using System.Reflection;
namespace Portfolio;

public static class AppVersion
{
    public static string Number { get; } = typeof(AppVersion).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion;
}
