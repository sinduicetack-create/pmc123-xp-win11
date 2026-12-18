from pathlib import Path
import argparse
import subprocess
import pefile

def main():
    arg = argparse.ArgumentParser()
    arg.add_argument('zig')
    arg.add_argument('generation', choices=("PMCAU", "PMCGF"))
    arg.add_argument('output', type=Path)
    cfg = arg.parse_args()
    source = Path(__file__).resolve().parent
    definition = source / f"{cfg.generation}.def"
    file, dll = ("audio.c", "WINMM.") if cfg.generation=="PMCAU" else ("font-fix.c", "GDI32.")
    subprocess.run([cfg.zig,"cc","-target","x86-windows-gnu","-shared","-O2","-s",str(source/file),
                    str(definition),"-luser32","-lgdi32","-o",str(cfg.output)],check=True)
    binary = bytearray(cfg.output.read_bytes())
    for entry in pefile.PE(data=binary).DIRECTORY_ENTRY_EXPORT.symbols:
        if entry.forwarder and entry.forwarder.startswith(("_"+dll).encode()):
            i = entry.forwarder_offset
            binary[i:i + len(entry.forwarder) + 1] = entry.forwarder[1:] + b"\x00\x00"
    exports = {entry.name.decode("ascii"): entry.forwarder for entry in
               pefile.PE(data=binary).DIRECTORY_ENTRY_EXPORT.symbols if entry.name}
    expected = {}
    for line in definition.read_text(encoding="ascii").splitlines()[2:]:
        key, value = line.strip().split("=", 1)
        expected[key] = value.encode("ascii") if value.startswith(dll) else None
    if exports != expected:
        raise ValueError("Invalid forwarding DLL export table")
    cfg.output.write_bytes(binary)

if __name__ == "__main__":
    main()
