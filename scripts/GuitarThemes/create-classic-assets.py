#!/usr/bin/env python3
"""Generate the original Classic Five-Fret meshes and neutral highlight maps."""
from pathlib import Path
from math import cos, sin, pi, tau, exp, hypot
import hashlib
import json
import struct
import uuid
import zlib


ROOT = Path(__file__).resolve().parents[2] / "Assets/StreamingAssets/GuitarThemes"
CLASSIC = "3a43f698-b785-4d1b-a2ec-3b305d63decc"
RINGS = "4a686721-4fa5-4cd5-8b80-89a3c12277fa"


def legacy_id(name):
    return str(uuid.UUID(bytes_le=hashlib.md5(name.encode()).digest()))


def manifest(folder, name, identifier, **contents):
    path = ROOT / folder
    path.mkdir(parents=True, exist_ok=True)
    (path / "theme.json").write_text(
        json.dumps(dict(version=1, id=identifier, name=name, **contents), indent=2) + "\n")
    return path


class Obj:
    def __init__(self, name):
        self.name = name
        self.vertices = []
        self.faces = []

    def ring(self, points, y):
        indices = []
        for x, z in points:
            indices.append(len(self.vertices) + 1)
            self.vertices.append((x, y, z))
        return indices

    def bridge(self, outer, inner, slot):
        for i, a in enumerate(outer):
            j = (i + 1) % len(outer)
            self.faces.append((slot, a, inner[i], inner[j], outer[j]))

    def cap(self, edge, slot, y, down=False):
        center, = self.ring([(0, 0)], y)
        for i, a in enumerate(edge):
            b = edge[(i + 1) % len(edge)]
            self.faces.append((slot, center, a if down else b, b if down else a))

    def write(self, directory):
        width = max(abs(x) for x, _, _ in self.vertices) or 1
        depth = max(abs(z) for _, _, z in self.vertices) or 1
        output = ["# Original geometry for YARG's Classic Five-Fret theme",
                  "o " + self.name]
        output.extend(f"v {x:.6f} {y:.6f} {z:.6f}" for x, y, z in self.vertices)
        output.extend(f"vt {0.5 + x / width / 2:.6f} {0.5 + z / depth / 2:.6f}"
                      for x, _, z in self.vertices)
        slot = ""
        for material, *face in self.faces:
            if material != slot:
                slot = material
                output.append("usemtl " + slot)
            output.append("f " + " ".join(f"{i}/{i}" for i in face))
        (directory / (self.name + ".obj")).write_text("\n".join(output) + "\n")


def circle(radius, points=32):
    return [(radius * cos(tau * i / points), radius * sin(tau * i / points)) for i in range(points)]


def star(radius, inward):
    # Chamfer the five points so the power rail has a highlight at grazing angles.
    points = []
    for i in range(10):
        angle = pi / 2 + i * pi / 5
        r = radius * (inward if i % 2 else 1)
        chamfer = 0.048 if i % 2 else 0.065
        points.extend((r * cos(angle + d), r * sin(angle + d)) for d in (-chamfer, chamfer))
    return points


def capsule(radius, half_width):
    # Explicit semicircles keep the long edges straight and their ends tangent.
    return [(side * half_width + radius * cos(angle), radius * sin(angle))
            for side, start in ((1, -pi / 2), (-1, pi / 2))
            for angle in (start + pi * i / 8 for i in range(9))]


def solid(name, footprint, profile, directory, bottom=True):
    model = Obj(name)
    previous, low_y = None, profile[0][1]
    for size, y, material in profile:
        edge = model.ring(footprint(size), y)
        if previous is None:
            if bottom:
                model.cap(edge, material, low_y, down=True)
        else:
            model.bridge(previous, edge, material)
        previous = edge
    if bottom:
        model.cap(previous, profile[-1][2], profile[-1][1])
    model.write(directory)


