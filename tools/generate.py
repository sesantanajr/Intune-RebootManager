#!/usr/bin/env python3
"""
Generates every artifact derived from tools/policy_catalog.py.

    python3 tools/generate.py          # write files
    python3 tools/generate.py --check  # fail (exit 1) if any generated file is out of date

Outputs: ADMX/ADML, C# catalog/settings/enums/profiles, policy reference (en-US, pt-BR) and its overview in the wiki,
traceability matrix (Markdown + CSV) and example profiles (JSON + REG).
"""
import csv
import io
import json
import os
import re
import sys
from xml.sax.saxutils import escape

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
sys.path.insert(0, os.path.join(ROOT, "tools"))
import policy_catalog as C  # noqa: E402

OUT = {}


def emit(rel, content):
    OUT[rel] = content.replace("\r\n", "\n")


def x(s):
    return escape(s, {'"': "&quot;"})


# --------------------------------------------------------------------------- value model
def values():
    """Flatten policies into registry values: (policy, element-or-None, value dict)."""
    for p in C.POLICIES:
        if p["kind"] == "bool":
            yield p, None, dict(value=p["value"], type="bool", default=p["default"], min=0, max=1)
        for e in p["elements"]:
            t = e["type"]
            if t == "boolean":
                yield p, e, dict(value=e["value"], type="bool", default=e["default"], min=0, max=1)
            elif t == "decimal":
                yield p, e, dict(value=e["value"], type="number", default=e["default"], min=e["min"], max=e["max"])
            elif t == "enum":
                vals = [i[1] for i in e["items"]]
                yield p, e, dict(value=e["value"], type="enum", default=e["default"], min=min(vals), max=max(vals))
            elif t == "text":
                yield p, e, dict(value=e["value"], type="text", default=e["default"], maxLength=e["maxLength"])


VALUES = list(values())
names = [v["value"] for _, _, v in VALUES]
assert len(names) == len(set(names)), "duplicate registry value names"
pnames = [p["name"] for p in C.POLICIES]
assert len(pnames) == len(set(pnames)), "duplicate policy names"


def reg_type(v):
    return "REG_SZ" if v["type"] == "text" else "REG_DWORD"


def default_text(v, e, lang):
    i = 0 if lang == "en" else 1
    if v["type"] == "bool":
        return ("Enabled (1)", "Habilitado (1)")[i] if v["default"] else ("Disabled (0)", "Desabilitado (0)")[i]
    if v["type"] == "enum":
        for code, val, lbl in e["items"]:
            if val == v["default"]:
                return "%s (%d)" % (lbl[i], val)
    if v["type"] == "text":
        return '"%s"' % v["default"] if v["default"] else ("empty (built-in text or image)", "vazio (texto ou imagem interna)")[i]
    unit = ""
    return "%s%s" % (v["default"], unit)


def range_text(v, e, lang):
    i = 0 if lang == "en" else 1
    if v["type"] == "bool":
        return "0-1"
    if v["type"] == "enum":
        return ", ".join("%d = %s" % (val, code) for code, val, _ in e["items"])
    if v["type"] == "text":
        return ("up to %d characters", "até %d caracteres")[i] % v["maxLength"]
    return "%d-%d" % (v["min"], v["max"])


