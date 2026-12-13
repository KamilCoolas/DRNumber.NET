#include <gmp.h>
#include <quadmath.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

_Static_assert(sizeof(__float128) == 16 && __FLT128_MANT_DIG__ == 113, "IEEE binary128 required");
_Static_assert(sizeof(long) == 8, "LP64 required");

typedef struct { int64_t n, d, shift; } operand;
typedef struct { uint64_t low, high; } word;
typedef struct { uint64_t gross, live, peak; } memory;
enum { ADD, MUL, DIV, INVOICE, SUM, DOT, COVARIANCE, VARIANCE };
typedef struct {
    int op, length, quad;
    void *x, *y;
    mpq_t qresult, a, b, c, e, f;
    __float128 result;
} state;

static _Thread_local int measuring;
static _Thread_local memory counters;
static _Thread_local int64_t delta;

static void change(size_t old, size_t size) {
    if (!measuring) return;
    counters.gross += size;
    delta += (int64_t)size - (int64_t)old;
    if (delta > (int64_t)counters.peak) counters.peak = delta;
}
static void *allocate(size_t size) { change(0, size); void *p = malloc(size); if (!p) abort(); return p; }
static void *resize(void *p, size_t old, size_t size) {
    change(old, size);
    void *q = realloc(p, size);
    if (!q) abort();
    return q;
}
static void release(void *p, size_t size) { change(size, 0); free(p); }

void drn_native_init(void) { mp_set_memory_functions(allocate, resize, release); }
void drn_measure_start(void) { counters = (memory){0}; delta = 0; measuring = 1; }
void drn_measure_stop(memory *result) {
    measuring = 0;
    counters.live = delta > 0 ? (uint64_t)delta : 0;
    *result = counters;
}

static void load_q(mpq_t q, operand in) {
    mpq_set_si(q, in.n, in.d);
    mpq_canonicalize(q);
    if (in.shift < 0) mpq_div_2exp(q, q, -in.shift);
    else if (in.shift > 0) mpq_mul_2exp(q, q, in.shift);
}
static __float128 load_quad(operand in) {
    return scalbnq((__float128)in.n / (__float128)in.d, (int)in.shift);
}

void *drn_prepare(const operand *x, const operand *y, int n, int op, int quad) {
    state *s = allocate(sizeof(*s));
    s->op = op; s->length = n; s->quad = quad;
    size_t width = quad ? sizeof(__float128) : sizeof(mpq_t);
    s->x = allocate(n * width); s->y = y ? allocate(n * width) : NULL;
    if (quad) {
        for (int i = 0; i < n; i++) {
            ((__float128 *)s->x)[i] = load_quad(x[i]);
            if (y) ((__float128 *)s->y)[i] = load_quad(y[i]);
        }
    } else {
        mpq_inits(s->qresult, s->a, s->b, s->c, s->e, s->f, NULL);
        for (int i = 0; i < n; i++) {
            mpq_init(((mpq_t *)s->x)[i]);
            load_q(((mpq_t *)s->x)[i], x[i]);
            if (y) {
                mpq_init(((mpq_t *)s->y)[i]);
                load_q(((mpq_t *)s->y)[i], y[i]);
            }
        }
    }
    return s;
}

void drn_release(void *context) {
    state *s = context;
    size_t width = s->quad ? sizeof(__float128) : sizeof(mpq_t);
    if (!s->quad) {
        for (int i = 0; i < s->length; i++) {
            mpq_clear(((mpq_t *)s->x)[i]);
            if (s->y) mpq_clear(((mpq_t *)s->y)[i]);
        }
        mpq_clears(s->qresult, s->a, s->b, s->c, s->e, s->f, NULL);
    }
    release(s->x, s->length * width);
    if (s->y) release(s->y, s->length * width);
    release(s, sizeof(*s));
}

static __float128 run_quad(state *s) {
    __float128 *x = s->x, *y = s->y;
    int n = s->length;
    switch (s->op) {
        case ADD: return x[0] + y[0];
        case MUL: return x[0] * y[0];
        case DIV: return x[0] / y[0];
        case INVOICE: return x[0] - x[0] * y[0];
    }
    __float128 sum = 0, mean_x = 0, mean_y = 0;
    if (s->op >= COVARIANCE) {
        for (int i = 0; i < n; i++) { mean_x += x[i]; mean_y += y[i]; }
        mean_x /= n; mean_y /= n;
    }
    for (int i = 0; i < n; i++) {
        if (s->op == SUM) sum += x[i];
        else if (s->op == DOT) sum += x[i] * y[i];
        else {
            __float128 dx = x[i] - mean_x;
            sum += dx * (s->op == VARIANCE ? dx : y[i] - mean_y);
        }
    }
    return s->op >= COVARIANCE ? sum / n : sum;
}

