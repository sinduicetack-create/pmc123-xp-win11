from pathlib import Path
import argparse
import subprocess
import pefile

def main():
    arg = argparse.ArgumentParser()
    arg.add_argument('zig')
    arg.add_argument('generation', type=int, choices=(1, 2, 3))
    arg.add_argument('output', type=Path)
    cfg = arg.parse_args()
    source = Path(__file__).resolve().parent
    definition = source / f"PM{cfg.generation}Map.def"
    options = [f"-DGAME_GENERATION={cfg.generation}"]
    if cfg.generation == 3:
        options.append("-DPM3_GAMEPLAY_EXPERIMENT")
    subprocess.run([cfg.zig, "cc", "-target", "x86-windows-gnu", "-shared", "-O2", *options,
                    str(source / "WindowInput.c"), str(definition), "-luser32", "-o", str(cfg.output)], check=True)
    binary = bytearray(cfg.output.read_bytes())
    for entry in pefile.PE(data=binary).DIRECTORY_ENTRY_EXPORT.symbols:
        if entry.forwarder and entry.forwarder.startswith(b"_USER32."):
            i = entry.forwarder_offset
            binary[i:i + len(entry.forwarder) + 1] = entry.forwarder[1:] + b"\x00\x00"
    exports = {entry.name.decode("ascii"): entry.forwarder for entry in
               pefile.PE(data=binary).DIRECTORY_ENTRY_EXPORT.symbols if entry.name}
    expected = {}
    for line in definition.read_text(encoding="ascii").splitlines()[2:]:
        key, value = line.strip().split("=", 1)
        expected[key] = value.encode("ascii") if value.startswith("USER32.") else None
    if exports != expected:
        raise ValueError("Invalid forwarding DLL export table")
    cfg.output.write_bytes(binary)

if __name__ == "__main__":
    main()
