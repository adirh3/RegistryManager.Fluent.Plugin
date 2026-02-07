using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using Blast.API.Search;
using Microsoft.Win32;
using TextCopy;

namespace RegistryManager.Fluent.Plugin;

internal sealed class RegistryExplorer
{
    private const int MaxDepth = 96;
    private const int MaxVisitedKeys = 600000;
    private const int MaxResultsPerBranch = 8;
    private static bool _searchTokensUnavailable;

    public bool KeyExists(RegistryPath path)
    {
        try
        {
            if (path.IsRoot)
                return true;

            using RegistryKey? key = OpenKey(path, writable: false);
            return key is not null;
        }
        catch
        {
            return false;
        }
    }

    public IReadOnlyList<RegistryKeyHit> BrowseKeys(
        RegistryPath parentPath,
        string filter,
        int limit,
        CancellationToken cancellationToken)
    {
        if (limit <= 0)
            return [];

        RegistryKey? key = OpenKey(parentPath, writable: false);
        if (key is null)
            return [];

        try
        {
            var results = new List<RegistryKeyHit>();
            foreach (string subKeyName in SafeGetSubKeyNames(key))
            {
                if (cancellationToken.IsCancellationRequested)
                    break;

                RegistryPath subPath = parentPath.Append(subKeyName);
                double score = CalculateMatchScore(subKeyName, filter, 12, 8, 4);
                if (!string.IsNullOrEmpty(filter) && score <= 0)
                    continue;

                if (string.IsNullOrEmpty(filter))
                    score = 11;

                results.Add(new RegistryKeyHit(subPath, score));
                if (results.Count >= limit)
                    break;
            }

            return results
                .OrderByDescending(r => r.Score)
                .ThenBy(r => r.Path.KeyName, StringComparer.OrdinalIgnoreCase)
                .Take(limit)
                .ToList();
        }
        finally
        {
            if (!parentPath.IsRoot)
                key.Dispose();
        }
    }

    public IReadOnlyList<RegistryValueHit> BrowseValues(
        RegistryPath keyPath,
        string filter,
        int limit,
        CancellationToken cancellationToken)
    {
        if (limit <= 0)
            return [];

        RegistryKey? key = OpenKey(keyPath, writable: false);
        if (key is null)
            return [];

        try
        {
            var results = new List<RegistryValueHit>();
            foreach (string valueName in SafeGetValueNames(key))
            {
                if (cancellationToken.IsCancellationRequested)
                    break;

                string displayName = string.IsNullOrEmpty(valueName) ? "(Default)" : valueName;
                RegistryValueKind valueKind = SafeGetValueKind(key, valueName);
                object valueData = SafeGetValueData(key, valueName);
                string valueText = RegistryValueFormatter.ToDisplayString(valueData, valueKind);

                double score = CalculateMatchScore(displayName, filter, 10, 7, 3) +
                               CalculateMatchScore(valueText, filter, 6, 4, 2);
                if (!string.IsNullOrEmpty(filter) && score <= 0)
                    continue;

                if (string.IsNullOrEmpty(filter))
                    score = 10;

                results.Add(new RegistryValueHit(keyPath, valueName, valueData, valueKind, score));
                if (results.Count >= limit)
                    break;
            }

            return results
                .OrderByDescending(r => r.Score)
                .ThenBy(r => r.ValueName, StringComparer.OrdinalIgnoreCase)
                .Take(limit)
                .ToList();
        }
        finally
        {
            if (!keyPath.IsRoot)
                key.Dispose();
        }
    }

