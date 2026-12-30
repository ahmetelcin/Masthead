using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.RegularExpressions;
using Masthead.App.Updates;
using Masthead.Core.Plugins;
using Masthead.Core.Store;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Crypto.Signers;
using Org.BouncyCastle.Security;

// Creates the update signing key and signs release builds.
// The private key is never printed, never stored unencrypted and never stored in a git repository.

var defaultKey = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".masthead", "update-signing.key");

try
{
    return args.ElementAtOrDefault(0) switch
    {
        "keygen" => KeyGen(Option("--key") ?? defaultKey, Option("--source")),
        "sign" when args.Length >= 2 => Sign(args[1], Option("--key") ?? defaultKey, args.Contains("--no-key-check")),
        "plugins" when args.Length >= 3 => SignPlugins(args[1], args[2], Option("--key") ?? defaultKey, args.Contains("--no-key-check")),
        _ => Usage(),
    };
}
catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or KeyFileException or InvalidDataException or PluginException)
{
    Console.Error.WriteLine($"Error: {ex.Message}");
    return 1;
}

string? Option(string name)
{
    var index = Array.IndexOf(args, name);
    return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
}

static int Usage()
{
    Console.Error.WriteLine("Usage:");
    Console.Error.WriteLine("  MastheadSign keygen [--key <path>] [--source <UpdateKey.cs>]");
    Console.Error.WriteLine("  MastheadSign sign <Masthead-Setup.exe> [--key <path>] [--no-key-check]");
    Console.Error.WriteLine("  MastheadSign plugins <built plugins> <output folder> [--key <path>] [--no-key-check]");
    return 2;
}

static int KeyGen(string keyPath, string? sourcePath)
{
    keyPath = Path.GetFullPath(keyPath);
    if (IsInsideGitRepository(keyPath))
    {
        Console.Error.WriteLine($"Error: {keyPath} is inside a git repository. Choose a location outside it.");
        return 1;
    }

    if (File.Exists(keyPath))
    {
        Console.Error.WriteLine($"Error: {keyPath} already exists. It wasn't changed.");
        return 1;
    }

    var passphrase = Passphrase.AskNew();
    var privateKey = new Ed25519PrivateKeyParameters(new SecureRandom());
    var publicKey = Convert.ToBase64String(privateKey.GeneratePublicKey().GetEncoded());

    Directory.CreateDirectory(Path.GetDirectoryName(keyPath)!);
    KeyFile.Write(keyPath, privateKey.GetEncoded(), passphrase);
    RestrictToCurrentUser(keyPath);

    // A key that can't be read back must not become the trusted one.
    if (!KeyFile.Read(keyPath, passphrase).SequenceEqual(privateKey.GetEncoded()))
    {
        File.Delete(keyPath);
        Console.Error.WriteLine("Error: the key couldn't be read back. Nothing was kept.");
        return 1;
    }

    if (sourcePath is not null)
    {
        var source = File.ReadAllText(sourcePath);
        File.WriteAllText(sourcePath, Regex.Replace(source, "PublicKey = \"[^\"]*\"", $"PublicKey = \"{publicKey}\""));
        Console.WriteLine($"Updated: {sourcePath}");
    }

    Console.WriteLine($"Private key: {keyPath}");
    Console.WriteLine($"Public key: {publicKey}");
    Console.WriteLine("Back up the key file and remember the passphrase. If you lose either, installed copies can't update themselves.");
    return 0;
}

static int Sign(string exePath, string keyPath, bool skipKeyCheck)
{
    if (!File.Exists(exePath))
    {
        Console.Error.WriteLine($"Error: {exePath} doesn't exist.");
        return 1;
    }

    if (LoadKey(keyPath, skipKeyCheck) is not { } privateKey)
        return 1;
    var publicKey = Convert.ToBase64String(privateKey.GeneratePublicKey().GetEncoded());

    var hash = UpdateSignature.HashFile(exePath);
    var signature = SignMessage(privateKey, UpdateSignature.MessageFor(hash));

    var hashText = $"{hash}  {Path.GetFileName(exePath)}";
    if (UpdateSignature.Verify(exePath, hashText, signature, publicKey) != UpdateCheck.Valid)
    {
        Console.Error.WriteLine("Error: the new signature didn't verify. Nothing was written.");
        return 1;
    }

    File.WriteAllText(exePath + ".sha256", hashText + "\n");
    File.WriteAllText(exePath + ".sig", signature + "\n");
    Console.WriteLine($"Signed: {exePath}");
    Console.WriteLine($"SHA-256: {hash}");
    return 0;
}

static int SignPlugins(string plugins, string output, string keyPath, bool skipKeyCheck)
{
    // Asked first, so that nothing is written when the passphrase is wrong.
    if (LoadKey(keyPath, skipKeyCheck) is not { } privateKey)
        return 1;
    if (PluginPacker.Pack(plugins, output) is not { } catalog)
    {
        Console.WriteLine("Nothing changed since the last catalog.");
        return 0;
    }

    var signature = SignMessage(privateKey, UpdateSignature.MessageForPlugins(catalog));
    if (!UpdateSignature.VerifyPlugins(catalog, signature, Convert.ToBase64String(privateKey.GeneratePublicKey().GetEncoded())))
    {
        Console.Error.WriteLine("Error: the new signature didn't verify. The catalog wasn't written.");
        return 1;
    }

    var path = Path.Combine(output, StoreCatalog.FileName);
    File.WriteAllBytes(path, catalog);
    File.WriteAllBytes(Path.Combine(output, StoreCatalog.SignedName), UpdateSignature.JoinPlugins(catalog, signature));
    var read = StoreCatalog.Parse(System.Text.Encoding.UTF8.GetString(catalog))!;
    Console.WriteLine($"Signed: {path}, catalog {read.Serial}");
    foreach (var plugin in read.Plugins)
        Console.WriteLine($"  {plugin.Id} {plugin.Version}, {plugin.Size / 1024} KB");
    return 0;
}

static Ed25519PrivateKeyParameters? LoadKey(string keyPath, bool skipKeyCheck)
{
    if (!File.Exists(keyPath))
    {
        Console.Error.WriteLine($"Error: {keyPath} doesn't exist. Run keygen first.");
        return null;
    }

    var privateKey = new Ed25519PrivateKeyParameters(KeyFile.Read(keyPath, Passphrase.Ask()));
    if (!skipKeyCheck && Convert.ToBase64String(privateKey.GeneratePublicKey().GetEncoded()) != UpdateKey.PublicKey)
    {
        Console.Error.WriteLine("Error: this key doesn't match the public key built into Masthead. Installed copies would reject what it signs.");
        return null;
    }

    return privateKey;
}

static string SignMessage(Ed25519PrivateKeyParameters privateKey, byte[] message)
{
    var signer = new Ed25519Signer();
    signer.Init(true, privateKey);
    signer.BlockUpdate(message, 0, message.Length);
    return Convert.ToBase64String(signer.GenerateSignature());
}

static bool IsInsideGitRepository(string path)
{
    for (var folder = Path.GetDirectoryName(path); folder is not null; folder = Path.GetDirectoryName(folder))
    {
        // A file in a linked worktree.
        if (Path.Exists(Path.Combine(folder, ".git")))
            return true;
    }

    return false;
}

static void RestrictToCurrentUser(string path)
{
    var user = WindowsIdentity.GetCurrent().User!;
    var security = new FileSecurity();
    security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
    security.AddAccessRule(new FileSystemAccessRule(user, FileSystemRights.FullControl, AccessControlType.Allow));
    new FileInfo(path).SetAccessControl(security);
}
