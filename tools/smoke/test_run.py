"""tools/smoke/run.py 의 설정 편집 로직 단위 테스트 (게임 실행 없음)."""
import importlib.util
import pathlib
import subprocess
import unittest
from unittest import mock

_RUN_PY = pathlib.Path(__file__).with_name('run.py')
_SPEC = importlib.util.spec_from_file_location('smoke_run', _RUN_PY)
smoke_run = importlib.util.module_from_spec(_SPEC)
_SPEC.loader.exec_module(smoke_run)


class SwitchOnTests(unittest.TestCase):
    def test_empty_config_creates_section(self):
        result = smoke_run.switch_on('')
        self.assertEqual(result, '[UNBEATABLE_Custom_Mode]\nSmokeTest = true\n')

    def test_missing_section_appends_with_blank_line_separator(self):
        src = '[Other]\nFlag = false'
        result = smoke_run.switch_on(src)
        self.assertEqual(result, '[Other]\nFlag = false\n\n[UNBEATABLE_Custom_Mode]\nSmokeTest = true\n')

    def test_missing_section_does_not_double_blank_line(self):
        src = '[Other]\nFlag = false\n\n'
        result = smoke_run.switch_on(src)
        self.assertEqual(result, '[Other]\nFlag = false\n\n[UNBEATABLE_Custom_Mode]\nSmokeTest = true\n')

    def test_replaces_existing_false_and_preserves_other_keys_and_sections(self):
        src = (
            '[UNBEATABLE_Custom_Mode]\r\n'
            'UnlockAll = true\r\n'
            'SmokeTest = false\r\n'
            'PruneOrphanedSongs = true\r\n'
            '[Next]\r\n'
            'SmokeTest = false\r\n'
        )
        result = smoke_run.switch_on(src)
        self.assertEqual(
            result,
            '[UNBEATABLE_Custom_Mode]\n'
            'SmokeTest = true\n'
            'UnlockAll = true\n'
            'PruneOrphanedSongs = true\n'
            '[Next]\n'
            'SmokeTest = false\n',
        )

    def test_deduplicates_multiple_smoketest_entries_in_target_section(self):
        src = '[UNBEATABLE_Custom_Mode]\nSmokeTest = false\n  SmokeTest = false\nUnlockAll = false\n'
        result = smoke_run.switch_on(src)
        self.assertEqual(result, '[UNBEATABLE_Custom_Mode]\nSmokeTest = true\nUnlockAll = false\n')


class SmokeHelperTests(unittest.TestCase):
    def test_filter_summary_lines_keeps_relevant_markers_and_applies_limit(self):
        lines = [
            'noise line 0',
            'UNBEATABLE Custom Mode v0.7.1',
            'HwaSongLoader: 1 folder(s) scanned',
            'noise line 1',
            'NullReferenceException: boom',
            '[SmokeTest] PASS - ok',
        ]
        self.assertEqual(
            smoke_run.filter_summary_lines('\n'.join(lines)),
            [
                'UNBEATABLE Custom Mode v0.7.1',
                'HwaSongLoader: 1 folder(s) scanned',
                'NullReferenceException: boom',
                '[SmokeTest] PASS - ok',
            ],
        )
        self.assertEqual(
            smoke_run.filter_summary_lines('\n'.join(lines), limit=2),
            ['NullReferenceException: boom', '[SmokeTest] PASS - ok'],
        )

    def test_verdict_regex_matches_pass_and_fail_only(self):
        self.assertIsNotNone(smoke_run.VERDICT_RE.search('[SmokeTest] PASS - ok'))
        self.assertIsNotNone(smoke_run.VERDICT_RE.search('[SmokeTest] FAIL - timeout'))
        self.assertIsNone(smoke_run.VERDICT_RE.search('[SmokeTest] starting'))

    def test_pid_parses_tasklist_csv_and_handles_subprocess_errors(self):
        fake = mock.Mock(stdout=b'"UNBEATABLE.exe","12345","Console","1","100,000 K"\r\n')
        with mock.patch.object(smoke_run.subprocess, 'run', return_value=fake):
            self.assertEqual(smoke_run.pid(), 12345)

        empty = mock.Mock(stdout=b'INFO: No tasks are running.\r\n')
        with mock.patch.object(smoke_run.subprocess, 'run', return_value=empty):
            self.assertIsNone(smoke_run.pid())

        with mock.patch.object(smoke_run.subprocess, 'run', side_effect=subprocess.TimeoutExpired('tasklist', 10)):
            self.assertIsNone(smoke_run.pid())

        with mock.patch.object(smoke_run.subprocess, 'run', side_effect=OSError('missing')):
            self.assertIsNone(smoke_run.pid())


if __name__ == '__main__':
    unittest.main()