    public IEnumerable<RegistrySearchHit> Find(
        string searchedText,
        int maxResults,
        CancellationToken cancellationToken,
        IReadOnlyList<RegistryPath>? scopeRoots = null)
    {
        if (string.IsNullOrWhiteSpace(searchedText) || maxResults <= 0)
            yield break;

        string term = searchedText.Trim();
        bool allowValueDataSearch = scopeRoots is { Count: > 0 } && scopeRoots.Any(root => !root.IsRoot);
        var yieldedSearchObjectIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int visited = 0;
        int yielded = 0;
        IReadOnlyList<RegistryPath> roots = scopeRoots is { Count: > 0 }
            ? scopeRoots
            : RegistryPathResolver.FindHives.Select(hive => new RegistryPath(hive, string.Empty)).ToArray();
        bool diversifyByBranch = scopeRoots is null || scopeRoots.Count == 0 || scopeRoots.All(path => path.IsRoot);
        var branchYieldCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        var stack = new Stack<(RegistryPath path, int depth)>();
        for (int i = roots.Count - 1; i >= 0; i--)
        {
            stack.Push((roots[i], 0));
        }

        while (stack.Count > 0 && !cancellationToken.IsCancellationRequested && visited < MaxVisitedKeys)
        {
            (RegistryPath path, int depth) item = stack.Pop();
            RegistryPath currentPath = item.path;
            int depth = item.depth;

            RegistryKey? key = OpenKey(currentPath, writable: false);
            if (key is null)
                continue;

            try
            {
                visited++;
                if (diversifyByBranch && IsBranchCapped(branchYieldCounts, currentPath))
                    continue;

                string keyName = currentPath.KeyName;
                double keyScore = CalculateMatchScore(keyName, term, 14, 9, 5) +
                                  CalculateMatchScore(currentPath.FullPath, term, 4, 2.5, 1.5);
                if (keyScore > 0 && yieldedSearchObjectIds.Add("key:" + currentPath.FullPath))
                {
                    if (diversifyByBranch && !TryTakeBranchSlot(branchYieldCounts, currentPath))
                        goto SkipKeyYield;

                    yield return new RegistrySearchHit(
                        RegistryHitKind.Key,
                        currentPath,
                        string.Empty,
                        null,
                        RegistryValueKind.Unknown,
                        keyScore);
                    yielded++;
                    if (yielded >= maxResults)
                        yield break;
                }
SkipKeyYield:

                double pathScore = CalculateMatchScore(currentPath.FullPath, term, 2, 1.5, 1);
                bool allowPathOnlyValueHits = term.Length >= 12;
                foreach (string valueName in SafeGetValueNames(key))
                {
                    if (cancellationToken.IsCancellationRequested)
                        break;

                    string displayName = string.IsNullOrEmpty(valueName) ? "(Default)" : valueName;
                    double valueNameScore = CalculateMatchScore(displayName, term, 12, 8, 4);
                    if (valueNameScore <= 0 && !allowValueDataSearch && !(allowPathOnlyValueHits && pathScore > 0))
                        continue;

                    RegistryValueKind kind = SafeGetValueKind(key, valueName);
                    object valueData = SafeGetValueData(key, valueName);

                    double valueDataScore = 0;
                    if (allowValueDataSearch && valueNameScore <= 0)
                    {
                        string valueText = RegistryValueFormatter.ToDisplayString(valueData, kind);
                        valueDataScore = CalculateMatchScore(valueText, term, 8, 5, 2);
                        if (valueDataScore <= 0 && !(allowPathOnlyValueHits && pathScore > 0))
                            continue;
                    }

                    // Avoid flooding results with values that only match due to the parent key path.
                    // For long/very specific terms, keep path-only value hits since they're usually useful details.
                    if (!allowPathOnlyValueHits && valueNameScore <= 0 && valueDataScore <= 0)
                        continue;

                    double valueScore = valueNameScore + valueDataScore + pathScore;
                    if (valueScore <= 0)
                        continue;

                    string dedupKey = "value:" + currentPath.FullPath + "|" + displayName;
                    if (!yieldedSearchObjectIds.Add(dedupKey))
                        continue;

                    yield return new RegistrySearchHit(
                        RegistryHitKind.Value,
                        currentPath,
                        valueName,
                        valueData,
                        kind,
                        valueScore);
                    yielded++;
                    if (yielded >= maxResults)
                        yield break;
                }

                if (depth >= MaxDepth)
                    continue;

                string[] subKeyNames = SafeGetSubKeyNames(key);
                if (subKeyNames.Length == 0)
                    continue;

                List<string> orderedNames = subKeyNames
                    .OrderByDescending(name => CalculateTraversalPriority(name, term, depth))
                    .ThenBy(name => name, StringComparer.OrdinalIgnoreCase)
                    .ToList();

                for (int i = orderedNames.Count - 1; i >= 0; i--)
                {
                    stack.Push((currentPath.Append(orderedNames[i]), depth + 1));
                }
            }
            finally
            {
                if (!currentPath.IsRoot)
                    key.Dispose();
            }
        }
    }

