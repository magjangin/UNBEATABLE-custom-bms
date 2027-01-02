"""tools/smoke/run.py 의 설정 편집 로직 단위 테스트 (게임 실행 없음)."""
import importlib.util
import pathlib
import unittest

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


if __name__ == '__main__':
    unittest.main()
