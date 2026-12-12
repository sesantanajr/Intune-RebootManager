# Contributing

Português (Brasil): [ver abaixo](#contribuindo-pt-br).

Thank you for helping. Please open an issue before large changes.

## Development setup

* .NET SDK 10 (see `global.json`). The solution builds on Windows, and also on Linux or macOS thanks to
  `EnableWindowsTargeting` (the Windows-only projects compile but run only on Windows).
* Python 3.10+ for the policy generator and the static validation (standard library only).
* Windows PowerShell 5.1 with Pester 5.7.1 and PSScriptAnalyzer for the script tests (Windows).

```bash
dotnet build RebootManager.slnx -c Release
dotnet test tests/RebootManager.Core.Tests -c Release
python3 tools/generate.py --check
python3 -m unittest discover -s tests/ADMX -v
python3 tools/check_links.py
```

## Rules

1. **Never trigger a real restart** on a development or production computer. Use `RebootManager.Diagnostics.exe simulate`,
   the unit tests (virtual clock) or a disposable VM. The E2E tests refuse to run outside CI unless `RM_E2E_ALLOWED=1`.
2. **Policies come from the catalog.** Edit `tools/policy_catalog.py`, run `python3 tools/generate.py`, commit the generated
   files. Every registry value must be consumed by code (`docs/TRACEABILITY.md`) and should be covered by a test.
3. **PowerShell**: compatible with Windows PowerShell 5.1, ASCII only (no accents in code), runs silently as SYSTEM, no
   restart commands, no downloads, no `Invoke-Expression`.
4. **Security**: no new pipe command may accept paths, command lines or scripts. Read `SECURITY.md` before touching the
   service, the IPC or the branding code.
5. **Docs**: English first, Portuguese (Brazil) second. Update the wiki page when behavior changes.
6. Commits: one feature per commit, imperative subject (`feat(engine): ...`, `fix(ui): ...`, `docs: ...`).

## Contribuindo (pt-BR)

* Nunca dispare uma reinicialização real em computador de desenvolvimento ou produção. Use o simulador, os testes ou uma VM
  descartável.
* Políticas vêm do catálogo `tools/policy_catalog.py`; rode `python3 tools/generate.py` e faça commit dos arquivos gerados.
* PowerShell compatível com 5.1, somente ASCII, silencioso como SYSTEM, sem comandos de reinicialização.
* Documentação em inglês primeiro e português do Brasil em seguida.
