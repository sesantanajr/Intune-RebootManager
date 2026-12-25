# Contributing

Português (Brasil): [ver abaixo](#contribuindo-pt-br).

Thank you for helping. Please open an issue before large changes.

## Development setup

* Windows 10 version 1809 or later, or Windows 11, with the .NET SDK 10 (see `global.json`). The SDK only builds the programs; they
  run on the .NET Framework that is part of Windows ([why](docs/adr/0001-runtime.md)).
* Python 3.10+ for the policy generator and the checks of the ADMX and of the links (standard library only, any system).
* Windows PowerShell 5.1. `Invoke-ScriptTests.ps1` brings Pester and PSScriptAnalyzer in the tested versions.

```powershell
.\build\Build.ps1                                  # compile, unit tests, out\bin
.\build\Build-IntunePackage.ps1                    # out\package, out\intune, out\release
.\tests\Invoke-ScriptTests.ps1 -Suite Scripts       # tests of the scripts and of the package
.\tests\Invoke-ScriptTests.ps1 -Suite Analyzer      # PSScriptAnalyzer
python tools/generate.py --check
python -m unittest discover -s tests/ADMX
python tools/build_wiki.py --check
python tools/check_links.py
```

GitHub runs all of this for every push, and also installs, upgrades, repairs and removes the package on Windows Server 2022, Windows
Server 2025 and Windows 11 for ARM64.

## Rules

1. **Never trigger a real restart** on a development or production computer. Use `RebootManager.Diagnostics.exe simulate`,
   the unit tests (virtual clock) or a disposable VM. The end-to-end tests install a service and change the policy of the
   computer; they refuse to run outside GitHub Actions unless `RM_E2E_ALLOWED=1`.
2. **Policies come from the catalog.** Edit `tools/policy_catalog.py`, run `python tools/generate.py`, commit the generated
   files. Names, types and defaults of existing values never change; a new major version gets a new ADMX namespace. Every registry value must be consumed by code (`docs/TRACEABILITY.md`) and should be covered by a test.
3. **PowerShell**: Windows PowerShell 5.1, 32-bit and 64-bit, ASCII only (no accents in code), runs silently as SYSTEM, no restart
   commands, no downloads, no `Invoke-Expression`.
4. **Security**: no new pipe command may accept paths, command lines or scripts. Read `docs/en-US/SECURITY-MODEL.md` before touching the
   service, the IPC or the branding code.
5. **Docs**: English first, Portuguese (Brazil) second. Update the wiki page when behavior changes.
6. Commits: one feature per commit, imperative subject (`feat(engine): ...`, `fix(ui): ...`, `docs: ...`).

## Contribuindo (pt-BR)

* Nunca dispare uma reinicialização real em computador de desenvolvimento ou produção. Use o simulador, os testes ou uma VM
  descartável.
* Para compilar: Windows com o .NET SDK 10, `.\build\Build.ps1` e `.\build\Build-IntunePackage.ps1`. Os testes dos scripts rodam com
  `.\tests\Invoke-ScriptTests.ps1`.
* Políticas vêm do catálogo `tools/policy_catalog.py`; rode `python tools/generate.py` e faça commit dos arquivos gerados. Nomes, tipos
  e padrões de valores existentes nunca mudam.
* PowerShell compatível com o 5.1 (32 e 64 bits), somente ASCII, silencioso como SYSTEM, sem comandos de reinicialização.
* Documentação em inglês primeiro e português do Brasil em seguida.
