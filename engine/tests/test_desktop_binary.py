from pathlib import Path
import sys
import unittest
sys.path.insert(0,str(Path(__file__).resolve().parents[1]/'desktop'))
from native_resources import verify, pe_resources


class DesktopBinaryTests(unittest.TestCase):
    def test_shipped_exe_contains_exact_administrator_manifest(self):
        root=Path(__file__).resolve().parents[2]
        self.assertEqual(verify(root/'AppBridge.exe'),(root/'engine/desktop/app.manifest').read_bytes())

    def test_native_file_version_matches_engine(self):
        from core import VERSION
        root=Path(__file__).resolve().parents[2]
        versions=[v for k,v in pe_resources(root/'AppBridge.exe').items() if k[:2]==(16,1)]
        self.assertEqual(len(versions),1)
        self.assertIn((VERSION+'.0').encode('utf-16-le'),versions[0])


if __name__=='__main__':unittest.main()
