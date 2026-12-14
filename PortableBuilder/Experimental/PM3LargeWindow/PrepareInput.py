"""Build an app-local USER32 forwarding DLL for the known portable test executables."""

import argparse
import hashlib
import pathlib
import shutil
import subprocess
import sys

import pefile


PM3_HASHES = {
    "PM3WIN-4K.exe": "731fe3d84e24df6b6f34d30c3912edae73fd2aaf889797bf9618a5c06a124564",
    "PM3WIN-Quick.exe": "765ab0a34615deff07e9f45698deef29051100892945e6e95b777db75e8ac1a9",
}
REPLACEMENTS = {
    "GetForegroundWindow": "Pm3Foreground@0",
    "SetForegroundWindow": "HostedSetForeground@4",
    "GetCursorPos": "Pm3Cursor@4",
    "ChangeDisplaySettingsA": "Pm3Display@8",
}


def prepare(game: pathlib.Path, zig: pathlib.Path, generation: int, gameplay_experiment: bool = False) -> None:
    if generation == 3:
        source = game / ".pm3-compat"
        destination = game / ".pm3-large-compat"
        inputs = [(source / name, pathlib.Path(name), checksum) for name, checksum in PM3_HASHES.items()]
    elif generation == 1:
        destination = game / ".pm1-large-compat"
        inputs = [(game / "PMWin-local.exe", pathlib.Path("PMWin-large.exe"),
                   "31dd82b125d33702a6b390aa6fe8d1cafa30c95d8b6092fdcf9cc6a42a92cd25")]
    else:
        source = game / ".winevdm"
        destination = game / ".winevdm-large"
        target = pathlib.Path("dll/user.exe16")
        inputs = [(source / target, target,
                   "03429f095acf0093726bce3e35ce4d8fd288c5f32c760044aedf9291351151ce")]

    images = {}
    exports = set()
    for path, name, expected in inputs:
        data = path.read_bytes()
        if hashlib.sha256(data).hexdigest() != expected:
            raise ValueError(f"Unsupported compatibility binary: {name}")
        pe = pefile.PE(data=data)
        user32, = [item for item in pe.DIRECTORY_ENTRY_IMPORT if item.dll.lower() == b"user32.dll"]
        name_offset = pe.get_offset_from_rva(user32.struct.Name)
        if data[name_offset : name_offset + 10].lower() != b"user32.dll":
            raise ValueError(f"Missing USER32 import in {name}")
        images[name] = data[:name_offset] + b"PM3MAP.DLL" + data[name_offset + 10 :]
        exports.update(item.name.decode("ascii") for item in user32.imports)

    if generation == 2:
        shutil.copytree(source, destination, dirs_exist_ok=True)
    else:
        destination.mkdir(exist_ok=True)
    definition = destination / "PM3MAP.def"
    replacements = dict(REPLACEMENTS)
    if generation != 3:
        replacements.update(GetMessagePos="HostedMessagePos@0", GetKeyState="HostedKeyState@4")
    lines = ["LIBRARY PM3MAP", "EXPORTS"]
    for name in sorted(exports):
        symbol = replacements.get(name, "USER32." + name)
        lines.append(f"    {name}={symbol}")
    definition.write_text("\n".join(lines) + "\n", encoding="ascii")
    compile_defines = [f"-DGAME_GENERATION={generation}"]
    if gameplay_experiment and generation == 3:
        compile_defines.append("-DPM3_GAMEPLAY_EXPERIMENT")
    subprocess.run(
        [str(zig), "cc", "-target", "x86-windows-gnu", "-shared", "-O2", *compile_defines,
         str(pathlib.Path(__file__).with_name("WindowInput.c")), str(definition),
         "-luser32", "-o", str(destination / "PM3MAP.dll")],
        check=True,
    )
    # COFF lld decorates x86 forwarders in some Zig versions. PE forwarders
    # are DLL.procedure strings, so only remove the linker-added prefix.
    proxy = destination / "PM3MAP.dll"
    binary = bytearray(proxy.read_bytes())
    for entry in pefile.PE(data=binary).DIRECTORY_ENTRY_EXPORT.symbols:
        if entry.forwarder and entry.forwarder.startswith(b"_USER32."):
            offset = entry.forwarder_offset
            binary[offset : offset + len(entry.forwarder) + 1] = entry.forwarder[1:] + b"\x00\x00"
    supported_exports = {entry.name.decode("ascii"): entry.forwarder for entry in
                         pefile.PE(data=binary).DIRECTORY_ENTRY_EXPORT.symbols if entry.name}
    for name in exports:
        expected = None if name in replacements else ("USER32." + name).encode("ascii")
        if name not in supported_exports or supported_exports[name] != expected:
            raise ValueError(f"Invalid USER32 export: {name}")
    proxy.write_bytes(binary)
    if generation == 3:
        for name in ("ddraw.dll", "DDrawCompat.ini", "PMMIDI.DLL"):
            shutil.copy2(source / name, destination / name)
    elif generation == 2:
        shutil.copy2(proxy, destination / "dll" / proxy.name)
    for name, data in images.items():
        (destination / name).write_bytes(data)
    if generation == 1:
        shutil.copy2(proxy, game / proxy.name)
        shutil.copy2(destination / "PMWin-large.exe", game / "PMWin-large.exe")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", type=pathlib.Path)
    parser.add_argument("zig", type=pathlib.Path)
    parser.add_argument("--generation", type=int, choices=(1, 2, 3), default=3)
    parser.add_argument("--gameplay-experiment", action="store_true")
    args = parser.parse_args()
    try:
        prepare(args.game.resolve(), args.zig.resolve(), args.generation, args.gameplay_experiment)
    except (OSError, ValueError, subprocess.CalledProcessError) as error:
        sys.exit(str(error))
