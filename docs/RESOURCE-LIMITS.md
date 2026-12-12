# Working memory and input bounds

Eight or sixteen bytes describe one stored numerical value. Construction
from `BigInteger`, long decimal and fraction parsing, large exponents,
exponent alignment, fallback rounding, and integral extraction can create
much larger temporary integers. Input exponents or coefficients can be
expensive before their represented value has been classified. General
formatting can expand a binary subnormal into thousands of characters.
Use `R` or the binary wire format when bounded output is required.

Exact denominators can grow with the number and input bit length of distinct
factors. Both accumulation and paired moments can promote into dynamically
allocated storage; the latter maintains several exact totals. `Clear` can
retain reusable buffers. Use an accumulator per worker or partition, and
synchronize access to a shared builder. Snapshots can be shared after
construction. Span APIs are synchronous and stop borrowing their inputs
when they return.

For untrusted data, set limits on bytes before UTF-8 decoding and JSON
processing, separately bound the coefficient digits and exponent magnitude,
and cap batch sizes and accepted operand sizes. Apply a deadline, concurrency
limit, and process memory budget to isolated workers for work that can require
arbitrary precision. A timeout on the caller's wait alone does not interrupt
a synchronous arithmetic operation. Choose limits for the workload and
consider how many distinct denominators can enter one builder. When an
oversized builder is no longer needed, let it become eligible for collection.

The reliability harness gives each child process a 120-second deadline and
a 256 MiB managed heap limit. Peak working set includes the runtime and
native memory. These are measurement controls. Applications can impose a
process limit separately using their host's facilities. The sampled probes
exercise long coefficients and exponents, expanded output, fallback and
promotion, buffer reuse and a large truncating quotient.
