"""Record four-slot observations from GBFR BuffTimerIndicator. No game writes."""
import argparse
import csv
from datetime import datetime
import json
import math
import os
from pathlib import Path
import struct
import subprocess
import sys
import tempfile
import time
from typing import NamedTuple

# Steam 2.1.1, Sandalphon only. A slot tag alone cannot identify its action.
TAGS = {h: n for n, h in enumerate((0x542F400F, 0xDA860BD8, 0x34222EA5, 0xEB81F079,
                                    0x31E089B9, 0x0B1BB3FB, 0x1031DBD0, 0xA7C5A324), 1)}
SLOT_BASE = 0x3358
SLOT = struct.Struct('<I24xf24xI20x')  # action, remaining seconds, tag
WING_TAGS = (2, 5, 1, 8)
WING_ACTIONS = (3100, 3400, 3000, 3700)


class Frame(NamedTuple):
    equipped: tuple
    tags: tuple
    actions: tuple
    cds: tuple

    @property
    def form(self):
        return 'wing' if self.actions == WING_ACTIONS else 'base'


def decode(skills, slots):
    """Keep equipped skills separate from the active actions and their timers."""
    if not isinstance(skills, list) or len(skills) != 4 or not slots or len(slots) != SLOT.size * 4:
        return None
    if any(not isinstance(item, dict) or item.get('slot') != i for i, item in enumerate(skills)):
        return None
    equipped = tuple(TAGS.get(item.get('ability_hash')) for item in skills)
    if None in equipped or len(set(equipped)) != 4:
        return None
    actions, cds, hashes = zip(*SLOT.iter_unpack(slots))
    tags = tuple(TAGS.get(h) for h in hashes)
    if not all(math.isfinite(v) and 0 <= v <= 600 for v in cds):
        return None
    # Reject partial transitions, unknown presets and mismatched actions.
    if actions == WING_ACTIONS:
        if tags != WING_TAGS:
            return None
    elif tags != equipped or actions != tuple(1900 + n * 100 for n in equipped):
        return None
    return Frame(equipped, tags, actions, tuple(round(v, 3) for v in cds))


def changes(before, after):
    """Report differences, never interpret a zero reading as proof of a reset."""
    if not after:
        return 'gap'
    if not before:
        return 'start'
    if before[:3] != after[:3]:
        return 'layout'
    if any(b - a > 0.5 for a, b in zip(before.cds, after.cds)):
        return 'rise'
    if any(a > 0.05 >= b for a, b in zip(before.cds, after.cds)):
        return 'zero'
    return 'sample'


