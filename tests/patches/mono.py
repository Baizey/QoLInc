"""Run the patch smoke executable in an isolated copy of the bundled runtime."""
import ctypes as c
import os
import sys

managed = os.path.abspath(sys.argv[1])
mono = os.path.join(os.path.dirname(managed), 'MonoBleedingEdge')
lib = c.CDLL(os.path.join(mono, 'x86_64/libmonobdwgc-2.0.so'), mode=c.RTLD_GLOBAL)


def call(name, result, *args):
    fn = getattr(lib, 'mono_' + name)
    fn.restype = result
    return fn(*args)


ptr = c.c_void_p
call('set_dirs', None, os.fsencode(managed), os.fsencode(os.path.join(mono, 'etc')))
call('set_assemblies_path', None, os.fsencode(managed))
call('config_parse', None, None)
domain = ptr(call('jit_init_version', ptr, b'patches', b'v4.0.30319'))
# GameData reads Application.platform even for a single-player eligibility check.
platform = c.CFUNCTYPE(c.c_int)(lambda: 13)  # RuntimePlatform.LinuxPlayer
call('add_internal_call', None, b'UnityEngine.Application::get_platform', platform)
# The roster fixture consists entirely of inactive actors awaiting travel.
inactive = c.CFUNCTYPE(c.c_int, ptr)(lambda actor: 0)
call('add_internal_call', None, b'UnityEngine.Behaviour::get_isActiveAndEnabled', inactive)
args = [os.fsencode(arg) for arg in sys.argv[2:]]
assembly = ptr(call('domain_assembly_open', ptr, domain, args[0]))
if not assembly:
    raise SystemExit('Smoke executable could not be opened')
sys.exit(call('jit_exec', c.c_int, domain, assembly, len(args), (c.c_char_p * len(args))(*args)))
