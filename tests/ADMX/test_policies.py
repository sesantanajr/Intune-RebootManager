"""Static validation of the ADMX/ADML templates and of the repository rules.

Run: python3 -m unittest discover -s tests/ADMX -v   (Python 3.10+, standard library only)

This is XML and consistency validation. It does NOT prove that Intune or the Group Policy editor imports the files: that is
confirmed only by importing them (see VALIDATION.md).
"""
from __future__ import annotations

import csv
import json
import re
import subprocess
import sys
import unittest
import xml.etree.ElementTree as ET
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "tools"))
import policy_catalog as C  # noqa: E402
import generate as G  # noqa: E402

VALUE_NAMES = {v["value"] for _, _, v in G.values()}

NS = {"p": "http://schemas.microsoft.com/GroupPolicy/2006/07/PolicyDefinitions"}
ADMX = ROOT / "policies" / "Intune-RebootManager.admx"
ADMLS = {lang: ROOT / "policies" / lang / "Intune-RebootManager.adml" for lang in ("en-US", "pt-BR")}
REF = re.compile(r"\$\((string|presentation)\.([A-Za-z0-9_]+)\)")


def adml_ids(path: Path) -> tuple[set[str], set[str], ET.Element]:
    root = ET.parse(path).getroot()
    strings = {s.get("id") for s in root.iterfind(".//p:stringTable/p:string", NS)}
    presentations = {p.get("id") for p in root.iterfind(".//p:presentationTable/p:presentation", NS)}
    return strings, presentations, root


class AdmxTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls) -> None:
        cls.admx_text = ADMX.read_text(encoding="utf-8")
        cls.admx = ET.parse(ADMX).getroot()
        cls.policies = list(cls.admx.iterfind(".//p:policies/p:policy", NS))

    def test_sizes_within_intune_limit(self) -> None:
        for f in [ADMX, *ADMLS.values()]:
            self.assertLess(f.stat().st_size, 1024 * 1024, f"{f.name} must be under 1 MB for Intune import")

    def test_namespace_and_prefix(self) -> None:
        target = self.admx.find(".//p:policyNamespaces/p:target", NS)
        self.assertEqual(target.get("namespace"), C.NAMESPACE)
        self.assertEqual(target.get("prefix"), C.PREFIX)
        self.assertIsNone(self.admx.find(".//p:policyNamespaces/p:using", NS), "self-contained: no external namespaces")

    def test_policies_are_machine_and_use_vendor_key(self) -> None:
        self.assertEqual(len(self.policies), len(C.POLICIES))
        names = set()
        for p in self.policies:
            self.assertEqual(p.get("class"), "Machine", p.get("name"))
            self.assertEqual(p.get("key"), C.REGISTRY_KEY, p.get("name"))
            self.assertFalse(p.get("key").lower().startswith(("software\\microsoft", "system")), "blocked path for ADMX ingestion")
            self.assertIsNotNone(p.find("p:supportedOn", NS), p.get("name"))
            self.assertIsNotNone(p.get("explainText"), p.get("name"))
            self.assertNotIn(p.get("name"), names)
            names.add(p.get("name"))

    def test_registry_values_unique_and_complete(self) -> None:
        values = re.findall(r'valueName="([^"]+)"', self.admx_text)
        self.assertEqual(len(values), len(set(values)), "a registry value is written by two policies")
        self.assertEqual(set(values), VALUE_NAMES)

    def test_categories_resolve(self) -> None:
        cats = {c.get("name") for c in self.admx.iterfind(".//p:categories/p:category", NS)}
        for c in self.admx.iterfind(".//p:categories/p:category", NS):
            parent = c.find("p:parentCategory", NS)
            if parent is not None:
                self.assertIn(parent.get("ref"), cats)
        for p in self.policies:
            self.assertIn(p.find("p:parentCategory", NS).get("ref"), cats)

    def test_every_reference_exists_in_both_languages(self) -> None:
        refs = REF.findall(self.admx_text)
        for lang, path in ADMLS.items():
            strings, presentations, _ = adml_ids(path)
            for kind, ident in refs:
                pool = strings if kind == "string" else presentations
                self.assertIn(ident, pool, f"{lang}: missing {kind}.{ident}")

    def test_languages_have_the_same_ids(self) -> None:
        en = adml_ids(ADMLS["en-US"])
        pt = adml_ids(ADMLS["pt-BR"])
        self.assertEqual(en[0], pt[0])
        self.assertEqual(en[1], pt[1])

    def test_no_combobox_and_presentation_controls_match_elements(self) -> None:
        for lang, path in ADMLS.items():
            _, _, root = adml_ids(path)
            self.assertIsNone(root.find(".//p:comboBox", NS), f"{lang}: comboBox is not supported by Intune ADMX import")
            refs = {c.get("refId") for c in root.iter() if c.get("refId")}
            ids = {e.get("id") for e in self.admx.iterfind(".//p:elements/*", NS)}
            self.assertEqual(refs, ids, f"{lang}: presentation controls must match the ADMX elements")

    def test_ranges_are_consistent(self) -> None:
        for d in self.admx.iterfind(".//p:elements/p:decimal", NS):
            lo, hi = int(d.get("minValue", "0")), int(d.get("maxValue", "0"))
            self.assertLessEqual(lo, hi, d.get("id"))


