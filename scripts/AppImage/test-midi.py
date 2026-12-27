#!/usr/bin/env python3
"""Exercise AppRun, ALSA and Minis' native ABI without requiring MIDI hardware."""
import ctypes as c
import os
from pathlib import Path
import subprocess
import sys
import tempfile


class RtMidiWrapper(c.Structure):
    # Match the SafeHandle interop layout in the locked Minis package.
    _fields_ = [('ptr', c.c_void_p), ('data', c.c_void_p), ('ok', c.c_bool), ('msg', c.c_char_p)]


appdir = Path(sys.argv[1]).resolve()
lib = appdir / 'usr/lib'
alsa = c.CDLL(str(lib / 'libasound.so.2'), mode=c.RTLD_GLOBAL)


def lookup(key):
    config = c.c_void_p.in_dll(alsa, 'snd_config')
    entry = c.c_void_p()
    value = c.c_char_p()
    assert alsa.snd_config_search(config, key, c.byref(entry)) == 0, key
    assert alsa.snd_config_get_string(entry, c.byref(value)) == 0, key
    return value.value


with tempfile.TemporaryDirectory() as temp:
    # Run the actual launcher with a probe in place of Unity.
    root = Path(temp)
    player = root / 'usr/lib/yarg/YARG'
    player.parent.mkdir(parents=True)
    player.write_text('#!/bin/sh\nprintf "%s" "${ALSA_CONFIG_PATH-unset}"\n')
    player.chmod(0o755)
    (root / 'usr/share').symlink_to(appdir / 'usr/share')
    env = dict(os.environ, APPDIR=temp)
    env.pop('ALSA_CONFIG_PATH', None)
    assert subprocess.check_output([appdir / 'AppRun'], env=env) == b'unset'
    for route, expected in [('', b'hw'), ('seq.default { type unavailable }', b'unavailable')]:
        conf = root / 'alsa.conf'
        conf.write_text('pcm.default { type null }\n' + route + '\n')
        env['ALSA_CONFIG_PATH'] = str(conf)
        os.environ['ALSA_CONFIG_PATH'] = subprocess.check_output([appdir / 'AppRun'], env=env, text=True)
        alsa.snd_config_update_free_global()
        assert alsa.snd_config_update() >= 0
        assert lookup(b'pcm.default.type') == b'null'
        assert lookup(b'seq.default.type') == expected

    # Deliberately unavailable driver. Minis reads the message after the
    # constructor has returned and the native exception has been destroyed.
    midi = c.CDLL(str(lib / 'yarg/YARG_Data/Plugins/libRtMidi.so'))
    midi.rtmidi_in_create_default.restype = c.POINTER(RtMidiWrapper)
    midi.rtmidi_in_free.argtypes = [c.POINTER(RtMidiWrapper)]
    handle = midi.rtmidi_in_create_default()
    try:
        assert not handle.contents.ok and not handle.contents.ptr
        assert b'ALSA sequencer' in handle.contents.msg
    finally:
        midi.rtmidi_in_free(handle)
print('MIDI launcher defaults, custom routes and native failure reporting passed.')
