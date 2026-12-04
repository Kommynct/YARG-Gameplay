#!/usr/bin/env python3
"""Generate the original Classic Five-Fret meshes and neutral highlight maps."""
from pathlib import Path
from math import cos, sin, pi, tau, exp, sqrt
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


def star(radius, inward=0.69):
    return [(radius * (inward if i % 2 else 1) * cos(pi / 2 + i * pi / 5),
             radius * (inward if i % 2 else 1) * sin(pi / 2 + i * pi / 5)) for i in range(10)]


def capsule(radius, half_width):
    return [(half_width * (1 if cos(a) >= 0 else -1) + radius * cos(a), radius * sin(a))
            for a in (tau * (i + 0.5) / 32 for i in range(32))]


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
    pixels = []
    for y in range(size):
        pixels.append(0)
        for x in range(size):
            u, v = (2*x/(size-1)-1, 2*y/(size-1)-1)
            if style == "tail":
                shade = 0.34 + 0.66 * exp(-3.8*v*v)
            else:
                radius = sqrt(u*u + v*v)
                specular = exp(-((u + 0.35)**2 / 0.045 + (v - 0.35)**2 / 0.46))
                gleam = exp(-((u - 0.38)**2 / 0.018 + (v - 0.15)**2 / 0.75))
                shade = 0.44 + 0.30 * min(radius, 1) + 0.24 * specular + 0.17 * gleam
            pixels.append(round(255 * min(shade, 1)))
    def chunk(kind, data):
        body = kind + data
        return struct.pack(">I", len(data)) + body + struct.pack(">I", zlib.crc32(body))
    path.write_bytes(b"\x89PNG\r\n\x1a\n" +
                     chunk(b"IHDR", struct.pack(">IIBBBBB", size, size, 8, 0, 0, 0, 0)) +
                     chunk(b"IDAT", zlib.compress(bytes(pixels), 9)) + chunk(b"IEND", b""))


def gem(name, note_type, power, folder):
    tap = note_type == "tap"
    hopo = note_type == "hopo"
    points = 10 if power else 32
    model = Obj(name)

    def step(radius, y, slot, tip=1):
        points_xy = star(radius, tip) if power and tip < 1 else circle(radius, points)
        edge = model.ring(points_xy, y)
        if model.edge:
            model.bridge(model.edge, edge, slot)
        else:
            model.cap(edge, slot, y, down=True)
        model.edge = edge

    model.edge = None
    step(0.157 if not power else 0.173, 0.009, "metal", 0.66)
    step(0.172 if not power else 0.192, 0.013, "metal" if not power else "power", 0.66)
    step(0.173 if not power else 0.19, 0.027, "metal" if not power else "power", 0.66)
    step(0.172, 0.034, "outline", 0.68)
    step(0.167, 0.043, "fret", 0.68)
    if tap:
        step(0.145, 0.048, "fret", 0.71)
    step(0.091, 0.078, "tapStrip" if tap else "fret")
    step(0.074 if hopo else 0.061, 0.082, "glow" if hopo else "outline")
    step(0.071 if hopo else 0.059, 0.092, "glow" if hopo else "highlight")
    step(0.055 if hopo else 0.050, 0.098 if hopo else 0.096, "glow" if hopo else "highlight")
    model.cap(model.edge, "glow" if hopo else "highlight", 0.098 if hopo else 0.096)
    model.write(folder)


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

    def note(model, emission=0.23):
        return dict(model=model + ".obj", texture="gem-shine.png", metallic=0.03, smoothness=0.72,
                    emission=emission, scale=[1, 1, 1], offset=[0, 0, 0], rotation=[0, 0, 0])

    names = ("normal", "hopo", "tap", "open", "openHopo")
    guitar = manifest("classic-five-fret", "Classic Five-Fret (Clone Hero-inspired)", CLASSIC,
        extends=RINGS, notes={kind: note(kind) for kind in names},
        starPowerNotes={kind: note(kind + "-sp") for kind in names},
        strikeline=dict(model="fret.obj", pressedModel="fret-pressed.obj", pressDepth=0.012,
                        offset=[0, 0, 0], metallic=0.08, smoothness=0.68),
        sustain=dict(width=0.077, height=0.006, crown=0.012, texture="tail-shine.png", endCap="cap.obj",
                     endCapScale=1.0, flat=False),
        openSustain=dict(width=1.76, height=0.004, texture="tail-shine.png", flat=False),
        activationEffect=dict(ring, model="activation.obj", duration=0.34, expand=2.4, particles=6))

    for name in ("normal", "hopo", "tap"):
        gem(name, name, False, guitar)
        gem(name + "-sp", name, True, guitar)
    for name in ("open", "openHopo"):
        for power in (False, True):
            solid(name + ("-sp" if power else ""), lambda r: capsule(r, 0.875),
                  [(0.078, 0.009, "metal"), (0.086, 0.015, "power" if power else "metal"),
                   (0.088, 0.026, "glow" if name == "openHopo" else "outline"),
                   (0.079, 0.044, "glow" if name == "openHopo" else "outline"),
                   (0.066, 0.051, "fret")], guitar)

    for pressed in (False, True):
        top = 0.026 if pressed else 0.037
        solid("fret-pressed" if pressed else "fret", circle,
              [(0.173, 0.008, "outline"), (0.177, 0.013, "color"),
               (0.167, 0.026, "color"), (0.137, 0.030, "color"),
               (0.123, top, "highlight"), (0.111, top, "highlight"),
               (0.096, 0.017, "inner" if pressed else "outline")], guitar)
    solid("cap", circle, [(0.037, 0.001, "color"), (0.036, 0.009, "color")], guitar)
    (guitar / "activation.obj").write_bytes((rings / "ring.obj").read_bytes())
    png(guitar / "gem-shine.png", "gem")
    png(guitar / "tail-shine.png", "tail")

    manifest("classic-accessible", "Classic Five-Fret High Contrast",
             "954e5414-6c16-4bd4-9c7a-7f1268eafe73", extends=CLASSIC,
             notes={"normal": {"scale": [1.07, 1.05, 1.02]}, "hopo": {"emission": 0.38},
                    "tap": {"scale": [0.89, 1, 1.03]}, "openHopo": {"emission": 0.38}},
             sustain={"width": 0.114}, hitEffect={"disabled": True}, activationEffect={"disabled": True})


if __name__ == "__main__":
    main()
