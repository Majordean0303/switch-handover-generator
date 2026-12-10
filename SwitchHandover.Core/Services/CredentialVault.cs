using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace SwitchHandover.Core.Services;

public sealed record CredentialProfile(string Name, string Username, string Password, string Secret = "")
{
    public bool HasSecret => !string.IsNullOrEmpty(Secret);
}

/// <summary>Portable, AES-256-GCM master-password-protected credential vault. Keys live only in memory while unlocked.</summary>
public sealed class CredentialVault : IDisposable
{
    private const int Iterations = 600_000;
    private static readonly byte[] Header = Encoding.UTF8.GetBytes("SwitchHandover vault v1");
    private readonly string _folder;
    private readonly object _gate = new();
    private byte[]? _key;
    private byte[]? _salt;
    private byte[]? _lastFileHash;
    private List<CredentialProfile> _profiles = [];
    private string VaultPath => Path.Combine(_folder, "vault.json");

    public CredentialVault(string? folder = null) => _folder = folder ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SwitchHandover", "Credentials");

    public bool Exists => File.Exists(VaultPath);
    public bool IsUnlocked { get { lock (_gate) return _key != null; } }

    public void Create(string password)
    {
        if (password == null || password.Length < 12)
            throw new ArgumentException("Use a master password of at least 12 characters.", nameof(password));
        lock (_gate)
        {
            if (Exists) throw new InvalidOperationException("A vault already exists. Unlock it instead.");
            Lock();
            _salt = RandomNumberGenerator.GetBytes(32);
            _key = Derive(password, _salt);
            try { Persist(create: true); } catch { Lock(); throw; }
        }
    }

    public void Unlock(string password)
    {
        ArgumentNullException.ThrowIfNull(password);
        lock (_gate)
        {
            Lock();
            byte[]? key = null, plain = null;
            try
            {
                if (new FileInfo(VaultPath).Length > 16 * 1024 * 1024)
                    throw new InvalidDataException("Vault is too large.");
                var bytes = File.ReadAllBytes(VaultPath);
                var file = JsonSerializer.Deserialize<VaultFile>(bytes) ?? throw new InvalidDataException("Invalid vault.");
                if (file.Version != 1 || file.Iterations != Iterations || file.Salt?.Length != 32 ||
                    file.Nonce?.Length != 12 || file.Tag?.Length != 16 || file.Data == null)
                    throw new InvalidDataException("Unsupported or damaged vault format.");
                key = Derive(password, file.Salt);
                plain = new byte[file.Data.Length];
                using var aes = new AesGcm(key, 16);
                aes.Decrypt(file.Nonce, file.Data, file.Tag, plain, Header);
                var profiles = JsonSerializer.Deserialize<List<CredentialProfile>>(plain) ??
                    throw new InvalidDataException("Invalid vault contents.");
                if (profiles.Any(p => p == null || string.IsNullOrWhiteSpace(p.Name) ||
                                      string.IsNullOrWhiteSpace(p.Username) || p.Password == null || p.Secret == null) ||
                    profiles.Select(p => p.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != profiles.Count)
                    throw new InvalidDataException("Invalid credential records.");
                _profiles = profiles;
                _salt = file.Salt;
                _lastFileHash = SHA256.HashData(bytes);
                _key = key;
                key = null;
            }
            catch (CryptographicException)
            {
                throw new CryptographicException("Wrong master password or damaged vault. Existing data was preserved.");
            }
            finally
            {
                if (key != null) CryptographicOperations.ZeroMemory(key);
                if (plain != null) CryptographicOperations.ZeroMemory(plain);
            }
        }
    }

    public void Lock()
    {
        lock (_gate)
        {
            if (_key != null) CryptographicOperations.ZeroMemory(_key);
            _key = _salt = _lastFileHash = null;
            _profiles.Clear();
        }
    }

    public IReadOnlyList<CredentialProfile> LoadAllCredentials()
    {
        lock (_gate) return _key == null ? [] : _profiles.ToArray();
    }

    public void SaveCredential(string name, string username, string password, string secret = "")
    {
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(username))
            throw new ArgumentException("Profile name and username are required.");
        ArgumentNullException.ThrowIfNull(password);
        ArgumentNullException.ThrowIfNull(secret);
        name = name.Trim();
        lock (_gate)
        {
            RequireUnlocked();
            var previous = _profiles;
            _profiles = _profiles.Where(p => !p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).ToList();
            _profiles.Add(new CredentialProfile(name, username.Trim(), password, secret));
            try { Persist(); } catch { _profiles = previous; throw; }
        }
    }

    public void DeleteCredential(string name)
    {
        lock (_gate)
        {
            RequireUnlocked();
            var previous = _profiles;
            _profiles = _profiles.Where(p => !p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).ToList();
            try { Persist(); } catch { _profiles = previous; throw; }
        }
    }

    /// <summary>Permanently erases the existing vault file and locks the store.</summary>
    public void ResetVault()
    {
        lock (_gate)
        {
            Lock();
            if (File.Exists(VaultPath))
                File.Delete(VaultPath);
            string lockPath = Path.Combine(_folder, "vault.lock");
            if (File.Exists(lockPath))
            {
                try { File.Delete(lockPath); } catch { }
            }
        }
    }

    private void RequireUnlocked()
    {
        if (_key == null) throw new InvalidOperationException("Unlock the credential vault first.");
    }

    private void Persist(bool create = false)
    {
        RequireUnlocked();
        Directory.CreateDirectory(_folder);
        using var lease = AcquireLockFile(Path.Combine(_folder, "vault.lock"));
        if (create ? Exists : !Exists || !CryptographicOperations.FixedTimeEquals(
                SHA256.HashData(File.ReadAllBytes(VaultPath)), _lastFileHash!))
            throw new IOException("Vault changed in another session. Lock and unlock it before saving.");

        var plain = JsonSerializer.SerializeToUtf8Bytes(_profiles);
        var temp = Path.Combine(_folder, $"vault.{Guid.NewGuid():N}.tmp");
        try
        {
            var file = new VaultFile
            {
                Salt = _salt!,
                Nonce = RandomNumberGenerator.GetBytes(12),
                Tag = new byte[16],
                Data = new byte[plain.Length]
            };
            using var aes = new AesGcm(_key!, 16);
            aes.Encrypt(file.Nonce, plain, file.Data, file.Tag, Header);
            var bytes = JsonSerializer.SerializeToUtf8Bytes(file);
            var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None };
            if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            using (var output = new FileStream(temp, options)) { output.Write(bytes); output.Flush(true); }
            File.Move(temp, VaultPath, overwrite: !create);
            _lastFileHash = SHA256.HashData(bytes);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plain);
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    private static FileStream AcquireLockFile(string lockPath)
    {
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                return new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException) when (attempt < 30)
            {
                Thread.Sleep(50);
            }
        }
    }

    private static byte[] Derive(string password, byte[] salt) =>
        Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, 32);

    public void Dispose() => Lock();

    private sealed class VaultFile
    {
        public int Version { get; set; } = 1;
        public int Iterations { get; set; } = CredentialVault.Iterations;
        public byte[] Salt { get; set; } = [];
        public byte[] Nonce { get; set; } = [];
        public byte[] Tag { get; set; } = [];
        public byte[] Data { get; set; } = [];
    }
}
