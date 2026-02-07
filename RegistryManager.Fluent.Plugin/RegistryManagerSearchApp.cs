using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Blast.Core;
using Blast.Core.Interfaces;
using Blast.Core.Objects;
using Blast.Core.Results;
using Microsoft.Win32;
using TextCopy;

namespace RegistryManager.Fluent.Plugin;

public sealed class RegistryManagerSearchApp : ISearchApplication
{
    internal const string MainTag = "registry";
    private const string SearchAppName = "Registry Manager";
    private const string SearchAppDescription = "Search and manage Windows Registry keys and values";
    private const int BrowseResultLimit = 30;
    private const int FindResultLimit = 40;

    private readonly RegistryExplorer _registryExplorer = new();
    private readonly RegistryQueryParser _queryParser = new();
    private readonly List<SearchTag> _defaultTags;
    private readonly SearchApplicationInfo _applicationInfo;

    public RegistryManagerSearchApp()
    {
        _defaultTags = RegistryPathResolver.CreateDefaultSearchTags().ToList();
        _applicationInfo = new SearchApplicationInfo(
            SearchAppName,
            SearchAppDescription,
            RegistryOperationCatalog.AppSupportedOperations)
        {
            SearchTagOnly = true,
            SupportsMultipleSearchTags = true,
            MinimumSearchLength = 1,
            MinimumTagSearchLength = 0,
            IsProcessSearchEnabled = false,
            IsProcessSearchOffline = false,
            SearchAllTime = ApplicationSearchTime.Moderate,
            ApplicationIconGlyph = "\uE713",
            DefaultSearchTags = _defaultTags,
            CacheResults = false
        };
    }

    public ValueTask LoadSearchApplicationAsync() => ValueTask.CompletedTask;

    public SearchApplicationInfo GetApplicationInfo() => _applicationInfo;

    public async IAsyncEnumerable<ISearchResult> SearchAsync(
        SearchRequest searchRequest,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested || searchRequest.SearchType == SearchType.SearchProcess)
            yield break;

        if (!ShouldHandleRequest(searchRequest.SearchTags))
            yield break;

        IReadOnlyList<RegistryPath> scopeRoots = ResolveScopeRoots(searchRequest);
        string queryText = searchRequest.DisplayedSearchText?.Trim() ?? string.Empty;
        RegistryQuery query = BuildQuery(searchRequest, queryText, scopeRoots);

        foreach (RegistryManagerSearchResult result in Search(query, queryText, scopeRoots, cancellationToken))
        {
            if (cancellationToken.IsCancellationRequested)
                yield break;

            yield return result;
        }

