namespace RegistryManager.Fluent.Plugin.Tests;

public sealed class RegistryQueryParserTests
{
    private readonly RegistryQueryParser _parser = new();

    [Fact]
    public void Parse_empty_query_with_registry_tag_returns_home()
    {
        RegistryQuery query = _parser.Parse(string.Empty, RegistryManagerSearchApp.MainTag);

        Assert.Equal(RegistryQueryMode.Home, query.Mode);
    }

    [Fact]
    public void Parse_empty_query_with_hive_tag_returns_browse()
    {
        RegistryQuery query = _parser.Parse(string.Empty, "hkcu");

        Assert.Equal(RegistryQueryMode.Browse, query.Mode);
        Assert.NotNull(query.Path);
        Assert.Equal("HKCU", query.Path.Value.ShortPath);
    }

    [Fact]
    public void Parse_find_prefix_returns_find_mode()
    {
        RegistryQuery query = _parser.Parse("find run", RegistryManagerSearchApp.MainTag);

        Assert.Equal(RegistryQueryMode.Find, query.Mode);
        Assert.Equal("run", query.SearchTerm);
    }

    [Fact]
    public void Parse_registry_path_returns_exact_browse()
    {
        RegistryQuery query = _parser.Parse(@"HKCU\Software", RegistryManagerSearchApp.MainTag);

        Assert.Equal(RegistryQueryMode.Browse, query.Mode);
        Assert.True(query.IsExactPath);
        Assert.Equal(@"HKCU\Software", query.Path?.ShortPath);
    }

    [Fact]
    public void Parse_non_path_text_returns_find_mode()
    {
        RegistryQuery query = _parser.Parse("autostart", RegistryManagerSearchApp.MainTag);

        Assert.Equal(RegistryQueryMode.Find, query.Mode);
        Assert.Equal("autostart", query.SearchTerm);
    }
}
