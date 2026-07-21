using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace OpenWithCleaner;

/// <summary>
/// Provides registry scan and delete operations for "Open With" entries.
/// Scans HKCU, HKCR, and HKLM paths.
/// </summary>
public static class RegistryHelper
{
    // ── Registry paths ──────────────────────────────────────────────
    private const string FileExtsPath =
        @"Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts";

    private const string ApplicationsPath =
        @"Software\Classes\Applications";

    private const string ClassesPath =
        @"Software\Classes";

    private static readonly string[] MuiCachePaths = new[]
    {
        @"Software\Classes\Local Settings\Software\Microsoft\Windows\Shell\MuiCache",
        @"Software\Microsoft\Windows\Shell\MuiCache",
    };

    // ── Public API ──────────────────────────────────────────────────

    /// <summary>
    /// Scan ALL registry locations that contribute to the "Open With" menu.
    /// </summary>
    public static List<OpenWithEntry> ScanAll()
    {
        var entries = new List<OpenWithEntry>();

        // 1. FileExts — per-extension MRU lists & ProgIds (HKCU)
        ScanFileExts(entries);

        // 2. Applications — per-user app registrations (HKCU)
        ScanApplicationsKey(entries);

        // 3. Classes\ — per-user class extensions (HKCU\Software\Classes\.ext)
        ScanUserClassesExtensions(entries);

        // 4. HKCR\*\OpenWithList & OpenWithProgids — global (all-file) entries
        ScanGlobalMru(entries);
        ScanGlobalProgids(entries);

        // 5. HKCR\SystemFileAssociations — system-defined types
        ScanSystemFileAssociations(entries);

        // 6. HKLM\...\Applications — machine-wide program registrations
        ScanMachineApplications(entries, RegistryHive.LocalMachine, @"SOFTWARE\Classes\Applications");
        ScanMachineApplications(entries, RegistryHive.LocalMachine, @"SOFTWARE\Wow6432Node\Classes\Applications");

        // 7. HKCR\.ext\OpenWithProgids — system-level ProgIds per extension
        //    (e.g. .docx may have ProgIds installed by Office, LibreOffice, WPS, etc.)
        ScanHkcrExtensionProgids(entries);
        ScanHkcrExtensionMru(entries);

        // 8. App Paths — registered application paths (HKLM)
        //    Dead paths here mean unregistered but cached programs.
        ScanAppPaths(entries, RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths");
        ScanAppPaths(entries, RegistryHive.LocalMachine, @"SOFTWARE\Wow6432Node\Microsoft\Windows\CurrentVersion\App Paths");

        // 9. RecentApps — recently used application cache (HKCU)
        ScanRecentApps(entries);

        // 10. AppModel Repository — Store (AppX) packages' file-type assoc.
        ScanAppModelRepository(entries);

        // 11. Extensions\ContractId\Windows.Launch — structured AppX assoc.
        ScanExtensionsContractId(entries);

        // 12. ProgID registrations — actual ProgID keys with shell\open\command
        //     Only per-user (HKCU) — HKLM system ProgIDs are NEVER safe to delete.
        ScanProgidRegistrations(entries, RegistryHive.CurrentUser, @"Software\Classes", "HKEY_CURRENT_USER");

        // 13. StartMenuInternet — registered browser/file-assoc clients (HKLM)
        ScanStartMenuInternet(entries);

        return entries;
    }

    /// <summary>
    /// Delete a single entry. Returns true on success.
    /// HKCR entries are mapped to HKCU or HKLM for actual deletion.
    /// </summary>
    public static bool DeleteEntry(OpenWithEntry entry)
    {
        // HKCR (ClassesRoot) is a virtual view - cannot write to it directly.
        // Map to HKCU first (per-user), then HKLM (machine-wide) as fallback.
        if (entry.Hive == RegistryHive.ClassesRoot)
            return DeleteEntryMapped(entry, RegistryHive.CurrentUser, @"Software\Classes\") ||
                   DeleteEntryMapped(entry, RegistryHive.LocalMachine, @"SOFTWARE\Classes\");

        return DeleteEntryAtHive(entry, entry.Hive);
    }

    private static bool DeleteEntryMapped(OpenWithEntry entry, RegistryHive targetHive, string prefix)
    {
        // Build a mapped copy of the entry with the target hive
        var mapped = new OpenWithEntry
        {
            IsSubKey = entry.IsSubKey,
            Hive = targetHive,
            KeyPath = prefix + entry.KeyPath,
            ValueName = entry.ValueName,
        };
        return DeleteEntryAtHive(mapped, targetHive);
    }

    private static bool DeleteEntryAtHive(OpenWithEntry entry, RegistryHive hive)
    {
        try
        {
            if (entry.IsSubKey)
            {
                using var parentKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64)
                    .OpenSubKey(entry.KeyPath, writable: true);
                if (parentKey == null) return false;
                parentKey.DeleteSubKeyTree(entry.ValueName, throwOnMissingSubKey: false);
                return true;
            }
            else
            {
                using var key = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64)
                    .OpenSubKey(entry.KeyPath, writable: true);
                if (key == null) return false;
                key.DeleteValue(entry.ValueName, throwOnMissingValue: false);

                if (entry.KeyPath.EndsWith(@"\OpenWithList"))
                    CleanupMruList(key);

                return true;
            }
        }
        catch (System.Security.SecurityException)
        {
            return false;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Resolve friendly name from MuiCache or ProgID default value.</summary>
    public static string GetFriendlyName(string program)
    {
        if (string.IsNullOrWhiteSpace(program)) return "";
        // Try MuiCache first
        foreach (var muiPath in MuiCachePaths)
        {
            using var key = Registry.CurrentUser.OpenSubKey(muiPath);
            if (key == null) continue;
            var val = key.GetValue(program) as string;
            if (!string.IsNullOrWhiteSpace(val)) return val;
            val = key.GetValue(program + ".FriendlyAppName") as string;
            if (!string.IsNullOrWhiteSpace(val)) return val;
            val = key.GetValue(@"Applications\" + program) as string;
            if (!string.IsNullOrWhiteSpace(val)) return val;
            var fn = Path.GetFileName(program);
            if (fn != program)
            {
                val = key.GetValue(fn) as string;
                if (!string.IsNullOrWhiteSpace(val)) return val;
                val = key.GetValue(fn + ".FriendlyAppName") as string;
                if (!string.IsNullOrWhiteSpace(val)) return val;
            }
        }
        // Fallback 1: read ProgID's default (unnamed) value from HKCR
        try
        {
            using var clsKey = Registry.ClassesRoot.OpenSubKey(program);
            if (clsKey != null)
            {
                var def = clsKey.GetValue("") as string;
                if (!string.IsNullOrWhiteSpace(def)) return def;
                // Fallback 2: ProgID\Application\ApplicationName
                using var appKey = clsKey.OpenSubKey("Application");
                if (appKey != null)
                {
                    var appName = appKey.GetValue("ApplicationName") as string;
                    if (!string.IsNullOrWhiteSpace(appName)) return appName;
                }
            }
        }
        catch { }
        return "";
    }

    // ── Status check helpers ────────────────────────────────────────

    public static bool IsExeAvailable(string exeName)
    {
        if (string.IsNullOrWhiteSpace(exeName)) return false;
        try
        {
            if (exeName.IndexOf('\\') >= 0 || exeName.IndexOf('/') >= 0)
                return File.Exists(exeName);
            var pathEnv = Environment.GetEnvironmentVariable("PATH");
            if (pathEnv != null)
            {
                foreach (var dir in pathEnv.Split(';'))
                {
                    var t = dir.Trim();
                    if (t.Length == 0) continue;
                    if (File.Exists(Path.Combine(t, exeName))) return true;
                }
            }
            var sys = Environment.GetFolderPath(Environment.SpecialFolder.System);
            if (File.Exists(Path.Combine(sys, exeName))) return true;
            var win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            if (File.Exists(Path.Combine(win, exeName))) return true;
        }
        catch { }
        return false;
    }

    public static bool IsProgIdValid(string progId)
    {
        if (string.IsNullOrWhiteSpace(progId)) return false;
        try
        {
            // AppX ProgIds: check if the ProgId key still has a valid command
            if (progId.StartsWith("AppX", StringComparison.OrdinalIgnoreCase))
            {
                using var appxKey = Registry.ClassesRoot.OpenSubKey(progId);
                if (appxKey == null) return false;
                // Has a shell command? If so, check if the exe exists.
                using var appxCmd = appxKey.OpenSubKey(@"shell\open\command");
                if (appxCmd != null)
                {
                    var cmd = appxCmd.GetValue("") as string;
                    if (!string.IsNullOrWhiteSpace(cmd))
                        return File.Exists(ExtractExePath(cmd));
                }
                // AppX ProgId exists but no command = stub from uninstalled app
                return false;
            }
            if (progId.StartsWith("Applications\\", StringComparison.OrdinalIgnoreCase))
                return IsExeAvailable(progId.Replace("Applications\\", ""));
            using var clsKey = Registry.ClassesRoot.OpenSubKey(progId);
            if (clsKey == null) return false;
            using var cmdKey = clsKey.OpenSubKey(@"shell\open\command");
            if (cmdKey != null)
            {
                var cmd = cmdKey.GetValue("") as string;
                if (!string.IsNullOrWhiteSpace(cmd))
                    return File.Exists(ExtractExePath(cmd));
            }
            return true;
        }
        catch { return false; }
    }

    public static string ExtractExePath(string command)
    {
        if (string.IsNullOrWhiteSpace(command)) return "";
        try
        {
            var t = command.Trim();
            if (t.StartsWith("\""))
            {
                var end = t.IndexOf('"', 1);
                return end > 1 ? t.Substring(1, end - 1) : "";
            }
            return t.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)[0];
        }
        catch { return ""; }
    }

    // ── Scan: FileExts (HKCU) ───────────────────────────────────────

    private static void ScanFileExts(List<OpenWithEntry> entries)
    {
        using var key = Registry.CurrentUser.OpenSubKey(FileExtsPath);
        if (key == null) return;
        foreach (var ext in key.GetSubKeyNames())
        {
            if (!ext.StartsWith(".")) continue;
            ScanOpenWithList(FileExtsPath, ext, "HKEY_CURRENT_USER", RegistryHive.CurrentUser, entries, "MRU List");
            ScanOpenWithProgids(FileExtsPath, ext, "HKEY_CURRENT_USER", RegistryHive.CurrentUser, entries, "ProgId");
        }
    }

    // ── Scan: HKCU\Software\Classes\.ext ────────────────────────────

    private static void ScanUserClassesExtensions(List<OpenWithEntry> entries)
    {
        using var key = Registry.CurrentUser.OpenSubKey(ClassesPath);
        if (key == null) return;
        foreach (var ext in key.GetSubKeyNames())
        {
            if (!ext.StartsWith(".")) continue;
            // Don't double-count Applications folder
            if (ext.Equals("Applications", StringComparison.OrdinalIgnoreCase)) continue;
            ScanOpenWithList(ClassesPath, ext, "HKEY_CURRENT_USER", RegistryHive.CurrentUser, entries, "MRU List");
            ScanOpenWithProgids(ClassesPath, ext, "HKEY_CURRENT_USER", RegistryHive.CurrentUser, entries, "ProgId");
        }
    }

    // ── Scan: HKCR\* (global) ───────────────────────────────────────

    private static void ScanGlobalMru(List<OpenWithEntry> entries)
    {
        const string path = @"*\OpenWithList";
        using var key = Registry.ClassesRoot.OpenSubKey(path);
        if (key == null) return;
        foreach (var name in key.GetValueNames())
        {
            if (string.Equals(name, "MRUList", StringComparison.OrdinalIgnoreCase)) continue;
            var prog = key.GetValue(name) as string;
            if (string.IsNullOrWhiteSpace(prog)) continue;
            entries.Add(new OpenWithEntry
            {
                Extension = "*",
                Program = prog,
                FriendlyName = GetFriendlyName(prog),
                SourceType = "Global MRU List",
                Status = IsExeAvailable(prog) ? "Exists" : "Missing",
                FullPath = $@"HKEY_CLASSES_ROOT\{path}  [{name}]",
                Hive = RegistryHive.ClassesRoot,
                KeyPath = path,
                ValueName = name,
            });
        }
    }

    private static void ScanGlobalProgids(List<OpenWithEntry> entries)
    {
        const string path = @"*\OpenWithProgids";
        using var key = Registry.ClassesRoot.OpenSubKey(path);
        if (key == null) return;
        foreach (var pid in key.GetValueNames())
        {
            if (string.IsNullOrWhiteSpace(pid)) continue;
            entries.Add(new OpenWithEntry
            {
                Extension = "*",
                Program = pid,
                FriendlyName = GetFriendlyName(pid),
                SourceType = "Global ProgId",
                Status = IsProgIdValid(pid) ? "Exists" : "Missing",
                FullPath = $@"HKEY_CLASSES_ROOT\{path}  [{pid}]",
                Hive = RegistryHive.ClassesRoot,
                KeyPath = path,
                ValueName = pid,
            });
        }
    }

    // ── Scan: HKCR\SystemFileAssociations ───────────────────────────

    private static void ScanSystemFileAssociations(List<OpenWithEntry> entries)
    {
        using var sfa = Registry.ClassesRoot.OpenSubKey(@"SystemFileAssociations");
        if (sfa == null) return;
        foreach (var typeName in sfa.GetSubKeyNames())
        {
            var listPath = $@"SystemFileAssociations\{typeName}\OpenWithList";
            using var listKey = Registry.ClassesRoot.OpenSubKey(listPath);
            if (listKey == null) continue;
            foreach (var name in listKey.GetValueNames())
            {
                if (string.Equals(name, "MRUList", StringComparison.OrdinalIgnoreCase)) continue;
                var prog = listKey.GetValue(name) as string;
                if (string.IsNullOrWhiteSpace(prog)) continue;
                entries.Add(new OpenWithEntry
                {
                    Extension = $"(System) {typeName}",
                    Program = prog,
                    FriendlyName = GetFriendlyName(prog),
                    SourceType = "System MRU List",
                    Status = IsExeAvailable(prog) ? "Exists" : "Missing",
                    FullPath = $@"HKEY_CLASSES_ROOT\{listPath}  [{name}]",
                    Hive = RegistryHive.ClassesRoot,
                    KeyPath = listPath,
                    ValueName = name,
                });
            }
        }
    }

    // ── Scan: HKCR\.ext\... — system-level extension ProgIds ─────────
    // These reflect ALL ProgIds registered for an extension system-wide.
    // This is where apps like LibreOffice, WPS, Adobe, etc. register themselves.

    private static void ScanHkcrExtensionProgids(List<OpenWithEntry> entries)
    {
        ScanExtensionProgidsAtHive(entries, RegistryHive.CurrentUser, @"Software\Classes", "HKEY_CURRENT_USER");
        ScanExtensionProgidsAtHive(entries, RegistryHive.LocalMachine, @"SOFTWARE\Classes", "HKEY_LOCAL_MACHINE");
        ScanExtensionProgidsAtHive(entries, RegistryHive.LocalMachine, @"SOFTWARE\Wow6432Node\Classes", "HKEY_LOCAL_MACHINE");
    }

    private static void ScanExtensionProgidsAtHive(List<OpenWithEntry> entries, RegistryHive hive, string basePath, string displayPrefix)
    {
        try
        {
            using var classesKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64).OpenSubKey(basePath);
            if (classesKey == null) return;

            foreach (var ext in classesKey.GetSubKeyNames())
            {
                if (!ext.StartsWith(".")) continue;

                var progPath = $@"{basePath}\{ext}\OpenWithProgids";
                using var progKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64).OpenSubKey(progPath);
                if (progKey == null) continue;

                foreach (var pid in progKey.GetValueNames())
                {
                    if (string.IsNullOrWhiteSpace(pid)) continue;
                    entries.Add(new OpenWithEntry
                    {
                        Extension = ext,
                        Program = pid,
                        FriendlyName = GetFriendlyName(pid),
                        SourceType = "ProgId",
                        Status = IsProgIdValid(pid) ? "Exists" : "Missing",
                        FullPath = $@"{displayPrefix}\{progPath}  [{pid}]",
                        Hive = hive,
                        KeyPath = progPath,
                        ValueName = pid,
                    });
                }
            }
        }
        catch
        {
        }
    }

    private static void ScanHkcrExtensionMru(List<OpenWithEntry> entries)
    {
        ScanExtensionMruAtHive(entries, RegistryHive.CurrentUser, @"Software\Classes", "HKEY_CURRENT_USER");
        ScanExtensionMruAtHive(entries, RegistryHive.LocalMachine, @"SOFTWARE\Classes", "HKEY_LOCAL_MACHINE");
        ScanExtensionMruAtHive(entries, RegistryHive.LocalMachine, @"SOFTWARE\Wow6432Node\Classes", "HKEY_LOCAL_MACHINE");
    }

    private static void ScanExtensionMruAtHive(List<OpenWithEntry> entries, RegistryHive hive, string basePath, string displayPrefix)
    {
        try
        {
            using var classesKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64).OpenSubKey(basePath);
            if (classesKey == null) return;

            foreach (var ext in classesKey.GetSubKeyNames())
            {
                if (!ext.StartsWith(".")) continue;

                var mruPath = $@"{basePath}\{ext}\OpenWithList";
                using var mruKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64).OpenSubKey(mruPath);
                if (mruKey == null) continue;

                foreach (var name in mruKey.GetValueNames())
                {
                    if (string.Equals(name, "MRUList", StringComparison.OrdinalIgnoreCase)) continue;
                    var prog = mruKey.GetValue(name) as string;
                    if (string.IsNullOrWhiteSpace(prog)) continue;
                    entries.Add(new OpenWithEntry
                    {
                        Extension = ext,
                        Program = prog,
                        FriendlyName = GetFriendlyName(prog),
                        SourceType = "MRU List",
                        Status = IsExeAvailable(prog) ? "Exists" : "Missing",
                        FullPath = $@"{displayPrefix}\{mruPath}  [{name}]",
                        Hive = hive,
                        KeyPath = mruPath,
                        ValueName = name,
                    });
                }
            }
        }
        catch
        {
        }
    }

    // ── Scan: HKLM\...\Applications ─────────────────────────────────

    private static void ScanMachineApplications(List<OpenWithEntry> entries, RegistryHive hive, string basePath)
    {
        try
        {
            using var key = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64)
                .OpenSubKey(basePath);
            if (key == null) return;

            foreach (var appName in key.GetSubKeyNames())
            {
                using var appKey = key.OpenSubKey(appName);
                if (appKey == null) continue;
                var exePath = appKey.GetValue("") as string;
                var hives = hive == RegistryHive.LocalMachine ? "HKEY_LOCAL_MACHINE" : hive.ToString();

                entries.Add(new OpenWithEntry
                {
                    Extension = "*",
                    Program = appName,
                    FriendlyName = !string.IsNullOrEmpty(exePath) ? GetFriendlyName(exePath) : "",
                    SourceType = "Application",
                    Status = !string.IsNullOrEmpty(exePath)
                        ? (File.Exists(exePath) ? "Exists" : "Missing")
                        : "Unknown",
                    FullPath = $@"{hives}\{basePath}\{appName}",
                    Hive = hive,
                    KeyPath = basePath,
                    ValueName = appName,
                    IsSubKey = true,
                });
            }
        }
        catch
        {
            // Access denied (not admin) — skip silently
        }
    }

    // ── Scan: App Paths (HKLM) — program registration cache ───────

    private static void ScanAppPaths(List<OpenWithEntry> entries, RegistryHive hive, string basePath)
    {
        try
        {
            using var key = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64)
                .OpenSubKey(basePath);
            if (key == null) return;

            foreach (var appName in key.GetSubKeyNames())
            {
                using var appKey = key.OpenSubKey(appName);
                if (appKey == null) continue;

                var exePath = appKey.GetValue("") as string;
                var friendlyName = appKey.GetValue("UseApplicationName") as string
                    ?? GetFriendlyName(appName);

                entries.Add(new OpenWithEntry
                {
                    Extension = "*",
                    Program = appName,
                    FriendlyName = friendlyName,
                    SourceType = "App Path",
                    Status = !string.IsNullOrEmpty(exePath)
                        ? (File.Exists(exePath) ? "Exists" : "Missing")
                        : "Unknown",
                    FullPath = $@"HKEY_LOCAL_MACHINE\{basePath}\{appName}",
                    Hive = hive,
                    KeyPath = basePath,
                    ValueName = appName,
                    IsSubKey = true,
                });
            }
        }
        catch
        {
            // Access denied — skip silently
        }
    }

    // ── Scan: RecentApps (HKCU) — recently used app cache ──────────

    private static void ScanRecentApps(List<OpenWithEntry> entries)
    {
        const string path = @"Software\Microsoft\Windows\CurrentVersion\Search\RecentApps";
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(path);
            if (key == null) return;

            foreach (var appName in key.GetSubKeyNames())
            {
                using var appKey = key.OpenSubKey(appName);
                if (appKey == null) continue;

                var exePath = appKey.GetValue("ExePath") as string
                    ?? appKey.GetValue("") as string
                    ?? "";

                var displayName = appKey.GetValue("DisplayName") as string
                    ?? GetFriendlyName(appName);

                entries.Add(new OpenWithEntry
                {
                    Extension = "*",
                    Program = appName,
                    FriendlyName = displayName,
                    SourceType = "Recent App",
                    Status = !string.IsNullOrEmpty(exePath)
                        ? (File.Exists(exePath) ? "Exists" : "Missing")
                        : "Unknown",
                    FullPath = $@"HKEY_CURRENT_USER\{path}\{appName}",
                    Hive = RegistryHive.CurrentUser,
                    KeyPath = path,
                    ValueName = appName,
                    IsSubKey = true,
                });
            }
        }
        catch
        {
            // Skip silently
        }
    }

    // ── Scan: AppModel Repository (AppX / Store packages) ──────────
    // Tries multiple registry paths where Store-app file-type associations may hide.
    // - HKCU\Software\Classes\Local Settings\... (per-user)
    // - HKCR\Local Settings\... (merged view, may not always work)
    // - HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\AppModel\... (machine-wide)

    private static void ScanAppModelRepository(List<OpenWithEntry> entries)
    {
        // Try HKCU first (most reliable for per-user Store app data)
        var paths = new[]
        {
            (hive: RegistryHive.CurrentUser, regView: RegistryView.Registry64,
             prefix: "HKEY_CURRENT_USER",
             p: @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages"),
        };

        foreach (var (hive, regView, prefix, p) in paths)
            ScanAppModelPath(entries, hive, regView, prefix, p);
    }

    private static void ScanAppModelPath(List<OpenWithEntry> entries,
        RegistryHive hive, RegistryView regView, string prefix, string p)
    {
        try
        {
            using var repo = RegistryKey.OpenBaseKey(hive, regView).OpenSubKey(p);
            if (repo == null) return;

            foreach (var pkg in repo.GetSubKeyNames())
            {
                using var pkgKey = repo.OpenSubKey(pkg);
                if (pkgKey == null) continue;

                var displayName = pkgKey.GetValue("DisplayName") as string ?? pkg;

                // Try AppCapabilities\FileTypeAssociation
                using var ftaKey = pkgKey.OpenSubKey(@"AppCapabilities\FileTypeAssociation");
                if (ftaKey != null)
                {
                    foreach (var ext in ftaKey.GetSubKeyNames())
                    {
                        if (!ext.StartsWith(".")) continue;
                        entries.Add(new OpenWithEntry
                        {
                            Extension = ext,
                            Program = pkg,
                            FriendlyName = displayName,
                            SourceType = "Store App",
                            Status = "Exists",
                            FullPath = $@"{prefix}\{p}\{pkg}\AppCapabilities\FileTypeAssociation\{ext}",
                            Hive = hive,
                            KeyPath = $@"{p}\{pkg}\AppCapabilities\FileTypeAssociation",
                            ValueName = ext,
                            IsSubKey = true,
                        });
                    }
                }
            }
        }
        catch
        {
            // Path may not exist
        }
    }

    // ── Scan: Extensions\ContractId\Windows.Launch — structured AppX assoc. ─
    // UWP apps declare file type support here via PackageId → ActivatableClassId.
    // Residual entries from uninstalled Store apps often remain here.

    private static void ScanExtensionsContractId(List<OpenWithEntry> entries)
    {
        const string p = @"Extensions\ContractId\Windows.Launch\PackageId";
        try
        {
            using var root = Registry.ClassesRoot.OpenSubKey(p);
            if (root == null) return;

            foreach (var pkgId in root.GetSubKeyNames())
            {
                using var pkgKey = root.OpenSubKey(pkgId);
                if (pkgKey == null) continue;

                // Each ActivatableClassId lists SupportedFileTypes
                var acPath = @"ActivatableClassId";
                using var acKey = pkgKey.OpenSubKey(acPath);
                if (acKey == null) continue;

                foreach (var classId in acKey.GetSubKeyNames())
                {
                    using var classKey = acKey.OpenSubKey(classId);
                    if (classKey == null) continue;

                    // Read SupportedFileTypes subkey — value names are extensions
                    using var sftKey = classKey.OpenSubKey("SupportedFileTypes");
                    if (sftKey == null) continue;

                    foreach (var ext in sftKey.GetValueNames())
                    {
                        if (!ext.StartsWith(".")) continue;
                        entries.Add(new OpenWithEntry
                        {
                            Extension = ext,
                            Program = pkgId,
                            FriendlyName = classId,
                            SourceType = "Store App",
                            Status = "Exists",
                            FullPath = $@"HKEY_CLASSES_ROOT\{p}\{pkgId}\{acPath}\{classId}\SupportedFileTypes  [{ext}]",
                            Hive = RegistryHive.ClassesRoot,
                            KeyPath = $@"{p}\{pkgId}\{acPath}\{classId}\SupportedFileTypes",
                            ValueName = ext,
                        });
                    }
                }
            }
        }
        catch
        {
            // Path may not exist
        }
    }

    // ── Scan: StartMenuInternet clients (HKLM) ──────────────────────
    // Browsers and other apps register file/URL associations here.
    // Even if the ProgId is removed from HKCR\.ext, residual entries
    // in Capabilities\FileAssociations can still show in "Open With".

    private static void ScanStartMenuInternet(List<OpenWithEntry> entries)
    {
        var roots = new[]
        {
            (RegistryHive.LocalMachine, @"SOFTWARE\Clients\StartMenuInternet", "HKEY_LOCAL_MACHINE"),
            (RegistryHive.LocalMachine, @"SOFTWARE\Wow6432Node\Clients\StartMenuInternet", "HKEY_LOCAL_MACHINE"),
        };

        foreach (var (hive, basePath, displayPrefix) in roots)
        {
            try
            {
                using var root = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64).OpenSubKey(basePath);
                if (root == null) continue;

                foreach (var clientName in root.GetSubKeyNames())
                {
                    var clientPath = $@"{basePath}\{clientName}";
                    using var clientKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64).OpenSubKey(clientPath);
                    if (clientKey == null) continue;

                    var displayName = clientKey.GetValue("") as string ?? clientName;

                    // FileAssociations
                    using var faKey = clientKey.OpenSubKey(@"Capabilities\FileAssociations");
                    if (faKey != null)
                    {
                        foreach (var ext in faKey.GetValueNames())
                        {
                            if (!ext.StartsWith(".")) continue;
                            var progId = faKey.GetValue(ext) as string ?? "";
                            if (string.IsNullOrWhiteSpace(progId)) continue;
                            entries.Add(new OpenWithEntry
                            {
                                Extension = ext,
                                Program = progId,
                                FriendlyName = displayName,
                                SourceType = "Application",
                                Status = IsProgIdValid(progId) ? "Exists" : "Missing",
                                FullPath = $@"{displayPrefix}\{clientPath}\Capabilities\FileAssociations  [{ext}]",
                                Hive = hive,
                                KeyPath = $@"{clientPath}\Capabilities\FileAssociations",
                                ValueName = ext,
                            });
                        }
                    }
                }
            }
            catch
            {
                // Access denied or path not found
            }
        }
    }

    // ── Application registrations (HKCU) ────────────────────────────

    private static void ScanApplicationsKey(List<OpenWithEntry> entries)
    {
        using var key = Registry.CurrentUser.OpenSubKey(ApplicationsPath);
        if (key == null) return;
        foreach (var appName in key.GetSubKeyNames())
        {
            using var appKey = key.OpenSubKey(appName);
            if (appKey == null) continue;
            var exePath = appKey.GetValue("") as string;
            var friendlyName = !string.IsNullOrEmpty(exePath) ? GetFriendlyName(exePath) : "";
            var status = "Unknown";
            if (!string.IsNullOrEmpty(exePath))
                status = File.Exists(exePath) ? "Exists" : "Missing";
            else if (!IsExeAvailable(appName))
                status = "Missing";

            entries.Add(new OpenWithEntry
            {
                Extension = "*",
                Program = appName,
                FriendlyName = friendlyName,
                SourceType = "Application",
                Status = status,
                FullPath = $@"HKEY_CURRENT_USER\{ApplicationsPath}\{appName}",
                Hive = RegistryHive.CurrentUser,
                KeyPath = ApplicationsPath,
                ValueName = appName,
                IsSubKey = true,
            });
        }
    }

    // ── Scan: ProgID Registrations — actual ProgID keys ────────────
    // Scans for ProgID entries like calibre64bit.AssocFile.AZW that have
    // shell\open\command with an exe path. These are the actual registered
    // program identities that appear in "Open With" menus.

    private static void ScanProgidRegistrations(List<OpenWithEntry> entries,
        RegistryHive hive, string basePath, string displayPrefix)
    {
        // System keys to skip — these are not ProgIDs
        var skipPrefixes = new[] { ".", "AppX", "App_", "{", "CLSID", "Interface",
            "Installer", "TypeLib", "Record", "ActivatableClasses",
            "Extensions", "Local Settings", "Wow6432Node", "PROCESSOR" };
        var skipExact = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Applications", "SystemFileAssociations", "AllFilesystemObjects",
            "Directory", "Drive", "Folder", "Network", "Printers",
            // ⚠ CRITICAL SYSTEM PROGIDs — deleting these breaks Windows
            "exefile", "cmdfile", "batfile", "comfile", "piffile",
            "lnkfile", "regfile", "vbsfile", "jsfile", "jsefile",
            "wsffile", "wshfile", "scrfile", "hlpfile",
            "inffile", "chmfile", "txtfile", "Unknown",
            "Briefcase", "Cabinet",
            "Shortcut", "InternetShortcut",
            "Device", "AudioCD", "DVD",
        };

        try
        {
            using var classesKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64)
                .OpenSubKey(basePath);
            if (classesKey == null) return;

            foreach (var sub in classesKey.GetSubKeyNames())
            {
                // Skip file extensions, system keys, AppX, etc.
                if (skipExact.Contains(sub)) continue;
                bool skip = false;
                foreach (var p in skipPrefixes)
                    if (sub.StartsWith(p, StringComparison.OrdinalIgnoreCase))
                    { skip = true; break; }
                if (skip) continue;

                // Check if this subkey has shell\open\command
                using var subKey = classesKey.OpenSubKey(sub);
                if (subKey == null) continue;

                var defaultName = subKey.GetValue("") as string; // Friendly name from ProgID

                using var cmdKey = subKey.OpenSubKey(@"shell\open\command");
                if (cmdKey == null)
                {
                    // No direct command — check DefaultApp or shell\(default)\command
                    using var defApp = subKey.OpenSubKey(@"shell\");
                    if (defApp != null)
                    {
                        var defCmd = defApp.GetValue("") as string;
                        if (!string.IsNullOrEmpty(defCmd))
                        {
                            using var defCmdKey = subKey.OpenSubKey($@"shell\{defCmd}\command");
                            if (defCmdKey != null && !string.IsNullOrEmpty(defCmdKey.GetValue("") as string))
                                ScanProgidEntry(entries, sub, defaultName, subKey, defCmdKey, hive, basePath, displayPrefix);
                        }
                    }
                    continue;
                }

                ScanProgidEntry(entries, sub, defaultName, subKey, cmdKey, hive, basePath, displayPrefix);
            }
        }
        catch
        {
            // Access denied or path not found
        }
    }

    private static void ScanProgidEntry(List<OpenWithEntry> entries, string progId,
        string? defaultName, RegistryKey subKey, RegistryKey cmdKey,
        RegistryHive hive, string basePath, string displayPrefix)
    {
        var cmd = cmdKey.GetValue("") as string;
        if (string.IsNullOrWhiteSpace(cmd)) return;

        var exePath = ExtractExePath(cmd);
        var friendly = defaultName ?? GetFriendlyName(progId);
        var displayHive = displayPrefix;

        entries.Add(new OpenWithEntry
        {
            Extension = "*",
            Program = progId,
            FriendlyName = friendly,
            SourceType = "ProgId Registration",
            Status = !string.IsNullOrEmpty(exePath)
                ? (File.Exists(exePath) ? "Exists" : "Missing")
                : "Unknown",
            FullPath = $@"{displayHive}\{basePath}\{progId}",
            Hive = hive,
            KeyPath = basePath,
            ValueName = progId,
            IsSubKey = true,
        });
    }

    // ── Generic MRU / ProgId scanners ───────────────────────────────

    private static void ScanOpenWithList(string basePath, string extName,
        string displayHive, RegistryHive hive, List<OpenWithEntry> entries, string sourceType)
    {
        var keyPath = $@"{basePath}\{extName}\OpenWithList";
        using var key = Registry.CurrentUser.OpenSubKey(keyPath);
        if (key == null) return;

        foreach (var name in key.GetValueNames())
        {
            if (string.Equals(name, "MRUList", StringComparison.OrdinalIgnoreCase)) continue;
            var prog = key.GetValue(name) as string;
            if (string.IsNullOrWhiteSpace(prog)) continue;
            entries.Add(new OpenWithEntry
            {
                Extension = extName,
                Program = prog,
                FriendlyName = GetFriendlyName(prog),
                SourceType = sourceType,
                Status = IsExeAvailable(prog) ? "Exists" : "Missing",
                FullPath = $@"{displayHive}\{keyPath}  [{name}]",
                Hive = hive,
                KeyPath = keyPath,
                ValueName = name,
            });
        }
    }

    private static void ScanOpenWithProgids(string basePath, string extName,
        string displayHive, RegistryHive hive, List<OpenWithEntry> entries, string sourceType)
    {
        var keyPath = $@"{basePath}\{extName}\OpenWithProgids";
        using var key = Registry.CurrentUser.OpenSubKey(keyPath);
        if (key == null) return;

        foreach (var pid in key.GetValueNames())
        {
            if (string.IsNullOrWhiteSpace(pid)) continue;
            entries.Add(new OpenWithEntry
            {
                Extension = extName,
                Program = pid,
                FriendlyName = GetFriendlyName(pid),
                SourceType = sourceType,
                Status = IsProgIdValid(pid) ? "Exists" : "Missing",
                FullPath = $@"{displayHive}\{keyPath}  [{pid}]",
                Hive = hive,
                KeyPath = keyPath,
                ValueName = pid,
            });
        }
    }

    // ── MRUList cleanup ─────────────────────────────────────────────

    private static void CleanupMruList(RegistryKey key)
    {
        var remaining = key.GetValueNames()
            .Where(n => !string.Equals(n, "MRUList", StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (remaining.Count == 0)
        {
            key.SetValue("MRUList", "", RegistryValueKind.String);
            return;
        }
        var oldMru = key.GetValue("MRUList") as string ?? "";
        var newMru = new string(oldMru.Where(c => remaining.Contains(c.ToString())).ToArray());
        key.SetValue("MRUList", newMru, RegistryValueKind.String);
    }
}
