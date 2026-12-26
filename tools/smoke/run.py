"""무인 실기 점검(약 1~2분, 무음): 게임을 켜 hwa 에서 변환된 곡을 플레이하고, 노트가 나오는지 확인한다.
끝나면 게임을 끄고 도우미 모드를 지운다. 곡을 끝까지 치지 않으므로 점수는 남지 않는다.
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

HERE = pathlib.Path(__file__).resolve().parent
EXE, APP_ID, MOD_DLL = 'UNBEATABLE.exe', 2240620, 'UNBEATABLE custom mode.dll'


def pid():
    out = subprocess.run(['tasklist', '/FI', f'IMAGENAME eq {EXE}', '/FO', 'CSV', '/NH'], capture_output=True).stdout
    m = re.search(rb'^"[^"]+","(\d+)"', out, re.M)
    return int(m[1]) if m else None


def main():
    sys.stdout.reconfigure(encoding='utf-8')
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument('--game', type=pathlib.Path, default=pathlib.Path(r'H:\steam\steamapps\common\UNBEATABLE'))
    p.add_argument('--dll', type=pathlib.Path, help='Mods 에 넣고 시험할 모드 DLL (생략하면 지금 설치된 것)')
    p.add_argument('--timeout', type=int, default=240)
    a = p.parse_args()
    if pid():
        sys.exit('게임이 이미 실행 중입니다. 끄고 다시 실행하세요.')
    log = a.game / 'MelonLoader' / 'Latest.log'
    driver = a.game / 'Mods' / 'zz_smoke_play.dll'
    subprocess.run(['dotnet', 'build', str(HERE / 'smoke.csproj'), '-c', 'Release', '-v', 'q', '-nologo', f'-p:GameDir={a.game}'], check=True)
    game, seen, started = None, '', time.time()
    try:
        if a.dll:
            shutil.copy2(a.dll, a.game / 'Mods' / MOD_DLL)
        shutil.copy2(HERE / 'bin/Release/net472/zz_smoke_play.dll', driver)
        log.unlink(missing_ok=True)
        os.startfile(f'steam://rungameid/{APP_ID}')
        while time.time() - started < a.timeout and not re.search(r'\[smoke\] (PASS|FAIL)', seen):
            time.sleep(1)
            now = pid()
            if game and not now:
                break
            game = now or game
            seen = log.read_text(encoding='utf-8', errors='replace') if log.exists() else ''
    finally:
        if game and pid() == game:
            subprocess.run(['taskkill', '/F', '/PID', str(game)], capture_output=True)
            for _ in range(20):
                if not pid():
                    break
                time.sleep(0.5)
        driver.unlink(missing_ok=True)
    lines = [x for x in seen.splitlines() if '[smoke]' in x or 'Custom Mode v' in x or 'HwaSongLoader' in x or 'Exception' in x]
    print('\n'.join(lines[-12:]) or '모드 로그가 없습니다.')
    if '[smoke] PASS' not in seen:
        sys.exit('FAIL 스모크가 PASS 까지 가지 못했습니다.')


if __name__ == '__main__':
    main()