def explain(p, lang):
    i = 0 if lang == "en" else 1
    L = {
        "en": dict(on="If you enable this policy setting:", off="If you disable this policy setting:",
                   nc="If you do not configure this policy setting:", deps="Dependencies:", imp="Operational impact:",
                   reg="Registry (HKLM\\%s):" % C.REGISTRY_KEY, sup="Supported on:", dflt="default", rng="range",
                   eon="the values below are written to the registry and applied at the next evaluation (within seconds).",
                   eoff="the product defaults below are used.", nct="the product default is used: %s.",
                   ex="Example:", none="None."),
        "pt": dict(on="Se você habilitar esta política:", off="Se você desabilitar esta política:",
                   nc="Se você não configurar esta política:", deps="Dependências:", imp="Impacto operacional:",
                   reg="Registro (HKLM\\%s):" % C.REGISTRY_KEY, sup="Com suporte em:", dflt="padrão", rng="faixa",
                   eon="os valores abaixo são gravados no registro e aplicados na próxima avaliação (em segundos).",
                   eoff="os valores padrão do produto, abaixo, são usados.", nct="o valor padrão do produto é usado: %s.",
                   ex="Exemplo:", none="Nenhuma."),
    }[lang]
    out = [p["summary"][i], ""]
    if p["kind"] == "bool":
        out += [L["on"] + " " + p["enabled"][i], "", L["off"] + " " + p["disabled"][i], "",
                L["nc"] + " " + L["nct"] % default_text(dict(type="bool", default=p["default"]), None, lang)]
    else:
        en = p["enabled"][i] if p["enabled"] else L["eon"]
        unset = p["unset"][i] if p["unset"] else L["eoff"]
        out += [L["on"] + " " + en, "", L["off"] + " " + unset, "", L["nc"] + " " + unset]
    out.append("")
    out.append(L["reg"])
    for pp, e, v in VALUES:
        if pp is not p:
            continue
        out.append("- %s (%s): %s %s; %s %s." % (v["value"], reg_type(v), L["dflt"], default_text(v, e, lang), L["rng"], range_text(v, e, lang)))
        if e and e.get("fmt") and e["fmt"][i]:
            out.append("  " + e["fmt"][i])
    ex = example(p)
    out += ["", L["ex"] + " " + ex]
    out += ["", L["deps"] + " " + (p["deps"][i] or L["none"])]
    if p["impact"][i]:
        out += ["", L["imp"] + " " + p["impact"][i]]
    out += ["", L["sup"] + " " + C.SUPPORTED[p["since"]][i]]
    return "\n".join(out)


SAMPLE_SHA256 = "9f86d081884c7d659a2feaa0c55ad015a3bf4f1b2b0b822cd15d6c15b0f00a08"


def example(p):
    parts = []
    for pp, e, v in VALUES:
        if pp is not p:
            continue
        if v["type"] == "bool":
            parts.append("%s=%d" % (v["value"], 1 - v["default"] if p["kind"] == "bool" else v["default"]))
        elif v["type"] == "text":
            sample = v["default"] or {
                "CompanyName": "Contoso", "DepartmentName": "IT Service Desk", "LogoPath": r"C:\ProgramData\Jornada365\RebootManager\Assets\logo.png",
                "BannerPath": r"C:\ProgramData\Jornada365\RebootManager\Assets\banner.png", "NotificationIconPath": r"C:\ProgramData\Jornada365\RebootManager\Assets\icon.ico",
                "SupportUrl": "https://support.contoso.com/restart", "SupportEmail": "servicedesk@contoso.com", "SupportPhone": "+1 555 0100",
                "AllowedBrandingHosts": "cdn.contoso.com", "CriticalProcesses": "obs64.exe,sapgui.exe", "NotificationTitle": "Restart required",
                "WindowTitle": "{CompanyName} - Restart", "InitialMessage": "Hello {UserName}, {ComputerName} has been running for {UptimeDays} days.",
                "WarningMessage": "{ComputerName} must restart by {Deadline}. Save your work and choose a time.",
                "CriticalMessage": "The restart of {ComputerName} cannot wait any longer. Time left: {RemainingTime}.",
                "FinalCountdownMessage": "{ComputerName} restarts in {Countdown}. Save your work now.",
                "FooterMessage": "Questions? {SupportPhone}", "RestartNowButtonText": "Restart now", "SnoozeButtonText": "Remind me in {NextSnooze}",
                "ScheduleButtonText": "Choose a time", "SupportButtonText": "Service desk",
                "LogoSha256": SAMPLE_SHA256, "BannerSha256": SAMPLE_SHA256, "IconSha256": SAMPLE_SHA256,
            }[v["value"]]
            parts.append('%s="%s"' % (v["value"], sample))
        else:
            parts.append("%s=%s" % (v["value"], v["default"]))
    return "; ".join(parts)


# --------------------------------------------------------------------------- ADMX
def supported_id(version):
    return "SUPPORTED_RebootManager_" + version.replace(".", "_")


