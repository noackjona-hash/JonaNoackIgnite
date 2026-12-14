## Summary of Changes
Kurze Zusammenfassung der Änderungen, Fehlerbehebungen oder Verbesserungen.

---

## Type of Change
- [ ] Bug fix (non-breaking change which fixes an issue)
- [ ] New feature (non-breaking change which adds functionality)
- [ ] Performance improvement (Go 1.24, x86_64 AVX2 SIMD, .NET 10 WPF)
- [ ] Scientific validation / Benchmarking (`test-data/`, `FLIR` radiometry)
- [ ] Desktop UI / Clinical workflow improvement (WPF PACS Workstation, `SelectInspectorTab`)
- [ ] Documentation / Poster / 3D Relief update
- [ ] Code cleanup, CI/CD, and refactoring

---

## Testing & Validation Checklist
- [ ] Go Core: `cd core && go vet ./... && go test -count=1 ./pkg/...` passes cleanly.
- [ ] .NET 10 Desktop: `dotnet build desktop/Ignite.Desktop.csproj -c Release` and `dotnet test desktop/Ignite.Desktop.Tests/Ignite.Desktop.Tests.csproj -c Release` pass without warnings/errors.
- [ ] Python Suite: `pytest tests/test_versioning.py tests/test_utils.py tests/test_cli.py tests/test_advanced_algorithms.py -v` passes.
- [ ] Deterministic reproducibility verified on identical input radiometry (bit-identical output, no unseeded randomness).
- [ ] WPF inspector tab navigation follows `AGENTS.md` (`SelectInspectorTab(...)` instead of raw index assignments).

---

## Privacy & Compliance (DSGVO)
- [ ] DSGVO Privacy Guard verified: `0` tracked files under `BilderArzt/` or `BilderArzt_20261202/`.
- [ ] Confirmed no unhashed patient-identifiable data is persisted to disk or logs.