    public bool TryOpenInRegedit(RegistryPath path)
    {
        try
        {
            using RegistryKey? regEditKey =
                Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Applets\Regedit", true);
            // Regedit reads this value on startup to select the initial key.
            // When regedit is already running, starting a new instance without /m often won't re-read LastKey.
            // /m forces a new regedit instance so navigation works reliably.
            regEditKey?.SetValue("LastKey", "Computer\\" + path.FullPath, RegistryValueKind.String);

            Process.Start(new ProcessStartInfo
            {
                FileName = "regedit.exe",
                Arguments = "/m",
                UseShellExecute = true
            })?.Dispose();
            return true;
        }
        catch
        {
            return false;
        }
    }

    public bool TryCreateSubKey(RegistryPath parentPath, out RegistryPath createdPath)
    {
        createdPath = default;
        RegistryKey? parentKey = OpenKey(parentPath, writable: true);
        if (parentKey is null)
            return false;

        try
        {
            string newKeyName = GetUniqueSubKeyName(parentKey, "New Key");
            RegistryKey? created = parentKey.CreateSubKey(newKeyName, writable: true);
            if (created is null)
                return false;

            created.Dispose();
            createdPath = parentPath.Append(newKeyName);
            return true;
        }
        catch
        {
            return false;
        }
        finally
        {
            if (!parentPath.IsRoot)
                parentKey.Dispose();
        }
    }

    public bool TryCreateValue(RegistryPath path, RegistryValueKind valueKind, out string createdValueName)
    {
        createdValueName = string.Empty;
        RegistryKey? key = OpenKey(path, writable: true);
        if (key is null)
            return false;

        try
        {
            createdValueName = GetUniqueValueName(key);
            object defaultValue = valueKind switch
            {
                RegistryValueKind.String => string.Empty,
                RegistryValueKind.ExpandString => string.Empty,
                RegistryValueKind.MultiString => Array.Empty<string>(),
                RegistryValueKind.DWord => 0,
                RegistryValueKind.QWord => 0L,
                RegistryValueKind.Binary => Array.Empty<byte>(),
                _ => string.Empty
            };

            key.SetValue(createdValueName, defaultValue, valueKind);
            return true;
        }
        catch
        {
            return false;
        }
        finally
        {
            if (!path.IsRoot)
                key.Dispose();
        }
    }

    public bool TrySetValueFromClipboard(RegistryPath keyPath, string valueName, RegistryValueKind currentKind)
    {
        try
        {
            string clipboardText = Clipboard.GetText();
            if (string.IsNullOrWhiteSpace(clipboardText))
                return false;

            return TrySetValueFromText(keyPath, valueName, currentKind, clipboardText);
        }
        catch
        {
            return false;
        }
    }

    public bool TrySetValueFromText(
        RegistryPath keyPath,
        string valueName,
        RegistryValueKind currentKind,
        string textValue)
    {
        try
        {
            object converted = RegistryValueFormatter.ConvertClipboardText(textValue ?? string.Empty, currentKind);
            RegistryKey? key = OpenKey(keyPath, writable: true);
            if (key is null)
                return false;

            try
            {
                key.SetValue(valueName ?? string.Empty, converted, currentKind);
                return true;
            }
            finally
            {
                if (!keyPath.IsRoot)
                    key.Dispose();
            }
        }
        catch
        {
            return false;
        }
    }

    public bool TryDeleteValue(RegistryPath keyPath, string valueName)
    {
        RegistryKey? key = OpenKey(keyPath, writable: true);
        if (key is null)
            return false;

        try
        {
            string[] names = SafeGetValueNames(key);
            if (!names.Any(n => string.Equals(n, valueName, StringComparison.OrdinalIgnoreCase)))
                return false;

            key.DeleteValue(valueName, throwOnMissingValue: false);
            return true;
        }
        catch
        {
            return false;
        }
        finally
        {
            if (!keyPath.IsRoot)
                key.Dispose();
        }
    }

