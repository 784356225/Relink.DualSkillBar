"""Build both mutually exclusive editions and verify each two-file Reloaded-II archive."""
from hashlib import sha256
import json
from pathlib import Path
from subprocess import run
import sys
from zipfile import ZipFile, ZipInfo, ZIP_DEFLATED


ROOT = Path(__file__).resolve().parents[1]


def package(output):
    here = ROOT / "src"
    run(['dotnet', 'build', 'DualSkillBar.csproj', '-c', 'Release'], cwd=here, check=True)
    release = here / 'bin/Release'
    pack(release / 'net9.0', output, 'Universal', '')
    pack(release / 'AI/net9.0', output, 'AI', '-AI')


def pack(folder, output, edition, suffix):
    manifest = json.loads((folder / 'ModConfig.json').read_bytes())
    mod = 'gbfrelink.dualskillbar.universal'
    dll = f'DualSkillBar.{edition}.dll'
    if manifest['ModId'] != mod or manifest['ModDll'] != dll:
        raise ValueError('wrong plugin')
    files = {mod + '/' + name: (folder / name).read_bytes() for name in ('ModConfig.json', dll)}
    output.mkdir(exist_ok=True, parents=True)
    target = output / f"Relink-Dual-Skill-Bar-{manifest['ModVersion']}{suffix}-Preview-2.1.1.zip"
    with ZipFile(target, 'w') as archive:
        for name, data in files.items():
            archive.writestr(ZipInfo(name), data, compress_type=ZIP_DEFLATED)
    with ZipFile(target) as archive:
        if archive.testzip() or archive.namelist() != list(files) or any(archive.read(k) != v for k, v in files.items()):
            raise ValueError('package verification failed')
    print(target, sha256(target.read_bytes()).hexdigest())


if __name__ == '__main__':
    package(Path(sys.argv[1]) if len(sys.argv) == 2 else ROOT / 'dist')
