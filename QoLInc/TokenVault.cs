using System;
using System.Runtime.InteropServices;

namespace QoLInc
{
    // Human approval is separate from network exchanges and service probes.
    internal static class LoginApproval
    {
        public const int Milliseconds = 10 * 60 * 1000;
    }

    internal interface ITokenVault
    {
        string Load();
        void Save(string refreshToken);
        void Clear();
    }

    // A write may have reached the service despite losing its acknowledgement.
    internal sealed class UnconfirmedVaultWrite : Exception { }

    // Linux x86-64 Secret Service (KWallet / GNOME Keyring). No shell, browser
    // profile, game settings, or plaintext fallback. Only called on workers.
    internal sealed class TokenVault : ITokenVault
    {
        // Stick to one vault for the whole login, including rotation and sign-out.
        public static ITokenVault Desktop()
        {
            string desktop = Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP") ?? "";
            string version = Environment.GetEnvironmentVariable("KDE_SESSION_VERSION");
            if (version == "6" || (String.IsNullOrEmpty(version) &&
                (desktop.IndexOf("KDE", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 (Environment.GetEnvironmentVariable("DESKTOP_SESSION") ?? "").StartsWith("plasma")))) return new KdeWallet();
            return new TokenVault();
        }

        private const string Secret = "libsecret-1.so.0";
        private const string Key = "account";
        private const string Account = "QoLInc.ChatGPT";
        private const string Schema = "com.github.Baizey.QoLInc.ChatGPT";

        // Fixed C varargs layouts: one string attribute, then a NULL terminator.
        [DllImport(Secret, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr secret_schema_new(string name, int flags, string key, int type, IntPtr end);
        [DllImport(Secret)] private static extern void secret_schema_unref(IntPtr schema);
        [DllImport(Secret, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr secret_password_lookup_sync(IntPtr schema, IntPtr cancel, out IntPtr error,
            string key, string account, IntPtr end);
        [DllImport(Secret, CallingConvention = CallingConvention.Cdecl)]
        private static extern int secret_password_store_sync(IntPtr schema, string collection, string label, string password,
            IntPtr cancel, out IntPtr error, string key, string account, IntPtr end);
        [DllImport(Secret, CallingConvention = CallingConvention.Cdecl)]
        private static extern int secret_password_clear_sync(IntPtr schema, IntPtr cancel, out IntPtr error,
            string key, string account, IntPtr end);
        [DllImport(Secret)] private static extern void secret_password_free(IntPtr password);
        [DllImport("libglib-2.0.so.0")] private static extern void g_error_free(IntPtr error);

        private static readonly IntPtr Nil = IntPtr.Zero;
        private static IntPtr Open()
        {
            if (Environment.OSVersion.Platform != PlatformID.Unix || IntPtr.Size != 8) throw new PlatformNotSupportedException();
            IntPtr schema = secret_schema_new(Schema, 0, Key, 0, Nil);
            if (schema == Nil) throw new CodexFault("Keyring unavailable");
            return schema;
        }

        private static void Check(IntPtr error)
        {
            if (error == Nil) return;
            g_error_free(error);
            throw new CodexFault("Keyring unavailable");
        }

        public string Load()
        {
            IntPtr schema = Open(), password = Nil, error;
            try
            {
                password = secret_password_lookup_sync(schema, Nil, out error, Key, Account, Nil);
                Check(error);
                return password == Nil ? null : Marshal.PtrToStringAnsi(password);
            }
            finally
            {
                if (password != Nil) secret_password_free(password);
                secret_schema_unref(schema);
            }
        }

        public void Save(string token)
        {
            if (String.IsNullOrEmpty(token) || token.IndexOf('\0') >= 0) throw new CodexFault("Invalid refresh token");
            IntPtr schema = Open(), error;
            try
            {
                int stored = secret_password_store_sync(schema, "default", "QoLInc · ChatGPT", token, Nil, out error, Key, Account, Nil);
                Check(error);
                if (stored == 0) throw new CodexFault("Could not save login");
            }
            finally { secret_schema_unref(schema); }
        }

        public void Clear()
        {
            IntPtr schema = Open(), error;
            try
            {
                secret_password_clear_sync(schema, Nil, out error, Key, Account, Nil);
                Check(error);
            }
            finally { secret_schema_unref(schema); }
            // Locked collections can be skipped by Clear without a GError.
            if (Load() != null) throw new CodexFault("Unlock keyring to remove login");
        }
    }
}
