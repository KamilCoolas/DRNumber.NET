# Validation

The executable tests compare stored results with an independent BigInteger rational oracle, the test-only Rationals 2.3.0 package, and a whole-format oracle that binary-searches the binary encoding and uses Stern–Brocot bounds at each rational scale. Small-format enumeration checks the bounded-neighbor search itself.

The full gate runs optimized and BigIntegerOnly arithmetic, exact-or-fail operations, both rounding policies, conversion, wide division, exact accumulation, statistics, predicates, Generic Math, alias equality and hashing. Deterministic fuzz workers and resource probes run with process deadlines. [Commands](../CONTRIBUTING.md)

The [public contract](../tests/DRNumber.CompatibilityTests/public-contract.txt) fixes 584 reflected entries and the SHA-256 digest of a deterministic transcript of raw words, arithmetic, binary, text, JSON and error behavior. The [workload outputs](../tests/DRNumber.CompatibilityTests/workload-words.csv) independently pin 344 benchmark results. Regenerate midpoint fixtures with `python3 scripts/generate-ties.py`. Each signed midpoint is checked against an independent whole-format search. The generated grid covers both tie priorities between rational values, binary/rational and binary/binary ties, subnormals, representable division witnesses and the transition to zero. Boundary controls check finite neighbors, overflow and zero denominators.

The package consumer restores from a local feed in a fresh cache. Native AOT builds the consumer on each target host. The CI matrix covers Linux, Windows and macOS, each on x64 and ARM64. Its default gate is smoke validation. A manual heavy run enables the full audit on all six hosts. The benchmark workflow checks workload outputs and executes a dry run.
