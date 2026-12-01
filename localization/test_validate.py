import contextlib
import importlib.util
import io
from pathlib import Path
import sys
import tempfile
import unittest
from unittest.mock import patch

spec = importlib.util.spec_from_file_location('validate', Path(__file__).with_name('validate.py'))
validate = importlib.util.module_from_spec(spec)
spec.loader.exec_module(validate)


class CatalogTest(unittest.TestCase):
    def test_protected_content_and_duplicates(self):
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder)
            english = root/'InitData/Translations/English'
            chinese = root/'InitData/Translations/ChineseSimplified'
            english.mkdir(parents=True)
            chinese.mkdir()
            (root/'InitData/Grimm/Characters/Sebastian').mkdir(parents=True)
            (english/'Probe.eng.mtf').write_text('"Use Print(x), Sebastian, $3" => "Use Print(x), Sebastian, $3"\n')
            target = chinese/'Probe.zh-Hans.mtf'
            good = '"Use Print(x), Sebastian, $3" => "请使用 Print(x)，Sebastian，$3"\n'
            target.write_text(good)
            with patch.object(sys, 'argv', ['validate', str(root), '--require-complete']), contextlib.redirect_stdout(io.StringIO()):
                self.assertEqual(validate.main(), 0)
                target.write_text(good.replace('请使用 Print(x)，Sebastian，$3', '请使用 Print(y)，塞巴斯蒂安'))
                self.assertEqual(validate.main(), 1)
                target.write_text(good+good.replace('请使用', '应使用'))
                self.assertEqual(validate.main(), 1)
                target.unlink()
                self.assertEqual(validate.main(), 1)


if __name__ == '__main__':
    unittest.main()
