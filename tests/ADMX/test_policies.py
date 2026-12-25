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
VALUES_1_0 = json.loads((Path(__file__).parent / "registry-values-1.0.json").read_text(encoding="utf-8"))


def adml_ids(path: Path) -> tuple[set[str], set[str], ET.Element]:
    root = ET.parse(path).getroot()
    strings = {s.get("id") for s in root.iterfind(".//p:stringTable/p:string", NS)}
    presentations = {p.get("id") for p in root.iterfind(".//p:presentationTable/p:presentation", NS)}
    return strings, presentations, root


def adml_texts(lang: str) -> dict[str, str]:
    root = ET.parse(ADMLS[lang]).getroot()
    return {s.get("id"): s.text or "" for s in root.iterfind(".//p:stringTable/p:string", NS)}


class AdmxTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls) -> None:
        cls.admx_text = ADMX.read_text(encoding="utf-8")
        cls.admx = ET.parse(ADMX).getroot()
        cls.policies = list(cls.admx.iterfind(".//p:policies/p:policy", NS))

    def test_sizes_within_intune_limit(self) -> None:
        for f in [ADMX, *ADMLS.values()]:
            self.assertLess(f.stat().st_size, 1024 * 1024, f"{f.name} must be under 1 MB for Intune import")

    def test_namespace_tells_the_major_version(self) -> None:
        """Intune refuses an ADMX whose namespace was already imported, so each major version has its own."""
        target = self.admx.find(".//p:policyNamespaces/p:target", NS)
        major = C.REVISION.split(".")[0]
        self.assertEqual(target.get("namespace"), f"Jornada365.Policies.RebootManager.V{major}")
        self.assertEqual(target.get("prefix"), f"j365rm{major}")
        for lang in ADMLS:  # with both versions imported, the administrator must be able to tell their settings apart
            self.assertTrue(adml_texts(lang)["Cat_RebootManager"].endswith(" " + major))
        self.assertIsNone(self.admx.find(".//p:policyNamespaces/p:using", NS), "self-contained: no external namespaces")

    def test_revision_follows_the_product_version(self) -> None:
        props = (ROOT / "Directory.Build.props").read_text(encoding="utf-8")
        version = re.search(r"<RmVersion>([0-9.]+)</RmVersion>", props).group(1)
        self.assertEqual(self.admx.get("revision"), version.rsplit(".", 1)[0])
        self.assertEqual(self.admx.find("p:resources", NS).get("minRequiredRevision"), self.admx.get("revision"))
        for path in ADMLS.values():
            self.assertEqual(ET.parse(path).getroot().get("revision"), self.admx.get("revision"))

    def test_values_of_version_1_0_keep_their_meaning(self) -> None:
        """A policy that was deployed with the ADMX of version 1.0 must do the same with every 1.x and 2.x application."""
        now = {v["value"]: (p, e, v) for p, e, v in G.values()}
        for name, was in VALUES_1_0.items():
            with self.subTest(name):
                self.assertIn(name, now, "value removed")
                p, e, v = now[name]
                self.assertEqual((p["name"], v["type"], v["default"]), (was["policy"], was["type"], was["default"]))
                if was["type"] == "number":
                    self.assertTrue(v["min"] <= was["min"] and v["max"] >= was["max"], "range is narrower")
                elif was["type"] == "text":
                    self.assertGreaterEqual(v["maxLength"], was["maxLength"])
                elif was["type"] == "enum":
                    items = {code: value for code, value, _ in e["items"]}
                    self.assertEqual({c: items.get(c) for c in was["items"]}, was["items"])

    def test_supported_on_tells_the_first_version_with_the_policy(self) -> None:
        old = {v["policy"] for v in VALUES_1_0.values()}
        for p in self.policies:
            expected = "SUPPORTED_RebootManager_1_0" if p.get("name") in old else "SUPPORTED_RebootManager_2_0"
            self.assertEqual(p.find("p:supportedOn", NS).get("ref"), expected, p.get("name"))
        for lang in ADMLS:
            texts = adml_texts(lang)
            self.assertIn("1.0", texts["SUPPORTED_RebootManager_1_0"])
            self.assertIn("2.0", texts["SUPPORTED_RebootManager_2_0"])
            for ident in ("SUPPORTED_RebootManager_1_0", "SUPPORTED_RebootManager_2_0"):
                self.assertNotRegex(texts[ident], r"(?i)test(ed|ado)", "what was tested is in VALIDATION.md, not in a policy")

    def test_help_text_is_well_formed(self) -> None:
        for lang in ADMLS:
            for ident, text in adml_texts(lang).items():
                with self.subTest(f"{lang} {ident}"):
                    self.assertTrue(text.strip(), "empty text")
                    self.assertNotRegex(text, r"\.\s*\(.*\)\.", "sentence ends before its parenthesis")
                    self.assertNotRegex(text, r"\S {2,}\S|\.\.(?!\\)|\s[.;,](?!\w)", "stray space or punctuation")

    def test_help_text_names_policies_by_their_title(self) -> None:
        """"Configure Deadline Precedence" in a help text must be the title of a policy the administrator can find."""
        for lang, start in (("en-US", r"\bConfigure (?=[A-Z])"), ("pt-BR", r"\bConfigurar (?=(?:o |a |os |as )?[A-Z])")):
            texts = adml_texts(lang)
            titles = [texts[p.get("name")] for p in self.policies]
            for ident, text in texts.items():
                for m in re.finditer(start, text):
                    self.assertTrue(any(text.startswith(t, m.start()) for t in titles), f"{lang} {ident}: {text[m.start():m.start() + 60]!r}")

    def test_help_text_does_not_offer_active_hours_as_a_default(self) -> None:
        """Active hours exist only when the policy is enabled; 8 and 17 are what the editor proposes."""
        self.assertIn("If you do not configure this policy setting: no active hours apply.", adml_texts("en-US")["ActiveHours_Help"])
        self.assertIn("Se você não configurar esta política: nenhum horário ativo é aplicado.", adml_texts("pt-BR")["ActiveHours_Help"])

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

    def test_wiki_lists_every_policy_in_both_languages(self) -> None:
        for i, page in enumerate(("wiki/en-US/Policy-Reference.md", "wiki/pt-BR/Referencia-de-Politicas.md")):
            text = (ROOT / page).read_text(encoding="utf-8")
            missing = [p["title"][i] for p in C.POLICIES if "| %s |" % p["title"][i] not in text] + [v for v in VALUE_NAMES if "| `%s` |" % v not in text]
            self.assertEqual(missing, [], page)
            for number in (len(C.POLICIES), len(VALUE_NAMES)):
                self.assertIn("**%d" % number, text, page)

    def test_every_registry_value_is_consumed_by_code(self) -> None:
        rows = list(csv.DictReader((ROOT / "docs" / "TRACEABILITY.csv").open(encoding="utf-8")))
        self.assertEqual(len(rows), len(VALUE_NAMES))
        missing = [r["Registry"] for r in rows if not r["Code"].strip()]
        self.assertEqual(missing, [], "decorative policies (no consumer in src/)")

    def test_consumers_in_the_catalog_exist(self) -> None:
        sources = "\n".join(f.read_text(encoding="utf-8") for f in (ROOT / "src").rglob("*.cs") if not {"bin", "obj"} & set(f.parts))
        for p in C.POLICIES:
            for name in re.sub(r"\(.*?\)", "", p["consumer"].split("->")[1]).split(","):
                self.assertRegex(sources, r"\b(class|record|struct) %s\b" % re.escape(name.strip().split(".")[0]), p["name"])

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
