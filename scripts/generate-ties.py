#!/usr/bin/env python3
"""Generate full-width midpoint certificates using exact integer arithmetic."""
import json
from fractions import Fraction
from pathlib import Path
from random import Random


def scale(e):
    return Fraction(1 << max(0, e), 1 << max(0, -e))


def neighbors(value, limit):
    # Consecutive Stern–Brocot bounds have determinant one. Stop when
    # their mediant exceeds either field, so no admissible interior remains.
    n, d = value.as_integer_ratio()
    a, b, c, f = 0, 1, 1, 0
    while a + c <= limit and b + f <= limit:
        left, right = n * b - d * a, d * c - n * f
        if not left or not right:
            break
        if left >= right:
            k = min(left // right, (limit - a) // c if c else limit,
                    (limit - b) // f if f else limit)
            a, b = a + k * c, b + k * f
        else:
            k = min(right // left, (limit - c) // a if a else limit,
                    (limit - f) // b)
            c, f = c + k * a, f + k * b
    return ((a, b), (c, f))


def certificates(width):
    frac, bias, field, ebits = (51, 1023, 28, 6) if width == 64 else (111, 16383, 58, 10)
    sign, mode = 1 << (width - 2), 1 << (width - 1)
    limit, minimum = (1 << field) - 1, -(1 << (ebits - 1))
    rng = Random(71041 + width)
    seen = set()

    def make(low, high):
        # Each endpoint is (magnitude, canonical word, signed rational exponent).
        a, b = low, high
        if a[0] == b[0] or (a[1], b[1]) in seen:
            return None
        seen.add((a[1], b[1]))
        value = (a[0] + b[0]) / 2
        e = (value.numerator & -value.numerator).bit_length() - (value.denominator & -value.denominator).bit_length()
        n, d = (value / scale(e)).as_integer_ratio()
        if a[1] < mode and b[1] < mode:
            winner = a if a[1] % 2 == 0 else b
            kind = 'binary/binary'
        elif min(a[1], b[1]) < mode:
            winner = min((a, b), key=lambda x: x[1])
            kind = 'binary/rational'
        else:
            winner = min((a, b), key=lambda x: (x[2], x[0]))
            kind = 'exponent-priority' if a[2] != b[2] else 'magnitude-priority'
        word = winner[1]
        return dict(width=width, id=f'{width}-{len(seen)}', numerator=str(n), denominator=str(d), exponent=e,
                    left=f'{a[1]:X}', right=f'{b[1]:X}', expected=f'{word:X}',
                    negativeExpected=f'{(word | sign) if word else 0:X}', kind=kind)

    # Binary spacing is uniform throughout the subnormal interval, including
    # its upper boundary. These inputs also yield exact binary division witnesses.
    quantum = scale(1 - bias - frac)
    for k in [0, 1, 2, (1 << frac) - 1, 1 << frac, (1 << frac) + 1]:
        yield make((k * quantum, k, 0), ((k + 1) * quantum, k + 1, 0))

    while len(seen) < 322:
        top = rng.choice([minimum - field, minimum, -1, 0, 1, -minimum - 1, -minimum + field,
                          rng.randrange(minimum - field - 2, -minimum + field + 2)])
        unit = scale(top - frac)
        mantissa = (1 << frac) + rng.randrange(1 << frac)
        target = (mantissa + Fraction(73, 151)) * unit
        base = ((top + bias) << frac) + mantissa - (1 << frac)
        low, high = (mantissa * unit, base, 0), ((mantissa + 1) * unit, base + 1, 0)
        # Any candidate in this binade has exponent in this interval, since
        # both nonzero rational fields lie between one and 2^field - 1.
        for j in range(max(minimum, top - field), min(-minimum - 1, top + field + 1) + 1):
            factor = scale(j)
            for p, q in neighbors(target / factor, limit):
                if not p or not q:
                    continue
                v = Fraction(p, q) * factor
                word = mode | ((j % (1 << ebits)) << (2 * field)) | (p << field) | q
                if low[0] < v < target:
                    low = (v, word, j)
                if target < v < high[0]:
                    high = (v, word, j)
                if v == target:
                    low = high = (v, word, j)
        row = make(low, high)
        if row:
            yield row


if __name__ == '__main__':
    path = Path(__file__).resolve().parents[1] / 'tests/DRNumber.Tests/Fixtures/certified-ties.jsonl'
    with path.open('w', encoding='utf-8', newline='\n') as stream:
        for width in (64, 128):
            for row in certificates(width):
                print(json.dumps(row, separators=(',', ':')), file=stream)