class RepositoryTests(unittest.TestCase):
    def test_generated_files_are_up_to_date(self) -> None:
        r = subprocess.run([sys.executable, str(ROOT / "tools" / "generate.py"), "--check"], capture_output=True, text=True)
        self.assertEqual(r.returncode, 0, r.stdout + r.stderr)

    def test_every_registry_value_is_consumed_by_code(self) -> None:
        rows = list(csv.DictReader((ROOT / "docs" / "TRACEABILITY.csv").open(encoding="utf-8")))
        self.assertEqual(len(rows), len(VALUE_NAMES))
        missing = [r["Registry"] for r in rows if not r["Code"].strip()]
        self.assertEqual(missing, [], "decorative policies (no consumer in src/)")

    def test_json_files_are_valid(self) -> None:
        files = list((ROOT / "examples").rglob("*.json")) + list((ROOT / "scripts").rglob("*.json"))
        self.assertGreater(len(files), 0)
        for f in files:
            json.loads(f.read_text(encoding="utf-8"))

    def test_compliance_rules_use_supported_values(self) -> None:
        rules = json.loads((ROOT / "scripts" / "Compliance" / "RebootCompliance.json").read_text(encoding="utf-8"))["Rules"]
        discovery = (ROOT / "scripts" / "Compliance" / "Discovery-RebootCompliance.ps1").read_text(encoding="utf-8")
        for r in rules:
            self.assertIn(r["Operator"], {"IsEquals", "NotEquals", "GreaterThan", "GreaterEquals", "LessThan", "LessEquals"})
            self.assertIn(r["DataType"], {"Boolean", "Int64", "Double", "String", "DateTime", "Version"})
            self.assertIn("en_US", [s["Language"] for s in r["RemediationStrings"]])
            self.assertIn(r["SettingName"], discovery, "setting not produced by the discovery script")

    def test_powershell_files_are_ascii(self) -> None:
        for f in list((ROOT / "scripts").rglob("*.ps*1")) + list((ROOT / "build").rglob("*.ps1")):
            data = f.read_bytes()
            if data.startswith(b"\xef\xbb\xbf"):
                data = data[3:]
            self.assertTrue(all(b < 128 for b in data), f"{f.relative_to(ROOT)} contains non-ASCII characters")

    def test_no_secrets_or_intunewin_committed(self) -> None:
        tracked = subprocess.run(["git", "-C", str(ROOT), "ls-files"], capture_output=True, text=True).stdout.splitlines()
        for name in tracked:
            self.assertFalse(name.lower().endswith((".intunewin", ".pfx", ".p12", ".key", ".snk")), name)
            self.assertNotIn("intunewinapputil", name.lower(), "Microsoft tool must not be redistributed")


if __name__ == "__main__":
    unittest.main()
