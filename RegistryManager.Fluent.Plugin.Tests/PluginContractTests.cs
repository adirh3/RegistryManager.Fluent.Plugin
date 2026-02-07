using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Blast.Core;
using Blast.Core.Interfaces;
using Blast.Core.Objects;
using Microsoft.Win32;
using Xunit;

namespace RegistryManager.Fluent.Plugin.Tests;

public sealed class PluginContractTests
{
    [Fact]
    public void SearchApp_implements_ISearchApplication_with_parameterless_ctor()
    {
        Type appType = typeof(RegistryManagerSearchApp);
        Assert.True(typeof(ISearchApplication).IsAssignableFrom(appType));
        Assert.NotNull(appType.GetConstructor(Type.EmptyTypes));
    }

    [Fact]
    public async Task SearchAsync_returns_a_result_for_the_main_tag()
    {
        var app = new RegistryManagerSearchApp();
        var request = new SearchRequest("HKCU", RegistryManagerSearchApp.MainTag, SearchType.SearchAll);

        bool yielded = false;
        await foreach (ISearchResult result in app.SearchAsync(request, CancellationToken.None))
        {
            yielded = true;
            Assert.NotNull(result);
            break;
        }

        Assert.True(yielded);
    }

    [Fact]
    public async Task SearchAsync_returns_no_results_for_unrelated_tag()
    {
        var app = new RegistryManagerSearchApp();
        var request = new SearchRequest("smoke", "not-the-plugin-tag", SearchType.SearchAll);

        bool yielded = false;
        await foreach (ISearchResult _ in app.SearchAsync(request, CancellationToken.None))
        {
            yielded = true;
            break;
        }

        Assert.False(yielded);
    }

    [Fact]
    public async Task SearchAsync_handles_registry_path_tag_scope()
    {
        var app = new RegistryManagerSearchApp();
        var request = new SearchRequest("", @"HKEY_CURRENT_USER\Software", SearchType.SearchAll);

        bool yielded = false;
        await foreach (ISearchResult result in app.SearchAsync(request, CancellationToken.None))
        {
            yielded = true;
            Assert.NotNull(result);
            break;
        }

        Assert.True(yielded);
    }

    [Fact]
    public void AppInfo_contains_registry_and_hive_tags()
    {
        var app = new RegistryManagerSearchApp();
        SearchApplicationInfo appInfo = app.GetApplicationInfo();

        Assert.NotNull(appInfo.DefaultSearchTags);
        string[] tags = appInfo.DefaultSearchTags.Select(t => t.Name).ToArray();

        Assert.Contains("registry", tags, StringComparer.OrdinalIgnoreCase);
        Assert.Contains("hkcu", tags, StringComparer.OrdinalIgnoreCase);
        Assert.Contains("hklm", tags, StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public void Value_result_contains_information_elements_for_preview()
    {
        bool parsed = RegistryPathResolver.TryParseRegistryPath(@"HKCU\Software", out RegistryPath keyPath);
        Assert.True(parsed);

        RegistryManagerSearchResult result = RegistryManagerSearchResult.CreateValue(
            searchedText: "test",
            keyPath: keyPath,
            valueName: "TestValue",
            valueData: 10,
            valueKind: RegistryValueKind.DWord,
            score: 1,
            tags: []);

        Assert.NotNull(result.InformationElements);
        Assert.Contains(result.InformationElements, i => i.Name == "Path" && i.CopyValue == @"HKEY_CURRENT_USER\Software");
        Assert.Contains(result.InformationElements, i => i.Name == "Value Name" && i.Value == "TestValue");
        Assert.Contains(result.InformationElements, i => i.Name == "Type" && i.Value == nameof(RegistryValueKind.DWord));
        Assert.Contains(result.InformationElements, i => i.Name == "Data" && i.Value.Contains("10", StringComparison.Ordinal));
    }

    [Fact]
    public void Value_result_uses_type_icon_and_clipboard_operation()
    {
        bool parsed = RegistryPathResolver.TryParseRegistryPath(@"HKCU\Software", out RegistryPath keyPath);
        Assert.True(parsed);

        RegistryManagerSearchResult result = RegistryManagerSearchResult.CreateValue(
            searchedText: "test",
            keyPath: keyPath,
            valueName: "TestValue",
            valueData: 42,
            valueKind: RegistryValueKind.DWord,
            score: 1,
            tags: []);

        Assert.Equal("\uE8EF", result.IconGlyph);
        Assert.Contains(result.SupportedOperations, operation => operation.OperationName == "Set Value from Clipboard");
        Assert.DoesNotContain(result.SupportedOperations, operation => operation.OperationName == "Edit Value");
        Assert.Equal(2, result.Tags.Count);
        Assert.Contains(result.Tags, tag => string.Equals(tag.Value, "registry", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(result.Tags, tag => tag.IsMainSearchTag &&
                                            string.Equals(tag.Value, @"HKEY_CURRENT_USER\Software",
                                                StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Key_result_uses_folder_icon_for_non_root_key()
    {
        bool parsed = RegistryPathResolver.TryParseRegistryPath(@"HKCU\Software", out RegistryPath keyPath);
        Assert.True(parsed);

        RegistryManagerSearchResult result = RegistryManagerSearchResult.CreateKey(
            searchedText: "software",
            keyPath: keyPath,
            score: 1,
            tags: [],
            allowDelete: true);

        Assert.Equal("\uE838", result.IconGlyph);
        Assert.Equal(2, result.Tags.Count);
        Assert.Contains(result.Tags, tag => string.Equals(tag.Value, "registry", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(result.Tags, tag => tag.IsMainSearchTag &&
                                            tag.Name == "Software" &&
                                            string.Equals(tag.Value, @"HKEY_CURRENT_USER\Software",
                                                StringComparison.OrdinalIgnoreCase));
    }
}
