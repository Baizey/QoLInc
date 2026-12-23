using System;
using QoLInc;

// Run only through mock.py. Never connect to the user's desktop wallet.
class Smoke
{
    static void Check(bool success)
    {
        if (!success) throw new Exception("Unexpected wallet result");
    }

    static void Main(string[] args)
    {
        string address = Environment.GetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS");
        Check(args.Length == 2 && args[0].StartsWith("unix:path=/") && args[0].Contains("/pi-tmp/") &&
            args[0].Contains("/mock-wallet-bus") && address == args[0]);
        foreach (string method in new string[] { "open", "keyDoesNotExist", "hasFolder", "createFolder",
            "hasEntry", "readPassword", "writePassword", "removeEntry" })
            Check(KdeWallet.TimeoutFor(method) == TimeSpan.FromMinutes(10).TotalMilliseconds);
        foreach (string method in new string[] { "localWallet", "isOpen", "close" })
            Check(KdeWallet.TimeoutFor(method) == 10000);
        ITokenVault vault = TokenVault.Desktop();
        Check(vault is KdeWallet);
        switch (args[1])
        {
            case "save":
                Check(vault.Load() == null);
                vault.Save("synthetic+one");
                break;
            case "rotate":
                Check(vault.Load() == "synthetic+one");
                vault.Save("synthetic-two");
                break;
            case "clear":
                Check(vault.Load() == "synthetic-two");
                vault.Clear();
                vault.Clear();
                Check(vault.Load() == null);
                break;
            case "expired":
            case "locked":
                try { vault.Clear(); }
                catch (CodexFault) { return; }
                throw new Exception("Auto-lock reported as successful deletion");
            default:
                try { vault.Save("synthetic-failure"); }
                catch (CodexFault) { Check(args[1] == "denied"); return; }
                catch (UnconfirmedVaultWrite) { Check(args[1] == "rejected" || args[1] == "lost"); return; }
                throw new Exception("Wallet failure was hidden");
        }
    }
}
