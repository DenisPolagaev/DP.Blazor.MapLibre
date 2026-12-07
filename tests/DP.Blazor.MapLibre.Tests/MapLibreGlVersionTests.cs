using System.IO;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using Xunit;

namespace DP.Blazor.MapLibre.Tests;

/// <summary>
/// Guards the bundled MapLibre GL JS version: the embedded value must match the
/// single source of truth (<c>maplibre-gl.version</c>), the LibMan manifest, the
/// TypeScript and browser-test dependencies, and the committed bundle files must
/// be the build of exactly that version.
/// </summary>
public class MapLibreGlVersionTests
{
    private static string RepoDirectory([CallerFilePath] string callerFilePath = "") =>
        // tests/DP.Blazor.MapLibre.Tests/MapLibreGlVersionTests.cs -> repository root
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(callerFilePath)!, "..", ".."));

    private static string ProjectDirectory([CallerFilePath] string callerFilePath = "") =>
        Path.Combine(RepoDirectory(callerFilePath), "src", "DP.Blazor.MapLibre");

    [Fact]
    public void EmbeddedVersion_MatchesSourceOfTruth_AndManifests()
    {
        var projectDir = ProjectDirectory();
        var version = MapLibreGl.Version.Trim();

        Assert.False(string.IsNullOrWhiteSpace(version), "MapLibreGl.Version must not be empty.");

        var versionFile = Path.Combine(projectDir, "maplibre-gl.version");
        Assert.True(File.Exists(versionFile), $"Expected {versionFile} to exist.");
        Assert.Equal(version, File.ReadAllText(versionFile).Trim());

        var libman = File.ReadAllText(Path.Combine(projectDir, "libman.json"));
        Assert.Contains($"\"maplibre-gl@{version}\"", libman);

        var tsPackage = File.ReadAllText(Path.Combine(projectDir, "ts", "package.json"));
        Assert.Contains($"\"maplibre-gl\": \"{version}\"", tsPackage);
    }

    [Theory]
    [InlineData("maplibre-gl.mjs")]
    [InlineData("maplibre-gl-worker.mjs")]
    [InlineData("maplibre-gl.css")]
    public void BundleArtifact_IsCommitted(string fileName)
    {
        var artifact = Path.Combine(ProjectDirectory(), "wwwroot", "maplibre-gl", "dist", fileName);
        Assert.True(File.Exists(artifact), $"Expected bundled MapLibre GL JS artifact {artifact} to be committed.");
    }

    [Fact]
    public void Bundle_DoesNotShip_TheDeprecatedSharedModule()
    {
        // MapLibre 6.13 made the worker self-contained; maplibre-gl-shared.mjs is an empty deprecated file
        // kept only so existing copy steps do not fail. We do not copy it and must not commit it again.
        var artifact = Path.Combine(ProjectDirectory(), "wwwroot", "maplibre-gl", "dist", "maplibre-gl-shared.mjs");
        Assert.False(File.Exists(artifact), $"{artifact} is deprecated since MapLibre 6.13 and must not be shipped.");
    }

    [Fact]
    public void BundleArtifacts_AreTheBuild_OfTheDeclaredVersion()
    {
        // The version file and the manifests can agree while the committed bundle is still the previous
        // release (a forgotten `libman restore`). The unpkg build stamps its release into the license
        // banner and the runtime version constant, so the artifacts themselves prove which build they are.
        var version = MapLibreGl.Version.Trim();
        var dist = Path.Combine(ProjectDirectory(), "wwwroot", "maplibre-gl", "dist");

        var main = File.ReadAllText(Path.Combine(dist, "maplibre-gl.mjs"));
        Assert.Contains($"v{version}/LICENSE.txt", main);
        Assert.Matches($"[`\"]{Regex.Escape(version)}[`\"]", main);

        var worker = File.ReadAllText(Path.Combine(dist, "maplibre-gl-worker.mjs"));
        Assert.Contains($"v{version}/LICENSE.txt", worker);
    }

    [Fact]
    public void BrowserTests_PackageJson_PinsTheSameVersion()
    {
        var version = MapLibreGl.Version.Trim();
        var packageJsonPath = Path.Combine(RepoDirectory(), "tests", "browser", "package.json");
        var packageJson = File.ReadAllText(packageJsonPath);

        Assert.Contains($"\"maplibre-gl\": \"{version}\"", packageJson);
    }

    [Theory]
    [InlineData("src/DP.Blazor.MapLibre/ts")]
    [InlineData("tests/browser")]
    public void Lockfiles_PinTheSameVersion(string relativeDirectory)
    {
        var version = MapLibreGl.Version.Trim();
        var lockPath = Path.Combine(
            RepoDirectory(),
            relativeDirectory.Replace('/', Path.DirectorySeparatorChar),
            "package-lock.json");

        Assert.True(File.Exists(lockPath), $"Expected {lockPath} to exist.");
        Assert.Equal(version, LockedMaplibreVersion(lockPath));
    }

    private static string LockedMaplibreVersion(string lockFilePath)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(lockFilePath));
        return document.RootElement
            .GetProperty("packages")
            .GetProperty("node_modules/maplibre-gl")
            .GetProperty("version")
            .GetString()!;
    }

}
