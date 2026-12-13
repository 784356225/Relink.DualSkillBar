"""Build an offline Sandalphon action-branch experiment for Relink 2.1.1."""

import argparse
import hashlib
import json
import subprocess
import tempfile
import zipfile
from pathlib import Path

SOURCE = 'system/player/data/pl2100/pl2100_action.msg'
SHA256 = '061a3aa7dc3302953082f8ccfa1b93aae1a443ff3933cba8e4ce4835bc23acba'
MOD_ID = 'gbfrelink.dualskillbar.sandalphon'
VERSION = '0.1.0'
SKILLS = ('Breath of Life', 'No Way Out', 'Ecliptica', 'The Power of One',
          'Revontulet', 'Alone in Heaven', 'Talviyo', 'Ethereal Prison')
# input field, original action, four groups of grounded combo states.
# The non-perfect paths lack a Just window; they are only used in tap mode.
ROUTES = {
    'just': ('branchYAtk_Just_', -1, ((100,), (111,), (112,), (114,))),
    'tap': ('branchYAtk_', 200, ((100,), (101, 111), (102, 112, 122), (114,))),
}


def token(text):
    """Encode the short ASCII keys and integer strings as MessagePack fixstr."""
    data = str(text).encode('ascii')
    if len(data) > 31:
        raise ValueError('Expected a short MessagePack string')
    return bytes([0xa0 + len(data)]) + data


def records(data):
    # Maps in this exact build use map32. There are 66 *duplicate* ActionInfo
    # keys. A normal dict round trip silently drops 65 actions. Keep raw slices.
    marker = token('ActionInfo') + b'\xdf\x00\x00\x00\x58' + token('id_')
    parts = data.split(marker)
    if len(parts) != 67 or parts[0] != b'\xdf\x00\x00\x00\x42':
        raise ValueError('Unexpected action table layout')
    table = {}
    for block in parts[1:]:
        length = block[0] - 0xa0
        if length not in (3, 4) or not block[1:length+1].isdigit():
            raise ValueError('Unexpected action ID encoding')
        action = int(block[1:length+1])
        if action in table:
            raise ValueError(f'Duplicate action ID {action}')
        table[action] = marker + block
    return parts[0], table


def patch(data, extra, mode):
    if hashlib.sha256(data).hexdigest() != SHA256:
        raise ValueError('Unsupported or already edited table. Use original Steam 2.1.1 data.')
    if len(extra) != 4 or len(set(extra)) != 4 or not set(extra) <= set(range(1, 9)):
        raise ValueError('Choose four distinct skill numbers from 1 to 8')
    field, original, groups = ROUTES[mode]
    prefix, table = records(data)
    key = token(field)
    old = key + token(original)
    for group, skill in zip(groups, extra):
        target = 2000 + 100 * (skill - 1)
        expected = token('abilityTag_') + token(f'AB_PL2100_{skill:02d}')
        if expected not in table[target]:
            raise ValueError(f'Ability tag mismatch for {target}')
        for action in group:
            block = table[action]
            if block.count(key) != 1 or old not in block:
                raise ValueError(f'Unexpected branch on action {action}')
            table[action] = block.replace(old, key + token(target), 1)
    return prefix + b''.join(table.values())


def build(data, extra, mode, output):
    result = patch(data, extra, mode)
    config = {
        'ModId': MOD_ID,
        'ModName': f'Sandalphon 4+4 - {mode.upper()} (offline experiment)',
        'ModVersion': VERSION,
        'ModAuthor': '784356225',
        'ModDescription': 'Experimental ground combo branches: ' +
                          ' / '.join(SKILLS[n-1] for n in extra) + '. Offline training only.',
        'ModDll': '',
        'IsUniversalMod': False,
        'SupportedAppId': ['granblue_fantasy_relink.exe'],
        'ModDependencies': ['reloaded.universal.redirector', 'gbfrelink.utility.manager'],
        'OptionalDependencies': [],
    }
    output.parent.mkdir(parents=True, exist_ok=True)
    with zipfile.ZipFile(output, 'x', compression=zipfile.ZIP_DEFLATED) as package:
        package.writestr(f'{MOD_ID}/ModConfig.json', json.dumps(config, indent=2))
        package.writestr(f'{MOD_ID}/GBFR/data/{SOURCE}', result)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    source = parser.add_mutually_exclusive_group(required=True)
    source.add_argument('--index', type=Path, help='Path to the original data.i')
    source.add_argument('--table', type=Path, help='Already extracted original pl2100_action.msg')
    parser.add_argument('--tool', type=Path, help='GBFRDataTools.exe 2.0.0 for --index')
    parser.add_argument('--mode', choices=ROUTES, default='just')
    parser.add_argument('--extra', type=int, nargs=4, default=[1, 2, 3, 4], metavar='N')
    parser.add_argument('--out', type=Path, help='New output ZIP; never overwrites files')
    args = parser.parse_args()
    if args.index and not args.tool:
        parser.error('--index requires --tool')
    if args.table and args.tool:
        parser.error('--tool is only used with --index')
    digits = ''.join(map(str, args.extra))
    output = args.out or Path('dist') / f'Sandalphon-4plus4-{args.mode}-{digits}-{VERSION}.zip'
    try:
        if args.table:
            data = args.table.read_bytes()
        else:
            with tempfile.TemporaryDirectory(prefix='relink-4plus4-') as tmp:
                subprocess.run([str(args.tool.resolve(strict=True)), 'extract', '-i',
                                str(args.index.resolve(strict=True)), '-o', tmp, '-f', SOURCE],
                               check=True)
                path = Path(tmp) / SOURCE
                if not path.is_file():
                    parser.error('No table extracted. Close the game and check the tool and data.i.')
                data = path.read_bytes()
        build(data, args.extra, args.mode, output)
    except (OSError, ValueError, subprocess.CalledProcessError) as exc:
        parser.error(str(exc))
    print('Keep equipped:', ', '.join(SKILLS[i-1] for i in range(1, 9) if i not in args.extra))
    for step, skill in enumerate(args.extra, 1):
        print(f'{step} light attacks -> special ({args.mode}): {SKILLS[skill-1]}')
    print('Offline test only. Skill activation and cooldown behavior are unverified.')
    print(output.resolve())


if __name__ == '__main__':
    main()
