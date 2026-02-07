using System;

namespace RegistryManager.Fluent.Plugin;

internal enum RegistryQueryMode
{
    Home,
    Browse,
    Find
}

internal sealed class RegistryQuery
{
    private RegistryQuery(RegistryQueryMode mode, RegistryPath? path, string filter, string searchTerm, bool isExactPath)
    {
        Mode = mode;
        Path = path;
        Filter = filter ?? string.Empty;
        SearchTerm = searchTerm ?? string.Empty;
        IsExactPath = isExactPath;
    }

    public RegistryQueryMode Mode { get; }

    public RegistryPath? Path { get; }

    public string Filter { get; }

    public string SearchTerm { get; }

    public bool IsExactPath { get; }

    public static RegistryQuery Home() => new(RegistryQueryMode.Home, null, string.Empty, string.Empty, false);

    public static RegistryQuery Browse(RegistryPath path, string filter, bool isExactPath) =>
        new(RegistryQueryMode.Browse, path, filter, string.Empty, isExactPath);

    public static RegistryQuery Find(string searchTerm) =>
        new(RegistryQueryMode.Find, null, string.Empty, searchTerm, false);
}

internal sealed class RegistryQueryParser
{
    public RegistryQuery Parse(string queryText, string searchedTag)
    {
        string text = queryText?.Trim() ?? string.Empty;
        if (text.Length == 0)
        {
            return RegistryPathResolver.TryGetPathForTag(searchedTag, out RegistryPath tagPath)
                ? RegistryQuery.Browse(tagPath, string.Empty, isExactPath: true)
                : RegistryQuery.Home();
        }

        if (string.Equals(text, "help", StringComparison.OrdinalIgnoreCase) || text == "?")
            return RegistryQuery.Home();

        if (TryExtractFindTerm(text, out string explicitFindTerm))
            return RegistryQuery.Find(explicitFindTerm);

        if (RegistryPathResolver.TryParseRegistryPath(text, out RegistryPath exactPath))
            return RegistryQuery.Browse(exactPath, string.Empty, isExactPath: true);

        if (RegistryPathResolver.TryParseParentPathWithFilter(text, out RegistryPath parentPath, out string filter))
            return RegistryQuery.Browse(parentPath, filter, isExactPath: false);

        return RegistryQuery.Find(text);
    }

    private static bool TryExtractFindTerm(string queryText, out string term)
    {
        term = string.Empty;
        if (queryText.Length < 2)
            return false;

        const StringComparison comparison = StringComparison.OrdinalIgnoreCase;
        if (queryText.StartsWith("find ", comparison))
            term = queryText[5..].Trim();
        else if (queryText.StartsWith("search ", comparison))
            term = queryText[7..].Trim();

        if (string.IsNullOrWhiteSpace(term))
            return false;

        return true;
    }
}