def admx():
    o = ['<?xml version="1.0" encoding="utf-8"?>',
         "<!--",
         "  Intune-RebootManager.admx - generated by tools/generate.py from tools/policy_catalog.py. Do not edit by hand.",
         "  https://github.com/sesantanajr/Intune-RebootManager",
         "  Self-contained: no dependency on Windows.admx or other namespaces. Machine policies only.",
         "-->",
         '<policyDefinitions xmlns:xsd="http://www.w3.org/2001/XMLSchema" xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance" revision="%s" schemaVersion="1.0" xmlns="http://schemas.microsoft.com/GroupPolicy/2006/07/PolicyDefinitions">' % C.REVISION,
         "  <policyNamespaces>",
         '    <target prefix="%s" namespace="%s" />' % (C.PREFIX, C.NAMESPACE),
         "  </policyNamespaces>",
         '  <resources minRequiredRevision="%s" />' % C.REVISION,
         "  <supportedOn>", "    <definitions>",
         *['      <definition name="%s" displayName="$(string.%s)" />' % (supported_id(v), supported_id(v)) for v in C.SUPPORTED],
         "    </definitions>", "  </supportedOn>", "  <categories>"]
    for cid, parent, _, _ in C.CATEGORIES:
        if parent:
            o.append('    <category name="%s" displayName="$(string.%s)"><parentCategory ref="%s" /></category>' % (cid, cid, parent))
        else:
            o.append('    <category name="%s" displayName="$(string.%s)" />' % (cid, cid))
    o += ["  </categories>", "  <policies>"]
    for p in C.POLICIES:
        attrs = 'name="%s" class="Machine" displayName="$(string.%s)" explainText="$(string.%s_Help)" key="%s"' % (
            p["name"], p["name"], p["name"], C.REGISTRY_KEY)
        if p["elements"]:
            attrs += ' presentation="$(presentation.%s)"' % p["name"]
        if p["kind"] == "bool":
            attrs += ' valueName="%s"' % p["value"]
        o.append("    <policy %s>" % attrs)
        o.append('      <parentCategory ref="%s" />' % p["cat"])
        o.append('      <supportedOn ref="%s" />' % supported_id(p["since"]))
        if p["kind"] == "bool":
            o.append('      <enabledValue><decimal value="1" /></enabledValue>')
            o.append('      <disabledValue><decimal value="0" /></disabledValue>')
        if p["elements"]:
            o.append("      <elements>")
            for e in p["elements"]:
                eid = e["value"]
                if e["type"] == "decimal":
                    o.append('        <decimal id="%s" valueName="%s" required="true" minValue="%d" maxValue="%d" />' % (eid, eid, e["min"], e["max"]))
                elif e["type"] == "text":
                    o.append('        <text id="%s" valueName="%s" maxLength="%d" />' % (eid, eid, e["maxLength"]))
                elif e["type"] == "boolean":
                    o.append('        <boolean id="%s" valueName="%s"><trueValue><decimal value="1" /></trueValue><falseValue><decimal value="0" /></falseValue></boolean>' % (eid, eid))
                elif e["type"] == "enum":
                    o.append('        <enum id="%s" valueName="%s" required="true">' % (eid, eid))
                    for code, val, _ in e["items"]:
                        o.append('          <item displayName="$(string.%s_%s)"><value><decimal value="%d" /></value></item>' % (eid, code, val))
                    o.append("        </enum>")
            o.append("      </elements>")
        o.append("    </policy>")
    o += ["  </policies>", "</policyDefinitions>", ""]
    return "\n".join(o)


