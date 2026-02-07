namespace RegistryManager.Fluent.Plugin.Tests;

public sealed class RegistryPathResolverTests
{
    [Theory]
    [InlineData(@"HKCU\Software", @"HKCU\Software")]
    [InlineData(@"HKEY_CURRENT_USER\Software", @"HKCU\Software")]
    [InlineData(@"Computer\HKEY_LOCAL_MACHINE\SOFTWARE", @"HKLM\SOFTWARE")]
    [InlineData(@"hkcr", @"HKCR")]
    public void TryParseRegistryPath_parses_supported_hive_formats(string input, string expectedShortPath)
    {
        bool parsed = RegistryPathResolver.TryParseRegistryPath(input, out RegistryPath path);

        Assert.True(parsed);
        Assert.Equal(expectedShortPath, path.ShortPath);
    }

    [Fact]
    public void TryParseParentPathWithFilter_splits_parent_and_filter()
    {
        bool parsed = RegistryPathResolver.TryParseParentPathWithFilter(
            @"HKCU\Software\Micro",
            out RegistryPath parentPath,
            out string filter);

        Assert.True(parsed);
        Assert.Equal(@"HKCU\Software", parentPath.ShortPath);
        Assert.Equal("Micro", filter);
    }

    [Fact]
    public void FindHives_includes_all_supported_hives()
    {
        string[] hiveNames = RegistryPathResolver.FindHives
            .Select(h => h.ShortName)
            .ToArray();

        Assert.Contains("HKCU", hiveNames);
        Assert.Contains("HKLM", hiveNames);
        Assert.Contains("HKCR", hiveNames);
        Assert.Contains("HKU", hiveNames);
        Assert.Contains("HKCC", hiveNames);
    }
}
