namespace Spondere.Client.Configuration;

/// <summary>Owns the client's on-disk layout.</summary>
/// <remarks>
/// Two roots, because the client writes two kinds of file. The device root is durable: it holds what has to
/// survive a restart - the credential and pool stores, the crash drafts, and the pinned server certificate. The
/// cache root is disposable: it holds projection state and content copies, all of which can be rebuilt, so it
/// lives in the operating system's temporary directory unless an operator relocates it.
/// <para>
/// The layout resolves paths and nothing else. A directory is created by whoever first writes into it.
/// </para>
/// </remarks>
internal sealed class ClientDataLayout
{
    private const string SpondereFolderName = ".spondere";
    private const string PoolsFolderName = "pools";
    private const string SecretsFolderName = "secrets";
    private const string VaultKeyFileName = "vault.key";
    private const string DraftsFolderName = "drafts";
    private const string BackupsFolderName = "backups";
    private const string CertsFolderName = "certs";
    private const string PolicyFolderName = "policy";
    private const string SafetyConfigFolderName = "safety-config";
    private const string ContentFolderName = "content";
    private const string ServerPinFileName = "server-pin.txt";
    private const string EditorLayoutFileName = "editor-layout.json";
    private const string PreferencesFileName = "preferences.json";
    private const string ThemesFolderName = "themes";
    private const string DumpsFolderName = "dumps";
    private const string TempFolderName = "temp";

    private readonly string _deviceRoot;

    internal ClientDataLayout(string deviceRoot)
    {
        _deviceRoot = deviceRoot;
    }

    /// <summary>The directory the projection cache is written to.</summary>
    /// <remarks>
    /// The cache is disposable, so it defaults to the operating system's temporary directory. An operator
    /// relocates it by setting this property at composition time; the rest of the client's files live under
    /// the device root instead.
    /// </remarks>
    public string CacheDir { get; set; } = Path.Combine(Path.GetTempPath(), "spondere-projection-cache");

    /// <summary>The default device root: a directory under the user's home.</summary>
    internal static string DefaultDeviceRoot => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), SpondereFolderName);

    /// <summary>Directory holding this device's local pool catalog.</summary>
    internal string PoolsRoot => Path.Combine(_deviceRoot, PoolsFolderName);

    /// <summary>Directory holding this device's local credential store.</summary>
    internal string SecretsRoot => Path.Combine(_deviceRoot, SecretsFolderName);

    /// <summary>File holding the key that seals this device's credential store, next to the store itself.</summary>
    internal string VaultKeyPath => Path.Combine(_deviceRoot, VaultKeyFileName);

    /// <summary>Directory holding the in-progress archetype drafts.</summary>
    internal string DraftsRoot => Path.Combine(_deviceRoot, DraftsFolderName);

    /// <summary>Directory holding the drafts kept after a crash.</summary>
    internal string BackupsRoot => Path.Combine(_deviceRoot, BackupsFolderName);

    /// <summary>File the server's certificate fingerprint is pinned in.</summary>
    internal string CertPinPath => Path.Combine(_deviceRoot, CertsFolderName, ServerPinFileName);

    /// <summary>File the editor layout is saved in.</summary>
    /// <value>The layout of this device's editor: which viewports are open and how they are arranged.</value>
    internal string EditorLayoutFilePath => Path.Combine(_deviceRoot, EditorLayoutFileName);

    /// <summary>File the client preferences are saved in.</summary>
    internal string PreferencesFilePath => Path.Combine(_deviceRoot, PreferencesFileName);

    /// <summary>Directory holding the user's theme files.</summary>
    /// <remarks>One CSS file per theme. The directory is served to the browser as static files.</remarks>
    internal string ThemesRoot => Path.Combine(_deviceRoot, ThemesFolderName);

    /// <summary>Directory holding the client policy folder: filesystem rules now, command configs when their phase lands.</summary>
    /// <remarks>
    /// A protected zone. The gate reads it as infrastructure and the UI writes it as user authority; no instance
    /// reaches it. Budget, HITL, approvals, and tool assignment rows are server data and never live here.
    /// </remarks>
    internal string PolicyRoot => Path.Combine(_deviceRoot, PolicyFolderName);

    /// <summary>Directory holding the safety config zone.</summary>
    /// <remarks>A protected zone, fully denied to instances. A sibling of the policy folder, never a folder inside it.</remarks>
    internal string SafetyConfigRoot => Path.Combine(_deviceRoot, SafetyConfigFolderName);

    /// <summary>Directory holding the projection state cache.</summary>
    internal string CacheRoot => CacheDir;

    /// <summary>Directory holding attachment bytes staged from the browser before send.</summary>
    internal string TempRoot => Path.Combine(_deviceRoot, TempFolderName);

    /// <summary>Directory holding diagnostic request-body dumps.</summary>
    internal string DumpsRoot => Path.Combine(_deviceRoot, DumpsFolderName);

    /// <summary>Directory holding the cached content copies.</summary>
    internal string ContentCacheRoot => Path.Combine(CacheDir, ContentFolderName);
}
