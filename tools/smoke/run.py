"""무인 실기 점검(약 1~2분, 무음): 모드의 SmokeTest 설정을 켜고 게임을 띄워, 모드가 변환된 곡을 스스로 플레이하고
[SmokeTest] PASS/FAIL 을 남길 때까지 기다린다. 끝나면 게임을 끄고 설정을 되돌린다. --dll 로 넣은 DLL 은 그대로 남는다.
점검은 모드 안(SmokeTest.cs)에 있으므로 따로 넣는 도우미 모드는 없다. v0.6.2 이하의 DLL 에는 이 기능이 없다.
곡을 끝까지 치지 않으므로 점수는 남지 않는다.
(실행 횟수·플레이 시간과 밀린 도전과제 정산은 평소에 게임을 켤 때처럼 저장된다.)

  python tools/smoke/run.py [--dll "<시험할 DLL>"] [--timeout 240]

종료 코드: 0 = PASS, 1 = FAIL·시간 초과·도중 종료. 게임이 이미 켜져 있으면 손대지 않고 끝낸다.
"""
import argparse
import os
import pathlib
import re
import shutil
import subprocess
import sys
import time

EXE, APP_ID, MOD_DLL = 'UNBEATABLE.exe', 2240620, 'UNBEATABLE custom mode.dll'
SECTION = '[UNBEATABLE_Custom_Mode]'


def pid():
    out = subprocess.run(['tasklist', '/FI', f'IMAGENAME eq {EXE}', '/FO', 'CSV', '/NH'], capture_output=True).stdout
    m = re.search(rb'^"[^"]+","(\d+)"', out, re.M)
    return int(m[1]) if m else None


def switch_on(text):
    """MelonPreferences.cfg(TOML)의 모드 절에서 SmokeTest 만 true 로 바꾼 글. 게임을 정상 종료한 적이 없으면 파일이 비어 있다."""
    lines = text.splitlines()
    if SECTION not in (x.strip() for x in lines):
        prefix = lines + ([''] if lines and lines[-1].strip() else [])
        return '\n'.join(prefix + [SECTION, 'SmokeTest = true', ''])
    start = next(i for i, x in enumerate(lines) if x.strip() == SECTION) + 1
    end = next((i for i in range(start, len(lines)) if lines[i].lstrip().startswith('[')), len(lines))
    body = [x for x in lines[start:end] if not re.match(r'\s*SmokeTest\s*=', x)]
    return '\n'.join(lines[:start] + ['SmokeTest = true'] + body + lines[end:]) + '\n'


def main():
    sys.stdout.reconfigure(encoding='utf-8')
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument('--game', type=pathlib.Path, default=pathlib.Path(r'H:\steam\steamapps\common\UNBEATABLE'))
    p.add_argument('--dll', type=pathlib.Path, help='Mods 에 넣고 시험할 모드 DLL (생략하면 지금 설치된 것)')
    p.add_argument('--timeout', type=int, default=240)
    a = p.parse_args()
    if pid():
        sys.exit('게임이 이미 실행 중입니다. 끄고 다시 실행하세요.')
    config, log = a.game / 'UserData' / 'MelonPreferences.cfg', a.game / 'MelonLoader' / 'Latest.log'
    saved = config.read_bytes() if config.exists() else None
    game, seen, started = None, '', time.time()
    try:
        config.parent.mkdir(parents=True, exist_ok=True)
        config.write_text(switch_on((saved or b'').decode('utf-8-sig')), encoding='utf-8', newline='\n')
        if a.dll:
            mods_dir = a.game / 'Mods'
            mods_dir.mkdir(parents=True, exist_ok=True)
            shutil.copy2(a.dll, mods_dir / MOD_DLL)
        log.unlink(missing_ok=True)
        os.startfile(f'steam://rungameid/{APP_ID}')
        while time.time() - started < a.timeout and not re.search(r'\[SmokeTest\] (PASS|FAIL)', seen):
            time.sleep(1)
            now = pid()
            if game and not now:
                break
            game = now or game
            if log.exists():
                try:
                    seen = log.read_text(encoding='utf-8', errors='replace')
                except OSError:
                    pass
    finally:
        if game and pid() == game:
            subprocess.run(['taskkill', '/F', '/PID', str(game)], capture_output=True)
            for _ in range(20):
                if not pid():
                    break
                time.sleep(0.5)
        if saved is None:
            config.unlink(missing_ok=True)
        else:
            config.write_bytes(saved)
    lines = [x for x in seen.splitlines() if '[SmokeTest]' in x or 'Custom Mode v' in x or 'HwaSongLoader' in x or 'Exception' in x]
    print('\n'.join(lines[-12:]) or '모드 로그가 없습니다.')
    if '[SmokeTest] PASS' not in seen:
        sys.exit('FAIL 스모크가 PASS 까지 가지 못했습니다.')


if __name__ == '__main__':
    main()
