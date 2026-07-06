namespace OpenWithCleaner;

/// <summary>
/// Represents a single "Open With" entry found in the registry.
/// </summary>
public class OpenWithEntry
{
    /// <summary>File extension, e.g. ".txt"</summary>
    public string Extension { get; set; } = "";

    /// <summary>Program name or ProgId, e.g. "NOTEPAD.EXE" or "txtfile"</summary>
    public string Program { get; set; } = "";

    /// <summary>Friendly display name resolved from MuiCache, if available</summary>
    public string FriendlyName { get; set; } = "";

    /// <summary>Source type: "MRU List", "ProgId", or "Application"</summary>
    public string SourceType { get; set; } = "";

    /// <summary>File status: "Exists", "Missing", or "Unknown"</summary>
    public string Status { get; set; } = "Unknown";

    /// <summary>User checkbox selection state for batch deletion</summary>
    public bool IsSelected { get; set; }

    /// <summary>Full registry key path for reference</summary>
    public string FullPath { get; set; } = "";

    // --- Internal fields used by RegistryHelper for deletion ---

    /// <summary>Registry hive (usually CurrentUser)</summary>
    [System.ComponentModel.Browsable(false)]
    public Microsoft.Win32.RegistryHive Hive { get; set; }

    /// <summary>Registry key path relative to hive</summary>
    [System.ComponentModel.Browsable(false)]
    public string KeyPath { get; set; } = "";

    /// <summary>Value name to delete (for OpenWithList: the letter a/b/c; for ProgIds: the ProgId itself)</summary>
    [System.ComponentModel.Browsable(false)]
    public string ValueName { get; set; } = "";

    /// <summary>If true, the entry represents a subkey (not a value) that should be deleted via DeleteSubKeyTree</summary>
    [System.ComponentModel.Browsable(false)]
    public bool IsSubKey { get; set; }
}
