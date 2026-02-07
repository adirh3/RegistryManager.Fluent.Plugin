using System;
using Microsoft.Win32;

namespace RegistryManager.Fluent.Plugin;

internal enum RegistryResultKind
{
    Key,
    Value,
    Command
}

internal enum RegistryOperationKind
{
    OpenInRegedit,
    CopyPath,
    CopyValueData,
    CopyValueName,
    ApplySuggestedQuery,
    CreateSubKey,
    CreateStringValue,
    CreateDwordValue,
    CreateQwordValue,
    SetValueFromClipboard,
    DeleteValue,
    DeleteKey,
    ExportKey
}

internal enum RegistryHitKind
{
    Key,
    Value
}

internal readonly record struct RegistryPath(RegistryHiveDescriptor Hive, string SubKey)
{
    public string FullPath => string.IsNullOrEmpty(SubKey) ? Hive.CanonicalName : Hive.CanonicalName + "\\" + SubKey;

    public string ShortPath => string.IsNullOrEmpty(SubKey) ? Hive.ShortName : Hive.ShortName + "\\" + SubKey;

    public string KeyName
    {
        get
        {
            if (string.IsNullOrEmpty(SubKey))
                return Hive.CanonicalName;

            int index = SubKey.LastIndexOf('\\');
            return index < 0 ? SubKey : SubKey[(index + 1)..];
        }
    }

    public bool IsRoot => string.IsNullOrEmpty(SubKey);

    public RegistryPath Append(string subKeyName)
    {
        if (string.IsNullOrWhiteSpace(subKeyName))
            return this;

        string appended = string.IsNullOrEmpty(SubKey)
            ? subKeyName.Trim('\\')
            : SubKey + "\\" + subKeyName.Trim('\\');
        return new RegistryPath(Hive, appended);
    }

    public bool TryGetParentAndLeaf(out RegistryPath parentPath, out string leafName)
    {
        parentPath = this;
        leafName = string.Empty;
        if (string.IsNullOrEmpty(SubKey))
            return false;

        int index = SubKey.LastIndexOf('\\');
        if (index < 0)
        {
            parentPath = new RegistryPath(Hive, string.Empty);
            leafName = SubKey;
            return true;
        }

        parentPath = new RegistryPath(Hive, SubKey[..index]);
        leafName = SubKey[(index + 1)..];
        return true;
    }
}

internal sealed record RegistryKeyHit(RegistryPath Path, double Score);

internal sealed record RegistryValueHit(
    RegistryPath KeyPath,
    string ValueName,
    object? ValueData,
    RegistryValueKind ValueKind,
    double Score);

internal sealed record RegistrySearchHit(
    RegistryHitKind HitKind,
    RegistryPath KeyPath,
    string ValueName,
    object? ValueData,
    RegistryValueKind ValueKind,
    double Score);
