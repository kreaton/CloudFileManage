using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32;

namespace CloudFileManage;

/// <summary>CF_SYNC_PROVIDER_STATUS: what the cloud provider of a folder last reported.</summary>
public enum ProviderStatus : uint
{
    Disconnected = 0x0,
    Idle = 0x1,
    PopulateNamespace = 0x2,
    PopulateMetadata = 0x4,
    PopulateContent = 0x8,
    SyncIncremental = 0x10,
    SyncFull = 0x20,
    ConnectivityLost = 0x40,
    Terminated = 0xC000_0001,
    Error = 0xC000_0002,
}

/// <summary>The cloud provider (OneDrive, Dropbox, …) that manages a folder, as the Cloud Files API reports it.</summary>
public sealed record ProviderInfo(string Name, string Version, ProviderStatus Status)
{
    /// <summary>
    /// Whether the provider is connected, so cloud-only files can be downloaded and the folder listing is current.
    /// </summary>
    public bool IsConnected => Status switch
    {
        ProviderStatus.Disconnected or ProviderStatus.Terminated or ProviderStatus.Error => false,
        _ => ((uint)Status & (uint)ProviderStatus.ConnectivityLost) == 0,
    };

    public string StatusText => Status switch
    {
        ProviderStatus.Disconnected => "not connected (is the app running?)",
        ProviderStatus.Terminated => "stopped",
        ProviderStatus.Error => "in error",
        _ when ((uint)Status & (uint)ProviderStatus.ConnectivityLost) != 0 => "offline (no connection to the cloud)",
        ProviderStatus.Idle => "connected",
        _ => "connected, syncing",
    };
}

/// <summary>A cloud folder registered with Windows for the current user, such as a OneDrive or Dropbox folder.</summary>
public sealed record SyncRoot(string Id, string DisplayName, string Path);

/// <summary>Finds the cloud folders registered on this PC, and the provider behind a folder.</summary>
[SupportedOSPlatform("windows")]
public static partial class SyncRoots
{
    private const string RegistryPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\SyncRootManager";
    private const int ErrorMoreData = unchecked((int)0x8007_00EA);

    /// <summary>
    /// The cloud folders registered for the current user (every provider that uses the Cloud Files API registers
    /// its folders here), sorted by name. Folders that no longer exist are left out.
    /// </summary>
    public static IReadOnlyList<SyncRoot> List()
    {
        var result = new List<SyncRoot>();
        var sid = WindowsIdentity.GetCurrent().User?.Value;
        using var manager = Registry.LocalMachine.OpenSubKey(RegistryPath);
        if (manager is null || sid is null)
        {
            return result;
        }

        foreach (var id in manager.GetSubKeyNames())
        {
            using var root = manager.OpenSubKey(id);
            using var users = root?.OpenSubKey("UserSyncRoots");
            if (users?.GetValue(sid) is not string path || !Directory.Exists(path))
            {
                continue;
            }

            var name = ResolveDisplayName(root!.GetValue("DisplayNameResource") as string) ?? id.Split('!')[0];
            result.Add(new SyncRoot(id, name, path));
        }

        result.Sort((a, b) => StringComparer.CurrentCultureIgnoreCase.Compare(a.DisplayName, b.DisplayName));
        return result;
    }

    /// <summary>The provider of the cloud folder that holds <paramref name="path"/>, or null when it isn't in one.</summary>
    public static ProviderInfo? GetProvider(string path)
    {
        // CF_SYNC_ROOT_STANDARD_INFO: SyncRootFileId (8), HydrationPolicy (4), PopulationPolicy (4), InSyncPolicy (4),
        // HardLinkPolicy (4), ProviderStatus (4), ProviderName WCHAR[256], ProviderVersion WCHAR[256], then the
        // provider's identity blob, which may not fit: ERROR_MORE_DATA still fills the fixed part.
        var buffer = new byte[4096];
        var hr = CfGetSyncRootInfoByPath(Path.GetFullPath(path), 1, buffer, (uint)buffer.Length, out _);
        if (hr < 0 && hr != ErrorMoreData)
        {
            return null;
        }

        var status = (ProviderStatus)BitConverter.ToUInt32(buffer, 24);
        var name = ReadString(buffer, 28);
        var version = ReadString(buffer, 28 + 512);
        return new ProviderInfo(name, version, status);
    }

    /// <summary>The registered display name of the cloud folder holding <paramref name="path"/>, if any.</summary>
    public static string? DisplayNameFor(string path)
    {
        var full = Path.GetFullPath(path).TrimEnd('\\') + "\\";
        return List()
            .Where(r => full.StartsWith(r.Path.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(r => r.Path.Length)
            .Select(r => r.DisplayName)
            .FirstOrDefault();
    }

    private static string ReadString(byte[] buffer, int offset)
    {
        var text = Encoding.Unicode.GetString(buffer, offset, 512);
        var end = text.IndexOf('\0');
        return end < 0 ? text : text[..end];
    }

    /// <summary>Display names may be resource references such as "@C:\…\app.dll,-101".</summary>
    private static string? ResolveDisplayName(string? resource)
    {
        if (string.IsNullOrWhiteSpace(resource))
        {
            return null;
        }

        if (!resource.StartsWith('@'))
        {
            return resource;
        }

        var output = new char[512];
        return SHLoadIndirectString(resource, output, (uint)output.Length, IntPtr.Zero) == 0
            ? new string(output, 0, Array.IndexOf(output, '\0') is var end and >= 0 ? end : output.Length)
            : null;
    }

    [LibraryImport("cldapi.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int CfGetSyncRootInfoByPath(
        string filePath, int infoClass, [Out] byte[] infoBuffer, uint infoBufferLength, out uint returnedLength);

    [LibraryImport("shlwapi.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int SHLoadIndirectString(string source, [Out] char[] outBuf, uint outBufSize, IntPtr reserved);
}
