import csv
import io
import json
from pathlib import Path
import struct
import tempfile
import unittest
from unittest.mock import patch

from research import observe as obs


HASHES = (0x542F400F, 0xDA860BD8, 0x34222EA5, 0xEB81F079,
          0x31E089B9, 0x0B1BB3FB, 0x1031DBD0, 0xA7C5A324)
MAIN = (6, 2, 1, 5)
NORMAL = (2500, 2100, 2000, 2400)
WING = (3100, 3400, 3000, 3700)


def skills(ids=MAIN):
    return [dict(slot=i, ability_hash=HASHES[n - 1]) for i, n in enumerate(ids)]


def slots(actions=NORMAL, tags=MAIN, cd=0):
    data = bytearray(320)
    for i, (action, tag) in enumerate(zip(actions, tags)):
        struct.pack_into('<I', data, i * 80, action)
        struct.pack_into('<f', data, i * 80 + 28, cd if i == 1 else 0)
        struct.pack_into('<I', data, i * 80 + 56, HASHES[tag - 1])
    return data


class ObserverTests(unittest.TestCase):
    def test_transformation(self):
        base = obs.decode(skills(), slots(cd=21.854))
        wing = obs.decode(skills(), slots(WING, (2, 5, 1, 8)))
        back = obs.decode(skills(), slots(cd=21.786))
        self.assertEqual(base.cds, (0, 21.854, 0, 0))
        self.assertEqual(wing.equipped, MAIN)
        self.assertEqual(wing.tags, (2, 5, 1, 8))
        self.assertEqual(wing.form, 'wing')
        self.assertEqual(obs.changes(base, wing), 'layout')
        self.assertEqual(obs.changes(wing, back), 'layout')
        self.assertEqual(obs.changes(back, obs.decode(skills(), slots())), 'zero')

    def test_identical_tags_do_not_hide_transformation(self):
        tags = (2, 5, 1, 8)
        base = obs.decode(skills(tags), slots((2100, 2400, 2000, 2700), tags))
        wing = obs.decode(skills(tags), slots(WING, tags))
        self.assertEqual(base.form, 'base')
        self.assertEqual(obs.changes(base, wing), 'layout')

    def test_reject_bad_telemetry(self):
        for ids in ((6, 2, 1), (6, 2, 2, 5), (2, 6, 1, 5)):
            self.assertIsNone(obs.decode(skills(ids), slots()))
        for data in (None, slots()[:-1], slots(WING), slots((2500, 3400, 2000, 2400))):
            self.assertIsNone(obs.decode(skills(), data))
        for bad in (float('nan'), float('inf'), -1, 1000):
            self.assertIsNone(obs.decode(skills(), slots(cd=bad)))

    def test_gap_and_publication(self):
        with tempfile.TemporaryDirectory() as root, patch.object(obs.time, 'monotonic') as clock:
            snap = Path(root) / 'observed.json'
            file = io.StringIO()
            clock.return_value = 0
            log = obs.Recorder(file, snap)
            frame = obs.decode(skills(), slots())
            log.accept(1, frame)
            log.accept(1, obs.decode(skills(), slots(WING, (2, 5, 1, 8))))
            data = json.loads(snap.read_text())
            self.assertEqual(data['Skills'], list(MAIN))
            self.assertEqual(data['Form'], 'wing')
            clock.return_value = 5
            log.accept(1, frame)
            log.accept(2, frame)
            log.accept(2, None)
            self.assertIsNone(json.loads(snap.read_text()))
            rows = list(csv.DictReader(io.StringIO(file.getvalue())))
            self.assertEqual(rows[1]['actions'], '3100 3400 3000 3700')
            self.assertEqual([r['event'] for r in rows],
                             ['start', 'layout', 'gap', 'start', 'gap', 'start', 'gap'])


if __name__ == '__main__':
    unittest.main()
