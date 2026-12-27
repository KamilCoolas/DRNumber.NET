#include <gmp.h>
#include <mpfr.h>
#include <quadmath.h>
#include <stdlib.h>

// 256 exact dyadic pairs. Storage persists across calls, including native outputs.
enum { N=256 };
static mpq_t a[N], b[N], c[N];
static mpfr_t x[N], y[N], z[N];
static __float128 u[N], v[N], w[N];
void init_vectors(int *p, int *q) {
    for(int i=0;i<N;i++) {
        mpq_inits(a[i],b[i],c[i],NULL);
        mpq_set_si(a[i],p[i],256);
        mpq_canonicalize(a[i]);
        mpq_set_si(b[i],q[i],1);
        mpfr_inits2(113,x[i],y[i],z[i],(mpfr_ptr)0);
        mpfr_set_q(x[i],a[i],MPFR_RNDN);
        mpfr_set_q(y[i],b[i],MPFR_RNDN);
        u[i]=(__float128)p[i]/256;
        v[i]=q[i];
    }
}
#define LOOP(expr) for(int i=0;i<N;i++){expr;}
#define OPS(a,b,c,d) switch(op){case 0: LOOP(a) break;case 1: LOOP(b) break;case 2: LOOP(c) break;case 3: LOOP(d) break;default: abort();}
#define F(op) mpfr_##op(z[i],x[i],y[i],MPFR_RNDN)
#define Q(op) mpq_##op(c[i],a[i],b[i])
void run_vectors(int type,int op) {
    if(type==0) { OPS(Q(add),Q(sub),Q(mul),Q(div)) }
    else if(type==1) { OPS(F(add),F(sub),F(mul),F(div)) }
    else { OPS(w[i]=u[i]+v[i],w[i]=u[i]-v[i],w[i]=u[i]*v[i],w[i]=u[i]/v[i]) }
}
int check_vectors(int type,double *expected) {
    for(int i=0;i<N;i++) {
        double r=expected[i];
        if(type==0 ? mpq_get_d(c[i])!=r : type==1 ? mpfr_cmp_d(z[i],r)!=0 : w[i]!=r) return 0;
    }
    return 1;
}
void free_vectors(void) {
    for(int i=0;i<N;i++){
        mpq_clears(a[i],b[i],c[i],NULL);
        mpfr_clears(x[i],y[i],z[i],(mpfr_ptr)0);
    }
}
