using System.Collections.Generic;
using System.Linq;
using Blast.Core.Interfaces;
using Blast.Core.Objects;
using Blast.Core.Results;
using Microsoft.Win32;

namespace RegistryManager.Fluent.Plugin;

internal sealed class RegistryManagerSearchResult : SearchResultBase
{
    private const string KeyResultType = "Registry Key";
    private const string ValueResultType = "Registry Value";
    private const string CommandResultType = "Registry Command";
    // Keep consistent with Fluent Search's default "folder" tag glyph (\uE838).
    private const string RegistryKeyIconGlyph = "\uE838";

    private RegistryManagerSearchResult(
        string searchedText,
        string resultName,
        string resultType,
        double score,
        IList<ISearchOperation> supportedOperations,
        ICollection<SearchTag> tags) : base(
        RegistryManagerSearchApp.MainTag,
        resultName,
        searchedText,
        resultType,
        score,
        supportedOperations,
        tags)
    {
        AlwaysShowResultType = true;
    }

    internal RegistryResultKind ResultKind { get; private init; }

    internal RegistryPath KeyPath { get; private init; }

    internal string ValueName { get; private init; } = string.Empty;

    internal object? ValueData { get; private init; }

    internal RegistryValueKind ValueKind { get; private init; } = RegistryValueKind.String;

    internal string SuggestedQuery { get; private init; } = string.Empty;

    internal bool IsKeyResult => ResultKind == RegistryResultKind.Key;

    internal bool IsValueResult => ResultKind == RegistryResultKind.Value;

    internal static RegistryManagerSearchResult CreateKey(
        string searchedText,
        RegistryPath keyPath,
        double score,
        ICollection<SearchTag> tags,
        bool allowDelete)
    {
        string keyName = keyPath.KeyName;
        ICollection<SearchTag> resultTags = CreateKeyResultTags(keyPath, keyName);
        var result = new RegistryManagerSearchResult(
            searchedText,
            keyName,
            KeyResultType,
            score,
            RegistryOperationCatalog.CreateKeyOperations(allowDelete, isRoot: keyPath.IsRoot),
            resultTags)
        {
            ResultKind = RegistryResultKind.Key,
            KeyPath = keyPath,
            Context = keyPath.FullPath,
            AdditionalInformation = keyPath.FullPath,
            InformationElements =
            [
                new InformationElement("Path", keyPath.FullPath) { CopyValue = keyPath.FullPath },
                new InformationElement("Hive", keyPath.Hive.CanonicalName),
                new InformationElement("Name", keyName)
            ],
            IconGlyph = GetKeyIconGlyph(keyPath),
            UseIconGlyph = true,
            SearchObjectId = "key:" + keyPath.FullPath.ToLowerInvariant(),
            PinUniqueId = "key:" + keyPath.FullPath.ToLowerInvariant()
        };

        return result;
    }

    internal static RegistryManagerSearchResult CreateValue(
        string searchedText,
        RegistryPath keyPath,
        string valueName,
        object? valueData,
        RegistryValueKind valueKind,
        double score,
        ICollection<SearchTag> tags)
    {
        string displayedValueName = string.IsNullOrEmpty(valueName) ? "(Default)" : valueName;
        string displayValueData = RegistryValueFormatter.ToDisplayString(valueData, valueKind);
        string clipboardValueData = RegistryValueFormatter.ToClipboardString(valueData, valueKind);
        string additionalInfo = keyPath.FullPath + "  •  " + displayValueData;
        string iconGlyph = RegistryValueFormatter.GetIconGlyph(valueKind);
        string valuePath = keyPath.FullPath + "\\" + displayedValueName;
        ICollection<SearchTag> resultTags = CreateValueResultTags(keyPath);
        var result = new RegistryManagerSearchResult(
            searchedText,
            displayedValueName,
            ValueResultType,
            score,
            RegistryOperationCatalog.CreateValueOperations(),
            resultTags)
        {
            ResultKind = RegistryResultKind.Value,
            KeyPath = keyPath,
            ValueName = valueName ?? string.Empty,
            ValueData = valueData,
            ValueKind = valueKind,
            Context = valuePath,
            AdditionalInformation = additionalInfo,
            InformationElements =
            [
                new InformationElement("Path", keyPath.FullPath) { CopyValue = keyPath.FullPath },
                new InformationElement("Value Name", displayedValueName)
                {
                    CopyValue = string.IsNullOrEmpty(valueName) ? string.Empty : valueName
                },
                new InformationElement("Type", valueKind.ToString()),
                new InformationElement("Data", displayValueData) { CopyValue = clipboardValueData }
            ],
            IconGlyph = iconGlyph,
            UseIconGlyph = true,
            SearchObjectId = "value:" + keyPath.FullPath.ToLowerInvariant() + "|" +
                             (valueName ?? string.Empty).ToLowerInvariant(),
            PinUniqueId = "value:" + keyPath.FullPath.ToLowerInvariant() + "|" +
                          (valueName ?? string.Empty).ToLowerInvariant()
        };

        return result;
    }

