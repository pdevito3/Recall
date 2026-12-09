namespace Recall.UnitTests.AppHost;

using System.Text.RegularExpressions;
using System.Xml.Linq;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Testing;
using Recall.AppHost;
using Recall.AppHost.AuthProviders;
using Shouldly;

[NotInParallel([TestConstraints.HostEnvironment, TestConstraints.StaticLogger])]
public partial class AppHostPinTests
{
    public static IEnumerable<string> ProviderNames => AuthProviderCatalog.All.Select(provider => provider.Name);

    [Test]
    public void each_aspire_package_has_the_version_of_the_apphost_sdk()
    {
        // Arrange
        var root = FindRepositoryRoot();
        var sdk = XDocument.Load(Path.Combine(root, "Recall.AppHost", "Recall.AppHost.csproj"))
            .Root!.Attribute("Sdk")!.Value;
        var sdkVersion = sdk.Split('/')[1];

        // Act
        var otherVersions = XDocument.Load(Path.Combine(root, "Directory.Packages.props"))
            .Descendants("PackageVersion")
            .Where(package => package.Attribute("Include")!.Value.StartsWith("Aspire.", StringComparison.Ordinal))
            .Where(package => !IsTheSdkVersionOrItsPreview(package.Attribute("Version")!.Value, sdkVersion))
            .Select(package => $"{package.Attribute("Include")!.Value} {package.Attribute("Version")!.Value}");

        // Assert
        otherVersions.ShouldBeEmpty(
            $"Each Aspire.* package in Directory.Packages.props must have the version of {sdk} in Recall.AppHost.csproj, or that version with a -preview suffix. " +
            "Run `aspire update`, or set these packages to the SDK version");
    }

    [Test]
    [Arguments("13.6.5", true)]
    [Arguments("13.6.5-preview.1.26101.1", true)]
    [Arguments("13.6.4", false)]
    [Arguments("13.6.50", false)]
    [Arguments("13.6.5-rc.1", false)]
    [Arguments("13.6.50-preview.1", false)]
    public void an_aspire_package_has_the_sdk_version_or_its_preview(string version, bool accepted)
    {
        // Act
        var result = IsTheSdkVersionOrItsPreview(version, "13.6.5");

        // Assert
        result.ShouldBe(accepted);
    }

    [Test]
    [MethodDataSource(nameof(ProviderNames))]
    public async Task no_resource_of_a_run_has_a_persistent_container(string provider)
    {
        // Act
        await using var builder = await CreateRunAsync(provider);

        // Assert
        builder.Resources
            .Where(resource => resource.Annotations.OfType<ContainerLifetimeAnnotation>()
                .Any(lifetime => lifetime.Lifetime == ContainerLifetime.Persistent))
            .Select(resource => resource.Name)
            .ShouldBeEmpty("A persistent container keeps its state between restarts of the AppHost. Remove WithLifetime(ContainerLifetime.Persistent)");
    }

    [Test]
    [MethodDataSource(nameof(ProviderNames))]
    public async Task each_added_container_has_an_exact_patch_tag(string provider)
    {
        // Act
        await using var builder = await CreateRunAsync(provider);

        // Assert
        // An integration such as AddPostgres pins its own image scheme. AddContainer gives a plain ContainerResource.
        builder.Resources
            .Where(resource => resource.GetType() == typeof(ContainerResource))
            .SelectMany(resource => resource.Annotations.OfType<ContainerImageAnnotation>()
                .Where(image => image.Tag is null || !ExactPatchTag().IsMatch(image.Tag))
                .Select(image => $"{resource.Name}: {image.Image}:{image.Tag}"))
            .ShouldBeEmpty("Give each AddContainer image an exact x.y.z tag in its provider class, as the ZeroFactor class does. A tag such as latest or 26.0 floats");
    }

    [Test]
    [MethodDataSource(nameof(ProviderNames))]
    public async Task each_postgres_container_has_an_exact_minor_tag(string provider)
    {
        // Act
        await using var builder = await CreateRunAsync(provider);

        // Assert
        // Postgres numbers a release major.minor, so 17.6 is exact and 17 floats. WithImageTag(Config.PostgresImageTag) sets it.
        builder.Resources
            .OfType<PostgresServerResource>()
            .SelectMany(resource => resource.Annotations.OfType<ContainerImageAnnotation>()
                .Where(image => image.Tag is null || !ExactPostgresTag().IsMatch(image.Tag))
                .Select(image => $"{resource.Name}: {image.Image}:{image.Tag}"))
            .ShouldBeEmpty("Give each AddPostgres an exact major.minor tag with WithImageTag(Config.PostgresImageTag). A tag such as 17 or latest floats");
    }

    [GeneratedRegex(@"^\d+\.\d+\.\d+(-[\w.]+)?$")]
    private static partial Regex ExactPatchTag();

    [GeneratedRegex(@"^\d+\.\d+(-[\w.]+)?$")]
    private static partial Regex ExactPostgresTag();

    private static bool IsTheSdkVersionOrItsPreview(string version, string sdkVersion) =>
        version == sdkVersion || version.StartsWith($"{sdkVersion}-preview.", StringComparison.Ordinal);

    private static Task<IDistributedApplicationTestingBuilder> CreateRunAsync(string provider) =>
        DistributedApplicationTestingBuilder.CreateAsync(
            typeof(Isolation), [$"--AuthProvider={provider}"], (options, _) => options.DisableDashboard = true);

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Recall.slnx")))
            directory = directory.Parent;

        return directory?.FullName ?? throw new InvalidOperationException("Could not find Recall.slnx above the test output directory.");
    }
}
