# RegistryManager.Fluent.Plugin

Fluent Search plugin for browsing and managing Windows Registry keys and values.

## Metadata

- Plugin Name: RegistryManager
- Display Name: Registry Manager
- Publisher: adirh3
- Search Tag: registry

## Features

- `registry` / `reg` tag for registry-focused search.
- Direct hive tags: `hkcu`, `hklm`, `hkcr`, `hku`, `hkcc`.
- `registry` tag searches recursively across all root hives.
- Hive/path tags search recursively inside that selected scope.
- Key results expose a main suggested tag with:
- Name: folder key name
- Value: full registry path (e.g. `HKEY_LOCAL_MACHINE\...`)
- Path browsing:
- Example: `registry HKCU\Software\Microsoft`
- Global search by key/value names and value data:
- Example: `registry find startup`
- Search is recursive across `HKCU`, `HKLM`, `HKCR`, `HKU`, and `HKCC`.
- Key operations:
- Open in Registry Editor
- Copy path
- Create subkey
- Create String/DWORD/QWORD values
- Delete key (with confirmation)
- Export key to `.reg`
- Value operations:
- Open parent key in Registry Editor
- Copy path/name/data
- Set value from clipboard (type-aware for String/DWORD/QWORD/MultiString/Binary)
- Delete value (with confirmation)

## Usage Tips

- Use empty `registry` query to see quick actions and root hives.
- Use a hive tag directly for scoped browsing, e.g. `hkcu software\microsoft`.
- Deletion operations prompt for confirmation in Fluent Search.
- Exported `.reg` files are created on Desktop (fallback: temp folder).

## Local commands

- dotnet build "RegistryManager.Fluent.Plugin.sln" -c Debug
- dotnet test "RegistryManager.Fluent.Plugin.sln" -c Debug