def publish(path, pid, frame):
    # Only known PL2100 layouts go to the preview. Do not publish timers or process internals.
    data = None
    if frame:
        data = {'Pid': pid, 'UtcMs': time.time_ns() // 1000000, 'Skills': frame.equipped, 'Form': frame.form}
    temp = path.with_suffix('.tmp')
    temp.write_text(json.dumps(data), encoding='utf-8')
    temp.replace(path)


class Recorder:
    def __init__(self, file, snapshot):
        self.writer = csv.writer(file)
        self.writer.writerow(['elapsed_s', 'event', 'form', 'equipped', 'active_tags', 'actions', 'cd1', 'cd2', 'cd3', 'cd4'])
        self.snapshot = snapshot
        self.start = time.monotonic()
        self.last_write = self.last_publish = self.last_frame = -1
        self.previous = None
        self.last_pid = None
        self.count = 0

    def accept(self, pid, frame):
        now = time.monotonic() - self.start
        if frame and self.previous and (pid != self.last_pid or now - self.last_frame > 1):
            self.accept(self.last_pid, None)
        self.last_frame, self.last_pid = now, pid
        event = changes(self.previous, frame)
        if self.snapshot and (event in ('start', 'layout') or (not frame and self.previous)
                              or (frame and now - self.last_publish >= 0.5)):
            publish(self.snapshot, pid, frame)
            self.last_publish = now
        if frame:
            if event != 'sample' or (frame != self.previous and now - self.last_write >= 0.1):
                columns = [' '.join(map(str, group)) for group in frame[:3]]
                self.writer.writerow([round(now, 3), event, frame.form, *columns, *frame.cds])
                self.count += 1
                self.last_write = now
                if event != 'sample':
                    print(f'{now:7.2f}s {event:7} {frame.form} {frame.actions}  CD {frame.cds}', flush=True)
        elif self.previous:
            self.writer.writerow([round(now, 3), event, *([''] * 8)])
            print('数据中断，不跨断点推断冷却。', flush=True)
        self.previous = frame


def run(reader, recorder, seconds, scratch):
    # Do not apply the Steam 2.1.1 layout to other game versions or a new process.
    check = "Get-Process granblue_fantasy_relink -ErrorAction SilentlyContinue | ForEach-Object { $_.Id; $_.MainModule.FileVersionInfo.FileVersion }"
    target = subprocess.run(['powershell.exe', '-NoProfile', '-NonInteractive', '-Command', check],
                            stdout=subprocess.PIPE, text=True, creationflags=subprocess.CREATE_NO_WINDOW,
                            timeout=10).stdout.splitlines()
    if len(target) != 2 or target[1] != '2.1.1':
        raise RuntimeError('需要且仅支持一个运行中的 Steam 2.1.1 游戏进程。')
    pid = int(target[0])
    os.environ['QT_QPA_PLATFORM'] = 'offscreen'
    sys.path.insert(0, str(reader / 'src'))
    from PySide6.QtWidgets import QApplication
    from PySide6.QtCore import QTimer
    import gbfr_overlay_qt_v6 as upstream
    # Relink Steam 2.1.1, not the upstream 2.0.6 layout. These are settings of
    # the local read-only overlay instance; no files or game state are patched.
    upstream.ABILITY_HASH_OFFSET = 0x1AEB4
    upstream.CHARID_HASH_OFFSET = 0x1AED0
    upstream.SKILL_SLOT_OFFSETS = [SLOT_BASE + i * SLOT.size + 28 for i in range(4)]
    upstream.SETTINGS_FILE = str(scratch / 'settings.json')
    upstream.PTR_CACHE_FILE = str(scratch / 'cache.txt')
    settings = dict(auto_check_update=False, debug_data_enabled=False, enable_sync_exe_list=False,
                    global_hotkey_show_enabled=False, global_hotkey_lock_enabled=False,
                    global_hotkey_settings_enabled=False, scan_ms=50)
    Path(upstream.SETTINGS_FILE).write_text(json.dumps(settings), encoding='utf-8')
    app = QApplication([])
    app.setQuitOnLastWindowClosed(False)
    controller = upstream.GBFROverlayQt()
    controller._update_startup_timer.stop()
    controller._update_periodic_timer.stop()
    if controller.settings.get('debug_data_enabled') or controller._hotkey_registered:
        raise RuntimeError('Unexpected reader settings')
    seen = status = None
    errors = []

    def observe():
        nonlocal seen, status
        try:
            batch = controller.skill_cd_data
            frame = None
            if (controller.status == 'ok' and controller.pid == pid and batch is not seen
                    and controller.pl_id == 'PL2100' and controller.char_type == 0x21
                    and controller._prev_actor and not controller.settings.get('debug_data_enabled')):
                actor = controller._prev_actor
                slots = upstream.rpm(controller.handle, actor + SLOT_BASE, SLOT.size * 4)
                if upstream.read_u64(controller.handle, controller.pptr + upstream.CHAR_PTR_OFF) == actor:
                    frame = decode(batch, slots)
            seen = batch
            info = controller.status if controller.status != 'ok' else ('tracking' if frame else 'unrecognized')
            if info != status:
                print('读取状态:', info, flush=True)
                status = info
            recorder.accept(controller.pid, frame)
        except Exception as exc:
            errors.append(exc)
            app.quit()

    controller.timer.timeout.connect(observe)
    QTimer.singleShot(seconds * 1000, app.quit)
    try:
        app.exec()
    finally:
        controller.close_handle()
        if recorder.snapshot:
            publish(recorder.snapshot, 0, None)
    if errors:
        raise errors[0]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--reader', type=Path, required=True, help='BuffTimerIndicator source folder')
    parser.add_argument('--seconds', type=int, default=300)
    parser.add_argument('--out', type=Path, default=Path('dist/observations'))
    parser.add_argument('--sync-preview', action='store_true')
    args = parser.parse_args()
    if not 1 <= args.seconds <= 3600:
        parser.error('seconds must be between 1 and 3600')
    args.out.mkdir(parents=True, exist_ok=True)
    output = args.out / datetime.now().strftime('slots-%Y%m%d-%H%M%S-%f.csv')
    snapshot = None
    if args.sync_preview:
        snapshot = Path(os.environ['LOCALAPPDATA']) / 'Relink.DualSkillBar' / 'observed.json'
        snapshot.parent.mkdir(parents=True, exist_ok=True)
    print(f'只读观测 {args.seconds} 秒，仅离线训练使用。输出：{output.resolve()}', flush=True)
    with tempfile.TemporaryDirectory() as scratch, output.open('x', encoding='utf-8', newline='', buffering=1) as file:
        recorder = Recorder(file, snapshot)
        run(args.reader.resolve(), recorder, args.seconds, Path(scratch))
    print('已记录行数:', recorder.count, flush=True)


if __name__ == '__main__':
    main()