def adml(lang):
    i = 0 if lang == "en-US" else 1
    short = "en" if i == 0 else "pt"
    o = ['<?xml version="1.0" encoding="utf-8"?>',
         "<!-- Intune-RebootManager.adml (%s) - generated by tools/generate.py. Do not edit by hand. -->" % lang,
         '<policyDefinitionResources xmlns:xsd="http://www.w3.org/2001/XMLSchema" xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance" revision="%s" schemaVersion="1.0" xmlns="http://schemas.microsoft.com/GroupPolicy/2006/07/PolicyDefinitions">' % C.REVISION,
         "  <displayName>Intune-RebootManager</displayName>",
         "  <description>%s</description>" % x(("Reboot management policies for Intune-RebootManager.", "Políticas de gerenciamento de reinicialização do Intune-RebootManager.")[i]),
         "  <resources>", "    <stringTable>",
         *['      <string id="%s">%s</string>' % (supported_id(v), x(t[i])) for v, t in C.SUPPORTED.items()]]
    for cid, _, en, pt in C.CATEGORIES:
        o.append('      <string id="%s">%s</string>' % (cid, x((en, pt)[i])))
    for p in C.POLICIES:
        o.append('      <string id="%s">%s</string>' % (p["name"], x(p["title"][i])))
        o.append('      <string id="%s_Help">%s</string>' % (p["name"], x(explain(p, short))))
        for e in p["elements"]:
            if e["type"] == "enum":
                for code, val, lbl in e["items"]:
                    o.append('      <string id="%s_%s">%s</string>' % (e["value"], code, x(lbl[i])))
    o += ["    </stringTable>", "    <presentationTable>"]
    for p in C.POLICIES:
        if not p["elements"]:
            continue
        o.append('      <presentation id="%s">' % p["name"])
        for e in p["elements"]:
            lbl = x(e["label"][i])
            if e["type"] == "decimal":
                o.append('        <decimalTextBox refId="%s" defaultValue="%d" spinStep="1">%s</decimalTextBox>' % (e["value"], e["default"], lbl))
            elif e["type"] == "text":
                d = "<defaultValue>%s</defaultValue>" % x(e["default"]) if e["default"] else ""
                o.append('        <textBox refId="%s"><label>%s</label>%s</textBox>' % (e["value"], lbl, d))
            elif e["type"] == "boolean":
                o.append('        <checkBox refId="%s" defaultChecked="%s">%s</checkBox>' % (e["value"], "true" if e["default"] else "false", lbl))
            elif e["type"] == "enum":
                idx = [it[1] for it in e["items"]].index(e["default"])
                o.append('        <dropdownList refId="%s" defaultItem="%d" noSort="true">%s</dropdownList>' % (e["value"], idx, lbl))
        o.append("      </presentation>")
    o += ["    </presentationTable>", "  </resources>", "</policyDefinitionResources>", ""]
    return "\n".join(o)


# --------------------------------------------------------------------------- C#
def cs_str(s):
    return '"' + s.replace("\\", "\\\\").replace('"', '\\"') + '"'


def prop_type(v, e):
    if v["type"] == "bool":
        return "bool"
    if v["type"] == "number":
        return "int"
    if v["type"] == "enum":
        return v["value"]
    return "string"


def csharp():
    o = ["// <auto-generated> by tools/generate.py from tools/policy_catalog.py. Do not edit by hand. </auto-generated>",
         "#nullable enable", "namespace RebootManager.Core.Policy;", "",
         "/// <summary>Policy registry key and the definition of every value (type, default, range).</summary>",
         "public static partial class PolicyCatalog", "{",
         "    public const string RegistryKey = %s;" % cs_str(C.REGISTRY_KEY),
         "    public const string AdmxNamespace = %s;" % cs_str(C.NAMESPACE),
         "    public const int PolicyCount = %d;" % len(C.POLICIES), "",
         "    public static readonly IReadOnlyList<PolicyValueDefinition> Values = new PolicyValueDefinition[]", "    {"]
    for p, e, v in VALUES:
        kind = {"bool": "Boolean", "number": "Number", "enum": "Enum", "text": "Text"}[v["type"]]
        if v["type"] == "text":
            o.append("        new(%s, PolicyValueKind.Text, %s, %s, 0, 0, %d)," % (cs_str(v["value"]), cs_str(p["name"]), cs_str(v["default"]), v["maxLength"]))
        else:
            o.append("        new(%s, PolicyValueKind.%s, %s, %d, %d, %d, 0)," % (cs_str(v["value"]), kind, cs_str(p["name"]), v["default"], v["min"], v["max"]))
    o += ["    };", "}", ""]
    for p, e, v in VALUES:
        if v["type"] == "enum":
            o.append("public enum %s" % v["value"])
            o.append("{")
            for code, val, lbl in e["items"]:
                o.append("    /// <summary>%s</summary>" % x(lbl[0]))
                o.append("    %s = %d," % (code, val))
            o += ["}", ""]
    o += ["/// <summary>Raw policy values after type and range validation. Derived values live in PolicySettings.cs.</summary>",
          "public sealed partial record PolicySettings", "{"]
    for p, e, v in VALUES:
        t = prop_type(v, e)
        if v["type"] == "bool":
            d = "true" if v["default"] else "false"
        elif v["type"] == "number":
            d = str(v["default"])
        elif v["type"] == "enum":
            d = "(%s)%d" % (t, v["default"])
        else:
            d = cs_str(v["default"])
        o.append("    /// <summary>%s - %s (policy %s).</summary>" % (x(v["value"]), x(p["title"][0]), p["name"]))
        o.append("    public %s %s { get; init; } = %s;" % (t, v["value"], d))
    o += ["", "    /// <summary>Builds settings from validated raw values (value name -> int or string).</summary>",
          "    public static PolicySettings FromValues(IReadOnlyDictionary<string, object> raw)", "    {",
          "        var s = new PolicySettings();", "        return s with", "        {"]
    for p, e, v in VALUES:
        t = prop_type(v, e)
        n = v["value"]
        if v["type"] == "bool":
            o.append("            %s = raw.TryGetValue(%s, out var v_%s) ? (int)v_%s != 0 : s.%s," % (n, cs_str(n), n, n, n))
        elif v["type"] == "number":
            o.append("            %s = raw.TryGetValue(%s, out var v_%s) ? (int)v_%s : s.%s," % (n, cs_str(n), n, n, n))
        elif v["type"] == "enum":
            o.append("            %s = raw.TryGetValue(%s, out var v_%s) ? (%s)(int)v_%s : s.%s," % (n, cs_str(n), n, t, n, n))
        else:
            o.append("            %s = raw.TryGetValue(%s, out var v_%s) ? (string)v_%s : s.%s," % (n, cs_str(n), n, n, n))
    o += ["        };", "    }", "",
          "    /// <summary>Raw values (value name -> int or string), used for hashing and last-known-good persistence.</summary>",
          "    public IReadOnlyDictionary<string, object> ToValues() => new Dictionary<string, object>", "    {"]
    for p, e, v in VALUES:
        n = v["value"]
        if v["type"] == "bool":
            o.append("        [%s] = %s ? 1 : 0," % (cs_str(n), n))
        elif v["type"] == "enum":
            o.append("        [%s] = (int)%s," % (cs_str(n), n))
        else:
            o.append("        [%s] = %s," % (cs_str(n), n))
    o += ["    };", "}", ""]
    return "\n".join(o)


