using System.Collections.Generic;
using Avalonia.Input;
using Blast.Core.Interfaces;

namespace RegistryManager.Fluent.Plugin;

internal static class RegistryOperationCatalog
{
    private static readonly RegistrySearchOperation OpenInRegedit = new(
        RegistryOperationKind.OpenInRegedit,
        "Open in Registry Editor",
        "Open this key in regedit",
        "\uE8A7",
        new KeyGesture(Key.O, KeyModifiers.Control));

    private static readonly RegistrySearchOperation CopyPath = new(
        RegistryOperationKind.CopyPath,
        "Copy Path",
        "Copy full registry path",
        "\uE8C8",
        new KeyGesture(Key.C, KeyModifiers.Control));

    private static readonly RegistrySearchOperation CopyValueName = new(
        RegistryOperationKind.CopyValueName,
        "Copy Value Name",
        "Copy selected value name",
        "\uE8C8",
        new KeyGesture(Key.C, KeyModifiers.Control | KeyModifiers.Shift));

    private static readonly RegistrySearchOperation CopyValueData = new(
        RegistryOperationKind.CopyValueData,
        "Copy Value Data",
        "Copy selected value data",
        "\uE8C8",
        new KeyGesture(Key.D, KeyModifiers.Control | KeyModifiers.Shift));

    private static readonly RegistrySearchOperation ApplySuggestedQuery = new(
        RegistryOperationKind.ApplySuggestedQuery,
        "Use Query",
        "Apply this query in the search box",
        "\uE8AD",
        hideMainWindow: false);

    private static readonly RegistrySearchOperation CreateSubKey = new(
        RegistryOperationKind.CreateSubKey,
        "Create Subkey",
        "Create a new subkey under this key",
        "\uE8F4",
        new KeyGesture(Key.N, KeyModifiers.Control | KeyModifiers.Shift),
        hideMainWindow: false);

    private static readonly RegistrySearchOperation CreateStringValue = new(
        RegistryOperationKind.CreateStringValue,
        "Create String Value",
        "Create a new string value",
        "\uE8A5",
        new KeyGesture(Key.S, KeyModifiers.Control | KeyModifiers.Shift),
        hideMainWindow: false);

    private static readonly RegistrySearchOperation CreateDwordValue = new(
        RegistryOperationKind.CreateDwordValue,
        "Create DWORD Value",
        "Create a new DWORD (32-bit) value",
        "\uE8EF",
        new KeyGesture(Key.D, KeyModifiers.Control | KeyModifiers.Shift),
        hideMainWindow: false);

    private static readonly RegistrySearchOperation CreateQwordValue = new(
        RegistryOperationKind.CreateQwordValue,
        "Create QWORD Value",
        "Create a new QWORD (64-bit) value",
        "\uE8EF",
        new KeyGesture(Key.Q, KeyModifiers.Control | KeyModifiers.Shift),
        hideMainWindow: false);

    private static readonly RegistrySearchOperation SetValueFromClipboard = new(
        RegistryOperationKind.SetValueFromClipboard,
        "Set Value from Clipboard",
        "Paste clipboard content into this registry value",
        "\uE77F",
        new KeyGesture(Key.V, KeyModifiers.Control),
        hideMainWindow: false);

    private static readonly RegistrySearchOperation DeleteValue = new(
        RegistryOperationKind.DeleteValue,
        "Delete Value",
        "Delete this registry value",
        "\uE74D",
        new KeyGesture(Key.Delete),
        requiresConfirmation: true,
        hideMainWindow: false);

    private static readonly RegistrySearchOperation DeleteKey = new(
        RegistryOperationKind.DeleteKey,
        "Delete Key",
        "Delete this key and all of its subkeys",
        "\uE74D",
        new KeyGesture(Key.Delete, KeyModifiers.Shift),
        requiresConfirmation: true,
        hideMainWindow: false);

    private static readonly RegistrySearchOperation ExportKey = new(
        RegistryOperationKind.ExportKey,
        "Export Key (.reg)",
        "Export this key to a .reg file (Desktop or temp folder)",
        "\uEDE1",
        new KeyGesture(Key.E, KeyModifiers.Control),
        hideMainWindow: false);

    internal static IReadOnlyList<ISearchOperation> AppSupportedOperations { get; } =
    [
        OpenInRegedit,
        CopyPath,
        CopyValueName,
        CopyValueData,
        ApplySuggestedQuery,
        CreateSubKey,
        CreateStringValue,
        CreateDwordValue,
        CreateQwordValue,
        SetValueFromClipboard,
        DeleteValue,
        DeleteKey,
        ExportKey
    ];

    public static IList<ISearchOperation> CreateKeyOperations(bool allowDelete, bool isRoot)
    {
        var operations = new List<ISearchOperation>
        {
            OpenInRegedit,
            CopyPath,
            CreateSubKey
        };

        // Registry hives (root keys) generally don't support value creation/export. Avoid offering ops that will fail.
        if (!isRoot)
        {
            operations.Add(CreateStringValue);
            operations.Add(CreateDwordValue);
            operations.Add(CreateQwordValue);
            operations.Add(ExportKey);
        }

        if (allowDelete)
            operations.Add(DeleteKey);

        return operations;
    }

    public static IList<ISearchOperation> CreateValueOperations()
    {
        return
        [
            OpenInRegedit,
            CopyPath,
            CopyValueName,
            CopyValueData,
            SetValueFromClipboard,
            DeleteValue
        ];
    }

    public static IList<ISearchOperation> CreateCommandOperations()
    {
        return [ApplySuggestedQuery, CopyPath];
    }
}
