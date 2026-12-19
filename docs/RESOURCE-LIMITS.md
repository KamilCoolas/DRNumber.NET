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

## Opt-in beta.3 controls

`DRNumber64.TryParseBounded` and `DRNumber128.TryParseBounded` accept
invariant decimal (including `e` notation), integer fractions and raw words,
with strict UTF-8 or UTF-16 spans. The byte limit applies before UTF-8 decoding.
The syntax uses invariant signs and a decimal point. The legacy culture-aware
and Generic Math APIs remain available. All limits are inclusive and zero is
restrictive. Null limit objects and invalid configuration are programming errors.

```csharp
var limits = new DRNumberParseLimits(128, 40, 40, 40, 100, 1024, 2_000_000);
var status = DRNumber64.TryParseBounded("1/7"u8, limits, Rounding.Binary, out var value);
```

The parser distinguishes invalid input, overflow, length/digit rejection,
structural/work rejection, cancellation and success. A rejected result is zero.
Digit limits count leading and trailing zeros, and the exponent limit applies
even to a zero coefficient. The bit estimate uses four bits per decimal digit,
including the scale, with a conservative allowance for the decimal codec.
Work is the source length plus the square of the maximum estimated input integer
bit length. It is an abstract admission metric, not a count of CPU instructions.
Raw words use their format width for the bit estimate. The estimate restricts
integer materialization before reduction and rounding; internal encoder scratch
space and number of search steps are not measured by this value. A valid input
may be refused conservatively; the parser never substitutes a result for a
budget rejection. Check the returned status before consuming the value.
Cancellation is observed during scanning (every 256 digits), before materializing
and encoding, and before returning success. UTF-8 decoding, BCL integer
operations, and a single rounding search may complete before observing cancellation.

For JSON, bound the entire message or token before decoding; existing JSON
converters continue to implement the existing serialization contracts.

## Controlled exact streams

Use `ControlledExactAccumulator` for exact sums and dot products and
`ControlledExactMoments` for paired statistics. Each has immutable
`ExactResourceLimits`, a count of accepted values, and `StateBits` for the
sum of reduced fraction bit lengths (including first x for paired moments).
The limits apply to accepted count, reduced numerator and denominator lengths,
conservative intermediate integer length for updates, and aggregate logical
state size. The empty state exists even with zero budgets. Stored operands are normalized in fixed-width parts before materializing the
reduced input fractions. Intermediate estimates are enforced before exponent
shifts, products and addition cross-multiplications; they deliberately can
reject representable or cancelling updates. Counts include zeros/products and
merged elements. An individual rejected update leaves all totals and the count
unchanged. A batch stops on the first failure and reports precisely how many
items it committed. Equal-length span validation throws on mismatched lengths.

```csharp
var limits = new ExactResourceLimits(2, 128, 128, 256, 256);
var state = new ControlledExactAccumulator(limits);
DRNumber64[] values = [DRNumber64.One, DRNumber64.FromFraction(1, 7), DRNumber64.One];
var batch = state.TryAddRange(values);
if (batch.Status == DRNumberOperationStatus.Success)
    Console.WriteLine(state.ToDRNumber64());
else
    Console.WriteLine($"{batch.Status}: accepted {batch.Processed}");
```

Controlled streams require exclusive ownership during use; independent
partitions can run concurrently and merge atomically under the destination's
limits. State snapshots contain immutable BigIntegers and can be shared.
`Clear` resets the count and releases the controlled stream's references to its
previous totals. Previously returned snapshots can keep those objects alive.
The existing unrestricted builders retain reusable limb buffers as before.

Cancellation is checked before each element and immediately before commit.
If cancellation races with the commit boundary, that element may be included in
the reported accepted prefix. Each BCL call is synchronous. `TryToDRNumber64` and `TryToDRNumber128` also report overflow and cancellation
before or after the single final encoding. Final encoding and
snapshot statistics operate on the admitted state, and their additional scratch
space is outside the update budget. Keep a separate host-level resource budget
for such calculations. The cancellable `Sum`, `DotProduct` and `Summarize`
overloads use chunks of up to 64 operands, check the token between chunks and
before/after final encoding, and throw `OperationCanceledException` without
returning a partial result. Non-cancellable tokens use the existing fast paths.
