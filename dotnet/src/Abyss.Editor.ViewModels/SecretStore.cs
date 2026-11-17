using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// The platform's own store of secrets, where the computer's sign-in to the Abyss Engine website is kept: Windows'
/// Credential Manager, the macOS keychain, the Secret Service on Linux. See <see cref="SecretStores"/>.
/// </summary>
public interface ISecretStore
{
    /// <summary>The secret kept under a name, or null when none is.</summary>
    /// <exception cref="SecretStoreException">The store could not be read.</exception>
    string? Read(string name);

    /// <summary>Keeps a secret under a name, in place of the one kept there before.</summary>
    /// <exception cref="SecretStoreException">The store could not be written.</exception>
    void Write(string name, string secret);

    /// <summary>Forgets the secret kept under a name, if one is.</summary>
    /// <exception cref="SecretStoreException">The store could not be written.</exception>
    void Delete(string name);
}

/// <summary>The platform's store of secrets refused what was asked of it, or there is none.</summary>
public sealed class SecretStoreException : Exception
{
    /// <summary>Says why.</summary>
    public SecretStoreException(string message)
        : base(message)
    {
    }

    /// <summary>Says why, and what the platform said.</summary>
    public SecretStoreException(string message, Exception inner)
        : base(message, inner)
    {
    }
}

/// <summary>
/// The secret stores there are, one for each platform.
/// </summary>
/// <remarks>
/// <para>
/// <b>One entry for the computer, which the Hub and every editor version read.</b> An entry is named by the caller
/// (<see cref="AbyssSite.CredentialName"/>), its secret is the text kept, UTF-8, and nothing else is in it: on
/// Windows a generic credential of that target name, persisted for the user on this computer and never roaming; on
/// macOS a generic password of that service and the account <c>sign-in</c>, in the login keychain; on Linux an item
/// of the Secret Service whose attribute <c>service</c> is the name. Another program that keeps to this reads what
/// one of them kept, which is the point.
/// </para>
/// <para>
/// <b>Linux through <c>secret-tool</c></b>, libsecret's own program: libsecret's functions take a schema built of
/// GLib types and variadic arguments, which a program of its own spares. A computer without it is told to install
/// it (<c>libsecret-tools</c>); untested, as the Linux editor is.
/// </para>
/// </remarks>
public static class SecretStores
{
    /// <summary>The store of the platform the editor runs on.</summary>
    public static ISecretStore ForThisComputer() =>
        OperatingSystem.IsWindows() ? new WindowsCredentials()
        : OperatingSystem.IsMacOS() ? new MacKeychain()
        : new SecretTool();
}

/// <summary>Windows' Credential Manager: generic credentials, through <c>advapi32</c>'s <c>CredReadW</c>, <c>CredWriteW</c> and <c>CredDeleteW</c>.</summary>
[SupportedOSPlatform("windows")]
internal sealed unsafe partial class WindowsCredentials : ISecretStore
{
    /// <summary><c>CRED_TYPE_GENERIC</c>: a credential of an application's own.</summary>
    private const uint Generic = 1;

    /// <summary><c>CRED_PERSIST_LOCAL_MACHINE</c>: kept for the user on this computer, never roaming to another.</summary>
    private const uint LocalMachine = 2;

    /// <summary><c>ERROR_NOT_FOUND</c>: no credential has the name.</summary>
    private const int NotFound = 1168;

    /// <summary>The user name Credential Manager lists the entry with; nothing reads it.</summary>
    private const string Listed = "Abyss Engine";

    private const string Comment = "The computer's sign-in to Abyss Engine, which the Hub and every editor share.";

    private const string KeyComment = "A password of a game's Android release key, which the Abyss Engine editor signs its app with.";

    public string? Read(string name)
    {
        if (!CredRead(name, Generic, 0, out nint found))
        {
            int error = Marshal.GetLastPInvokeError();
            return error == NotFound ? null : throw new SecretStoreException($"Credential Manager could not be read: {new Win32Exception(error).Message}");
        }

        try
        {
            var credential = (Credential*)found;
            return Encoding.UTF8.GetString(credential->CredentialBlob, (int)credential->CredentialBlobSize);
        }
        finally
        {
            CredFree(found);
        }
    }

