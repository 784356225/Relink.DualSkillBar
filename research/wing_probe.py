"""Offline Sandalphon 2.1.1 experiment. Reads an extracted file, never installs anything."""
import argparse
import hashlib
import json
from pathlib import Path
from zipfile import ZIP_DEFLATED, ZipFile

import msgpack


SOURCE_SHA256 = '061a3aa7dc3302953082f8ccfa1b93aae1a443ff3933cba8e4ce4835bc23acba'
MOD_ID = 'gbfrelink.dualskillbar.wingprobe'
RESOURCE = 'GBFR/data/system/player/data/pl2100/pl2100_action.msg'


def decode(data):
    # The root is a map with 66 copies of the key ActionInfo, not a dictionary.
    rows = msgpack.unpackb(data, raw=False, object_pairs_hook=list)
    if len(rows) != 66 or any(key != 'ActionInfo' for key, _ in rows):
        raise ValueError('Unexpected action table')
    return rows


def probe(data):
    if hashlib.sha256(data).hexdigest() != SOURCE_SHA256:
        raise ValueError('Expected the original Steam 2.1.1 PL2100 action file')
    expected = decode(data)
    target = 'AB_PL2100_13'
    (row,) = [pairs for _, pairs in expected if ('abilityTag_', target) in pairs]
    if ('id_', '3100') not in row:
        raise ValueError('Wing action missing')
    field = 'abilityChargeTime_'
    row[row.index((field, '25'))] = (field, '55')

    # Preserve the original integer/map encodings and all repeated keys byte for byte.
    tag = msgpack.packb(target)
    old = msgpack.packb(field) + msgpack.packb('25')
    pos = data.index(old, data.index(tag) + len(tag)) + len(old) - 2
    patched = data[:pos] + b'5' + data[pos + 1:]
    if decode(patched) != expected:
        raise ValueError('Unexpected difference in decoded table')
    return patched


def build(source, output):
    data = probe(source.read_bytes())
    config = {
        'ModId': MOD_ID,
        'ModName': 'Sandalphon - Wing cooldown probe (offline test only)',
        'ModVersion': '0.1.0', 'ModAuthor': '784356225',
        'ModDescription': 'Only changes action 3100 base cooldown from 25 to 55. Not an extra skill bar.',
        'ModDll': '', 'IsUniversalMod': False,
        'SupportedAppId': ['granblue_fantasy_relink.exe'],
        'ModDependencies': ['reloaded.universal.redirector', 'gbfrelink.utility.manager'],
        'OptionalDependencies': [],
    }
    with ZipFile(output, 'x', compression=ZIP_DEFLATED) as archive:
        archive.writestr(f'{MOD_ID}/ModConfig.json', json.dumps(config, indent=2))
        archive.writestr(f'{MOD_ID}/{RESOURCE}', data)
    print(f'{output}: AB_PL2100_13 / action 3100 / 25 -> 55; not installed')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('source', type=Path, help='original pl2100_action.msg')
    parser.add_argument('output', type=Path, help='new personal test ZIP (must not exist)')
    args = parser.parse_args()
    build(args.source, args.output)
