# Changelog

## 0.9.0-beta.4 — arithmetic performance

- Certify bounded rational neighbors with full integer residuals and retain the prior fallback.
- Skip approximation searches on exact-only probes and reduce large odd factors in exact sums.
- Preserve the beta.3 public surface, encoding, rounding, budgets and cancellation behavior.

### New guides and examples

[Choosing a numeric type](https://github.com/KamilCoolas/DRNumber.NET/blob/main/docs/choosing-a-number/README.md) explains when to use each width. [Practical applications](https://github.com/KamilCoolas/DRNumber.NET/blob/main/docs/use-cases/README.md) walks through the [executable examples](https://github.com/KamilCoolas/DRNumber.NET/blob/main/samples/Applications/README.md), including two independently checked 64-term sums. [Performance, accuracy and memory](https://github.com/KamilCoolas/DRNumber.NET/blob/main/docs/benchmarks/beta4/README.md) includes the division review and cases where other types win.

## 0.9.0-beta.3 — reliability and resource control

- Add bounded invariant UTF-16 and UTF-8 parsing for both widths and rounding policies with explicit outcomes.
- Add controlled exact accumulators and paired moments with inclusive structural budgets, atomic element updates and accepted-prefix batches.
- Add cooperative cancellation to controlled streams, parsing, sum, dot product and paired statistics.
- Add a Resource & Reliability Lab and executable example scenarios.

## 0.9.0-beta.2 — application examples and Playground

- Add six executable application examples with independent mathematical references.
- Add direct comparisons with Rationals and PeterO.Numbers ERational for two summation profiles, including complete GMP export, raw timing samples and error data.
- Add a browser-local .NET 10 WebAssembly Playground for number and bit inspection, rounding, arithmetic, exact accumulation and benchmark exploration.
- Preserve the existing numerical formats, API, wire contract, Native AOT support and dependency-free runtime package.

## 0.9.0-beta.1 — initial public release

DRNumber64 and DRNumber128 provide binary and scaled rational storage, explicit rounding, exact reductions and paired statistics. The .NET 10 library includes Generic Math, UTF-8 text, JSON, big-endian wire formats and a Native AOT consumer example.