    public void Write(string name, string secret)
    {
        byte[] blob = Encoding.UTF8.GetBytes(secret);
        try
        {
            fixed (char* target = name)
            fixed (char* comment = name.StartsWith("AbyssEngine Android ", StringComparison.Ordinal) ? KeyComment : Comment)
            fixed (char* user = Listed)
            fixed (byte* data = blob)
            {
                var credential = new Credential
                {
                    Type = Generic,
                    TargetName = target,
                    Comment = comment,
                    CredentialBlobSize = (uint)blob.Length,
                    CredentialBlob = data,
                    Persist = LocalMachine,
                    UserName = user,
                };
                if (!CredWrite(&credential, 0))
                {
                    throw new SecretStoreException($"Credential Manager could not be written: {new Win32Exception(Marshal.GetLastPInvokeError()).Message}");
                }
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(blob);
        }
    }

    public void Delete(string name)
    {
        if (!CredDelete(name, Generic, 0) && Marshal.GetLastPInvokeError() is var error and not NotFound)
        {
            throw new SecretStoreException($"Credential Manager could not be written: {new Win32Exception(error).Message}");
        }
    }

    /// <summary><c>CREDENTIALW</c>, as <c>wincred.h</c> lays it out.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Credential
    {
        public uint Flags;
        public uint Type;
        public char* TargetName;
        public char* Comment;
        public uint LastWrittenLow;
        public uint LastWrittenHigh;
        public uint CredentialBlobSize;
        public byte* CredentialBlob;
        public uint Persist;
        public uint AttributeCount;
        public void* Attributes;
        public char* TargetAlias;
        public char* UserName;
    }

    [LibraryImport("advapi32.dll", EntryPoint = "CredReadW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CredRead(string target, uint type, uint flags, out nint credential);

    [LibraryImport("advapi32.dll", EntryPoint = "CredWriteW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CredWrite(Credential* credential, uint flags);

    [LibraryImport("advapi32.dll", EntryPoint = "CredDeleteW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CredDelete(string target, uint type, uint flags);

    [LibraryImport("advapi32.dll")]
    private static partial void CredFree(nint buffer);
}

/// <summary>The macOS keychain: a generic password, through the Security framework's keychain functions.</summary>
[SupportedOSPlatform("macos")]
internal sealed unsafe partial class MacKeychain : ISecretStore
{
    private const string Security = "/System/Library/Frameworks/Security.framework/Security";
    private const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";

    /// <summary><c>errSecItemNotFound</c>.</summary>
    private const int NotFound = -25300;

    private static readonly byte[] Account = "sign-in"u8.ToArray();

    public string? Read(string name)
    {
        byte[] service = Encoding.UTF8.GetBytes(name);
        uint length;
        nint data;
        int status;
        fixed (byte* serviceName = service)
        fixed (byte* account = Account)
        {
            status = SecKeychainFindGenericPassword(0, (uint)service.Length, serviceName, (uint)Account.Length, account, &length, &data, null);
        }

        if (status == NotFound)
        {
            return null;
        }

        Check(status, "read");
        try
        {
            return Encoding.UTF8.GetString((byte*)data, (int)length);
        }
        finally
        {
            _ = SecKeychainItemFreeContent(0, data);
        }
    }

    public void Write(string name, string secret)
    {
        byte[] service = Encoding.UTF8.GetBytes(name);
        byte[] password = Encoding.UTF8.GetBytes(secret);
        try
        {
            fixed (byte* serviceName = service)
            fixed (byte* account = Account)
            fixed (byte* data = password)
            {
                nint item;
                int found = SecKeychainFindGenericPassword(0, (uint)service.Length, serviceName, (uint)Account.Length, account, null, null, &item);
                if (found == NotFound)
                {
                    Check(SecKeychainAddGenericPassword(0, (uint)service.Length, serviceName, (uint)Account.Length, account, (uint)password.Length, data, null), "written");
                    return;
                }

                Check(found, "written");
                try
                {
                    Check(SecKeychainItemModifyAttributesAndData(item, 0, (uint)password.Length, data), "written");
                }
                finally
                {
                    CFRelease(item);
                }
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(password);
        }
    }

    public void Delete(string name)
    {
        byte[] service = Encoding.UTF8.GetBytes(name);
        fixed (byte* serviceName = service)
        fixed (byte* account = Account)
        {
            nint item;
            int found = SecKeychainFindGenericPassword(0, (uint)service.Length, serviceName, (uint)Account.Length, account, null, null, &item);
            if (found == NotFound)
            {
                return;
            }

            Check(found, "written");
            try
            {
                Check(SecKeychainItemDelete(item), "written");
            }
            finally
            {
                CFRelease(item);
            }
        }
    }

    private static void Check(int status, string what)
    {
        if (status != 0)
        {
            throw new SecretStoreException($"The keychain could not be {what} (OSStatus {status}).");
        }
    }

    [LibraryImport(Security)]
    private static partial int SecKeychainFindGenericPassword(nint keychainOrArray, uint serviceNameLength, byte* serviceName, uint accountNameLength, byte* accountName, uint* passwordLength, nint* passwordData, nint* itemRef);

    [LibraryImport(Security)]
    private static partial int SecKeychainAddGenericPassword(nint keychain, uint serviceNameLength, byte* serviceName, uint accountNameLength, byte* accountName, uint passwordLength, byte* passwordData, nint* itemRef);

    [LibraryImport(Security)]
    private static partial int SecKeychainItemModifyAttributesAndData(nint itemRef, nint attributes, uint length, byte* data);

    [LibraryImport(Security)]
    private static partial int SecKeychainItemDelete(nint itemRef);

    [LibraryImport(Security)]
    private static partial int SecKeychainItemFreeContent(nint attributes, nint data);

    [LibraryImport(CoreFoundation)]
    private static partial void CFRelease(nint item);
}

/// <summary>The Secret Service on Linux, through libsecret's <c>secret-tool</c>: the secret on its standard input, never on a command line.</summary>
internal sealed class SecretTool : ISecretStore
{
    private const string Program = "secret-tool";
    private const string Attribute = "service";

    /// <summary>How long the keyring is given, which may first ask for its password.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromMinutes(2);

    public string? Read(string name)
    {
        // Nothing found is exit 1 with nothing said.
        (int exit, string output, string error) = Run(null, "lookup", Attribute, name);
        return exit == 0 ? output : exit == 1 && error.Length == 0 ? null : throw Refused("read", error);
    }

    public void Write(string name, string secret)
    {
        (int exit, _, string error) = Run(secret, "store", "--label=Abyss Engine sign-in", Attribute, name);
        if (exit != 0)
        {
            throw Refused("written", error);
        }
    }

    public void Delete(string name)
    {
        (int exit, _, string error) = Run(null, "clear", Attribute, name);
        if (exit != 0 && error.Length > 0)
        {
            throw Refused("written", error);
        }
    }

    private static SecretStoreException Refused(string what, string error) =>
        new($"The Secret Service could not be {what}: {(error.Length > 0 ? error : "secret-tool failed")}.");

    private static (int Exit, string Output, string Error) Run(string? input, params string[] arguments)
    {
        var start = new ProcessStartInfo(Program)
        {
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        try
        {
            using Process process = Process.Start(start) ?? throw new SecretStoreException("secret-tool did not start.");
            process.StandardInput.Write(input ?? string.Empty);
            process.StandardInput.Close();
            Task<string> output = process.StandardOutput.ReadToEndAsync();
            Task<string> error = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(Patience))
            {
                process.Kill();
                throw new SecretStoreException("The Secret Service did not answer.");
            }

            return (process.ExitCode, output.Result.TrimEnd('\n'), error.Result.Trim());
        }
        catch (Win32Exception missing)
        {
            throw new SecretStoreException("Signing in keeps the sign-in in the Secret Service through secret-tool, which is not installed: install libsecret-tools.", missing);
        }
    }
}
