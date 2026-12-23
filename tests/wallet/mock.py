"""Private session bus with no service activation and no desktop credentials."""
import os
import subprocess
import sys
import threading
from pathlib import Path
from xml.sax.saxutils import escape

import dbus
import dbus.service
from dbus.mainloop.glib import DBusGMainLoop
from gi.repository import GLib


API = "org.kde.KWallet"


class Wallet(dbus.service.Object):
    folder = False
    token = ""
    mode = ""
    handles = 0
    lookups = 0
    keep_open = False
    invalidated = False

    @dbus.service.method(API, in_signature="", out_signature="s")
    def localWallet(self):
        self.lookups += 1
        return "changed-default" if self.lookups > 1 and self.token else "test"

    @dbus.service.method(API, in_signature="sss", out_signature="b")
    def keyDoesNotExist(self, wallet, folder, key):
        return not self.token

    @dbus.service.method(API, in_signature="i", out_signature="b")
    def isOpen(self, handle):
        return handle == 42 and self.mode != "locked" and not self.invalidated

    @dbus.service.method(API, in_signature="sxs", out_signature="i")
    def open(self, name, window, app):
        assert (name, window, app) == ("test", 0, "QoLInc")
        if self.mode == "denied":
            return -1
        self.handles += 1
        return 42

    @dbus.service.method(API, in_signature="ibs", out_signature="i")
    def close(self, handle, force, app):
        assert (handle, force, app) == (42, False, "QoLInc")
        self.handles -= 1
        self.invalidated = self.mode == "expired"
        # KDE 6.32 leaves a valid handle open on close(handle, false, app).
        return 1 if self.keep_open or self.invalidated else 0

    @dbus.service.method(API, in_signature="iss", out_signature="b")
    def hasFolder(self, handle, folder, app):
        assert (handle, folder, app) == (42, "QoLInc", "QoLInc")
        return self.folder and self.mode != "locked"

    @dbus.service.method(API, in_signature="iss", out_signature="b")
    def createFolder(self, handle, folder, app):
        assert not self.folder
        self.folder = True
        return True

    @dbus.service.method(API, in_signature="issss", out_signature="i")
    def writePassword(self, handle, folder, key, value, app):
        assert self.folder and (handle, folder, key, app) == (42, "QoLInc", "ChatGPT OAuth refresh", "QoLInc")
        if self.mode == "rejected":
            return -1
        if self.mode != "lost":
            self.token = value
        return 0

    @dbus.service.method(API, in_signature="isss", out_signature="s")
    def readPassword(self, handle, folder, key, app):
        return self.token

    @dbus.service.method(API, in_signature="isss", out_signature="b")
    def hasEntry(self, handle, folder, key, app):
        return bool(self.token)

    @dbus.service.method(API, in_signature="isss", out_signature="i")
    def removeEntry(self, handle, folder, key, app):
        self.token = ""
        return 0


def run(address):
    DBusGMainLoop(set_as_default=True)
    bus = dbus.bus.BusConnection(address)
    name = dbus.service.BusName("org.kde.kwalletd6", bus=bus, do_not_queue=True)
    wallet = Wallet(name, "/modules/kwalletd6")
    loop = GLib.MainLoop()
    threading.Thread(target=loop.run, daemon=True).start()
    env = dict(os.environ, DBUS_SESSION_BUS_ADDRESS=address, XDG_CURRENT_DESKTOP="KDE")
    for wallet.keep_open in (False, True):
        wallet.folder = False
        for mode in ("save", "rotate", "clear", "denied", "rejected", "lost", "locked", "expired"):
            wallet.mode = mode
            wallet.lookups = 0
            wallet.invalidated = False
            subprocess.run([*sys.argv[1:], address, mode], env=env, check=True, timeout=15)
            assert wallet.handles == 0
        assert not wallet.token
    loop.quit()
    print("Passed: mock KWallet close and keep-open, sign-in, restart, rotation, deletion, denial and write failure.")


work = Path(os.environ["TMPDIR"]).resolve()
assert (Path.home() / "pi-tmp").resolve() in work.parents
config = work / "wallet-bus.conf"
config.write_text(f"""<busconfig><type>session</type><listen>unix:path={escape(str(work))}/mock-wallet-bus</listen>
<policy context="default"><allow send_destination="*"/><allow receive_sender="*"/><allow own="*"/></policy>
</busconfig>""")
with subprocess.Popen(["dbus-daemon", "--nofork", "--print-address=1", f"--config-file={config}"],
                      stdout=subprocess.PIPE, text=True) as daemon:
    try:
        address = daemon.stdout.readline().strip()
        assert address.startswith(f"unix:path={work}/mock-wallet-bus,")
        run(address)
    finally:
        daemon.terminate()
