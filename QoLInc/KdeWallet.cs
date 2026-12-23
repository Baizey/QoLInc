using System;
using System.Runtime.InteropServices;

namespace QoLInc
{
    // KWallet's native interface is available over the session bus even in
    // Steam runtimes without libsecret. Never put secrets in command arguments.
    internal sealed class KdeWallet : ITokenVault
    {
        private const string App = "QoLInc", Folder = "QoLInc", Key = "ChatGPT OAuth refresh";

        private string wallet;
        private bool dispatched;

        public string Load() { return Access(null, false); }
        public void Clear() { Access(null, true); wallet = null; }
        public void Save(string token)
        {
            if (String.IsNullOrEmpty(token) || token.IndexOf('\0') >= 0) throw new CodexFault("Invalid refresh token");
            dispatched = false;
            try { Access(token, false); }
            catch (Exception)
            {
                if (dispatched) throw new UnconfirmedVaultWrite();
                throw;
            }
        }

        private string Access(string token, bool clear)
        {
            using (Bus bus = new Bus())
            {
                if (String.IsNullOrEmpty(wallet)) wallet = (string)bus.Call("localWallet", "s");
                if (String.IsNullOrEmpty(wallet)) throw Unavailable();
                // Avoid requesting an unlock merely to discover an empty wallet.
                if (!clear && token == null && (bool)bus.Call("keyDoesNotExist", "b", wallet, Folder, Key)) return null;
                int handle = (int)bus.Call("open", "i", wallet, 0L, App);
                if (handle < 0) throw Unavailable();
                try
                {
                    if (!(bool)bus.Call("hasFolder", "b", handle, Folder, App))
                    {
                        if (token == null) return null;
                        if (!(bool)bus.Call("createFolder", "b", handle, Folder, App)) throw Unavailable();
                    }
                    if (token != null)
                    {
                        dispatched = true;
                        if ((int)bus.Call("writePassword", "i", handle, Folder, Key, token, App) != 0) throw Unavailable();
                    }
                    if (clear)
                    {
                        if ((bool)bus.Call("hasEntry", "b", handle, Folder, Key, App) &&
                            ((int)bus.Call("removeEntry", "i", handle, Folder, Key, App) != 0 ||
                            (bool)bus.Call("hasEntry", "b", handle, Folder, Key, App))) throw Unavailable();
                        return null;
                    }
                    string saved = (string)bus.Call("readPassword", "s", handle, Folder, Key, App);
                    if (token != null && saved != token) throw Unavailable();
                    return String.IsNullOrEmpty(saved) ? null : saved;
                }
                finally
                {
                    // A locked wallet can report false for both hasFolder and
                    // hasEntry. Do not mistake a stale handle for a deletion.
                    bool valid = (bool)bus.Call("isOpen", "b", handle);
                    int result = (int)bus.Call("close", "i", handle, false, App);
                    // KDE 6.32 returns 1 for a non-forcing close of a live
                    // handle, but also for a missing one. Confirm it stayed open.
                    if (!valid || (result != 0 && (result != 1 || !(bool)bus.Call("isOpen", "b", handle))))
                        throw Unavailable();
                }
            }
        }

        internal static int TimeoutFor(string method)
        {
            // Desktop authorization can appear on access to an entry, not
            // just when opening the wallet. Keep handle housekeeping short.
            return method == "localWallet" || method == "isOpen" || method == "close"
                ? 10000 : LoginApproval.Milliseconds;
        }

        private static CodexFault Unavailable() { return new CodexFault("KWallet unavailable"); }

        private sealed class Bus : IDisposable
        {
            private const string Lib = "libdbus-1.so.3";
            private const string Service = "org.kde.kwalletd6", Path = "/modules/kwalletd6", Interface = "org.kde.KWallet";
            private readonly IntPtr connection;
            private static readonly IntPtr Nil = IntPtr.Zero;