    internal static RegistryManagerSearchResult CreateCommand(
        string title,
        string description,
        string suggestedQuery,
        double score,
        ICollection<SearchTag> tags)
    {
        string queryText = suggestedQuery ?? string.Empty;
        ICollection<SearchTag> resultTags = CreateRegistryOnlyTags();
        var result = new RegistryManagerSearchResult(
            searchedText: queryText,
            resultName: title,
            resultType: CommandResultType,
            score: score,
            supportedOperations: RegistryOperationCatalog.CreateCommandOperations(),
            tags: resultTags)
        {
            ResultKind = RegistryResultKind.Command,
            SuggestedQuery = queryText,
            Context = queryText,
            AdditionalInformation = description,
            IconGlyph = "\uE946",
            UseIconGlyph = true,
            SearchObjectId = "cmd:" + title,
            PinUniqueId = "cmd:" + title,
            CanPin = false,
            ShouldCacheResult = false,
            DisableDragAndDrop = true
        };

        return result;
    }

    internal string GetCopyPath()
    {
        return ResultKind switch
        {
            RegistryResultKind.Key => KeyPath.FullPath,
            RegistryResultKind.Value => KeyPath.FullPath + "\\" + GetDisplayValueName(),
            RegistryResultKind.Command => SuggestedQuery,
            _ => Context
        };
    }

    internal string GetDisplayValueName()
    {
        return string.IsNullOrEmpty(ValueName) ? "(Default)" : ValueName;
    }

    internal string GetDisplayValueData()
    {
        return RegistryValueFormatter.ToClipboardString(ValueData, ValueKind);
    }

    private static ICollection<SearchTag> CreateKeyResultTags(
        RegistryPath keyPath,
        string keyName)
    {
        return
        [
            CreateRegistryTag(),
            CreateFolderTag(keyName, keyPath.FullPath)
        ];
    }

    private static ICollection<SearchTag> CreateValueResultTags(RegistryPath keyPath)
    {
        return
        [
            CreateRegistryTag(),
            CreateFolderTag(keyPath.KeyName, keyPath.FullPath)
        ];
    }

    private static ICollection<SearchTag> CreateRegistryOnlyTags()
    {
        return [CreateRegistryTag()];
    }

    private static SearchTag CreateRegistryTag()
    {
        return new SearchTag
        {
            Name = RegistryManagerSearchApp.MainTag,
            Value = RegistryManagerSearchApp.MainTag,
            Description = "Search and manage registry keys and values",
            IconGlyph = "\uE713",
            IsMainSearchTag = false
        };
    }

    private static SearchTag CreateFolderTag(string folderName, string fullPath)
    {
        return new SearchTag
        {
            Name = folderName,
            Value = fullPath,
            SuggestionValue = folderName,
            Description = "Search inside " + fullPath,
            IconGlyph = RegistryKeyIconGlyph,
            IsMainSearchTag = true
        };
    }

    private static string GetKeyIconGlyph(RegistryPath keyPath)
    {
        return keyPath.IsRoot ? keyPath.Hive.IconGlyph : RegistryKeyIconGlyph;
    }

    protected override void OnSelectedSearchResultChanged()
    {
    }
}
