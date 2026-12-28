"""Keep Unity-produced Linux runtime libraries without opening the root artifact allowlist broadly."""
from pathlib import Path
import sys
import unittest

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from public_policy import allowed, description, PLAYER_ROOT_FILES


class LinuxPlayerRoots(unittest.TestCase):
    def test_unity_player_libraries_are_retained(self):
        for name in ['BomRenderer.x86_64', 'UnityPlayer.so', 'libdecor-0.so.0', 'libdecor-cairo.so']:
            self.assertIn(name, PLAYER_ROOT_FILES)
            self.assertTrue(allowed(name))
        self.assertEqual(description()['compiledPlayerRootFiles'], sorted(PLAYER_ROOT_FILES))

    def test_other_root_plugins_and_source_are_not_implicitly_allowed(self):
        for name in ['unapproved-extra.so', 'UnityPlayer.cpp', '../libdecor-cairo.so', 'renderer.env']:
            self.assertFalse(allowed(name))