def png(path, style):
    # A grayscale albedo map keeps the lane hue under the color profile's control.
    size = 64
    pixels = bytearray()
    ribbon = style in ("tail", "open-tail")
    for y in range(size):
        pixels.append(0)
        for x in range(size):
            u, v = (2*x/(size-1)-1, 2*y/(size-1)-1)
            if ribbon:
                if style == "open-tail":
                    shade = 0.52 + 0.21 * exp(-2.5 * v * v)
                    opacity = 0.52 * max(0, 1 - v * v) ** 1.4
                else:
                    shade = 0.75 + 0.25 * exp(-9 * v * v)
                    opacity = max(0, 1 - v ** 6)
                gray = round(255 * shade)
                pixels.extend((gray, gray, gray, round(255 * opacity)))
                continue
            if style == "open-bar":
                shade = 0.40 + 0.38 * exp(-((v + 0.35) / 0.42) ** 2)
                pixels.append(round(255 * shade))
                continue
            radius = min(hypot(u, v), 1)
            glint = exp(-((u + 0.42) ** 2 / 0.035 + (v - 0.28) ** 2 / 0.40))
            shoulder = exp(-((u - 0.34) ** 2 / 0.14 + (v - 0.32) ** 2 / 0.53))
            shade = 0.32 + 0.38 * radius + 0.35 * glint + 0.16 * shoulder
            pixels.append(round(255 * min(shade, 1)))
    def chunk(kind, data):
        body = kind + data
        return struct.pack(">I", len(data)) + body + struct.pack(">I", zlib.crc32(body))
    path.write_bytes(b"\x89PNG\r\n\x1a\n" +
                     chunk(b"IHDR", struct.pack(">IIBBBBB", size, size, 8, 6 if ribbon else 0, 0, 0, 0)) +
                     chunk(b"IDAT", zlib.compress(bytes(pixels), 9)) + chunk(b"IEND", b""))


def gem(name, note_type, power, folder):
    tap = note_type == "tap"
    hopo = note_type == "hopo"
    model = Obj(name)
    edge = None

    def step(radius, height, slot, inward=None):
        nonlocal edge
        points = star(radius, inward if inward is not None else 1.0) if power else circle(radius, 20)
        ring = model.ring([(x, z * 0.93) for x, z in points], height)
        if edge is None:
            model.cap(ring, slot, height, down=True)
        else:
            model.bridge(edge, ring, slot)
        edge = ring

    if power:
        step(0.172, 0.005, "power", 0.68)
        step(0.180, 0.013, "power", 0.68)
        step(0.174, 0.027, "power", 0.68)
        step(0.154, 0.035, "outline", 0.72)
        step(0.141, 0.044, "fret", 0.76)
    else:
        step(0.151, 0.005, "metal")
        step(0.162, 0.012, "metal")
        step(0.161, 0.029, "metal")
        step(0.156, 0.036, "outline")
        step(0.158, 0.048, "fret")

    # Keep a raised colored shoulder on every type. The tap face then steps
    # down into a broad, profile-controlled dark panel under its silver crown.
    if tap:
        step(0.129 if not power else 0.115, 0.057, "fret")
        step(0.071, 0.058, "tapStrip")
    else:
        step(0.112 if not power else 0.102, 0.065, "fret")
        step(0.085 if hopo else 0.070, 0.083, "fret")
    step(0.077 if hopo else 0.062, 0.077 if tap else 0.085, "outline")
    crown = "glow" if hopo else "highlight"
    step(0.071 if hopo else 0.050, 0.103 if hopo else 0.093, crown)
    height = 0.110 if hopo else 0.097
    step(0.054 if hopo else 0.037, height, crown)
    model.cap(edge, crown, height)
    model.write(folder)


def open_bar(name, hopo, power, folder):
    rail = "power" if power else "metal"
    inset = "glow" if hopo else "outline"
    solid(name, lambda radius: capsule(radius, 0.896),
          [(0.065, 0.004, rail), (0.073, 0.010, rail),
           (0.070, 0.022, rail), (0.066, 0.026, inset),
           (0.047 if hopo else 0.057, 0.036, inset),
           (0.036 if hopo else 0.052, 0.042, "color")], folder)


