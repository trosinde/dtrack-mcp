using System.Runtime.Versioning;
using System.Security.Cryptography;

namespace DTrackMcp.Core.Connections;

public interface ISecretProtector
{
    byte[] Protect(byte[] plain);

    /// <exception cref="CryptographicException">The blob cannot be decrypted (other user, damaged).</exception>
    byte[] Unprotect(byte[] blob);
}

/// <summary>Windows DPAPI, CurrentUser scope: only the same Windows account can decrypt.</summary>
[SupportedOSPlatform("windows")]
public sealed class DpapiSecretProtector : ISecretProtector
{
    private static readonly byte[] Entropy = "DTrackMcp.v1.ApiKey"u8.ToArray();

    public byte[] Protect(byte[] plain) => ProtectedData.Protect(plain, Entropy, DataProtectionScope.CurrentUser);

    public byte[] Unprotect(byte[] blob) => ProtectedData.Unprotect(blob, Entropy, DataProtectionScope.CurrentUser);
}

/// <summary>
/// Used where DPAPI does not exist (Linux CI, integration tests in a container): stores nothing,
/// API keys come only from the environment variable DTRACKMCP_KEY_&lt;CONNECTION&gt;.
/// </summary>
public sealed class EnvironmentOnlyProtector : ISecretProtector
{
    public const string Message = "Storing API keys needs Windows (DPAPI). Set DTRACKMCP_KEY_<CONNECTION> instead.";

    public byte[] Protect(byte[] plain) => throw new PlatformNotSupportedException(Message);

    public byte[] Unprotect(byte[] blob) => throw new CryptographicException(Message);
}

public static class SecretProtectors
{
    /// <summary>DPAPI on Windows; elsewhere only environment keys are possible.</summary>
    public static ISecretProtector CreateDefault() =>
        OperatingSystem.IsWindows() ? new DpapiSecretProtector() : new EnvironmentOnlyProtector();
}

public sealed class SecretUnreadableException(string connection, Exception? inner = null)
    : Exception($"API key for connection {connection} missing or not readable – set it in DTrack MCP Manager (or: dtrack-mcp connection set-key {connection})", inner)
{
    public const string ShortText = "API key missing";
}
