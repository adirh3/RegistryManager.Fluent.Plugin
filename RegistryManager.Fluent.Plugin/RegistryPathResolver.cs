using System;
using System.Collections.Generic;
using System.Linq;
using Blast.Core.Results;
using Microsoft.Win32;

namespace RegistryManager.Fluent.Plugin;

internal sealed class RegistryHiveDescriptor
{
    private readonly HashSet<string> _normalizedAliases;

    public RegistryHiveDescriptor(
        RegistryHive hive,
        string canonicalName,
        string shortName,
        string iconGlyph,
        string description,
        params string[] aliases)
    {
        Hive = hive;
        CanonicalName = canonicalName;
        ShortName = shortName;
        IconGlyph = iconGlyph;
        Description = description;
        _normalizedAliases = aliases
            .Append(canonicalName)
            .Append(shortName)
            .Select(RegistryPathResolver.NormalizeToken)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    public RegistryHive Hive { get; }

    public string CanonicalName { get; }

    public string ShortName { get; }

    public string IconGlyph { get; }

    public string Description { get; }

    public bool Matches(string hiveText)
    {
        return _normalizedAliases.Contains(RegistryPathResolver.NormalizeToken(hiveText));
    }
}

internal static class RegistryPathResolver
{
    private static readonly RegistryHiveDescriptor[] Hives =
    [
        new RegistryHiveDescriptor(
            RegistryHive.CurrentUser,
            "HKEY_CURRENT_USER",
            "HKCU",
            "\uE77B",
            "Current user settings",
            "hkeycurrentuser"),
        new RegistryHiveDescriptor(
            RegistryHive.LocalMachine,
            "HKEY_LOCAL_MACHINE",
            "HKLM",
            "\uE770",
            "Machine-wide settings",
            "hkeylocalmachine"),
        new RegistryHiveDescriptor(
            RegistryHive.ClassesRoot,
            "HKEY_CLASSES_ROOT",
            "HKCR",
            "\uE950",
            "File associations and COM classes",
            "hkeyclassesroot"),
        new RegistryHiveDescriptor(
            RegistryHive.Users,
            "HKEY_USERS",
            "HKU",
            "\uE716",
            "Loaded user hives",
            "hkeyusers"),
        new RegistryHiveDescriptor(
            RegistryHive.CurrentConfig,
            "HKEY_CURRENT_CONFIG",
            "HKCC",
            "\uE772",
            "Current hardware profile",
            "hkeycurrentconfig")
    ];

    private static readonly RegistryHiveDescriptor[] SearchHives =
    [
        Hives[1], // HKLM
        Hives[0], // HKCU
        Hives[2], // HKCR
        Hives[3], // HKU
        Hives[4]  // HKCC
    ];

    public static IReadOnlyList<RegistryHiveDescriptor> AllHives => Hives;

    public static IReadOnlyList<RegistryHiveDescriptor> FindHives => SearchHives;

    public static bool IsKnownTag(string tag)
    {
        if (string.IsNullOrWhiteSpace(tag))
            return false;

        string normalized = NormalizeToken(tag);
        return normalized is RegistryManagerSearchApp.MainTag or "reg" || Hives.Any(h => h.Matches(normalized));
    }

    public static ICollection<SearchTag> CreateDefaultSearchTags()
    {
        var tags = new List<SearchTag>
        {
            new()
            {
                Name = RegistryManagerSearchApp.MainTag,
                Description = "Search and manage registry keys and values",
                IconGlyph = "\uE713"
            },
            new()
            {
                Name = "reg",
                Description = "Alias for registry search",
                IconGlyph = "\uE713"
            }
        };

        foreach (RegistryHiveDescriptor hive in Hives)
        {
            tags.Add(new SearchTag
            {
                Name = hive.ShortName.ToLowerInvariant(),
                Description = hive.Description,
                IconGlyph = hive.IconGlyph
            });
        }

        return tags;
    }

    public static bool TryResolveHive(string input, out RegistryHiveDescriptor descriptor)
    {
        RegistryHiveDescriptor? match = Hives.FirstOrDefault(h => h.Matches(input));
        if (match is null)
        {
            descriptor = null!;
            return false;
        }

        descriptor = match;
        return true;
    }

    public static bool TryGetPathForTag(string searchedTag, out RegistryPath path)
    {
        path = default;
        if (string.IsNullOrWhiteSpace(searchedTag))
            return false;

        if (!TryResolveHive(searchedTag, out RegistryHiveDescriptor hive))
            return false;

        path = new RegistryPath(hive, string.Empty);
        return true;
    }

    public static bool TryParseRegistryPath(string value, out RegistryPath path)
    {
        path = default;
        if (string.IsNullOrWhiteSpace(value))
            return false;

        string normalized = NormalizePath(value);
        if (normalized.StartsWith("computer\\", StringComparison.OrdinalIgnoreCase))
            normalized = normalized["computer\\".Length..];
        normalized = normalized.Trim('\\');
        if (normalized.Length == 0)
            return false;

        int firstSeparator = normalized.IndexOf('\\');
        string hiveText = firstSeparator < 0 ? normalized : normalized[..firstSeparator];
        if (!TryResolveHive(hiveText, out RegistryHiveDescriptor hive))
            return false;

        string subKey = firstSeparator < 0 ? string.Empty : normalized[(firstSeparator + 1)..].Trim('\\');
        path = new RegistryPath(hive, subKey);
        return true;
    }

    public static bool TryParseParentPathWithFilter(string value, out RegistryPath parentPath, out string filter)
    {
        parentPath = default;
        filter = string.Empty;
        if (string.IsNullOrWhiteSpace(value))
            return false;

        string normalized = NormalizePath(value).Trim('\\');
        int lastSeparator = normalized.LastIndexOf('\\');
        if (lastSeparator <= 0 || lastSeparator >= normalized.Length - 1)
            return false;

        filter = normalized[(lastSeparator + 1)..].Trim();
        if (filter.Length == 0)
            return false;

        string parent = normalized[..lastSeparator];
        return TryParseRegistryPath(parent, out parentPath);
    }

    internal static string NormalizeToken(string token)
    {
        return (token ?? string.Empty)
            .Trim()
            .Replace("_", string.Empty, StringComparison.Ordinal)
            .Replace(" ", string.Empty, StringComparison.Ordinal)
            .Replace(":", string.Empty, StringComparison.Ordinal)
            .ToLowerInvariant();
    }

    private static string NormalizePath(string value)
    {
        return (value ?? string.Empty).Trim().Replace('/', '\\');
    }
}
