## Summary

<!-- What changes and why. Link the issue. -->

## Checklist

- [ ] `python tools/generate.py` run after changing `tools/policy_catalog.py` (ADMX/ADML, C# catalog, docs and traceability regenerated)
- [ ] Every new policy is consumed by code and covered by a test (see `docs/TRACEABILITY.md`)
- [ ] `.\build\Build.ps1`, `.\tests\Invoke-ScriptTests.ps1 -Suite Scripts` and `python -m unittest discover -s tests/ADMX` pass
- [ ] PowerShell: Windows PowerShell 5.1 compatible, ASCII only, no restart commands
- [ ] Docs updated in English and Portuguese (Brazil), including the wiki when behavior changes
- [ ] No real restart was triggered on a development or production computer while testing
