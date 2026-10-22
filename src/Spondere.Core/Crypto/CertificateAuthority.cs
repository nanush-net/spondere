using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Security.Principal;
using Spondere.Core.Persistence;

namespace Spondere.Core.Crypto;

/// <summary>Generates and loads a process's local certificate authority and its signed component certificate.</summary>
/// <remarks>
/// The authority root and the component certificate live in one directory owned by this process. The files carry
/// no password: the private keys are protected by the file system alone, the same model the rest of the system's
/// key files use.
/// </remarks>
public sealed class CertificateAuthority
{
    private const string RootFileName = "ca-root.pfx";
    private const string ComponentFileName = "component.pfx";
    private const int RootLifetimeYears = 20;
    private const int ComponentLifetimeYears = 10;

    private readonly string _certDirectory;
    private readonly string _componentName;

    /// <summary>Creates an authority over a certificate directory.</summary>
    /// <param name="certDirectory">Directory holding the authority root and the component certificate. Created on first generation.</param>
    /// <param name="componentName">Name the authority root's subject carries.</param>
    public CertificateAuthority(string certDirectory, string componentName)
    {
        _certDirectory = certDirectory;
        _componentName = componentName;
    }

    /// <summary>Loads the stored authority root and component certificate.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The root and component certificate, or null when the directory holds no pair.</returns>
    /// <exception cref="CryptographicException">A stored file cannot be read as a PKCS#12 bundle.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    public async Task<(X509Certificate2 root, X509Certificate2 component)?> LoadAsync(
        CancellationToken cancellationToken)
    {
        string rootPath = Path.Combine(_certDirectory, RootFileName);
        string componentPath = Path.Combine(_certDirectory, ComponentFileName);

        if (!File.Exists(rootPath) || !File.Exists(componentPath))
            return null;

        byte[] rootBytes = await File.ReadAllBytesAsync(rootPath, cancellationToken);
        byte[] componentBytes = await File.ReadAllBytesAsync(componentPath, cancellationToken);

        return (
            X509CertificateLoader.LoadPkcs12(rootBytes, password: null),
            X509CertificateLoader.LoadPkcs12(componentBytes, password: null));
    }

    /// <summary>Generates an authority root and a component certificate and stores both.</summary>
    /// <remarks>The root lives twenty years and the component certificate ten, so neither certificate outlives its issuer inside the life of an installation.</remarks>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The stored root and component certificate. Never null.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    public async Task<(X509Certificate2 root, X509Certificate2 component)> GenerateAsync(
        CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(_certDirectory);

        // The directory is closed before anything is written into it, so a stored bundle is never
        // readable by another account, not even between the write and the file's own restriction.
        RestrictDirectoryToCurrentUser(_certDirectory);

        using ECDsa rootKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using X509Certificate2 unsignedRoot = CreateRoot(rootKey);

        using ECDsa componentKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using X509Certificate2 unsignedComponent = CreateComponent(unsignedRoot, componentKey);

        X509Certificate2 root = await PersistAsync(unsignedRoot, RootFileName, cancellationToken);
        X509Certificate2 component = await PersistAsync(unsignedComponent, ComponentFileName, cancellationToken);

        return (root, component);
    }

    private X509Certificate2 CreateRoot(ECDsa key)
    {
        CertificateRequest request = new(
            new X500DistinguishedName($"CN={_componentName} Local CA"),
            key,
            HashAlgorithmName.SHA256);

        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(
            X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign,
            true));
        request.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(request.PublicKey, false));

        DateTimeOffset now = DateTimeOffset.UtcNow;

        // Backdated by a day so a certificate minted on one machine is valid on another whose
        // clock sits slightly behind.
        return request.CreateSelfSigned(now.AddDays(-1), now.AddYears(RootLifetimeYears));
    }

    private static X509Certificate2 CreateComponent(X509Certificate2 root, ECDsa key)
    {
        CertificateRequest request = new(
            new X500DistinguishedName("CN=localhost"),
            key,
            HashAlgorithmName.SHA256);

        SubjectAlternativeNameBuilder alternativeNames = new();
        alternativeNames.AddDnsName("localhost");

        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, true));

        // Server authentication: the component certificate is presented on a TLS listener, and
        // the platform validators reject a server certificate without this usage.
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(
            new OidCollection { new("1.3.6.1.5.5.7.3.1") },
            false));
        request.CertificateExtensions.Add(alternativeNames.Build());

        DateTimeOffset now = DateTimeOffset.UtcNow;
        using X509Certificate2 issued = request.Create(
            root,
            now.AddDays(-1),
            now.AddYears(ComponentLifetimeYears),
            RandomNumberGenerator.GetBytes(16));

        return issued.CopyWithPrivateKey(key);
    }

    private async Task<X509Certificate2> PersistAsync(
        X509Certificate2 certificate,
        string fileName,
        CancellationToken cancellationToken)
    {
        byte[] pfx = certificate.Export(X509ContentType.Pfx, (string?)null);
        string path = Path.Combine(_certDirectory, fileName);

        await AtomicWrite.WriteAllBytesAsync(path, pfx, cancellationToken);
        RestrictToCurrentUser(path);

        // Reloaded from the stored bytes so the certificate handed to the caller has the same
        // key storage shape as one loaded on a later run.
        return X509CertificateLoader.LoadPkcs12(pfx, password: null);
    }

    /// <summary>Restricts a stored key file to the account that runs this process.</summary>
    /// <remarks>
    /// One rule for every file holding key material: the certificate bundles and the store key are protected the
    /// same way, so a change to how a key file is closed to other accounts happens here and nowhere else.
    /// </remarks>
    /// <param name="path">The file to restrict.</param>
    internal static void RestrictToCurrentUser(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            FileSecurity security = new();
            security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
            security.AddAccessRule(new FileSystemAccessRule(
                WindowsIdentity.GetCurrent().User!,
                FileSystemRights.FullControl,
                AccessControlType.Allow));

            new FileInfo(path).SetAccessControl(security);
            return;
        }

        File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
    }

    private static void RestrictDirectoryToCurrentUser(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            DirectorySecurity security = new();
            security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
            security.AddAccessRule(new FileSystemAccessRule(
                WindowsIdentity.GetCurrent().User!,
                FileSystemRights.FullControl,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                PropagationFlags.None,
                AccessControlType.Allow));

            new DirectoryInfo(path).SetAccessControl(security);
            return;
        }

        File.SetUnixFileMode(
            path,
            UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }
}