            // DBusMessageIter is caller-allocated opaque storage (72 bytes on x86-64).
            [StructLayout(LayoutKind.Sequential, Size = 128)] private struct Iter { private IntPtr alignment; }
            [DllImport(Lib)] private static extern int dbus_threads_init_default();
            [DllImport(Lib)] private static extern IntPtr dbus_bus_get_private(int bus, IntPtr error);
            [DllImport(Lib)] private static extern void dbus_connection_set_exit_on_disconnect(IntPtr bus, int exit);
            [DllImport(Lib)] private static extern void dbus_connection_close(IntPtr bus);
            [DllImport(Lib)] private static extern void dbus_connection_unref(IntPtr bus);
            [DllImport(Lib)] private static extern IntPtr dbus_message_new_method_call(string service, string path, string iface, string method);
            [DllImport(Lib)] private static extern void dbus_message_unref(IntPtr message);
            [DllImport(Lib)] private static extern void dbus_message_iter_init_append(IntPtr message, out Iter iter);
            [DllImport(Lib)] private static extern int dbus_message_iter_append_basic(ref Iter iter, int type, ref IntPtr value);
            [DllImport(Lib)] private static extern IntPtr dbus_connection_send_with_reply_and_block(IntPtr bus, IntPtr message, int timeout, IntPtr error);
            [DllImport(Lib)] private static extern int dbus_message_has_signature(IntPtr message, string signature);
            [DllImport(Lib)] private static extern int dbus_message_iter_init(IntPtr message, out Iter iter);
            [DllImport(Lib)] private static extern void dbus_message_iter_get_basic(ref Iter iter, ref IntPtr value);

            public Bus()
            {
                if (Environment.OSVersion.Platform != PlatformID.Unix || IntPtr.Size != 8 || !BitConverter.IsLittleEndian ||
                    String.IsNullOrEmpty(Environment.GetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS")) ||
                    dbus_threads_init_default() == 0) throw Unavailable();
                connection = dbus_bus_get_private(0, Nil); // DBUS_BUS_SESSION
                if (connection == Nil) throw Unavailable();
                dbus_connection_set_exit_on_disconnect(connection, 0);
            }

            private static void Append(ref Iter iter, object arg)
            {
                // libdbus takes a pointer to a basic value, including char*.
                // All supported basic types fit one little-endian 64-bit slot.
                int type = arg is string ? 's' : arg is long ? 'x' : arg is bool ? 'b' : 'i';
                IntPtr value = type == 's' ? Marshal.StringToHGlobalAnsi((string)arg) : new IntPtr(Convert.ToInt64(arg));
                try { if (dbus_message_iter_append_basic(ref iter, type, ref value) == 0) throw Unavailable(); }
                finally { if (type == 's') Marshal.ZeroFreeGlobalAllocAnsi(value); }
            }

            public object Call(string method, string signature, params object[] args)
            {
                IntPtr request = dbus_message_new_method_call(Service, Path, Interface, method), reply = Nil;
                if (request == Nil) throw Unavailable();
                try
                {
                    Iter iter;
                    dbus_message_iter_init_append(request, out iter);
                    foreach (object arg in args) Append(ref iter, arg);
                    reply = dbus_connection_send_with_reply_and_block(connection, request, TimeoutFor(method), Nil);
                    if (reply == Nil || dbus_message_has_signature(reply, signature) == 0 ||
                        dbus_message_iter_init(reply, out iter) == 0) throw Unavailable();
                    IntPtr value = Nil;
                    dbus_message_iter_get_basic(ref iter, ref value);
                    if (signature == "s") return Marshal.PtrToStringAnsi(value);
                    if (signature == "b") return value != Nil;
                    return unchecked((int)value.ToInt64());
                }
                finally
                {
                    if (reply != Nil) dbus_message_unref(reply);
                    dbus_message_unref(request);
                }
            }

            public void Dispose()
            {
                dbus_connection_close(connection);
                dbus_connection_unref(connection);
            }
        }
    }
}
