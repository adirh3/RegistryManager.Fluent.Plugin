using System;
using Microsoft.Win32;
using RegistryManager.Fluent.Plugin;

static class Program
{
    public static int Main()
    {
        var explorer = new RegistryExplorer();
        var hive = new RegistryHiveDescriptor(
            RegistryHive.CurrentUser,
            "HKEY_CURRENT_USER",
            "HKCU",
            "\uE77B",
            "Current user settings",
            "hkeycurrentuser");

        var basePath = new RegistryPath(hive, @"Software\RegistryManager.Fluent.Plugin.Test");
        Console.WriteLine("BaseKey: " + basePath.ShortPath);

        try
        {
            // Ensure base exists.
            try
            {
                using RegistryKey? createdBase = Registry.CurrentUser.CreateSubKey(@"Software\RegistryManager.Fluent.Plugin.Test", writable: true);
                if (createdBase is null)
                {
                    Console.WriteLine("FAIL: Create base HKCU test key");
                    return 1;
                }
            }
            catch (Exception e)
            {
                Console.WriteLine("FAIL: Create base HKCU test key: " + e.Message);
                return 1;
            }

            if (!explorer.TryCreateSubKey(basePath, out var createdKey))
            {
                Console.WriteLine("FAIL: CreateSubKey");
                return 1;
            }

            Console.WriteLine("OK: CreateSubKey -> " + createdKey.ShortPath);

            if (!explorer.TryCreateValue(createdKey, RegistryValueKind.String, out var stringName))
            {
                Console.WriteLine("FAIL: CreateStringValue");
                return 1;
            }

            if (!explorer.TryCreateValue(createdKey, RegistryValueKind.DWord, out var dwordName))
            {
                Console.WriteLine("FAIL: CreateDwordValue");
                return 1;
            }

            if (!explorer.TryCreateValue(createdKey, RegistryValueKind.QWord, out var qwordName))
            {
                Console.WriteLine("FAIL: CreateQwordValue");
                return 1;
            }

            Console.WriteLine($"OK: Create values -> {stringName}, {dwordName}, {qwordName}");

            if (!explorer.TrySetValueFromText(createdKey, dwordName, RegistryValueKind.DWord, "0x2A"))
            {
                Console.WriteLine("FAIL: SetValueFromText (DWORD)");
                return 1;
            }

            if (!explorer.TrySetValueFromText(createdKey, qwordName, RegistryValueKind.QWord, "123"))
            {
                Console.WriteLine("FAIL: SetValueFromText (QWORD)");
                return 1;
            }

            Console.WriteLine("OK: SetValueFromText");

            if (!explorer.TryExportKey(createdKey, out var exportPath))
            {
                Console.WriteLine("FAIL: ExportKey");
                return 1;
            }

            Console.WriteLine("OK: ExportKey -> " + exportPath);

            if (!explorer.TryDeleteValue(createdKey, stringName))
            {
                Console.WriteLine("FAIL: DeleteValue");
                return 1;
            }

            Console.WriteLine("OK: DeleteValue");

            if (!explorer.TryDeleteKey(createdKey, out var parent))
            {
                Console.WriteLine("FAIL: DeleteKey");
                return 1;
            }

            Console.WriteLine("OK: DeleteKey -> parent " + parent.ShortPath);
            return 0;
        }
        finally
        {
            // Best-effort cleanup of the whole test tree.
            try
            {
                using RegistryKey? baseKey = Registry.CurrentUser.OpenSubKey("Software", writable: true);
                baseKey?.DeleteSubKeyTree("RegistryManager.Fluent.Plugin.Test", throwOnMissingSubKey: false);
            }
            catch
            {
                // ignored
            }
        }
    }
}
