using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using System.Text.Json;
using Mica.Domain.Contracts;

namespace Mica.Services.Security;

/// <summary>
/// In-memory secret store intended for unit tests and ephemeral sessions.
/// </summary>
public sealed class InMemorySecretStore : ISecretStore
{
    private readonly ConcurrentDictionary<string, string> _secrets = new(StringComparer.Ordinal);

    public Task SaveSecretAsync(string keyName, string secretValue, CancellationToken ct = default)
    {
        _secrets[keyName] = secretValue;
        return Task.CompletedTask;
    }

    public Task<string?> GetSecretAsync(string keyName, CancellationToken ct = default)
    {
        _secrets.TryGetValue(keyName, out var value);
        return Task.FromResult(value);
    }

    public Task DeleteSecretAsync(string keyName, CancellationToken ct = default)
    {
        _secrets.TryRemove(keyName, out _);
        return Task.CompletedTask;
    }
}

/// <summary>
/// Encrypts and persists user API keys under LocalAppData using Windows DPAPI (CurrentUser scope).
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsDpapiSecretStore : ISecretStore
{
    private readonly string _storeFilePath;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public WindowsDpapiSecretStore(string? storeFilePath = null)
    {
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException("Windows DPAPI secret storage is only supported on Windows.");
        }

        var appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var folder = Path.Combine(appData, "Mica");
        Directory.CreateDirectory(folder);
        _storeFilePath = storeFilePath ?? Path.Combine(folder, "secrets.dat");
    }

    public async Task SaveSecretAsync(string keyName, string secretValue, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(keyName);
        ArgumentException.ThrowIfNullOrWhiteSpace(secretValue);

        await _gate.WaitAsync(ct);
        try
        {
            var map = await LoadAllInternalAsync(ct);
            map[keyName] = ProtectString(secretValue);
            await SaveAllInternalAsync(map, ct);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<string?> GetSecretAsync(string keyName, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(keyName))
        {
            return null;
        }

        await _gate.WaitAsync(ct);
        try
        {
            var map = await LoadAllInternalAsync(ct);
            return map.TryGetValue(keyName, out var protectedBase64)
                ? UnprotectString(protectedBase64)
                : null;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task DeleteSecretAsync(string keyName, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(keyName))
        {
            return;
        }

        await _gate.WaitAsync(ct);
        try
        {
            var map = await LoadAllInternalAsync(ct);
            if (map.Remove(keyName))
            {
                await SaveAllInternalAsync(map, ct);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<Dictionary<string, string>> LoadAllInternalAsync(CancellationToken ct)
    {
        if (!File.Exists(_storeFilePath))
        {
            return new Dictionary<string, string>(StringComparer.Ordinal);
        }

        var json = await File.ReadAllTextAsync(_storeFilePath, ct);
        if (string.IsNullOrWhiteSpace(json))
        {
            return new Dictionary<string, string>(StringComparer.Ordinal);
        }

        return JsonSerializer.Deserialize<Dictionary<string, string>>(json)
               ?? new Dictionary<string, string>(StringComparer.Ordinal);
    }

    private async Task SaveAllInternalAsync(Dictionary<string, string> map, CancellationToken ct)
    {
        var directory = Path.GetDirectoryName(_storeFilePath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var json = JsonSerializer.Serialize(map);
        await File.WriteAllTextAsync(_storeFilePath, json, ct);
    }

    private static string ProtectString(string plainText)
    {
        var inputBytes = Encoding.UTF8.GetBytes(plainText);
        var encryptedBytes = NativeDpapi.Protect(inputBytes);
        return Convert.ToBase64String(encryptedBytes);
    }

    private static string UnprotectString(string protectedBase64)
    {
        var encryptedBytes = Convert.FromBase64String(protectedBase64);
        var plainBytes = NativeDpapi.Unprotect(encryptedBytes);
        return Encoding.UTF8.GetString(plainBytes);
    }

    private static class NativeDpapi
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct DataBlob
        {
            public int cbData;
            public nint pbData;
        }

        [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool CryptProtectData(
            ref DataBlob pDataIn,
            string? szDataDescr,
            nint pOptionalEntropy,
            nint pvReserved,
            nint pPromptStruct,
            int dwFlags,
            out DataBlob pDataOut);

        [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool CryptUnprotectData(
            ref DataBlob pDataIn,
            nint ppszDataDescr,
            nint pOptionalEntropy,
            nint pvReserved,
            nint pPromptStruct,
            int dwFlags,
            out DataBlob pDataOut);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern nint LocalFree(nint hMem);

        public static byte[] Protect(byte[] plainBytes)
        {
            var inBlob = CreateBlob(plainBytes);
            var outBlob = default(DataBlob);
            try
            {
                if (!CryptProtectData(ref inBlob, "MicaSecret", nint.Zero, nint.Zero, nint.Zero, 0, out outBlob))
                {
                    throw new InvalidOperationException($"DPAPI protection failed with error {Marshal.GetLastWin32Error()}.");
                }

                return ReadAndFreeBlob(outBlob);
            }
            finally
            {
                if (inBlob.pbData != nint.Zero)
                {
                    Marshal.FreeHGlobal(inBlob.pbData);
                }
            }
        }

        public static byte[] Unprotect(byte[] encryptedBytes)
        {
            var inBlob = CreateBlob(encryptedBytes);
            var outBlob = default(DataBlob);
            try
            {
                if (!CryptUnprotectData(ref inBlob, nint.Zero, nint.Zero, nint.Zero, nint.Zero, 0, out outBlob))
                {
                    throw new InvalidOperationException($"DPAPI unprotection failed with error {Marshal.GetLastWin32Error()}.");
                }

                return ReadAndFreeBlob(outBlob);
            }
            finally
            {
                if (inBlob.pbData != nint.Zero)
                {
                    Marshal.FreeHGlobal(inBlob.pbData);
                }
            }
        }

        private static DataBlob CreateBlob(byte[] bytes)
        {
            var ptr = Marshal.AllocHGlobal(bytes.Length);
            Marshal.Copy(bytes, 0, ptr, bytes.Length);
            return new DataBlob { cbData = bytes.Length, pbData = ptr };
        }

        private static byte[] ReadAndFreeBlob(DataBlob blob)
        {
            try
            {
                var result = new byte[blob.cbData];
                Marshal.Copy(blob.pbData, result, 0, blob.cbData);
                return result;
            }
            finally
            {
                if (blob.pbData != nint.Zero)
                {
                    LocalFree(blob.pbData);
                }
            }
        }
    }
}