static void run_exact(state *s) {
    mpq_t *x = s->x, *y = s->y;
    int n = s->length;
    switch (s->op) {
        case ADD: mpq_add(s->qresult, x[0], y[0]); return;
        case MUL: mpq_mul(s->qresult, x[0], y[0]); return;
        case DIV: mpq_div(s->qresult, x[0], y[0]); return;
        case INVOICE: mpq_mul(s->a, x[0], y[0]); mpq_sub(s->qresult, x[0], s->a); return;
    }
    mpq_set_ui(s->qresult, 0, 1);
    if (s->op >= COVARIANCE) {
        mpq_set_ui(s->a, 0, 1); mpq_set_ui(s->b, 0, 1); mpq_set_ui(s->f, n, 1);
        for (int i = 0; i < n; i++) {
            mpq_add(s->a, s->a, x[i]);
            if (s->op == COVARIANCE) mpq_add(s->b, s->b, y[i]);
        }
        mpq_div(s->a, s->a, s->f); mpq_div(s->b, s->b, s->f);
    }
    for (int i = 0; i < n; i++) {
        if (s->op == SUM) { mpq_add(s->qresult, s->qresult, x[i]); continue; }
        if (s->op == DOT) mpq_mul(s->c, x[i], y[i]);
        else {
            mpq_sub(s->c, x[i], s->a);
            if (s->op == VARIANCE) mpq_mul(s->c, s->c, s->c);
            else { mpq_sub(s->e, y[i], s->b); mpq_mul(s->c, s->c, s->e); }
        }
        mpq_add(s->qresult, s->qresult, s->c);
    }
    if (s->op >= COVARIANCE) mpq_div(s->qresult, s->qresult, s->f);
}

word drn_run(void *context) {
    state *s = context;
    if (!s->quad) {
        run_exact(s);
        return (word){mpz_get_ui(mpq_numref(s->qresult)), mpz_get_ui(mpq_denref(s->qresult))};
    }
    word bits;
    s->result = run_quad(s);
    memcpy(&bits, &s->result, sizeof(bits));
    return bits;
}

word drn_full(const operand *x, const operand *y, int n, int op, int quad) {
    void *s = drn_prepare(x, y, n, op, quad);
    word result = drn_run(s);
    drn_release(s);
    return result;
}

int drn_exact_text(void *context, char *text, int capacity) {
    state *s = context;
    const mpq_t *value = &s->qresult;
    if (mpz_sizeinbase(mpq_numref(*value), 10) + mpz_sizeinbase(mpq_denref(*value), 10) + 3 > (size_t)capacity)
        return 0;
    mpq_get_str(text, 10, *value);
    return 1;
}

int drn_retained_bytes(void *context) {
    state *s = context;
    if (s->quad) return s->length * 2 * sizeof(__float128);
    size_t retained = s->length * 2 * sizeof(mpq_t);
    mpq_t *x = s->x, *y = s->y;
    for (int i = 0; i < s->length; i++) {
        retained += (mpq_numref(x[i])->_mp_alloc + mpq_denref(x[i])->_mp_alloc +
            mpq_numref(y[i])->_mp_alloc + mpq_denref(y[i])->_mp_alloc) * sizeof(mp_limb_t);
    }
    return (int)retained;
}

// Complete canonical export with a caller-provided, bounded buffer per integer.
int drn_sum_export(void *context, unsigned char *num, unsigned char *den, size_t capacity,
                   size_t *nlen, size_t *dlen, int *sign) {
    state *s = context;
    run_exact(s);
    mpz_srcptr n = mpq_numref(s->qresult), d = mpq_denref(s->qresult);
    if ((mpz_sizeinbase(n, 2) + 7) / 8 > capacity || (mpz_sizeinbase(d, 2) + 7) / 8 > capacity)
        return 0;
    mpz_export(num, nlen, -1, 1, 0, 0, n);
    mpz_export(den, dlen, -1, 1, 0, 0, d);
    *sign = mpz_sgn(n);
    return 1;
}

int drn_sum_retained(void *context) {
    state *s = context;
    if (s->quad) return s->length * sizeof(__float128);
    size_t retained = s->length * sizeof(mpq_t);
    mpq_t *x = s->x;
    for (int i = 0; i < s->length; i++)
        retained += (mpq_numref(x[i])->_mp_alloc + mpq_denref(x[i])->_mp_alloc) * sizeof(mp_limb_t);
    return (int)retained;
}