def receptor(pressed, folder):
    solid("fret-pressed" if pressed else "fret", lambda radius: circle(radius, 24),
          [(0.163, 0.004, "outline"), (0.173, 0.009, "outline"),
           (0.170, 0.015, "color"), (0.154, 0.021, "color"),
           (0.139, 0.023, "outline"), (0.129, 0.025, "highlight"),
           (0.122, 0.021, "highlight"), (0.107, 0.012, "outline"),
           (0.099 if pressed else 0.090, 0.007 if pressed else 0.009, "inner" if pressed else "outline")], folder)


def main():
    for folder, name in (("rectangular", "Rectangular"), ("circular", "Circular (Beta)"),
                         ("on-fire", "YARG on Fire")):
        manifest(folder, name, legacy_id(name))

    ring = dict(model="ring.obj", scale=[1, 1, 1], offset=[0, 0.026, 0],
                rotation=[0, 0, 0], duration=0.23, expand=2.1, rise=0.015,
                particles=0, metallic=0.0, smoothness=0.32, emission=1.8, disabled=False)
    rings = manifest("ring-flames", "Ring Flames", RINGS, effectsOnly=True, hitEffect=dict(ring, ringFlame=True))
    solid("ring", circle, [(0.12, 0, "shadow"), (0.134, 0.008, "color"),
          (0.113, 0.013, "hot"), (0.089, 0.008, "color"), (0.081, 0, "shadow")], rings, False)

    def note(model):
        texture = "open-bar.png" if model.startswith("open") else "gem-shine.png"
        return dict(model=model + ".obj", texture=texture, metallic=0.04,
                    smoothness=0.58, emission=0.10)

    names = ("normal", "hopo", "tap", "open", "openHopo")
    guitar = manifest("classic-five-fret", "Classic Five-Fret (Clone Hero-inspired)", CLASSIC,
        extends=RINGS, notes={kind: note(kind) for kind in names},
        starPowerNotes={kind: note(kind + "-sp") for kind in names},
        strikeline=dict(model="fret.obj", pressedModel="fret-pressed.obj", pressDepth=0.012,
                        metallic=0.04, smoothness=0.48),
        sustain=dict(width=0.125, height=0.007, crown=0.012, texture="tail-shine.png", endCap="cap.obj",
                     endCapScale=1.0, flat=False),
        openSustain=dict(width=0.80, height=0.004, texture="open-tail-shine.png", flat=False),
        activationEffect=dict(ring, model="activation.obj", duration=0.34, expand=2.4, particles=6))

    for name in ("normal", "hopo", "tap"):
        gem(name, name, False, guitar)
        gem(name + "-sp", name, True, guitar)
    for name in ("open", "openHopo"):
        for power in (False, True):
            open_bar(name + ("-sp" if power else ""), name == "openHopo", power, guitar)

    for pressed in (False, True):
        receptor(pressed, guitar)
    solid("cap", lambda radius: circle(radius, 12),
          [(0.051, 0.001, "color"), (0.060, 0.004, "color"),
           (0.042, 0.008, "color")], guitar)
    (guitar / "activation.obj").write_bytes((rings / "ring.obj").read_bytes())
    png(guitar / "gem-shine.png", "gem")
    png(guitar / "tail-shine.png", "tail")
    png(guitar / "open-tail-shine.png", "open-tail")
    png(guitar / "open-bar.png", "open-bar")

    manifest("classic-accessible", "Classic Five-Fret High Contrast",
             "954e5414-6c16-4bd4-9c7a-7f1268eafe73", extends=CLASSIC,
             notes={"normal": {"scale": [1.07, 1.05, 1.02]}, "hopo": {"emission": 0.38},
                    "tap": {"scale": [0.89, 1, 1.03]}, "openHopo": {"emission": 0.38}},
             sustain={"width": 0.164}, hitEffect={"disabled": True}, activationEffect={"disabled": True})


if __name__ == "__main__":
    main()
