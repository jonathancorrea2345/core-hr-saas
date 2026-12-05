using System.Xml.Linq;

namespace CoreHr.Application.Tests.Architecture;

public class ProjectDependencyTests
{
    [Theory]
    [InlineData("CoreHr.Domain", "")]
    [InlineData("CoreHr.Application", "CoreHr.Domain")]
    [InlineData("CoreHr.Infrastructure", "CoreHr.Application")]
    [InlineData("CoreHr.Contracts", "")]
    [InlineData("CoreHr.Api", "CoreHr.Application,CoreHr.Contracts,CoreHr.Infrastructure")]
    [InlineData("CoreHr.Web", "CoreHr.Contracts")]
    public void Project_references_only_the_allowed_projects(string project, string allowed)
    {
        var expected = allowed.Split(',', StringSplitOptions.RemoveEmptyEntries);

        var actual = References(project, "ProjectReference")
            .Select(path => Path.GetFileNameWithoutExtension(path.Replace('\\', '/')))
            .Order(StringComparer.Ordinal);

        Assert.Equal(expected, actual);
    }

    [Theory]
    [InlineData("CoreHr.Domain")]
    [InlineData("CoreHr.Application")]
    [InlineData("CoreHr.Contracts")]
    public void Core_project_has_no_package_or_framework_references(string project)
    {
        Assert.Empty(References(project, "PackageReference"));
        Assert.Empty(References(project, "FrameworkReference"));
        Assert.Empty(References(project, "Reference"));
    }

    [Fact]
    public void Shared_build_files_add_no_references()
    {
        string[] elements = ["ProjectReference", "PackageReference", "FrameworkReference", "Reference"];
        var root = RepositoryRoot();
        var sharedFiles = new[] { root, Path.Combine(root, "src") }
            .SelectMany(directory => Directory.EnumerateFiles(directory, "Directory.Build.*"));

        Assert.All(sharedFiles, file =>
            Assert.DoesNotContain(
                XDocument.Load(file).Descendants(),
                node => elements.Contains(node.Name.LocalName)));
    }

    private static IEnumerable<string> References(string project, string element) =>
        XDocument.Load(Path.Combine(RepositoryRoot(), "src", project, $"{project}.csproj"))
            .Descendants(element)
            .Select(reference => reference.Attribute("Include")!.Value);

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "CoreHr.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("CoreHr.slnx was not found.");
    }
}