def csharp_profiles():
    o = ["// <auto-generated> by tools/generate.py from tools/policy_catalog.py. Do not edit by hand. </auto-generated>",
         "#nullable enable", "namespace RebootManager.Core.Policy;", "",
         "/// <summary>Reference profiles of the documentation (examples/Policies). Used by the simulator.</summary>",
         "public static class ReferenceProfiles", "{",
         "    public static readonly IReadOnlyDictionary<string, IReadOnlyDictionary<string, object>> All =",
         "        new Dictionary<string, IReadOnlyDictionary<string, object>>(StringComparer.OrdinalIgnoreCase)", "        {"]
    for name, prof in C.PROFILES.items():
        o.append("            [%s] = new Dictionary<string, object>" % cs_str(name))
        o.append("            {")
        for k, val in prof["values"].items():
            assert k in names, "profile %s uses unknown value %s" % (name, k)
            o.append("                [%s] = %s," % (cs_str(k), cs_str(val) if isinstance(val, str) else val))
        o.append("            },")
    o += ["        };", "}", ""]
    return "\n".join(o)


# --------------------------------------------------------------------------- docs
def find_refs(name):
    """Source files (outside generated code) that reference a PolicySettings property."""
    hits = {"code": [], "tests": []}
    pat = re.compile(r"\b%s\b" % re.escape(name))
    for base, key in (("src", "code"), ("tests", "tests")):
        for d, dirs, files in os.walk(os.path.join(ROOT, base)):
            dirs[:] = sorted(x for x in dirs if x not in ("bin", "obj"))
            files.sort()
            for f in files:
                if not f.endswith((".cs", ".xaml", ".ps1")) or f.endswith(".g.cs"):
                    continue
                path = os.path.join(d, f)
                with open(path, encoding="utf-8") as fh:
                    if pat.search(fh.read()):
                        hits[key].append(os.path.relpath(path, ROOT).replace("\\", "/"))
    return hits


