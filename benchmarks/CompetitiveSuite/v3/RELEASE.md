# DRNumber.NET 0.9.0-beta.4

**Historical phase-two candidate · .NET 10 · C# 14**

For the release review see [the English report](../../../docs/benchmarks/beta4/README.md). Historical checksums include the earlier README and changelog.

## Release notes

Large, inexact fractions can now use a bounded search on two rational exponent grids. Every proposed bracket is checked against the complete integers before it can affect the answer. The previous exact search handles unsupported or inconclusive inputs. Exact-only probes avoid work on approximations. The exact accumulator removes large common odd factors with shifts and subtraction before returning to the existing GCD routine.

The defaults, API, 8-byte and 16-byte layouts, wire format, JSON, Generic Math, cancellation and resource limits are unchanged. No production NuGet dependency was added.

On one Linux x64 host, after additional warmup with two logical CPUs, the full 16- and 64-term changing-denominator sums using DR64 improved by 10.36× [9.97, 10.77] and 3.91× [3.69, 4.14]. DR128 improved by 1.21× [1.15, 1.28] and 1.23× [1.18, 1.28], below the 1.3× goal. The intervals are approximate paired 95% intervals over three process pairs. Both input loading and one final BestFraction rounding are included. Results depend on input structure, warmup and runtime. See the [complete comparisons](data/comparison.csv) and [Polish assessment](../RAPORT-FAZA-2.md) for early-tier runs and negative results.

## Compatibility record

- Release validation passed in optimized and BigIntegerOnly modes. The signature, layout and wire fixture contains 688 entries. Its hash is D2EB7D990A9E1F31DB8591FEA8DC86CCEE565466469432FBA48DBAF225B1533E.
- [Audit log](data/compatibility.txt) covers serialization, numerical checks, resource controls, fuzzing, fresh package consumption and the Linux x64 Native AOT executable. [Mutation checks](data/mutations.txt) killed all 79 variants. After the full audit two additional exact-probe witnesses passed the quick suite in both modes. They changed test code only.
- [Differential replay](data/replay.csv) compared 24,028,800 observations with the frozen source, including the independent oracle on 59,799 finite BestFraction cases. The final replay loaded the DLL with SHA-256 305f8b480359db66ab3da1be7d92ac354a8daf0a4f2162118a0d185472809385. The independent model also checked 30,884 small-grid queries.
- Two independent build directories produced identical DLL, PDB, nupkg and snupkg bytes. [Inspection](data/pack.txt) verified all 38 embedded source documents. [Package digests](data/packages.sha256) identify the local artifacts.

## Local checklist

- [x] Preserve phase 1, check the frozen gates, run the full solution build and verify formatting.
- [x] Compare public contracts and numeric results, audit ties and failure paths, test resource boundaries.
- [x] Reproduce package bytes, check NuGet metadata, XML, symbols, README examples, demo snippets and local consumer.
- [x] Run the Native AOT package consumer on Linux x64. Keep the existing six-platform CI configuration.
- [x] Validate both desktop and mobile layouts offline in Chromium and Firefox.
- [ ] Review the change and run the external six-platform matrix on the exact revision.
- [ ] After a separately approved merge, rebuild and verify the release revision. Review the existing beta.3-only release workflow before preparing any future tag.
- [ ] Obtain explicit authorization for each external operation. No push, pull request, merge, tag, release, publication or deployment was performed.

Run at the repository root, with the pinned SDK and Native AOT prerequisites.

```bash
set -euo pipefail
export BuildInParallel=false
dotnet build DRNumber.NET.slnx -m:1 -c Release
bash benchmarks/CompetitiveSuite/v3/quick.sh
python3 scripts/check.py audit --aot-rid linux-x64
for script in scripts/check-*-mutants.py; do python3 "$script"; done
bash scripts/check-format.sh
python3 scripts/check-panel.py
python3 scripts/check-applications.py
python3 scripts/check-links.py
feed=$(mktemp -d)
dotnet pack src/DRNumber -c Release -m:1 -o "$feed"
python3 scripts/inspect-package.py "$feed"
bash scripts/reproduce-package.sh
python3 scripts/check-readme.py "$feed"
(cd "$feed" && sha256sum *.nupkg *.snupkg > SHA256SUMS)
cat "$feed/SHA256SUMS"
```

A local feed of matching AOT runtime packs may be supplied with --runtime-feed. The fresh Applications consumer restores Rationals and PeterO.Numbers through its own package-source mapping.
