#!/usr/bin/env python3
"""Exercise ALSA's default playback and mixer endpoints on a private null sink."""
import ctypes as c
import os
from pathlib import Path
import subprocess
import sys
import tempfile


def check(result, operation):
    if result < 0:
        raise RuntimeError(f'{operation} failed ({result})')


def test_endpoints(library):
    alsa = c.CDLL(library, mode=c.RTLD_GLOBAL)
    pcm, mixer = c.c_void_p(), c.c_void_p()
    check(alsa.snd_pcm_open(c.byref(pcm), b'default', 0, 0), 'open PCM')
    try:
        check(alsa.snd_mixer_open(c.byref(mixer), 0), 'open mixer')
        try:
            check(alsa.snd_mixer_attach(mixer, b'default'), 'attach default mixer')
            check(alsa.snd_mixer_selem_register(mixer, None, None), 'register mixer elements')
            check(alsa.snd_mixer_load(mixer), 'load mixer')
            if alsa.snd_mixer_get_count(mixer) == 0:
                raise RuntimeError('The private mixer has no controls')
        finally:
            alsa.snd_mixer_close(mixer)
    finally:
        alsa.snd_pcm_close(pcm)


# Run only in this process. The desktop's PulseAudio and PipeWire sessions
# must never be the target, including on startup or cleanup failure.
with tempfile.TemporaryDirectory() as temp:
    socket = temp + '/pulse.sock'
    os.environ.update(HOME=temp, XDG_CONFIG_HOME=temp, XDG_RUNTIME_DIR=temp,
                      PULSE_RUNTIME_PATH=temp, PULSE_SERVER='unix:' + socket,
                      PULSE_SINK='test_sink', ALSA_CONFIG_PATH=str(Path(__file__).with_name('private-pulse.conf').resolve()))
    subprocess.run(['pulseaudio', '-n', '--daemonize=yes', '--exit-idle-time=30',
                    '--load=module-native-protocol-unix socket=' + socket,
                    '--load=module-null-sink sink_name=test_sink rate=48000 channels=2'], check=True)
    try:
        test_endpoints(sys.argv[1])
    finally:
        subprocess.run(['pactl', '--server=unix:' + socket, 'exit'], check=True)
print('Private PCM playback and default mixer controls passed.')