    public bool TryDeleteKey(RegistryPath keyPath, out RegistryPath parentPath)
    {
        parentPath = keyPath;
        if (keyPath.IsRoot || !keyPath.TryGetParentAndLeaf(out parentPath, out string subKeyName))
            return false;

        RegistryKey? parentKey = OpenKey(parentPath, writable: true);
        if (parentKey is null)
            return false;

        try
        {
            parentKey.DeleteSubKeyTree(subKeyName, throwOnMissingSubKey: false);
            return true;
        }
        catch
        {
            return false;
        }
        finally
        {
            if (!parentPath.IsRoot)
                parentKey.Dispose();
        }
    }

    public bool TryExportKey(RegistryPath keyPath, out string exportPath)
    {
        exportPath = string.Empty;
        if (keyPath.IsRoot)
            return false;

        try
        {
            string folder = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
                folder = Path.GetTempPath();

            string sanitizedBaseName = SanitizeFileName(keyPath.ShortPath.Replace('\\', '_'));
            string fileName = sanitizedBaseName + ".reg";
            string fullPath = Path.Combine(folder, fileName);

            if (File.Exists(fullPath))
            {
                string timestamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
                fullPath = Path.Combine(folder, sanitizedBaseName + "-" + timestamp + ".reg");
            }

            using Process? process = Process.Start(new ProcessStartInfo
            {
                FileName = "reg.exe",
                Arguments = $"export \"{keyPath.ShortPath}\" \"{fullPath}\" /y",
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            });

            if (process is null)
                return false;

            // Export can take a while for large keys.
            process.WaitForExit(60000);
            if (process.ExitCode != 0 || !File.Exists(fullPath))
            {
                // Preserve diagnostics for troubleshooting.
                try
                {
                    string stderr = process.StandardError.ReadToEnd();
                    string stdout = process.StandardOutput.ReadToEnd();
                    File.WriteAllText(fullPath + ".log",
                        $"ExitCode: {process.ExitCode}{Environment.NewLine}STDOUT:{Environment.NewLine}{stdout}{Environment.NewLine}STDERR:{Environment.NewLine}{stderr}");
                }
                catch
                {
                    // ignored
                }

                return false;
            }

            exportPath = fullPath;
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static RegistryKey? OpenKey(RegistryPath path, bool writable)
    {
        RegistryKey? root = path.Hive.Hive switch
        {
            RegistryHive.ClassesRoot => Registry.ClassesRoot,
            RegistryHive.CurrentUser => Registry.CurrentUser,
            RegistryHive.LocalMachine => Registry.LocalMachine,
            RegistryHive.Users => Registry.Users,
            RegistryHive.CurrentConfig => Registry.CurrentConfig,
            _ => null
        };

        if (root is null)
            return null;

        if (path.IsRoot)
            return root;

        try
        {
            return root.OpenSubKey(path.SubKey, writable);
        }
        catch
        {
            return null;
        }
    }

    private static string[] SafeGetSubKeyNames(RegistryKey key)
    {
        try
        {
            return key.GetSubKeyNames() ?? [];
        }
        catch
        {
            return [];
        }
    }

    private static string[] SafeGetValueNames(RegistryKey key)
    {
        try
        {
            return key.GetValueNames() ?? [];
        }
        catch
        {
            return [];
        }
    }

    private static RegistryValueKind SafeGetValueKind(RegistryKey key, string valueName)
    {
        try
        {
            return key.GetValueKind(valueName);
        }
        catch
        {
            return RegistryValueKind.String;
        }
    }

    private static object SafeGetValueData(RegistryKey key, string valueName)
    {
        try
        {
            return key.GetValue(valueName, string.Empty, RegistryValueOptions.DoNotExpandEnvironmentNames) ?? string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }

    private static string GetUniqueSubKeyName(RegistryKey parentKey, string baseName)
    {
        string[] existingNames = SafeGetSubKeyNames(parentKey);
        var existing = new HashSet<string>(existingNames, StringComparer.OrdinalIgnoreCase);
        if (!existing.Contains(baseName))
            return baseName;

        for (int index = 1; index < 1000; index++)
        {
            string candidate = $"{baseName} ({index})";
            if (!existing.Contains(candidate))
                return candidate;
        }

        return baseName + " " + Guid.NewGuid().ToString("N")[..4];
    }

    private static string GetUniqueValueName(RegistryKey key)
    {
        string[] existingNames = SafeGetValueNames(key);
        var existing = new HashSet<string>(existingNames, StringComparer.OrdinalIgnoreCase);
        const string baseName = "New Value";
        if (!existing.Contains(baseName))
            return baseName;

        for (int index = 1; index < 1000; index++)
        {
            string candidate = $"{baseName} #{index}";
            if (!existing.Contains(candidate))
                return candidate;
        }

        return baseName + " " + Guid.NewGuid().ToString("N")[..4];
    }

    private static double CalculateMatchScore(
        string candidate,
        string term,
        double exactScore,
        double startsWithScore,
        double containsScore)
    {
        if (string.IsNullOrWhiteSpace(term) || string.IsNullOrWhiteSpace(candidate))
            return 0;

        double tokenScore = SafeSearchTokens(candidate, term);
        if (string.Equals(candidate, term, StringComparison.OrdinalIgnoreCase))
            return exactScore + tokenScore;
        if (candidate.StartsWith(term, StringComparison.OrdinalIgnoreCase))
            return startsWithScore + tokenScore;
        if (candidate.Contains(term, StringComparison.OrdinalIgnoreCase))
            return containsScore + tokenScore;

        return tokenScore > 0 ? Math.Min(containsScore, tokenScore) : 0;
    }

    private static double CalculateTraversalPriority(string candidate, string term, int depth)
    {
        if (string.IsNullOrWhiteSpace(term) || string.IsNullOrWhiteSpace(candidate))
            return 0;

        double priority = 0;
        if (candidate.StartsWith(term, StringComparison.OrdinalIgnoreCase))
            priority += 8;
        else if (candidate.Contains(term, StringComparison.OrdinalIgnoreCase))
            priority += 5;
        else
            priority += SafeSearchTokens(candidate, term);

        if (depth <= 3)
            priority += GetCommonRootBranchPriority(candidate);

        return priority;
    }

    private static double GetCommonRootBranchPriority(string candidate)
    {
        if (string.IsNullOrWhiteSpace(candidate))
            return 0;

        string upper = candidate.ToUpperInvariant();
        if (upper.StartsWith("CONTROLSET", StringComparison.Ordinal))
            return 4;

        return upper switch
        {
            "SOFTWARE" => 6,
            "SYSTEM" => 7,
            "RESOURCEPOLICYSTORE" => 6,
            "CURRENTCONTROLSET" => 5,
            "CURRENTVERSION" => 3,
            "MICROSOFT" => 3,
            "WINDOWS" => 3,
            "WINDOWSRUNTIME" => 8,
            "ACTIVATABLECLASSID" => 8,
            "WOW6432NODE" => 2,
            _ => 0
        };
    }

    private static double SafeSearchTokens(string candidate, string term)
    {
        if (_searchTokensUnavailable)
            return 0;

        try
        {
            return candidate.SearchTokens(term, strictSearch: true);
        }
        catch
        {
            _searchTokensUnavailable = true;
            return 0;
        }
    }

    private static bool TryTakeBranchSlot(
        IDictionary<string, int> branchYieldCounts,
        RegistryPath path)
    {
        string branchKey = GetBranchKey(path);
        if (branchYieldCounts.TryGetValue(branchKey, out int count))
        {
            if (count >= MaxResultsPerBranch)
                return false;

            branchYieldCounts[branchKey] = count + 1;
            return true;
        }

        branchYieldCounts[branchKey] = 1;
        return true;
    }

    private static bool IsBranchCapped(
        IDictionary<string, int> branchYieldCounts,
        RegistryPath path)
    {
        string branchKey = GetBranchKey(path);
        return branchYieldCounts.TryGetValue(branchKey, out int count) && count >= MaxResultsPerBranch;
    }

    private static string GetBranchKey(RegistryPath path)
    {
        if (string.IsNullOrEmpty(path.SubKey))
            return path.Hive.ShortName;

        string[] parts = path.SubKey.Split(['\\'], StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
            return path.Hive.ShortName;

        int take = Math.Min(3, parts.Length);
        return path.Hive.ShortName + "\\" + string.Join("\\", parts.Take(take));
    }

    private static string SanitizeFileName(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return "registry-export";

        char[] invalid = Path.GetInvalidFileNameChars();
        var cleanChars = value
            .Select(ch => invalid.Contains(ch) ? '_' : ch)
            .ToArray();
        string clean = new string(cleanChars).Trim();
        return string.IsNullOrEmpty(clean) ? "registry-export" : clean;
    }
}