def reference(lang):
    i = 0 if lang == "en-US" else 1
    t = {
        0: dict(title="Complete ADMX Policy Reference", intro="Generated from tools/policy_catalog.py. Registry key: `HKLM\\%s`. Every policy is a computer policy (class Machine)." % C.REGISTRY_KEY,
                count="Policies: **%d** in %d categories; registry values: **%d**." % (len(C.POLICIES), len(C.CATEGORIES) - 2, len(VALUES)),
                cols="| Value | Type | Default | Range |", pol="Policy"),
        1: dict(title="Referência Completa das Políticas ADMX", intro="Gerado a partir de tools/policy_catalog.py. Chave do registro: `HKLM\\%s`. Todas as políticas são de computador (class Machine)." % C.REGISTRY_KEY,
                count="Políticas: **%d** em %d categorias; valores de registro: **%d**." % (len(C.POLICIES), len(C.CATEGORIES) - 2, len(VALUES)),
                cols="| Valor | Tipo | Padrão | Faixa |", pol="Política"),
    }[i]
    short = "en" if i == 0 else "pt"
    o = ["# " + t["title"], "", "<!-- generated by tools/generate.py; do not edit -->", "", t["intro"], "", t["count"], ""]
    for cid, parent, en, pt in C.CATEGORIES[2:]:
        o.append("## " + (en, pt)[i])
        o.append("")
        for p in [q for q in C.POLICIES if q["cat"] == cid]:
            o.append("### " + p["title"][i])
            o.append("")
            o.append("`%s` - %s" % (p["name"], p["summary"][i]))
            o.append("")
            o.append(t["cols"])
            o.append("|---|---|---|---|")
            for pp, e, v in VALUES:
                if pp is p:
                    o.append("| `%s` | %s | %s | %s |" % (v["value"], reg_type(v), default_text(v, e, short).replace("|", "\\|"),
                                                        range_text(v, e, short).replace("|", "\\|")))
            o.append("")
            body = explain(p, short).split("\n")[2:]
            o.append("<details><summary>%s</summary>" % ("Details", "Detalhes")[i])
            o.append("")
            for line in body:
                o.append(line)
            o.append("")
            o.append("</details>")
            o.append("")
    return "\n".join(o)


# Wiki pages that explain the policies of a category.
EXPLAINED = {
    "Cat_General": (["Restart-Modes", "Boot-Detection-and-Fast-Startup"], ["Modos-de-Reinicializacao", "Deteccao-de-Boot-e-Fast-Startup"]),
    "Cat_Uptime": (["How-the-Restart-Cycle-Works"], ["Como-Funciona-o-Ciclo"]),
    "Cat_Enforcement": (["Restart-Modes", "Deadlines-and-Final-Countdown"], ["Modos-de-Reinicializacao", "Prazos-e-Contagem-Final"]),
    "Cat_Snooze": (["Snooze-Strategies"], ["Estrategias-de-Adiamento"]),
    "Cat_Notifications": (["Notifications"], ["Notificacoes"]),
    "Cat_Branding": (["Branding"], ["Identidade-Visual"]),
    "Cat_Messages": (["Message-Variables"], ["Variaveis-de-Mensagem"]),
    "Cat_Scheduling": (["Maintenance-Windows"], ["Janelas-de-Manutencao"]),
    "Cat_Exceptions": (["Exceptions-and-Deferrals", "Shared-and-Multi-User-Devices"], ["Excecoes", "Dispositivos-Compartilhados"]),
    "Cat_UX": (["Notifications", "Accessibility"], ["Notificacoes", "Acessibilidade"]),
    "Cat_WindowsUpdate": (["Windows-Update-Integration"], ["Integracao-com-Windows-Update"]),
    "Cat_Logging": (["Logs", "Status-and-Reporting"], ["Registros-de-Log", "Status-e-Relatorios"]),
    "Cat_Advanced": (["Notifications", "Architecture"], ["Notificacoes", "Arquitetura"]),
}

