# DRNumber.NET 0.9.0-beta.3 — release review

See [GitHub Releases](https://github.com/KamilCoolas/DRNumber.NET/releases) and [NuGet versions](https://www.nuget.org/packages/DRNumber.NET) for publication status.

## Release notes

- Explicit invariant parsing budgets for UTF-16 and strict UTF-8 input, with both widths and both rounding policies. Outcomes identify malformed input, overflow, length/digit limits, structural/work rejection and cancellation.
- Controlled exact sums, products and paired moments with immutable limits, atomic element and merge commits, accepted-prefix batch accounting, clear/reuse and immutable snapshots.
- Cooperative cancellation on controlled operations and optional cancellable sum, dot product and paired statistics overloads. Existing unbounded calls retain their optimized paths.
- Fixed-width normalization on bounded exact ingress prevents allocation of rejected wide shifts and reduces transient allocations on common numerical grids.
- Four runnable example scenarios and a Resource & Reliability Lab using the existing .NET WebAssembly worker.
- No additional production package dependencies. The 8-byte and 16-byte stored formats and the beta.2 wire digest are preserved.

## API review and compatibility

The compatibility fixture increases from 584 to 688 reflected entries with an unchanged wire transcript digest `D2EB7D990A9E1F31DB8591FEA8DC86CCEE565466469432FBA48DBAF225B1533E`. The emission check requires every previous signature and the wire digest before accepting a new fixture. The additive surface includes `DRNumberOperationStatus`, `DRNumberParseLimits`, `ExactResourceLimits`, `ExactBatchResult`, `ControlledExactAccumulator`, `ControlledExactMoments`, `TryParseBounded`, cancellable reductions/statistics and controlled encoding methods. Explicit names and distinct arity avoid ambiguity with legacy calls. Resource API status semantics, conservative admission and snapshot/final-encoding boundaries are described in [resource limits](RESOURCE-LIMITS.md).

Review before 1.0: the new naming and configuration surface, count/digit inclusion, prospective JSON and culture-aware limits, work metric semantics, cancellation and possible bounded final statistics encoding. Confirm platform and supported-version policy, source/binary/wire compatibility rules, and obsoletion policy before freezing the surface.

## Artifact provenance

The beta.3 release is based on public `main` commit `7e41788e7450d6307bbfb310142a988fe9f3153b`. SDK 10.0.405, runtime 10.0.16, Linux x64; deterministic build and portable embedded sources. The final README and changelog update changed the package archive while preserving the audited DLL, PDB and symbols. Two independent directories produced identical files before NuGet repository signing.

| Artifact | SHA-256 |
| --- | --- |
| DRNumber.dll | `33545b600b315c83c3f52dc9cd461fb1a65b19c058452a69d2a477f7a72145b6` |
| DRNumber.pdb | `6ee62bfc8c8157b976b4a362d046aaff4d1efce1580310797eb7292813cb36dc` |
| DRNumber.NET.0.9.0-beta.3.nupkg | `b338349afe6f4e02caec969ded7ccdb54467cd043a2d8239215066418f38c040` |
| DRNumber.NET.0.9.0-beta.3.snupkg | `83312a2984b2594a53780e8bb7711905c6836f03cb363cc89a8e3653630b2ef8` |

Package inspection checked the manifest, MIT license, empty runtime dependency group, XML documentation, portable PDB, 37 embedded sources and normalized source paths. The package was restored into fresh local consumers and exercised by the Native AOT consumer on Linux x64.

## Local verification

- [x] Local candidate metadata and package generation.
- [x] Linux x64 smoke and Native AOT consumer, public signature and wire fixture, independent package reproduction and package inspection.
- [x] Browser-local calculations and worker recovery verified in Chromium and Firefox; WebKit requires a compatible test host. Safari needs a real Safari host.
- [x] Fresh resource timing, competitive accuracy/performance, intermediate state and capacity diagnostics, expanded geometry and offset statistics, and twenty-observation percentile panels retained. See [final local measurements](benchmarks/beta3/final/README.md).
- [x] Replayed all 71 mutation checks using normal managed failure exits, added deterministic parsing and transactional resource fuzz in both arithmetic modes, rebuilt the complete solution and revalidated the same package hashes through fresh local smoke and Native AOT. The final Chromium desktop/mobile and Firefox runs passed.
Hosted checks are recorded in [Product validation](https://github.com/KamilCoolas/DRNumber.NET/actions/workflows/ci.yml) and [Playground](https://github.com/KamilCoolas/DRNumber.NET/actions/workflows/playground.yml). The local browser results cover Chromium and Firefox. WebKit and Safari still require compatible hosts.

Structural controls protect selected operations from declared input and state growth. They are conservative admission checks, with no process-wide memory or hard real-time guarantee. Legacy JSON and unbounded arithmetic require application-level ingress and worker controls. See [security reporting](../SECURITY.md) for private vulnerability submission.
