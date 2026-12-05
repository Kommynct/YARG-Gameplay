#!/usr/bin/env python3
"""Generate Classic’s open-note assets and the built-in guitar theme manifests."""
from pathlib import Path
from math import cos, exp, pi, sin, tau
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


def open_note(name, folder, hopo, star_power):
    rail = "power" if star_power else "metal"
    channel = "openAccent" if star_power else "color"
    # The thicker sidewall is visible near the strikeline. Recess the
    # profile-colored channel so it still reads as a separate part at distance.
    profile = [(0.050, 0.010, rail), (0.061, 0.018, rail),
               (0.063, 0.028, rail), (0.059, 0.039, "outline"),
               (0.047, 0.051, "highlight"), (0.039, 0.045, channel)]
    depth_scale = 1.44
    if hopo:
        profile = [(0.060, 0.010, rail), (0.079, 0.018, rail),
                   (0.080, 0.030, rail), (0.075, 0.047, "color"),
                   (0.056, 0.064, "openGlow"), (0.034, 0.062, "openGlow"),
                   (0.023, 0.050, "openAccent")]
        depth_scale = 1.28

    def footprint(radius):
        return [(side * 0.884 + 1.23 * radius * cos(angle), depth_scale * radius * sin(angle))
                for side, start in ((1, -pi / 2), (-1, pi / 2))
                for angle in (start + pi * step / 8 for step in range(9))]

    solid(name, footprint, profile, folder)


def texture(path, kind):
    size = 64
    pixels = bytearray()
    ribbon = kind != "channel"

    def smoothstep(value):
        t = min(1, max(0, value))
        return t * t * (3 - 2 * t)

    for y in range(size):
        v = 2 * y / (size - 1) - 1
        pixels.append(0)
        if kind == "channel":
            shade = round(255 * (0.44 + 0.35 * exp(-((v - 0.28) / 0.38) ** 2)))
            pixels.extend([shade] * size)
            continue

        outer_fade = smoothstep((1 - abs(v)) / 0.27)
        if kind == "open":
            shoulder = exp(-((abs(v) - 0.68) / 0.23) ** 2)
            shade = round(255 * (0.51 + 0.38 * shoulder))
            opacity = (0.15 + 0.30 * shoulder) * outer_fade
        else:
            core = exp(-(v / 0.79) ** 4)
            shade = round(255 * (0.74 + 0.26 * core))
            opacity = (0.55 + 0.43 * core) * outer_fade
        for x in range(size):
            u = x / (size - 1)
            tip_fade = smoothstep(u / 0.18)
            pixels.extend((shade, shade, shade, round(255 * opacity * tip_fade)))

    def chunk(kind, data):
        body = kind + data
        return struct.pack(">I", len(data)) + body + struct.pack(">I", zlib.crc32(body))

    header = struct.pack(">IIBBBBB", size, size, 8, 6 if ribbon else 0, 0, 0, 0)
    path.write_bytes(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", header) +
                     chunk(b"IDAT", zlib.compress(pixels, 9)) + chunk(b"IEND", b""))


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

    # Use Circular's authored geometry, materials, alignment and effects.
    notes = {kind: {"scale": [size, size, size]}
             for kind, size in (("normal", 1.06), ("hopo", 1.06), ("tap", 1.02))}
    power_notes = notes.copy()
    for key, name in (("open", "open-strum"), ("openHopo", "open-hopo")):
        notes[key] = dict(model=name + ".obj", texture="open-channel.png",
                          metallic=0.06, smoothness=0.62, emission=0.26)
        power_notes[key] = dict(notes[key], model=name + "-power.obj")
    classic = manifest("classic-five-fret", "Classic Five-Fret", CLASSIC,
                       extends=legacy_id("Circular (Beta)"), notes=notes, starPowerNotes=power_notes,
                       sustain=dict(width=0.19, height=0.012, crown=0.006, texture="lane-sustain.png",
                                    headInset=0.075, tailWidthRatio=0.81, normalizeTexture=True,
                                    useRibbonMaterial=True, flat=True, heldEmission=1.55),
                       openSustain=dict(width=1.20, height=0.006, texture="open-sustain.png",
                                        headInset=0.098, tailWidthRatio=0.91, normalizeTexture=True,
                                        useOpenAccent=True, useRibbonMaterial=True, heldEmission=1.10))
    for hopo, name in ((False, "open-strum"), (True, "open-hopo")):
        open_note(name, classic, hopo, False)
        open_note(name + "-power", classic, hopo, True)
    texture(classic / "open-channel.png", "channel")
    texture(classic / "open-sustain.png", "open")
    texture(classic / "lane-sustain.png", "lane")

    manifest("classic-accessible", "Classic Five-Fret High Contrast",
             "954e5414-6c16-4bd4-9c7a-7f1268eafe73", extends=CLASSIC,
             notes={"normal": {"scale": [1.16, 1.16, 1.16]},
                    "tap": {"scale": [0.91, 0.91, 0.91]}},
             sustain={"width": 0.20}, hitEffect={"disabled": True}, activationEffect={"disabled": True})


if __name__ == "__main__":
    main()
