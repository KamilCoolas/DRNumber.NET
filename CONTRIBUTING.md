# Contributing

Install the .NET 10 SDK pinned in `global.json` and Python 3.11 or later. Run these commands from the repository root. Bash wrappers are available on Unix. On Windows run the Python validation entry point directly.

| Task | Command |
| --- | --- |
| Release build | `dotnet build DRNumber.NET.slnx -c Release` |
| Smoke tests and fresh package consumers | `python3 scripts/check.py smoke` |
| Full numerical and resource audit, optimized and BigIntegerOnly | `python3 scripts/check.py audit` |
| Native AOT consumer (example RID) | `python3 scripts/check.py smoke --aot-rid linux-x64` |
| Check formatting | `bash scripts/check-format.sh` |
| Build local NuGet and symbols | `dotnet pack src/DRNumber -c Release -o .artifacts/feed` |
| Inspect local package and symbols | `python3 scripts/inspect-package.py .artifacts/feed` |
| Reproduce package bytes in independent directories | `bash scripts/reproduce-package.sh` |
| Replay competitive panel on Linux x64 | `bash scripts/competitive.sh` |
| Verify benchmark tables and evidence | `python3 scripts/check-panel.py` |
| Run practical examples | `dotnet run --project samples/Applications -c Release` |
| Replay the expanded panel on Linux x64 | `bash scripts/competitive.sh --applications` |
| Verify application panel evidence | `python3 scripts/check-applications.py` |
| Build and test the Playground | [Playground commands](playground/README.md) |

For an arithmetic regression, add the smallest reproducing operands to the corresponding executable check in `tests/DRNumber.Tests`. Use exact fractions, raw words and the independent oracle where applicable. Exercise both widths and both policies. Verify exact-or-fail success and failure separately. Preserve the seed for randomized failures. Run the full audit and the relevant `scripts/check-*-mutants.py` script after editing a numerical path.

The competitive panel requires GCC with quadmath, GMP development headers, pkg-config and BenchmarkDotNet. Timed runs and numeric audits write to separate per-run directories under `.artifacts`. [Validation](docs/VALIDATION.md) · [Benchmark replay](docs/benchmarks/README.md)

Use `python3 scripts/check-readme.py .artifacts/feed` to compile the README snippets against your local package and compare their output with the examples. Run `python3 scripts/check-links.py` to validate project links.

## Release checklist

Build and review the local candidate first. Push the feature branch and open a
PR only after maintainer approval. Run the heavy CI matrix on that revision.
After an authorized merge, build and validate the exact main revision again,
then record the package and symbol hashes.

With separate deployment approval, select GitHub Actions as the Pages source,
configure a required reviewer on the `github-pages` environment, and run the
Playground workflow on main with the approved commit SHA and deployment
enabled. Verify the served site under the repository subpath. With separate
release approval, tag the validated revision and create the prerelease.
Publish the exact validated NuGet and symbol artifacts only with package
publication approval, then check indexing and restore the exact version from
a fresh public cache.