        await Task.CompletedTask;
    }

    public ValueTask<IHandleResult> HandleSearchResult(ISearchResult searchResult)
    {
        if (searchResult is not RegistryManagerSearchResult registryResult)
            return ValueTask.FromResult<IHandleResult>(new HandleResult(false, false));

        RegistryOperationKind operationKind = registryResult.SelectedOperation is RegistrySearchOperation operation
            ? operation.RegistryOperationKind
            : registryResult.ResultKind == RegistryResultKind.Command
                ? RegistryOperationKind.ApplySuggestedQuery
                : RegistryOperationKind.OpenInRegedit;

        IHandleResult handleResult = operationKind switch
        {
            RegistryOperationKind.ApplySuggestedQuery => ApplySuggestedQuery(registryResult),
            RegistryOperationKind.OpenInRegedit => new HandleResult(
                _registryExplorer.TryOpenInRegedit(registryResult.KeyPath), false),
            RegistryOperationKind.CopyPath => CopyToClipboard(registryResult.GetCopyPath()),
            RegistryOperationKind.CopyValueName => CopyToClipboard(registryResult.GetDisplayValueName()),
            RegistryOperationKind.CopyValueData => CopyToClipboard(registryResult.GetDisplayValueData()),
            RegistryOperationKind.CreateSubKey => CreateSubKey(registryResult),
            RegistryOperationKind.CreateStringValue => CreateValue(registryResult, RegistryValueKind.String),
            RegistryOperationKind.CreateDwordValue => CreateValue(registryResult, RegistryValueKind.DWord),
            RegistryOperationKind.CreateQwordValue => CreateValue(registryResult, RegistryValueKind.QWord),
            RegistryOperationKind.SetValueFromClipboard => SetValueFromClipboard(registryResult),
            RegistryOperationKind.DeleteValue => DeleteValue(registryResult),
            RegistryOperationKind.DeleteKey => DeleteKey(registryResult),
            RegistryOperationKind.ExportKey => ExportKey(registryResult),
            _ => new HandleResult(false, false)
        };

        return ValueTask.FromResult(handleResult);
    }

    private static bool ShouldHandleRequest(IEnumerable<string> tags)
    {
        if (tags is null)
            return false;

        foreach (string tag in tags)
        {
            if (RegistryPathResolver.IsKnownTag(tag) || RegistryPathResolver.TryParseRegistryPath(tag, out _))
                return true;
        }

        return false;
    }

    private RegistryQuery BuildQuery(
        SearchRequest searchRequest,
        string queryText,
        IReadOnlyList<RegistryPath> scopeRoots)
    {
        if (scopeRoots.Count > 0)
        {
            return BuildScopedQuery(queryText, scopeRoots[0]);
        }

        return _queryParser.Parse(ResolveQueryText(searchRequest), searchRequest.SearchedTag);
    }

    private IEnumerable<RegistryManagerSearchResult> Search(
        RegistryQuery query,
        string searchedText,
        IReadOnlyList<RegistryPath> scopeRoots,
        CancellationToken cancellationToken)
    {
        switch (query.Mode)
        {
            case RegistryQueryMode.Home:
                return BuildHomeResults(searchedText);
            case RegistryQueryMode.Browse:
                return BrowseRegistry(query, searchedText, cancellationToken);
            case RegistryQueryMode.Find:
                return FindInRegistry(query.SearchTerm, searchedText, scopeRoots, cancellationToken);
            default:
                return Enumerable.Empty<RegistryManagerSearchResult>();
        }
    }

    private IEnumerable<RegistryManagerSearchResult> BuildHomeResults(string searchedText)
    {
        var results = new List<RegistryManagerSearchResult>
        {
            RegistryManagerSearchResult.CreateCommand(
                "Find Registry Key or Value",
                "Type: find <text> to search by key/value name and value data",
                "find ",
                17,
                _defaultTags),
            RegistryManagerSearchResult.CreateCommand(
                "Current User Startup",
                "Jump directly to HKCU startup entries",
                @"HKCU\Software\Microsoft\Windows\CurrentVersion\Run",
                16,
                _defaultTags),
            RegistryManagerSearchResult.CreateCommand(
                "Machine Startup",
                "Jump directly to HKLM startup entries",
                @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Run",
                15,
                _defaultTags)
        };

        double hiveScore = 14;
        foreach (RegistryHiveDescriptor hive in RegistryPathResolver.AllHives)
        {
            results.Add(RegistryManagerSearchResult.CreateKey(
                searchedText,
                new RegistryPath(hive, string.Empty),
                hiveScore,
                _defaultTags,
                allowDelete: false));
            hiveScore -= 0.2;
        }

        return results;
    }

    private IEnumerable<RegistryManagerSearchResult> BrowseRegistry(
        RegistryQuery query,
        string searchedText,
        CancellationToken cancellationToken)
    {
        if (query.Path is null)
            return Enumerable.Empty<RegistryManagerSearchResult>();

        RegistryPath path = query.Path.Value;
        string filter = query.Filter ?? string.Empty;
        bool keyExists = _registryExplorer.KeyExists(path);
        var results = new List<RegistryManagerSearchResult>();

        if (!keyExists && query.IsExactPath && path.TryGetParentAndLeaf(out RegistryPath parentPath, out string leaf) &&
            _registryExplorer.KeyExists(parentPath))
        {
            path = parentPath;
            filter = leaf;
            keyExists = true;
        }

        if (keyExists)
        {
            results.Add(RegistryManagerSearchResult.CreateKey(
                searchedText,
                path,
                score: 22,
                _defaultTags,
                allowDelete: !path.IsRoot));

            foreach (RegistryKeyHit keyHit in _registryExplorer.BrowseKeys(path, filter, BrowseResultLimit, cancellationToken))
            {
                results.Add(RegistryManagerSearchResult.CreateKey(
                    searchedText,
                    keyHit.Path,
                    keyHit.Score,
                    _defaultTags,
                    allowDelete: !keyHit.Path.IsRoot));
            }

            foreach (RegistryValueHit valueHit in _registryExplorer.BrowseValues(path, filter, BrowseResultLimit, cancellationToken))
            {
                results.Add(RegistryManagerSearchResult.CreateValue(
                    searchedText,
                    valueHit.KeyPath,
                    valueHit.ValueName,
                    valueHit.ValueData,
                    valueHit.ValueKind,
                    valueHit.Score,
                    _defaultTags));
            }
        }

        if (results.Count > 0)
            return results;

        string missingKeyText = query.IsExactPath
            ? $"Registry key not found: {path.FullPath}"
            : $"No matching entries found under: {path.FullPath}";

        return
        [
            RegistryManagerSearchResult.CreateCommand(
                "No Matches",
                missingKeyText,
                "find " + filter,
                8,
                _defaultTags)
        ];
    }

    private IEnumerable<RegistryManagerSearchResult> FindInRegistry(
        string term,
        string searchedText,
        IReadOnlyList<RegistryPath> scopeRoots,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(term))
        {
            foreach (RegistryManagerSearchResult result in BuildHomeResults(searchedText))
            {
                yield return result;
            }

            yield break;
        }

        string trimmedTerm = term.Trim();
        if (trimmedTerm.Length < 2)
        {
            yield return RegistryManagerSearchResult.CreateCommand(
                "Search term is too short",
                "Use at least 2 characters for recursive registry search",
                "find run",
                8,
                _defaultTags);
            yield break;
        }

        bool any = false;
        foreach (RegistrySearchHit hit in _registryExplorer.Find(trimmedTerm, FindResultLimit, cancellationToken,
                     scopeRoots.Count > 0 ? scopeRoots : null))
        {
            if (cancellationToken.IsCancellationRequested)
                yield break;

            any = true;
            yield return hit.HitKind == RegistryHitKind.Key
                ? RegistryManagerSearchResult.CreateKey(
                    searchedText,
                    hit.KeyPath,
                    hit.Score,
                    _defaultTags,
                    allowDelete: !hit.KeyPath.IsRoot)
                : RegistryManagerSearchResult.CreateValue(
                    searchedText,
                    hit.KeyPath,
                    hit.ValueName,
                    hit.ValueData,
                    hit.ValueKind,
                    hit.Score,
                    _defaultTags);
        }

        if (any)
            yield break;

        string searchScope = scopeRoots.Count == 0
            ? "all registry hives"
            : string.Join(", ", scopeRoots.Select(path => path.ShortPath));

        yield return RegistryManagerSearchResult.CreateCommand(
            "No Registry Results",
            $"No key/value matches found for \"{trimmedTerm}\" in {searchScope}",
            trimmedTerm,
            8,
            _defaultTags);
    }

    private static IHandleResult CopyToClipboard(string text)
    {
        try
        {
            Clipboard.SetText(text ?? string.Empty);
            return new HandleResult(true, false);
        }
        catch
        {
            return new HandleResult(false, false);
        }
    }

    private static IHandleResult ApplySuggestedQuery(RegistryManagerSearchResult result)
    {
        if (string.IsNullOrWhiteSpace(result.SuggestedQuery))
            return new HandleResult(false, false);

        return SearchAgain(result.SuggestedQuery);
    }

    private IHandleResult CreateSubKey(RegistryManagerSearchResult result)
    {
        if (!result.IsKeyResult || !_registryExplorer.TryCreateSubKey(result.KeyPath, out RegistryPath createdPath))
            return new HandleResult(false, false);

        return SearchAgain(createdPath.ShortPath);
    }

    private IHandleResult CreateValue(RegistryManagerSearchResult result, RegistryValueKind valueKind)
    {
        if (!result.IsKeyResult || result.KeyPath.IsRoot ||
            !_registryExplorer.TryCreateValue(result.KeyPath, valueKind, out string valueName))
            return new HandleResult(false, false);

        return SearchAgain($"{result.KeyPath.ShortPath}\\{valueName}");
    }

    private IHandleResult SetValueFromClipboard(RegistryManagerSearchResult result)
    {
        if (!result.IsValueResult)
            return new HandleResult(false, false);

        bool success = _registryExplorer.TrySetValueFromClipboard(
            result.KeyPath,
            result.ValueName,
            result.ValueKind);

        return success ? SearchAgain(result.KeyPath.ShortPath) : new HandleResult(false, false);
    }

    private IHandleResult DeleteValue(RegistryManagerSearchResult result)
    {
        if (!result.IsValueResult || !_registryExplorer.TryDeleteValue(result.KeyPath, result.ValueName))
            return new HandleResult(false, false);

        return SearchAgain(result.KeyPath.ShortPath);
    }

    private IHandleResult DeleteKey(RegistryManagerSearchResult result)
    {
        if (!result.IsKeyResult || result.KeyPath.IsRoot ||
            !_registryExplorer.TryDeleteKey(result.KeyPath, out RegistryPath parentPath))
        {
            return new HandleResult(false, false);
        }

        return SearchAgain(parentPath.ShortPath);
    }

    private IHandleResult ExportKey(RegistryManagerSearchResult result)
    {
        if (!result.IsKeyResult || result.KeyPath.IsRoot || !_registryExplorer.TryExportKey(result.KeyPath, out string filePath))
            return new HandleResult(false, false);

        // Useful follow-up action: make the export path immediately available.
        try
        {
            Clipboard.SetText(filePath);
        }
        catch
        {
            // ignored
        }

        return new HandleResult(true, false);
    }

    private static HandleResult SearchAgain(string searchText)
    {
        return new HandleResult(
            succeed: true,
            searchAgain: true,
            searchRequest: new SearchRequest(searchText, MainTag, SearchType.SearchAll));
    }

    private static IReadOnlyList<RegistryPath> ResolveScopeRoots(SearchRequest searchRequest)
    {
        var roots = new List<RegistryPath>();

        foreach (string tag in searchRequest.SearchTags ?? [])
        {
            if (TryResolveScopePathForTag(tag, out RegistryPath path))
                AddUniquePath(roots, path);
        }

        if (roots.Count == 0 && TryResolveScopePathForTag(searchRequest.SearchedTag, out RegistryPath searchedTagPath))
        {
            AddUniquePath(roots, searchedTagPath);
        }

        return roots;
    }

    private static bool TryResolveScopePathForTag(string tag, out RegistryPath path)
    {
        if (RegistryPathResolver.TryParseRegistryPath(tag, out path))
            return true;

        return RegistryPathResolver.TryGetPathForTag(tag, out path);
    }

    private static void AddUniquePath(ICollection<RegistryPath> roots, RegistryPath path)
    {
        if (!roots.Contains(path))
            roots.Add(path);
    }

    private static RegistryQuery BuildScopedQuery(string queryText, RegistryPath scopeRoot)
    {
        if (string.IsNullOrWhiteSpace(queryText))
            return RegistryQuery.Browse(scopeRoot, string.Empty, isExactPath: true);

        if (TryExtractFindTerm(queryText, out string explicitFindTerm))
            return RegistryQuery.Find(explicitFindTerm);

        if (RegistryPathResolver.TryParseRegistryPath(queryText, out RegistryPath absolutePath))
            return RegistryQuery.Browse(absolutePath, string.Empty, isExactPath: true);

        string relativePathCandidate = queryText.Replace('/', '\\').Trim();
        if (relativePathCandidate.IndexOf('\\') >= 0)
        {
            RegistryPath scopedPath = scopeRoot.Append(relativePathCandidate);
            return RegistryQuery.Browse(scopedPath, string.Empty, isExactPath: true);
        }

        return RegistryQuery.Find(queryText);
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

        return !string.IsNullOrWhiteSpace(term);
    }

    private static string ResolveQueryText(SearchRequest searchRequest)
    {
        string queryText = searchRequest.DisplayedSearchText?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(queryText))
        {
            return RegistryPathResolver.TryGetPathForTag(searchRequest.SearchedTag, out RegistryPath pathFromTag)
                ? pathFromTag.ShortPath
                : string.Empty;
        }

        if (RegistryPathResolver.TryGetPathForTag(searchRequest.SearchedTag, out RegistryPath scopedPath) &&
            !RegistryPathResolver.TryParseRegistryPath(queryText, out _) &&
            !queryText.StartsWith("find ", StringComparison.OrdinalIgnoreCase) &&
            !queryText.StartsWith("search ", StringComparison.OrdinalIgnoreCase))
        {
            return $"{scopedPath.ShortPath}\\{queryText}";
        }

        return queryText;
    }
}