WIKI_INTRO = ("""\
# Policy Reference

<!-- generated by tools/generate.py; do not edit -->

Português (Brasil): [Referência de políticas](Referencia-de-Politicas)

Every policy at a glance: **%(policies)d policies** in %(categories)d categories, which write **%(values)d registry values** below `HKLM\\%(key)s`. The [complete reference](https://github.com/sesantanajr/Intune-RebootManager/blob/main/docs/en-US/POLICY-REFERENCE.md) adds the description, the dependencies, the effects and an example of each one. The same texts are in the help of every policy in Intune and in Group Policy.

## Good to know

* All of them are computer policies. In the editors they are below *Jornada 365 > %(product)s*.
* **Not configured means the default** of the tables below. The defaults only observe: no reminders, no restarts.
* An automatic restart needs three settings together: `ManagementMode` = 2, `MandatoryRestart` = 1 and `AuditMode` = 0 ([Restart modes](Restart-Modes)).
* Numbers are `REG_DWORD`, texts are `REG_SZ`. For numbers with names, the default is shown with its text in the editor.
* A value outside its range makes the policy invalid. The reminders then go on with the last valid policy, and the product never restarts the computer by itself until the value is corrected.
* `RebootManager.Diagnostics.exe validate-policy` checks a computer, `effective-policy` shows what applies there ([Diagnostics CLI](Diagnostics-CLI)).
* Ready-made combinations: [Reference profiles](Reference-Profiles).

## Categories

| Category | Policies | Explained in |
|---|---|---|""", """\
# Referência de políticas

<!-- generated by tools/generate.py; do not edit -->

English: [Policy Reference](Policy-Reference)

Todas as políticas em uma página: **%(policies)d políticas** em %(categories)d categorias, que gravam **%(values)d valores de registro** em `HKLM\\%(key)s`. A [referência completa](https://github.com/sesantanajr/Intune-RebootManager/blob/main/docs/pt-BR/POLICY-REFERENCE.md) traz também a descrição, as dependências, o impacto e um exemplo de cada uma. Os mesmos textos estão na ajuda de cada política no Intune e na Política de Grupo.

## Bom saber

* Todas são políticas de computador. Nos editores, ficam em *Jornada 365 > %(product)s*.
* **Não configurada significa o padrão** das tabelas abaixo. Os padrões só observam: sem lembretes e sem reinicializações.
* Uma reinicialização automática exige três configurações juntas: `ManagementMode` = 2, `MandatoryRestart` = 1 e `AuditMode` = 0 ([Modos de reinicialização](Modos-de-Reinicializacao)).
* Números são `REG_DWORD`, textos são `REG_SZ`. Nos números com nome, o padrão aparece com o texto do editor.
* Um valor fora da faixa torna a política inválida. Os lembretes então continuam com a última política válida, e o produto nunca reinicia o computador por conta própria até o valor ser corrigido.
* `RebootManager.Diagnostics.exe validate-policy` confere um computador, e `effective-policy` mostra o que vale nele ([CLI de diagnóstico](CLI-de-Diagnostico)).
* Combinações prontas: [Perfis de referência](Perfis-de-Referencia).

## Categorias

| Categoria | Políticas | Explicada em |
|---|---|---|""")


def wiki_title(page, i):
    with open(os.path.join(ROOT, "wiki", ("en-US", "pt-BR")[i], page + ".md"), encoding="utf-8") as fh:
        return re.search(r"^# (.+)$", fh.read(), re.M).group(1)


def wiki_overview(i):
    """The page of the wiki with one table for each category; i is 0 for en-US and 1 for pt-BR."""
    categories = C.CATEGORIES[2:]
    o = [WIKI_INTRO[i] % dict(policies=len(C.POLICIES), categories=len(categories), values=len(VALUES), key=C.REGISTRY_KEY, product=C.CATEGORIES[1][2 + i])]
    for category in categories:
        title = category[2 + i]
        pages = ", ".join("[%s](%s)" % (wiki_title(p, i), p) for p in EXPLAINED[category[0]][i])
        o.append("| [%s](#%s) | %d | %s |" % (title, title.lower().replace(" ", "-"), sum(p["cat"] == category[0] for p in C.POLICIES), pages))
    for category in categories:
        o += ["", "## " + category[2 + i], "", ("| Policy | Value | Default | Range |", "| Política | Valor | Padrão | Faixa |")[i], "|---|---|---|---|"]
        last = None
        for p, e, v in VALUES:
            if p["cat"] == category[0]:
                # The name only in the first row of a policy with several values.
                o.append("| %s | `%s` | %s | %s |" % ("" if p is last else p["title"][i], v["value"], default_text(v, e, ("en", "pt")[i]), range_text(v, e, ("en", "pt")[i])))
                last = p
    return "\n".join(o) + "\n"


