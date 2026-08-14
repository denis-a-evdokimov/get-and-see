using System.Xml.Linq;
using Shouldly;
using Xunit;

namespace GetAndSee.Tests.Ui;

public sealed class LocalizationResourceTests
{
    [Fact]
    public void Turkish_and_english_dictionaries_have_identical_keys()
    {
        string root = FindRepositoryRoot();
        string resources = Path.Combine(root, "src", "GetAndSee.Gui", "Resources");
        ReadKeys(Path.Combine(resources, "Strings.tr.xaml"))
            .ShouldBe(ReadKeys(Path.Combine(resources, "Strings.en.xaml")), ignoreOrder: true);
    }

    private static string[] ReadKeys(string path)
    {
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        return XDocument.Load(path).Root!.Elements()
            .Select(element => (string?)element.Attribute(x + "Key"))
            .Where(static key => key is not null)
            .Select(static key => key!)
            .ToArray();
    }

    private static string FindRepositoryRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "get-and-see.sln")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new DirectoryNotFoundException("Repository root was not found.");
    }
}
