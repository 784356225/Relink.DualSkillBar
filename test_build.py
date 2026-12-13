"""Python's unittest; optional independent decode with a local game table."""

import json
import os
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch as mock_patch
import zipfile

import build


def sample():
    # Small synthetic blocks for testing the byte-splicer, NOT game assets.
    ids = [100, 101, 102, 111, 112, 114, 122, *range(2000, 2800, 100), *range(500, 551)]
    t = build.token
    data = bytearray(b'\xdf\x00\x00\x00\x42')
    for number in ids:
        tag = f'AB_PL2100_{(number-1900)//100:02d}' if number >= 2000 else ''
        data += t('ActionInfo') + b'\xdf\x00\x00\x00\x58' + t('id_') + t(number)
        data += t('abilityTag_') + t(tag) + t('branchYAtk_') + t(200)
        data += t('branchYAtk_Just_') + t(-1)
        for i in range(84):
            data += t(i) + t('untouched')
    return bytes(data)


class BranchTests(unittest.TestCase):
    def setUp(self):
        self.data = sample()

    def test_wrong_build(self):
        with self.assertRaisesRegex(ValueError, 'Unsupported'):
            build.patch(self.data, [1, 2, 3, 4], 'just')

    def test_reject_bad_skill_lists(self):
        with mock_patch.object(build, 'SHA256', build.hashlib.sha256(self.data).hexdigest()):
            for skills in ([1, 2, 3], [5, 6, 6, 8], [1, 2, 0, 4], [1, 2, 3, 9]):
                with self.subTest(skills=skills), self.assertRaisesRegex(ValueError, 'distinct'):
                    build.patch(self.data, skills, 'just')

    def test_just_does_not_replace_normal_or_hold(self):
        with mock_patch.object(build, 'SHA256', build.hashlib.sha256(self.data).hexdigest()):
            result = build.patch(self.data, [8, 2, 5, 3], 'just')
        before = build.records(self.data)[1]
        after = build.records(result)[1]
        targets = {100: 2700, 111: 2100, 112: 2400, 114: 2200}
        for number, block in before.items():
            if number in targets:
                block = block.replace(build.token(-1), build.token(targets[number]))
            self.assertEqual(block, after[number])

    def test_tap_and_package(self):
        with tempfile.TemporaryDirectory() as tmp:
            path = Path(tmp) / 'a.zip'
            with mock_patch.object(build, 'SHA256', build.hashlib.sha256(self.data).hexdigest()):
                build.build(self.data, [1, 2, 3, 4], 'tap', path)
                with self.assertRaises(FileExistsError):
                    build.build(self.data, [1, 2, 3, 4], 'tap', path)
            with zipfile.ZipFile(path) as z:
                self.assertIsNone(z.testzip())
                self.assertEqual(len(z.namelist()), 2)
                self.assertEqual(json.loads(z.read(build.MOD_ID + '/ModConfig.json'))['ModId'], build.MOD_ID)
                result = z.read(build.MOD_ID + '/GBFR/data/' + build.SOURCE)
        after = build.records(result)[1]
        targets = {100: 2000, 101: 2100, 111: 2100, 102: 2200, 112: 2200, 122: 2200, 114: 2300}
        for number, block in build.records(self.data)[1].items():
            if number in targets:
                block = block.replace(build.token(200), build.token(targets[number]))
            self.assertEqual(block, after[number])

    @unittest.skipUnless(os.getenv('RELINK_ACTION_TABLE'), 'optional: local game data and msgpack')
    def test_real_table(self):
        import msgpack

        def decode(raw):
            pairs = msgpack.unpackb(raw, raw=False, object_pairs_hook=list)
            self.assertEqual([k for k, _ in pairs], ['ActionInfo'] * 66)
            return {int(dict(items)['id_']): items for _, items in pairs}

        raw = Path(os.environ['RELINK_ACTION_TABLE']).read_bytes()
        original = decode(raw)
        for mode, key, targets in (
            ('just', 'branchYAtk_Just_', {100: 2000, 111: 2100, 112: 2200, 114: 2300}),
            ('tap', 'branchYAtk_', {100: 2000, 101: 2100, 111: 2100, 102: 2200,
                                     112: 2200, 122: 2200, 114: 2300}),
        ):
            actual = decode(build.patch(raw, [1, 2, 3, 4], mode))
            self.assertEqual(list(actual), list(original))
            for number, fields in original.items():
                expected = [(k, str(targets[number]) if k == key and number in targets else v)
                            for k, v in fields]
                self.assertEqual(actual[number], expected)


if __name__ == '__main__':
    unittest.main()