def traceability():
    rows = []
    for p, e, v in VALUES:
        refs = find_refs(v["value"])
        rows.append(dict(Policy=p["name"], Category=p["cat"].replace("Cat_", ""),
                         AdmxElement=("policy valueName" if e is None else e["type"]),
                         AdmlStrings="%s, %s_Help" % (p["name"], p["name"]),
                         Registry="HKLM\\%s\\%s (%s)" % (C.REGISTRY_KEY, v["value"], reg_type(v)),
                         Setting="PolicySettings.%s" % v["value"], Consumer=p["consumer"],
                         Code="; ".join(sorted(set(refs["code"]))), Tests="; ".join(sorted(set(refs["tests"]))),
                         Docs="docs/en-US/POLICY-REFERENCE.md; docs/pt-BR/POLICY-REFERENCE.md"))
    buf = io.StringIO()
    w = csv.DictWriter(buf, fieldnames=list(rows[0].keys()), lineterminator="\n")
    w.writeheader()
    w.writerows(rows)
    md = ["# Traceability Matrix", "", "<!-- generated by tools/generate.py; do not edit -->", "",
          "ADMX -> ADML -> Registry -> Code -> Tests -> Documentation, one row per registry value (%d values, %d policies). "
          "The Code and Tests columns are computed by scanning `src/` and `tests/` for the property name; "
          "`tests/ADMX/test_policies.py` fails when a value has no consumer outside the generated files." % (len(rows), len(C.POLICIES)), "",
          "| Policy | Registry value | Setting | Consumer | Code | Tests |", "|---|---|---|---|---|---|"]
    for r in rows:
        md.append("| %s | `%s` | `%s` | %s | %s | %s |" % (r["Policy"], r["Registry"].split("\\")[-1], r["Setting"], r["Consumer"],
                                                    "<br>".join(r["Code"].split("; ")) or "**MISSING**",
                                                    "<br>".join(r["Tests"].split("; ")) or "-"))
    return "\n".join(md) + "\n", buf.getvalue()


def examples():
    for name, prof in C.PROFILES.items():
        doc = {"$comment": "Reference profile (NOT an Intune import file). Apply with ADMX policies, GPO, or examples/Registry/%s.reg in a lab." % name,
               "profile": name, "description": prof["desc"][0], "descricao": prof["desc"][1],
               "registryKey": "HKLM\\" + C.REGISTRY_KEY, "values": prof["values"]}
        emit("examples/Policies/%s.json" % name, json.dumps(doc, indent=2, ensure_ascii=False) + "\n")
        reg = ["Windows Registry Editor Version 5.00", "",
               "; Intune-RebootManager reference profile: %s (LAB USE ONLY - production uses ADMX/GPO)" % name,
               "; %s" % prof["desc"][0], "", "[HKEY_LOCAL_MACHINE\\%s]" % C.REGISTRY_KEY]
        for k, val in prof["values"].items():
            if isinstance(val, str):
                reg.append('"%s"="%s"' % (k, val.replace("\\", "\\\\").replace('"', '\\"')))
            else:
                reg.append('"%s"=dword:%08x' % (k, val))
        emit("examples/Registry/%s.reg" % name, "\r\n".join(reg) + "\r\n")


def main():
    emit("policies/Intune-RebootManager.admx", admx())
    emit("policies/en-US/Intune-RebootManager.adml", adml("en-US"))
    emit("policies/pt-BR/Intune-RebootManager.adml", adml("pt-BR"))
    emit("src/RebootManager.Core/Policy/PolicyCatalog.g.cs", csharp())
    emit("src/RebootManager.Core/Policy/ReferenceProfiles.g.cs", csharp_profiles())
    emit("docs/en-US/POLICY-REFERENCE.md", reference("en-US"))
    emit("docs/pt-BR/POLICY-REFERENCE.md", reference("pt-BR"))
    emit("wiki/en-US/Policy-Reference.md", wiki_overview(0))
    emit("wiki/pt-BR/Referencia-de-Politicas.md", wiki_overview(1))
    md, csvtext = traceability()
    emit("docs/TRACEABILITY.md", md)
    emit("docs/TRACEABILITY.csv", csvtext)
    examples()
    check = "--check" in sys.argv
    stale = []
    for rel, content in OUT.items():
        path = os.path.join(ROOT, rel)
        data = content.encode("utf-8")
        if rel.endswith(".reg"):
            data = content.replace("\n", "\r\n").replace("\r\r\n", "\r\n").encode("utf-16")  # regedit expects UTF-16 LE BOM
        old = open(path, "rb").read() if os.path.exists(path) else None
        if old != data:
            stale.append(rel)
            if not check:
                os.makedirs(os.path.dirname(path), exist_ok=True)
                with open(path, "wb") as fh:
                    fh.write(data)
    if check and stale:
        print("Generated files are out of date (run python3 tools/generate.py):")
        print("\n".join("  " + s for s in stale))
        return 1
    print("%s %d files (%d policies, %d registry values)%s" % ("Checked" if check else "Generated", len(OUT), len(C.POLICIES), len(VALUES),
                                                              "" if check else "; changed: %d" % len(stale)))
    return 0


if __name__ == "__main__":
    sys.exit(main())
