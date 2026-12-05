#!/usr/bin/env python3
"""Generate the built-in guitar theme manifests and Ring Flames mesh."""
from pathlib import Path
from math import cos, sin, tau
import hashlib
import json
import uuid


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
    manifest("classic-five-fret", "Classic Five-Fret", CLASSIC,
             extends=legacy_id("Circular (Beta)"), notes=notes, starPowerNotes=notes,
             sustain={"width": 0.14})

    manifest("classic-accessible", "Classic Five-Fret High Contrast",
             "954e5414-6c16-4bd4-9c7a-7f1268eafe73", extends=CLASSIC,
             notes={"normal": {"scale": [1.16, 1.16, 1.16]},
                    "tap": {"scale": [0.91, 0.91, 0.91]}},
             sustain={"width": 0.20}, hitEffect={"disabled": True}, activationEffect={"disabled": True})


if __name__ == "__main__":
    main()
